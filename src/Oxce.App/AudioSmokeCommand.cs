using System.Buffers.Binary;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Engine.Audio;
using Oxce.Formats.Audio;
using Oxce.Platform.Sdl;

/// <summary>
/// The unattended run of the sound alone, which needs no game: a quiet tone from a WAV file made in memory, on every voice of the mixer at once, and a short track that repeats and is decoded beside the device, for a second on the
/// system's device or the driver that the environment names. It fails when a voice or the track does not play to the end of the second, or when the device's callback fails or allocates.
/// </summary>
internal static class AudioSmokeCommand
{
    private const int SampleRate = 22_050;

    // The buses with one voice each.
    private static readonly AudioBus[] Single = [AudioBus.Ambient, AudioBus.UnitResponse];

    public static int Run(TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        var options = UserOptions.Defaults;
        if (!SdlAudioDevice.TryOpen(options.GetInt("audioSampleRate"), options.GetInt("audioChunkSize"), silent: false, out var device, out var reason))
        {
            error.WriteLine($"SDL3 audio smoke could not open a playback device: {reason}");
            return 1;
        }
        output.WriteLine($"Platform: {Environment.OSVersion.Platform} {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}");
        output.WriteLine($"SDL version: {SdlRuntimeInfo.Version}");
        output.WriteLine($"SDL audio driver: {device.Driver}");
        output.WriteLine($"SDL audio device: {device.SampleRate} Hz, {device.BufferFrames} frames");
        return Play(device, new DiagnosticCollector(), TimeSpan.FromSeconds(1), output, error);
    }

    /// <summary>Plays on the device, which it closes.</summary>
    /// <param name="device">The device.</param>
    /// <param name="diagnostics">Hears what goes wrong.</param>
    /// <param name="duration">How long it plays once the track is open.</param>
    /// <param name="output">Told what has played.</param>
    /// <param name="error">Told why it failed.</param>
    /// <param name="callbackPatience">How much longer it waits for the callback's first call, 30 seconds by default.</param>
    internal static int Play(IAudioDevice device, DiagnosticCollector diagnostics, TimeSpan duration, TextWriter output, TextWriter error, TimeSpan? callbackPatience = null)
    {
        var tone = Tone(SampleRate / 4);
        using var audio = new AudioService(() => device, diagnostics);
        var sound = SoundFileCodec.Decode(tone);
        var clip = PcmAudioClip.Over(sound.Samples, sound.SampleRate, sound.Channels);
        AudioBus[] buses = [.. Enumerable.Repeat(AudioBus.Effects, ManagedAudioMixer.DefaultMaximumEffectVoices), .. Enumerable.Repeat(AudioBus.UserInterface, ManagedAudioMixer.InterfaceVoices), .. Single];
        // All of them together are as loud as one tone at a half.
        var voices = Array.ConvertAll(buses, bus => device.Output.Play(clip, new AudioPlaybackOptions(bus, LoopCount: -1, Gain: 0.5f / buses.Length)));
        audio.PlayMusic("smoke", () => SoundFileCodec.OpenStream(() => new MemoryStream(tone)));
        // As the application's loop does; the track is opened beside it, for which a busy machine may take its time.
        bool Opening() => audio.Cues.Any(static cue => cue.Outcome == AudioCueOutcome.Loading);
        for (var start = Environment.TickCount64; Opening() && Environment.TickCount64 - start < 30_000; Thread.Sleep(10)) audio.Update();
        for (var start = Environment.TickCount64; Environment.TickCount64 - start < duration.TotalMilliseconds; Thread.Sleep(10)) audio.Update();
        // The device's thread may not have had its turn yet on a busy machine.
        var patience = (callbackPatience ?? TimeSpan.FromSeconds(30)).TotalMilliseconds;
        for (var start = Environment.TickCount64; audio.CallbackCost is { Calls: 0 } && Environment.TickCount64 - start < patience; Thread.Sleep(10)) audio.Update();
        var playing = voices.Count(static voice => voice.IsPlaying);
        var cost = audio.CallbackCost;
        output.WriteLine($"Voices: {playing} of {voices.Length}; track: {(audio.IsMusicPlaying ? $"playing as {audio.MusicFormat}" : "not playing")}; empty music buffers: {audio.EmptyMusicBuffers}{CampaignComposition.DescribeCost(cost)}");
        foreach (var told in diagnostics.Snapshot()) error.WriteLine($"{told.Code}: {told.Message}");
        if (device.HasFailed || playing != voices.Length || !audio.IsMusicPlaying || cost is { Calls: 0 } or { Allocates: true })
        {
            error.WriteLine("The SDL3 audio smoke failed: a voice, the track or the device's callback.");
            return 1;
        }
        output.WriteLine("SDL3 managed-mixer audio stream completed.");
        return 0;
    }

    /// <summary>A WAV file with 440 Hz at an eighth of the full loudness.</summary>
    private static byte[] Tone(int frames)
    {
        var file = new byte[44 + frames * 2];
        var span = file.AsSpan();
        "RIFF"u8.CopyTo(span);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], file.Length - 8);
        "WAVEfmt "u8.CopyTo(span[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(span[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(span[22..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(span[24..], SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..], SampleRate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(span[32..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(span[34..], 16);
        "data"u8.CopyTo(span[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[40..], frames * 2);
        for (var frame = 0; frame < frames; frame++)
            BinaryPrimitives.WriteInt16LittleEndian(span[(44 + frame * 2)..], (short)Math.Round(Math.Sin(2 * Math.PI * 440 * frame / SampleRate) * short.MaxValue / 8));
        return file;
    }
}
