namespace Oxce.Engine.Audio;

public enum AudioBus
{
    Effects,
    UserInterface,
    Ambient,
    UnitResponse,
    Music,
}

/// <param name="Bus">The bus.</param>
/// <param name="LoopCount">How often it is repeated after its first time; -1 for ever.</param>
/// <param name="Gain">The volume, from 0 to 1.</param>
/// <param name="Pan">From -1, left, to 1, right.</param>
/// <param name="OriginalSpeed">Whether it plays as fast as in the reference (<see cref="OriginalSampleSpeed"/>) and not as its rate says.</param>
public readonly record struct AudioPlaybackOptions(
    AudioBus Bus,
    int LoopCount = 0,
    float Gain = 1,
    float Pan = 0,
    bool OriginalSpeed = false)
{
    public void Validate()
    {
        if (!Enum.IsDefined(Bus))
        {
            throw new ArgumentOutOfRangeException(nameof(Bus));
        }

        if (LoopCount < -1)
        {
            throw new ArgumentOutOfRangeException(nameof(LoopCount));
        }

        if (!float.IsFinite(Gain) || Gain is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(Gain));
        }

        if (!float.IsFinite(Pan) || Pan is < -1 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(Pan));
        }
    }
}

public sealed class PcmAudioClip
{
    private readonly ReadOnlyMemory<short> _samples;

    /// <summary>A clip with a copy of the samples.</summary>
    public PcmAudioClip(ReadOnlySpan<short> interleavedSamples, int sampleRate, int channels)
        : this((ReadOnlyMemory<short>)interleavedSamples.ToArray(), sampleRate, channels)
    {
    }

    private PcmAudioClip(ReadOnlyMemory<short> interleavedSamples, int sampleRate, int channels)
    {
        if (interleavedSamples.IsEmpty)
        {
            throw new ArgumentException("A PCM clip must contain at least one sample frame.", nameof(interleavedSamples));
        }

        if (sampleRate is < 1 or > 384_000)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        }

        if (channels is < 1 or > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(channels));
        }

        if (interleavedSamples.Length % channels != 0)
        {
            throw new ArgumentException("Interleaved sample count must be divisible by the channel count.", nameof(interleavedSamples));
        }

        _samples = interleavedSamples;
        SampleRate = sampleRate;
        Channels = channels;
    }

    public int SampleRate { get; }

    public int Channels { get; }

    public int FrameCount => _samples.Length / Channels;

    public ReadOnlyMemory<short> Samples => _samples;

    /// <summary>A clip over samples that nobody changes any more, without a copy.</summary>
    public static PcmAudioClip Over(ReadOnlyMemory<short> interleavedSamples, int sampleRate, int channels) => new(interleavedSamples, sampleRate, channels);
}

public interface IAudioPlayback : IDisposable
{
    /// <summary>Whether the output took the clip; false when no voice was free or nothing plays at all.</summary>
    bool Started { get; }

    /// <summary>Whether it is not over yet; one that is paused still plays.</summary>
    bool IsPlaying { get; }

    /// <summary>Holds it where it is, or lets it go on from there.</summary>
    void SetPaused(bool paused);

    void Halt();
}

public interface IAudioOutput : IDisposable
{
    bool IsAvailable { get; }

    void SetBusGain(AudioBus bus, double gain);

    bool IsBusPlaying(AudioBus bus);

    void StopBus(AudioBus bus);

    IAudioPlayback Play(PcmAudioClip clip, AudioPlaybackOptions options);

    /// <summary>Plays a track while it is decoded; it repeats by itself. It can be played once, and whoever halts it stops it too.</summary>
    /// <param name="audio">The track.</param>
    /// <param name="bus">The bus.</param>
    /// <param name="originalSpeed"><see cref="AudioPlaybackOptions.OriginalSpeed"/>; it means nothing for a track that is synthesized.</param>
    IAudioPlayback PlayStream(StreamedAudio audio, AudioBus bus, bool originalSpeed = false);

    void PauseAll();

    void ResumeAll();

    void StopAll();
}

/// <summary>An open device of the system, with the output that is heard on it.</summary>
public interface IAudioDevice : IDisposable
{
    IAudioOutput Output { get; }

    /// <summary>Whether the device has stopped working since it was opened.</summary>
    bool HasFailed { get; }

    /// <summary>What its callback has cost so far; null for a device that has none.</summary>
    AudioCallbackCost? CallbackCost => null;
}

/// <summary>What a device's callback, which gives the samples and must be done before the last ones are over, has cost.</summary>
/// <param name="Calls">How many times samples were asked for.</param>
/// <param name="Buffer">How long the samples of the largest call are heard.</param>
/// <param name="Percentile99">The time that 99 of 100 of the last calls but the first stayed within.</param>
/// <param name="Slowest">The time of the slowest one but for the first, which has the compilation of its code in it.</param>
/// <param name="AllocatedBytes">What all calls together have allocated, without the first one, for which the runtime itself does once.</param>
/// <param name="AllocatingCalls">In how many calls that was. One may be none of the callback's: a collection of the garbage counts what is left of the thread's allocation buffer as allocated when it takes that away.</param>
public readonly record struct AudioCallbackCost(long Calls, TimeSpan Buffer, TimeSpan Percentile99, TimeSpan Slowest, long AllocatedBytes, long AllocatingCalls)
{
    /// <summary>Whether the callback itself allocates.</summary>
    public bool Allocates => AllocatingCalls > 1;
}

public interface IAudioSampleSource
{
    int SampleRate { get; }

    int Channels { get; }

    void Mix(Span<short> destination);
}
