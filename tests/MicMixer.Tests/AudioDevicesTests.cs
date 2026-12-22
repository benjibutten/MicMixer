using AwesomeAssertions;
using MicMixer.Audio;
using Xunit;

namespace MicMixer.Tests;

public sealed class AudioDevicesTests
{
    [Theory]
    [InlineData("CABLE Input (VB-Audio Virtual Cable)", true)]
    [InlineData("CABLE Output (VB-Audio Virtual Cable)", true)]
    [InlineData("CABLE-A Input (VB-Audio Cable A)", true)]
    [InlineData("Line 1 (Virtual Audio Cable)", true)]
    [InlineData("Voicemeeter Input (VB-Audio Voicemeeter VAIO)", true)]
    [InlineData("Speakers (Realtek(R) Audio)", false)]
    [InlineData("Microphone (Voicemod Virtual Audio Device (WDM))", false)]
    public void LooksLikeVirtualCable_ShouldRecognizeCommonCableDrivers(string name, bool expected)
    {
        AudioDevices.LooksLikeVirtualCable(new AudioDeviceOption("id", name)).Should().Be(expected);
    }

    [Theory]
    [InlineData("CABLE Input (VB-Audio Virtual Cable)", "CABLE Output (VB-Audio Virtual Cable)")]
    [InlineData("MicMixer Input (VB-Audio Virtual Cable)", "MicMixer Output (VB-Audio Virtual Cable)")]
    [InlineData("Line 1 (Virtual Audio Cable)", "Line 1 (Virtual Audio Cable)")]
    public void FindRecordingEnd_ShouldPairThePlaybackEndWithItsMicrophone(string playback, string expected)
    {
        var inputs = new List<AudioDeviceOption>
        {
            new("mic", "Microphone (Realtek(R) Audio)"),
            new("vb", "CABLE Output (VB-Audio Virtual Cable)"),
            new("renamed", "MicMixer Output (VB-Audio Virtual Cable)"),
            new("vac", "Line 1 (Virtual Audio Cable)")
        };

        AudioDevices.FindRecordingEnd(new AudioDeviceOption("out", playback), inputs)!.FriendlyName.Should().Be(expected);
    }

    [Fact]
    public void SelectCableOutput_ShouldPreferTheInputEnd_OverVbCables16ChannelEnd()
    {
        var outputs = new List<AudioDeviceOption>
        {
            new("speakers", "Speakers (Realtek(R) Audio)"),
            new("16ch", "CABLE In 16ch (VB-Audio Virtual Cable)"),
            new("input", "MicMixer Input (VB-Audio Virtual Cable)")
        };

        AudioDevices.SelectCableOutput(outputs, null)!.Id.Should().Be("input");
    }

    [Fact]
    public void SelectInput_ShouldNeverGuessTheCable_BecauseItWouldFeedTheMixBackIn()
    {
        var inputs = new List<AudioDeviceOption>
        {
            new("mic", "Microphone (Realtek(R) Audio)"),
            new("cable", "CABLE Output (VB-Audio Virtual Cable)")
        };

        AudioDevices.SelectInput(inputs, null, AudioDevices.LooksLikeVoiceModDevice, excludedId: "mic").Should().BeNull();
        AudioDevices.SelectInput(inputs, "cable", AudioDevices.LooksLikeVoiceModDevice, excludedId: "mic")!.Id.Should().Be("cable");
    }

    [Fact]
    public void SelectInput_ShouldNotGuessTheCableAsAMicrophone_WhenAnotherDeviceExists()
    {
        var inputs = new List<AudioDeviceOption>
        {
            new("cable", "CABLE Output (VB-Audio Virtual Cable)"),
            new("mic", "Microphone (Realtek(R) Audio)"),
            new("headset", "Headset Microphone (USB Audio)")
        };

        AudioDevices.SelectInput(inputs, null, AudioDevices.LooksLikeNormalMic)!.Id.Should().Be("mic");
        AudioDevices.SelectInput(inputs, null, AudioDevices.LooksLikeVoiceModDevice, excludedId: "mic")!.Id.Should().Be("headset");
    }

    [Fact]
    public void WithDefaultEntry_ShouldPutTheEntryFirst_NamedAfterTheWindowsDefaultDevice()
    {
        var mic = new AudioDeviceOption("mic", "Microphone (Realtek(R) Audio)");

        List<AudioDeviceOption> choices = AudioDevices.WithDefaultEntry([mic], mic);

        choices.Should().HaveCount(2);
        choices[0].Should().Be(new AudioDeviceOption(AudioDevices.DefaultDeviceId, "Windows default: Microphone (Realtek(R) Audio)"));
        choices[1].Should().Be(mic);
        AudioDevices.WithDefaultEntry([], null)[0].FriendlyName.Should().Be("Windows default (no device)");
    }

    [Fact]
    public void Select_ShouldReturnTheDefaultEntry_OnlyWhenItIsTheSavedChoice()
    {
        var mic = new AudioDeviceOption("mic", "Microphone (Realtek(R) Audio)");
        var speakers = new AudioDeviceOption("speakers", "Speakers (Realtek(R) Audio)");
        List<AudioDeviceOption> micChoices = AudioDevices.WithDefaultEntry([mic], mic);
        List<AudioDeviceOption> monitorChoices = AudioDevices.WithDefaultEntry([speakers], speakers);

        AudioDevices.SelectInput(micChoices, AudioDevices.DefaultDeviceId, AudioDevices.LooksLikeNormalMic)!.Id.Should().Be(AudioDevices.DefaultDeviceId);
        AudioDevices.SelectInput(micChoices, null, AudioDevices.LooksLikeNormalMic)!.Id.Should().Be("mic");
        AudioDevices.SelectInput(micChoices, "unplugged", AudioDevices.LooksLikeNormalMic)!.Id.Should().Be("mic");

        AudioDevices.SelectMonitor(monitorChoices, AudioDevices.DefaultDeviceId)!.Id.Should().Be(AudioDevices.DefaultDeviceId);
        AudioDevices.SelectMonitor(monitorChoices, null)!.Id.Should().Be("speakers");
        AudioDevices.SelectMonitor(AudioDevices.WithDefaultEntry([], null), "unplugged").Should().BeNull();
    }
}
