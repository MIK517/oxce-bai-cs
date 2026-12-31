using Oxce.Formats.Audio;

namespace Oxce.UnitTests.Engine;

/// <summary>A track of known samples, which tells what was done to it.</summary>
internal sealed class MadeAudioSource(short[] samples, int sampleRate = 8_000, int channels = 1) : PcmAudioSource
{
    private int _position;
    private bool _failed;

    public override int SampleRate => sampleRate;

    public override int Channels => channels;

    public override int Scale => Louder;

    public override bool HasOwnVolume => OwnVolume;

    public override bool IsSynthesized => Synthesized;

    /// <summary>How much louder than its samples it is.</summary>
    public int Louder { get; init; } = 1;

    /// <summary>Whether it has the volume as AdLib has it.</summary>
    public bool OwnVolume { get; init; }

    /// <summary>Whether it is made as it plays, as AdLib's and MIDI's are.</summary>
    public bool Synthesized { get; init; }

    /// <summary>The sample before which the source throws; -1 for none.</summary>
    public int FailAt { get; init; } = -1;

    /// <summary>What it throws there; null for damaged data.</summary>
    public Exception? FailWith { get; init; }

    /// <summary>Whether it is whole again after it has thrown once.</summary>
    public bool FailOnce { get; init; }

    public bool FailRewind { get; init; }

    public bool FailClose { get; init; }

    /// <summary>What a read says it has written, whatever it has.</summary>
    public int? Claims { get; init; }

    /// <summary>Whether nothing is left of the samples after a rewind.</summary>
    public bool OnlyOnce { get; init; }

    /// <summary>Called by each read, on the decoder's thread.</summary>
    public Action? Reading { get; set; }

    public int Reads { get; private set; }

    public int Rewinds { get; private set; }

    public int Closed { get; private set; }

    /// <summary>The thread that closed it.</summary>
    public int ClosedBy { get; private set; }

    /// <summary>Samples from 1 on, none of which is a silent one.</summary>
    public static short[] Ramp(int count) => [.. Enumerable.Range(0, count).Select(static index => (short)(index % 30_000 + 1))];

    public override int Read(Span<short> destination)
    {
        Reads++;
        Reading?.Invoke();
        ObjectDisposedException.ThrowIf(Closed != 0, this);
        var count = Math.Min(destination.Length, samples.Length - _position);
        if (FailAt >= 0 && _position + count > FailAt && !(FailOnce && _failed))
        {
            _failed = true;
            throw FailWith ?? new InvalidDataException("damaged");
        }
        samples.AsSpan(_position, count).CopyTo(destination);
        _position += count;
        return Claims ?? count;
    }

    public override void Rewind()
    {
        Rewinds++;
        if (FailRewind) throw new IOException("gone");
        _position = OnlyOnce ? samples.Length : 0;
    }

    protected override void Dispose(bool disposing)
    {
        Closed++;
        ClosedBy = Environment.CurrentManagedThreadId;
        base.Dispose(disposing);
        if (FailClose) throw new IOException("not closed");
    }
}
