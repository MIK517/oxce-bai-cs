namespace Oxce.Formats.Audio;

/// <summary>Turns the audio packets of a Vorbis stream into samples (Vorbis I, section 4.3).</summary>
internal sealed class VorbisDecoder
{
    private readonly VorbisFormat _format;
    private readonly VorbisSetup _setup;
    private readonly VorbisTransform _short;
    private readonly VorbisTransform _long;
    private readonly VorbisFloorCurve[] _curves;
    private readonly bool[] _isSilent;
    private readonly bool[] _isGroupSilent;
    private readonly float[][] _group;
    private readonly float[][] _spectra;
    private readonly float[] _block;
    // The second half of the last block of each channel.
    private readonly float[][] _last;
    private int _lastBlock;

    public VorbisDecoder(VorbisFormat format, VorbisSetup setup)
    {
        (_format, _setup) = (format, setup);
        _short = new(format.ShortBlock);
        _long = new(format.LongBlock);
        _curves = CreateAll(static () => new VorbisFloorCurve());
        _isSilent = new bool[format.Channels];
        _isGroupSilent = new bool[format.Channels];
        _group = new float[format.Channels][];
        _spectra = CreateAll(() => new float[format.LongBlock / 2]);
        _block = new float[format.LongBlock];
        _last = CreateAll(() => new float[format.LongBlock / 2]);
        Samples = CreateAll(() => new float[format.LongBlock / 2]);

        T[] CreateAll<T>(Func<T> create) => [.. Enumerable.Range(0, format.Channels).Select(_ => create())];
    }

    /// <summary>The samples of each channel that the last packet gave.</summary>
    public float[][] Samples { get; }

    /// <summary>The samples of a packet's block, or 0 for a packet that cannot be decoded. Two blocks that follow each other give a quarter of each of them.</summary>
    public int BlockLength(OggPacket packet) => _setup.ReadMode(new(packet.Data, packet.Length)) is { } mode ? Length(mode.IsLong) : 0;

    /// <summary>Decodes a packet into <see cref="Samples"/>.</summary>
    /// <returns>The sample frames; none for the first block, and for a packet that cannot be decoded, which leaves no trace.</returns>
    public int Decode(OggPacket packet)
    {
        var bits = new VorbisBits(packet.Data, packet.Length);
        if (_setup.ReadMode(bits) is not var (isLong, mapping)) return 0;
        var length = Length(isLong);
        // Whether the blocks on both sides are long. What counts here is the last block that was decoded.
        if (isLong) bits.Skip(2);
        if (bits.IsPastEnd) return 0;
        ReadSpectra(bits, mapping, length / 2);

        // The middles of the two blocks lie a quarter of each apart, and the shorter one's half is where they lie over each other.
        var frames = _lastBlock == 0 ? 0 : _lastBlock / 4 + length / 4;
        var overlap = Math.Min(_lastBlock, length) / 2;
        var overlapStart = _lastBlock / 4 - overlap / 2;
        var window = (overlap == _format.ShortBlock / 2 ? _short : _long).Window;
        var transform = isLong ? _long : _short;
        for (var channel = 0; channel < _format.Channels; channel++)
        {
            transform.Run(_spectra[channel], _block);
            var last = _last[channel].AsSpan();
            if (frames > 0)
            {
                var samples = Samples[channel].AsSpan(0, frames);
                last[..overlapStart].CopyTo(samples);
                var rising = _block.AsSpan(length / 4 - overlap / 2);
                for (var index = 0; index < overlap; index++) samples[overlapStart + index] = last[overlapStart + index] * window[overlap - 1 - index] + rising[index] * window[index];
                rising[overlap..(length / 2 - length / 4 + overlap / 2)].CopyTo(samples[(overlapStart + overlap)..]);
            }
            _block.AsSpan(length / 2, length / 2).CopyTo(last);
        }
        _lastBlock = length;
        return frames;
    }

    private int Length(bool isLong) => isLong ? _format.LongBlock : _format.ShortBlock;

    private void ReadSpectra(VorbisBits bits, VorbisMapping mapping, int lines)
    {
        for (var channel = 0; channel < _format.Channels; channel++)
        {
            _isSilent[channel] = !mapping.Submaps[mapping.Groups[channel]].Floor.Read(bits, _curves[channel]);
            _spectra[channel].AsSpan(0, lines).Clear();
        }
        // Of two coupled channels both are there if one is heard. A silent one stays silent in the end.
        Span<bool> isLeftOut = stackalloc bool[_format.Channels];
        _isSilent.CopyTo(isLeftOut);
        foreach (var (magnitude, angle) in mapping.Couplings)
            if (!isLeftOut[magnitude] || !isLeftOut[angle]) isLeftOut[magnitude] = isLeftOut[angle] = false;

        for (var index = 0; index < mapping.Submaps.Length; index++)
        {
            var count = 0;
            for (var channel = 0; channel < _format.Channels; channel++)
                if (mapping.Groups[channel] == index) (_group[count], _isGroupSilent[count++]) = (_spectra[channel], isLeftOut[channel]);
            mapping.Submaps[index].Residue.Decode(bits, _group.AsSpan(0, count), _isGroupSilent.AsSpan(0, count), lines);
        }

        for (var index = mapping.Couplings.Length - 1; index >= 0; index--)
            Uncouple(_spectra[mapping.Couplings[index].Magnitude].AsSpan(0, lines), _spectra[mapping.Couplings[index].Angle].AsSpan(0, lines));

        for (var channel = 0; channel < _format.Channels; channel++)
        {
            var spectrum = _spectra[channel].AsSpan(0, lines);
            if (_isSilent[channel]) spectrum.Clear();
            else mapping.Submaps[mapping.Groups[channel]].Floor.Apply(_curves[channel], spectrum);
        }
    }

    /// <summary>Two channels out of the larger of them and their difference.</summary>
    private static void Uncouple(Span<float> magnitudes, Span<float> angles)
    {
        for (var line = 0; line < magnitudes.Length; line++)
        {
            var (magnitude, angle) = (magnitudes[line], angles[line]);
            var other = magnitude > 0 == angle > 0 ? magnitude - angle : magnitude + angle;
            if (angle > 0) angles[line] = other;
            else (magnitudes[line], angles[line]) = (other, magnitude);
        }
    }
}

/// <summary>The inverse MDCT of blocks of one length, and their window (Vorbis I, section 1.3.2).</summary>
internal sealed class VorbisTransform
{
    // A transform of half as many lines is a Fourier transform of a quarter of them, with a turn before and after it.
    private readonly int _points;
    private readonly float[] _turnReal;
    private readonly float[] _turnImaginary;
    private readonly float[] _rootReal;
    private readonly float[] _rootImaginary;
    private readonly int[] _reversed;
    private readonly float[] _real;
    private readonly float[] _imaginary;

    public VorbisTransform(int length)
    {
        _points = length / 4;
        _turnReal = new float[_points];
        _turnImaginary = new float[_points];
        _rootReal = new float[_points / 2];
        _rootImaginary = new float[_points / 2];
        _reversed = new int[_points];
        _real = new float[_points];
        _imaginary = new float[_points];
        for (var point = 0; point < _points; point++)
        {
            var (sine, cosine) = Math.SinCos(-Math.PI * (4 * point + 0.5) / (2 * length));
            (_turnReal[point], _turnImaginary[point]) = ((float)cosine, (float)sine);
            _reversed[point] = _reversed[point / 2] / 2 | (point % 2 != 0 ? _points / 2 : 0);
        }
        for (var point = 0; point < _points / 2; point++)
        {
            var (sine, cosine) = Math.SinCos(-2 * Math.PI * point / _points);
            (_rootReal[point], _rootImaginary[point]) = ((float)cosine, (float)sine);
        }
        Window = new float[length / 2];
        for (var index = 0; index < Window.Length; index++)
        {
            var sine = Math.Sin((index + 0.5) / length * Math.PI);
            Window[index] = (float)Math.Sin(Math.PI / 2 * sine * sine);
        }
    }

    /// <summary>The rising half of the window; the falling one is its mirror image.</summary>
    public float[] Window { get; }

    /// <summary>The samples of a block, twice as many as the spectrum has lines, without the window.</summary>
    public void Run(ReadOnlySpan<float> spectrum, Span<float> block)
    {
        var lines = 2 * _points;
        for (var point = 0; point < _points; point++)
        {
            var (real, imaginary) = (spectrum[2 * point], spectrum[lines - 1 - 2 * point]);
            var target = _reversed[point];
            _real[target] = real * _turnReal[point] - imaginary * _turnImaginary[point];
            _imaginary[target] = real * _turnImaginary[point] + imaginary * _turnReal[point];
        }
        for (var half = 1; half < _points; half *= 2) Combine(half);

        // The cosines give half of the block; the rest of it mirrors them, with the sign turned but for the first quarter.
        var quarter = _points;
        for (var point = 0; point < _points; point++)
        {
            Place(2 * point, _real[point] * _turnReal[point] - _imaginary[point] * _turnImaginary[point], block, quarter);
            Place(lines - 1 - 2 * point, -(_real[point] * _turnImaginary[point] + _imaginary[point] * _turnReal[point]), block, quarter);
        }
    }

    private static void Place(int index, float value, Span<float> block, int quarter)
    {
        if (index >= quarter)
        {
            block[index - quarter] = value;
            block[3 * quarter - 1 - index] = -value;
        }
        else
        {
            block[3 * quarter - 1 - index] = -value;
            block[3 * quarter + index] = -value;
        }
    }

    private void Combine(int half)
    {
        var step = _points / (2 * half);
        for (var start = 0; start < _points; start += 2 * half)
        {
            var real = _real.AsSpan(start, 2 * half);
            var imaginary = _imaginary.AsSpan(start, 2 * half);
            for (var index = 0; index < half; index++)
            {
                var (rootReal, rootImaginary) = (_rootReal[index * step], _rootImaginary[index * step]);
                var turnedReal = real[half + index] * rootReal - imaginary[half + index] * rootImaginary;
                var turnedImaginary = real[half + index] * rootImaginary + imaginary[half + index] * rootReal;
                (real[half + index], imaginary[half + index]) = (real[index] - turnedReal, imaginary[index] - turnedImaginary);
                real[index] += turnedReal;
                imaginary[index] += turnedImaginary;
            }
        }
    }
}
