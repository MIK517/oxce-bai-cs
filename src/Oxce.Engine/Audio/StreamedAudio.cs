using Oxce.Formats.Audio;

namespace Oxce.Engine.Audio;

/// <summary>
/// A track that is decoded ahead of the device into a buffer (ADR 0057, "Music is streamed"). One thread decodes, <see cref="Run"/>'s, and one reads, the mixer's in the device's callback, which waits for nothing: the two share only
/// the counts of what was written and read. The thread that decodes closes the source, after its last piece; a track that is stopped before <see cref="Run"/> is closed by whoever stops it.
/// </summary>
public sealed class StreamedAudio
{
    /// <summary>
    /// What is decoded ahead: 352 KiB for stereo at 44,100 Hz. The decoder looks for room every quarter of a second, so the disk or the system may hold it up for 1.75 s before anything is missing. The WAV files of the
    /// private mods need far less: a piece takes about 0.01 ms, the slowest took 4.4 ms, and the slowest file opened in 20 ms. The rest is room for slower disks and decoders.
    /// </summary>
    public const int DefaultBufferMilliseconds = 2_000;

    /// <summary>The frames that are decoded at once.</summary>
    public const int PieceFrames = 4_096;

    private const int MinimumPieces = 2;

    private readonly PcmAudioSource _source;
    private readonly short[] _ring;
    private readonly int _frames;
    // Guards the states below, never the samples. The device's callback does not take it.
    private readonly object _gate = new();
    private int _remainingLoops;
    private bool _heardSinceStart;
    // The whole of a track that is shorter than a piece. An archive's file is opened again at each repeat, which would be thousands of times for one piece.
    private short[]? _short;
    private int _shortPosition;
    private bool _running;
    private bool _closed;
    private volatile bool _stopped;
    private volatile bool _ended;
    private volatile Exception? _failure;
    private long _written;
    private long _read;
    private long _emptyBuffers;

    /// <param name="source">The samples; they are this object's from now on.</param>
    /// <param name="loopCount">How often the track is repeated after its first time; -1 for ever.</param>
    /// <param name="bufferMilliseconds">How much is decoded ahead, rounded up to whole pieces.</param>
    public StreamedAudio(PcmAudioSource source, int loopCount = 0, int bufferMilliseconds = DefaultBufferMilliseconds)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        ArgumentOutOfRangeException.ThrowIfLessThan(loopCount, -1);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bufferMilliseconds);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bufferMilliseconds, 60_000);
        (SampleRate, Channels) = (source.SampleRate, source.Channels);
        if (SampleRate is < 1 or > PcmAudioSource.MaximumSampleRate) throw new ArgumentOutOfRangeException(nameof(source), "The sample rate is not supported.");
        if (Channels is < 1 or > PcmAudioSource.MaximumChannels) throw new ArgumentOutOfRangeException(nameof(source), "The channels are not supported.");
        (Scale, HasOwnVolume, IsSynthesized) = (source.Scale, source.HasOwnVolume, source.IsSynthesized);
        _remainingLoops = loopCount;
        var pieces = Math.Max(MinimumPieces, ((long)SampleRate * bufferMilliseconds / 1000 + PieceFrames - 1) / PieceFrames);
        _frames = checked((int)pieces * PieceFrames);
        _ring = new short[checked(_frames * Channels)];
    }

    public int SampleRate { get; }

    public int Channels { get; }

    /// <summary><see cref="PcmAudioSource.Scale"/>.</summary>
    public int Scale { get; }

    /// <summary><see cref="PcmAudioSource.HasOwnVolume"/>.</summary>
    public bool HasOwnVolume { get; }

    /// <summary><see cref="PcmAudioSource.IsSynthesized"/>.</summary>
    public bool IsSynthesized { get; }

    /// <summary>The frames that the buffer holds.</summary>
    public int BufferFrames => _frames;

    /// <summary>Whether nothing more is decoded: the track is over, or its source has failed.</summary>
    public bool Ended => _ended;

    /// <summary>What ended the track before its time; what was decoded until then is still heard.</summary>
    public Exception? Failure => _failure;

    /// <summary>Whether the source is closed.</summary>
    public bool IsClosed
    {
        get
        {
            lock (_gate) return _closed;
        }
    }

    /// <summary>The frames decoded so far.</summary>
    public long DecodedFrames => Volatile.Read(ref _written);

    /// <summary>How many of the device's buffers were not filled, since the decoder was late. The wait for the first frame is none.</summary>
    public long EmptyBuffers => Volatile.Read(ref _emptyBuffers);

    /// <summary>The frames that are there to be read.</summary>
    internal int AvailableFrames => (int)(Volatile.Read(ref _written) - Volatile.Read(ref _read));

    /// <summary>
    /// Decodes the next piece if there is room for it, over the end of the track into its next time without a gap. For the thread that decodes; before <see cref="Run"/> it is the one that made this object.
    /// </summary>
    /// <returns>Whether a piece was decoded and another may follow.</returns>
    public bool Fill()
    {
        if (_stopped || _ended || _frames - AvailableFrames < PieceFrames) return false;
        // The buffer has whole pieces and only the last one is short, so a piece never runs over its end.
        var written = _written;
        var piece = _ring.AsSpan((int)(written % _frames) * Channels, PieceFrames * Channels);
        var count = 0;
        var ended = false;
        try
        {
            while (true)
            {
                var read = ReadNext(piece[count..]);
                if (read < 0 || read > piece.Length - count || read % Channels != 0) throw new InvalidDataException("The source gave no whole frames.");
                count += read;
                _heardSinceStart |= read != 0;
                if (count == piece.Length) break;
                // A track without a single frame would be repeated here for ever.
                if (_remainingLoops == 0 || !_heardSinceStart)
                {
                    ended = true;
                    break;
                }
                // Whoever waits for the end waits for no other opening of the file.
                if (_stopped) break;
                if (_remainingLoops > 0) _remainingLoops--;
                _heardSinceStart = false;
                if (written == 0) _short ??= piece[..count].ToArray();
                if (_short is null) _source.Rewind();
                else _shortPosition = 0;
            }
        }
        catch (Exception error)
        {
            // Whatever a mod's file does to its decoder, the game goes on; the service tells of it.
            _failure = error;
            ended = true;
        }
        Volatile.Write(ref _written, written + count / Channels);
        // After the samples: who sees the end sees them too.
        if (ended) _ended = true;
        return !ended;
    }

    /// <summary>Decodes ahead until the track ends or is stopped, and closes the source. It holds its thread all the while.</summary>
    public void Run()
    {
        lock (_gate)
        {
            if (_running || _closed) return;
            _running = true;
        }
        // The callback signals nothing, so the room is looked for: often enough that at most an eighth of the buffer is missing.
        var pause = (int)Math.Max(1, _frames * 1000L / SampleRate / 8);
        while (true)
        {
            if (Fill()) continue;
            lock (_gate)
            {
                if (_stopped || _ended) break;
                Monitor.Wait(_gate, pause);
            }
        }
        CloseSource();
        lock (_gate)
        {
            (_running, _closed) = (false, true);
            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>Ends the decoding without waiting for it. What is in the buffer stays, so the voice has to be halted too.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            _stopped = true;
            Monitor.PulseAll(_gate);
            if (_running || _closed) return;
            _closed = true;
        }
        CloseSource();
    }

    /// <summary>Waits, after a <see cref="Stop"/>, until the source is closed.</summary>
    public void WaitUntilClosed()
    {
        lock (_gate)
        {
            while (_running) Monitor.Wait(_gate);
        }
    }

    /// <summary>One of the available frames, counted from the next one. For the thread that reads.</summary>
    internal ReadOnlySpan<short> Frame(int ahead) => _ring.AsSpan((int)((_read + ahead) % _frames) * Channels, Channels);

    /// <summary>Gives the room of that many frames back.</summary>
    internal void Release(int frames) => Volatile.Write(ref _read, _read + frames);

    /// <summary>The device wanted a frame that is not there yet.</summary>
    internal void CountEmptyBuffer()
    {
        if (_read != 0) Volatile.Write(ref _emptyBuffers, _emptyBuffers + 1);
    }

    private int ReadNext(Span<short> destination)
    {
        if (_short is null) return _source.Read(destination);
        var count = Math.Min(_short.Length - _shortPosition, destination.Length);
        _short.AsSpan(_shortPosition, count).CopyTo(destination);
        _shortPosition += count;
        return count;
    }

    private void CloseSource()
    {
        try
        {
            _source.Dispose();
        }
        catch (Exception error)
        {
            _failure ??= error;
        }
    }
}
