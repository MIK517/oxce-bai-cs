using Oxce.Engine.Audio;

namespace Oxce.UnitTests.Engine;

/// <summary>A sound device that is heard by a test: what is played, on which bus, and the volumes. A voice plays until its bus is stopped or <see cref="End"/>.</summary>
internal sealed class RecordingAudioDevice : IAudioDevice, IAudioOutput
{
    private readonly HashSet<AudioBus> _playing = [];

    public List<(short FirstSample, AudioPlaybackOptions Options)> Played { get; } = [];

    /// <summary>The tracks, with what was done to each: "paused", "resumed", "halted", or "halted late" when its source was closed under the voice.</summary>
    public List<(StreamedAudio Audio, AudioBus Bus, List<string> Done)> Streams { get; } = [];

    /// <summary>Whether each track was asked for at the reference's speed.</summary>
    public List<bool> OriginalSpeeds { get; } = [];

    public Dictionary<AudioBus, double> Gains { get; } = [];

    public List<AudioBus> Stopped { get; } = [];

    /// <summary>Whether no voice is free.</summary>
    public bool Full { get; set; }

    public bool HasFailed { get; set; }

    public bool Disposed { get; private set; }

    public IAudioOutput Output => this;

    public bool IsAvailable => !Disposed;

    public void End(AudioBus bus) => _playing.Remove(bus);

    // As the mixer refuses it, in the middle of the game.
    public void SetBusGain(AudioBus bus, double gain) => Gains[bus] = gain is >= 0 and <= 1 ? gain : throw new ArgumentOutOfRangeException(nameof(gain));

    public bool IsBusPlaying(AudioBus bus) => _playing.Contains(bus);

    public void StopBus(AudioBus bus)
    {
        Stopped.Add(bus);
        End(bus);
    }

    public IAudioPlayback Play(PcmAudioClip clip, AudioPlaybackOptions options)
    {
        if (Full) return new Playback(false);
        options.Validate();
        Played.Add((clip.Samples.Span[0], options));
        _playing.Add(options.Bus);
        return new Playback(true);
    }

    public IAudioPlayback PlayStream(StreamedAudio audio, AudioBus bus, bool originalSpeed = false)
    {
        if (Full) return new Playback(false);
        OriginalSpeeds.Add(originalSpeed);
        var done = new List<string>();
        Streams.Add((audio, bus, done));
        _playing.Add(bus);
        return new StreamPlayback(this, audio, bus, done);
    }

    public void PauseAll() => throw new NotSupportedException();

    public void ResumeAll() => throw new NotSupportedException();

    public void StopAll() => throw new NotSupportedException();

    public void Dispose() => Disposed = true;

    private sealed record Playback(bool Started) : IAudioPlayback
    {
        public bool IsPlaying => Started;

        public void SetPaused(bool paused) => throw new NotSupportedException();

        public void Halt()
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class StreamPlayback(RecordingAudioDevice device, StreamedAudio audio, AudioBus bus, List<string> done) : IAudioPlayback
    {
        public bool Started => true;

        public bool IsPlaying => !done.Exists(static what => what.StartsWith("halted", StringComparison.Ordinal)) && device.IsBusPlaying(bus);

        public void SetPaused(bool paused) => done.Add(paused ? "paused" : "resumed");

        public void Halt() => done.Add(audio.IsClosed ? "halted late" : "halted");

        public void Dispose() => Halt();
    }
}
