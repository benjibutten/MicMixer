using NAudio.CoreAudioApi;

namespace MicMixer.Audio;

internal sealed record AudioDeviceOption(string Id, string FriendlyName);

/// <summary>
/// The active endpoints of both directions, and the ones Windows uses by default.
/// A default is null when the direction has no device.
/// </summary>
internal sealed record ActiveAudioDevices(
    List<AudioDeviceOption> Inputs,
    List<AudioDeviceOption> Outputs,
    AudioDeviceOption? DefaultInput,
    AudioDeviceOption? DefaultOutput);

/// <summary>
/// Active Windows audio endpoints, and how MicMixer recognizes and pre-selects them.
/// Windows has no "virtual device" flag, so recognition is by driver naming.
/// </summary>
internal static class AudioDevices
{
    /// <summary>Saved in place of an endpoint id by a choice that follows the Windows default device.</summary>
    public const string DefaultDeviceId = "default";

    public static ActiveAudioDevices EnumerateActive()
    {
        using var enumerator = new MMDeviceEnumerator();
        return new ActiveAudioDevices(
            Read(enumerator, DataFlow.Capture),
            Read(enumerator, DataFlow.Render),
            ReadDefault(enumerator, DataFlow.Capture),
            ReadDefault(enumerator, DataFlow.Render));
    }

    /// <summary>
    /// <paramref name="devices"/> with the entry that follows the Windows default device
    /// first, named after the device it currently means.
    /// </summary>
    public static List<AudioDeviceOption> WithDefaultEntry(IEnumerable<AudioDeviceOption> devices, AudioDeviceOption? windowsDefault)
    {
        string name = windowsDefault == null ? "Windows default (no device)" : $"Windows default: {windowsDefault.FriendlyName}";
        return [new AudioDeviceOption(DefaultDeviceId, name), .. devices];
    }

    private static AudioDeviceOption? ReadDefault(MMDeviceEnumerator enumerator, DataFlow dataFlow)
    {
        if (!enumerator.TryGetDefaultAudioEndpoint(dataFlow, Role.Console, out MMDevice? device) || device == null)
        {
            return null;
        }

        using (device)
        {
            return new AudioDeviceOption(device.ID, device.FriendlyName);
        }
    }

    private static List<AudioDeviceOption> Read(MMDeviceEnumerator enumerator, DataFlow dataFlow)
    {
        var options = new List<AudioDeviceOption>();
        foreach (MMDevice device in enumerator.EnumerateAudioEndPoints(dataFlow, DeviceState.Active))
        {
            using (device)
            {
                options.Add(new AudioDeviceOption(device.ID, device.FriendlyName));
            }
        }

        return options;
    }

    /// <summary>
    /// Either end of VB-CABLE (all variants), Virtual Audio Cable ("Line 1 (Virtual Audio Cable)")
    /// or Voicemeeter.
    /// </summary>
    public static bool LooksLikeVirtualCable(AudioDeviceOption device)
    {
        string name = device.FriendlyName;
        return name.Contains("vb-audio", StringComparison.OrdinalIgnoreCase)
            || name.Contains("virtual cable", StringComparison.OrdinalIgnoreCase)
            || name.Contains("virtual audio cable", StringComparison.OrdinalIgnoreCase)
            || name.Contains("cable input", StringComparison.OrdinalIgnoreCase)
            || name.Contains("cable output", StringComparison.OrdinalIgnoreCase)
            || name.Contains("voicemeeter", StringComparison.OrdinalIgnoreCase);
    }

    public static bool LooksLikeVoiceModDevice(AudioDeviceOption device)
    {
        string name = device.FriendlyName;
        return name.Contains("voicemod", StringComparison.OrdinalIgnoreCase)
            || name.Contains("voice mod", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A physical microphone: neither a voice changer nor the recording end of a cable.</summary>
    public static bool LooksLikeNormalMic(AudioDeviceOption device) =>
        !LooksLikeVoiceModDevice(device) && !LooksLikeVirtualCable(device);

    /// <summary>
    /// The recording device a game should use for the cable MicMixer plays into:
    /// VB-CABLE pairs "CABLE Input" with "CABLE Output", Virtual Audio Cable uses
    /// the same name for both ends.
    /// </summary>
    public static AudioDeviceOption? FindRecordingEnd(AudioDeviceOption playbackEnd, IReadOnlyList<AudioDeviceOption> inputs)
    {
        string swapped = playbackEnd.FriendlyName.Replace("input", "Output", StringComparison.OrdinalIgnoreCase);
        return inputs.FirstOrDefault(device => string.Equals(device.FriendlyName, swapped, StringComparison.OrdinalIgnoreCase))
            ?? inputs.FirstOrDefault(device => string.Equals(device.FriendlyName, playbackEnd.FriendlyName, StringComparison.OrdinalIgnoreCase))
            ?? inputs.FirstOrDefault(LooksLikeVirtualCable);
    }

    public static AudioDeviceOption? SelectInput(
        IReadOnlyList<AudioDeviceOption> devices,
        string? preferredId,
        Func<AudioDeviceOption, bool> heuristic,
        string? excludedId = null)
    {
        // The recording end of a cable is a microphone to Windows, but as a source it
        // would feed the mix back into itself. It is never guessed; no device is safer.
        var guessable = Guessable(devices).Where(device => device.Id != excludedId);
        return devices.FirstOrDefault(device => device.Id == preferredId)
            ?? guessable.FirstOrDefault(heuristic)
            ?? guessable.FirstOrDefault(device => !LooksLikeVirtualCable(device));
    }

    public static AudioDeviceOption? SelectCableOutput(IReadOnlyList<AudioDeviceOption> devices, string? preferredId)
    {
        return devices.FirstOrDefault(device => device.Id == preferredId)
            ?? FindCablePlaybackEnd(devices)
            ?? devices.FirstOrDefault();
    }

    /// <summary>
    /// The end of a virtual cable to play the mix into. An end named "Input" comes first,
    /// so VB-CABLE's "CABLE Input" wins over its "CABLE In 16ch" whatever order Windows lists them in.
    /// </summary>
    public static AudioDeviceOption? FindCablePlaybackEnd(IEnumerable<AudioDeviceOption> outputs) =>
        outputs.Where(LooksLikeVirtualCable)
            .OrderByDescending(device => device.FriendlyName.Contains("Input", StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault();

    public static AudioDeviceOption? SelectMonitor(IReadOnlyList<AudioDeviceOption> devices, string? preferredId)
    {
        return devices.FirstOrDefault(device => device.Id == preferredId)
            ?? Guessable(devices).FirstOrDefault(device => !LooksLikeVirtualCable(device))
            ?? Guessable(devices).FirstOrDefault();
    }

    /// <summary>The devices a guess may land on. Following the Windows default is only ever a deliberate choice.</summary>
    private static IEnumerable<AudioDeviceOption> Guessable(IEnumerable<AudioDeviceOption> devices) =>
        devices.Where(device => device.Id != DefaultDeviceId);
}
