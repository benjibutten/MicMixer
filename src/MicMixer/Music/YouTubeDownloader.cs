using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using MicMixer.Admin;
using Serilog;

namespace MicMixer.Music;

public readonly record struct DownloadProgress(double? Percent, string Status);

/// <summary>
/// Converts a video URL to an MP3 in the music folder by invoking yt-dlp.
/// </summary>
public sealed partial class YouTubeDownloader
{
    /// <summary>
    /// YouTube player clients to try, in order. The audio URLs handed out for the
    /// default clients are rejected with HTTP 403 once the transfer starts, while the
    /// embedded-web client still serves usable ones. Videos that disallow embedding
    /// (age-restricted ones, for example) fail on that client instead, so yt-dlp's own
    /// defaults remain as a second attempt.
    /// </summary>
    private static readonly string?[] PlayerClients = ["web_embedded", null];

    private readonly ToolBootstrapper _tools;

    public YouTubeDownloader(ToolBootstrapper tools)
    {
        _tools = tools;
    }

    /// <summary>
    /// Downloads and converts the given URL. Returns the path to the created MP3
    /// when yt-dlp reported it, otherwise null (caller refreshes the playlist regardless).
    /// </summary>
    public async Task<string?> DownloadAudioAsync(
        string url,
        string destinationFolder,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destinationFolder);
        Log.Information("Starting yt-dlp download for {Url}.", url);

        string? lastError = null;
        bool isYouTubeUrl = DownloadUrlValidator.IsYouTubeUrl(url);
        string?[] playerClients = isYouTubeUrl ? PlayerClients : [null];

        foreach (string? playerClient in playerClients)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (lastError != null)
            {
                progress?.Report(new DownloadProgress(null, "Retrying..."));
            }

            (string? resultPath, string? error) = await RunYtDlpAsync(
                url, destinationFolder, playerClient, progress, cancellationToken);

            if (error == null)
            {
                Log.Information("yt-dlp finished: {ResultPath}.", resultPath ?? "(unknown file)");
                return resultPath;
            }

            Log.Warning(
                "yt-dlp failed using player client {PlayerClient}: {Error}",
                playerClient ?? "(yt-dlp default)",
                error);
            lastError = error;
        }

        throw new InvalidOperationException(lastError ?? "yt-dlp failed without an error message.");
    }

    internal IReadOnlyList<string> BuildArguments(string url, string destinationFolder, string? playerClient)
    {
        var arguments = new List<string>
        {
            "-x",
            "--audio-format", "mp3",
            "--audio-quality", "0",
            "--ffmpeg-location", _tools.ToolsDirectory,
            "--no-playlist",
            // Last line of defence: even if a link slips past DownloadUrlValidator and
            // resolves to a playlist, only its first entry is ever fetched.
            "--playlist-items", "1",
            "--newline",
            "--no-simulate",
            "--print", "after_move:filepath",
            // --print implies quiet mode, which hides both [download] and [ExtractAudio].
            "--no-quiet",
            "-o", Path.Combine(destinationFolder, "%(title)s.%(ext)s")
        };

        if (DownloadUrlValidator.IsYouTubeUrl(url))
        {
            // Solving YouTube's "n" challenge needs a JavaScript runtime; without one
            // the media URLs stay scrambled and the transfer fails with HTTP 403.
            arguments.Add("--js-runtimes");
            arguments.Add("deno:" + _tools.DenoPath);
        }

        if (playerClient != null)
        {
            arguments.Add("--extractor-args");
            arguments.Add("youtube:player_client=" + playerClient);
        }

        arguments.Add(url);
        return arguments;
    }

    /// <summary>
    /// Runs yt-dlp once. Returns the created file (when yt-dlp reported one) and the
    /// error message, which is null exactly when the run succeeded.
    /// </summary>
    private async Task<(string? ResultPath, string? Error)> RunYtDlpAsync(
        string url,
        string destinationFolder,
        string? playerClient,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        string? resultPath = null;
        var errorOutput = new StringBuilder();
        var arguments = BuildArguments(url, destinationFolder, playerClient);

        void OnOutputLine(string line)
        {
            if (ParseProgress(line) is { } update)
            {
                progress?.Report(update);
            }
            else if (line.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) && Path.IsPathRooted(line))
            {
                resultPath = line.Trim();
            }
        }

        void OnErrorLine(string line)
        {
            errorOutput.AppendLine(line);
            Log.Debug("yt-dlp stderr: {Line}", line);
        }

        int exitCode = await RunToolAsync(_tools.YtDlpPath, arguments, OnOutputLine, OnErrorLine, cancellationToken);

        return exitCode == 0
            ? (resultPath, null)
            : (null, ExtractErrorMessage(errorOutput.ToString()));
    }

    private static async Task<int> RunToolAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        Action<string> onOutputLine,
        Action<string> onErrorLine,
        CancellationToken cancellationToken)
    {
        // yt-dlp (Python) writes piped output in the ANSI code page by default,
        // which mangles titles like "I'm Fine" (U+2019). Force UTF-8 end to end.
        var environment = new Dictionary<string, string> { ["PYTHONIOENCODING"] = "utf-8" };

        // The tools live in the user's profile, where any program the user runs can
        // replace them, and yt-dlp unpacks the libraries it loads into %TEMP%. Run as
        // administrator, any of those programs could get administrator rights through it.
        if (Elevation.IsElevated)
        {
            return await UnelevatedProcess.RunAsync(
                fileName, arguments, environment, onOutputLine, onErrorLine, cancellationToken);
        }

        return await RunProcessAsync(
            fileName, arguments, environment, onOutputLine, onErrorLine, cancellationToken);
    }

    /// <summary>
    /// Runs <paramref name="fileName"/> to completion with nothing to read on standard
    /// input, passing every line it writes to <paramref name="onOutputLine"/> or
    /// <paramref name="onErrorLine"/>, and returns its exit code. Cancelling ends the
    /// program and everything it started, then throws <see cref="OperationCanceledException"/>.
    /// </summary>
    internal static async Task<int> RunProcessAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string> environment,
        Action<string> onOutputLine,
        Action<string> onErrorLine,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(fileName, arguments)
        {
            CreateNoWindow = true,
            KillOnParentExit = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach ((string name, string value) in environment)
        {
            startInfo.Environment[name] = value;
        }

        using Process process = Process.Start(startInfo)!;
        try
        {
            // A tool that asks a question gets end-of-file, not a wait for an answer nobody can type.
            process.StandardInput.Close();

            await foreach (ProcessOutputLine line in process.ReadAllLinesAsync(cancellationToken).ConfigureAwait(false))
            {
                if (line.StandardError)
                {
                    onErrorLine(line.Content);
                }
                else
                {
                    onOutputLine(line.Content);
                }
            }

            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return process.ExitCode;
        }
        finally
        {
            // Cancelling stops the reading but leaves the tool running.
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    private static string ExtractErrorMessage(string stderr)
    {
        var lines = stderr
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        return lines.LastOrDefault(line => line.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
            ?? lines.LastOrDefault()
            ?? "yt-dlp failed without an error message.";
    }

    internal static DownloadProgress? ParseProgress(string line)
    {
        if (line.StartsWith("[ExtractAudio]", StringComparison.Ordinal))
        {
            return new DownloadProgress(null, "Converting to MP3...");
        }

        var match = DownloadPercentRegex().Match(line);
        if (match.Success && double.TryParse(
                match.Groups[1].ValueSpan,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out double percent))
        {
            return new DownloadProgress(percent, "Downloading...");
        }

        return null;
    }

    // A [download] Destination line can contain a percentage in the title.
    [GeneratedRegex(@"^\[download\]\s+(\d+(?:\.\d+)?)%")]
    private static partial Regex DownloadPercentRegex();
}
