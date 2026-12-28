namespace Oxce.Formats.Audio;

/// <summary>
/// Samples that are decoded in pieces, for what is too long to be held whole (ADR 0057, "Music is streamed"). It belongs to one thread at a time. A file is a mod's and may be damaged: <see cref="Read"/> and
/// <see cref="Rewind"/> throw <see cref="InvalidDataException"/> or <see cref="IOException"/> then.
/// </summary>
public abstract class PcmAudioSource : IDisposable
{
    public const int MaximumSampleRate = 384_000;
    public const int MaximumChannels = 8;

    /// <summary>The sample frames in a second; it stays the same.</summary>
    public abstract int SampleRate { get; }

    /// <summary>The samples of a frame; it stays the same.</summary>
    public abstract int Channels { get; }

    /// <summary>The next interleaved samples.</summary>
    /// <param name="destination">Room for whole frames.</param>
    /// <returns>How many samples were written, in whole frames. Fewer than there is room for means that the end was reached.</returns>
    public abstract int Read(Span<short> destination);

    /// <summary>Back to the first sample, by a seek or by opening the file again.</summary>
    public abstract void Rewind();

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
    }
}
