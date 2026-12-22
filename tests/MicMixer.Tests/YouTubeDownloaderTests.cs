using System.Diagnostics;
using System.IO;
using AwesomeAssertions;
using MicMixer.Music;
using Xunit;

namespace MicMixer.Tests;

public sealed class YouTubeDownloaderTests
{
    private static readonly Dictionary<string, string> NoEnvironment = [];

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=Rj8k5oync78", "web_embedded")]
    [InlineData("https://example.com/song.m4a", null)]
    public void BuildArguments_ShouldKeepProgressAndConversionVisible_WhenPrintingTheFinalPath(
        string url, string? playerClient)
    {
        var downloader = new YouTubeDownloader(new ToolBootstrapper());

        var arguments = downloader.BuildArguments(url, @"C:\Music", playerClient);

        arguments.Should().ContainInOrder("--print", "after_move:filepath", "--no-quiet");
        arguments.Should().Contain("--newline");
        arguments.Should().Contain("--no-simulate");
    }

    [Fact]
    public void ParseProgress_ShouldIgnorePercentagesInTheDestinationAndTitle()
    {
        YouTubeDownloader.ParseProgress(@"[download] Destination: C:\Music\100% mix.m4a").Should().BeNull();
        YouTubeDownloader.ParseProgress(@"C:\Music\100% mix.mp3").Should().BeNull();
        YouTubeDownloader.ParseProgress("[download]    6.9% of  101.05KiB at  227.31KiB/s ETA 00:00")
            .Should().Be(new DownloadProgress(6.9, "Downloading..."));
        YouTubeDownloader.ParseProgress("[download] 100% of  101.05KiB in 00:00:00")
            .Should().Be(new DownloadProgress(100, "Downloading..."));
        YouTubeDownloader.ParseProgress(@"[ExtractAudio] Destination: C:\Music\100% mix.mp3")
            .Should().Be(new DownloadProgress(null, "Converting to MP3..."));
    }

    [Fact]
    public async Task RunProcessAsync_ShouldPassLinesAndExitCode_WhenTheToolFinishes()
    {
        var output = new List<string>();
        var error = new List<string>();

        int exitCode = await YouTubeDownloader.RunProcessAsync(
            SystemTool("cmd.exe"),
            ["/d", "/c", "echo %GREETING%& echo oops>&2& exit 3"],
            new Dictionary<string, string> { ["GREETING"] = "hello" },
            output.Add,
            error.Add,
            TestContext.Current.CancellationToken);

        exitCode.Should().Be(3);
        output.Should().Equal("hello");
        error.Should().Equal("oops");
    }

    [Fact]
    public async Task RunProcessAsync_ShouldGiveEndOfFile_WhenTheToolReadsStandardInput()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));

        // findstr reads standard input until it ends, and exits with 1 when no line matched.
        int exitCode = await YouTubeDownloader.RunProcessAsync(
            SystemTool("findstr.exe"), ["x"], NoEnvironment, _ => { }, _ => { }, timeout.Token);

        exitCode.Should().Be(1);
    }

    [Fact]
    public async Task RunProcessAsync_ShouldEndTheTool_WhenCancelled()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromSeconds(10));
        int toolId = 0;

        Func<Task> run = () => YouTubeDownloader.RunProcessAsync(
            Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            ["-NoProfile", "-Command", "$PID; Start-Sleep 60"],
            NoEnvironment,
            line =>
            {
                toolId = int.Parse(line);
                cancellation.Cancel();
            },
            _ => { },
            cancellation.Token);

        await run.Should().ThrowAsync<OperationCanceledException>();
        toolId.Should().BePositive();
        HasEnded(toolId).Should().BeTrue();
    }

    private static string SystemTool(string name) => Path.Combine(Environment.SystemDirectory, name);

    private static bool HasEnded(int processId)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);
            return process.WaitForExit(TimeSpan.FromSeconds(5));
        }
        catch (ArgumentException)
        {
            return true;
        }
    }
}
