using Oxce.Engine.Audio;

namespace Oxce.UnitTests.Engine;

/// <summary>A sound device that is heard by a test: what is played, on which bus, and the volumes. A voice plays until its bus is stopped or <see cref="End"/>.</summary>
internal sealed class RecordingAudioDevice : IAudioDevice, IAudioOutput
{
    private readonly HashSet<AudioBus> _playing = [];

    public List<(short FirstSample, AudioPlaybackOptions Options)> Played { get; } = [];

    public Dictionary<AudioBus, double> Gains { get; } = [];

    public List<AudioBus> Stopped { get; } = [];

    /// <summary>Whether no voice is free.</summary>
    public bool Full { get; set; }

    public bool HasFailed { get; set; }

    public bool Disposed { get; private set; }

    public IAudioOutput Output => this;

    public bool IsAvailable => !Disposed;

    public void End(AudioBus bus) => _playing.Remove(bus);

    public void SetBusGain(AudioBus bus, double gain) => Gains[bus] = gain;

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

    public void PauseAll() => throw new NotSupportedException();

    public void ResumeAll() => throw new NotSupportedException();

    public void StopAll() => throw new NotSupportedException();

    public void Dispose() => Disposed = true;

    private sealed record Playback(bool Started) : IAudioPlayback
    {
        public bool IsPlaying => Started;

        public void Halt()
        {
        }

        public void Dispose()
        {
        }
    }
}
