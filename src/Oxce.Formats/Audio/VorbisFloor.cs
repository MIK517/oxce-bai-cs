namespace Oxce.Formats.Audio;

/// <summary>What a packet tells of the floor of one channel.</summary>
internal sealed class VorbisFloorCurve
{
    /// <summary>The heights of a <see cref="VorbisLineFloor"/>.</summary>
    public int[] Heights { get; } = new int[VorbisLineFloor.MaximumPoints];

    /// <summary>Which of its points are corners of the curve. The others lie on the line between two of them.</summary>
    public bool[] IsCorner { get; } = new bool[VorbisLineFloor.MaximumPoints];

    /// <summary>The angles of a <see cref="VorbisFilterFloor"/>.</summary>
    public float[] Angles { get; } = new float[VorbisFilterFloor.MaximumOrder];

    public double Amplitude { get; set; }
}

/// <summary>The rough shape of a spectrum (Vorbis I, sections 6 and 7).</summary>
internal abstract class VorbisFloor
{
    /// <summary>Reads the curve of a channel.</summary>
    /// <returns>False if the channel is silent, also when the packet ends in the curve.</returns>
    public abstract bool Read(VorbisBits bits, VorbisFloorCurve curve);

    /// <summary>Multiplies the lines of the spectrum by the curve.</summary>
    public abstract void Apply(VorbisFloorCurve curve, Span<float> spectrum);

    public static VorbisFloor Create(VorbisBits bits, VorbisCodebook[] codebooks) => bits.Read(16) switch
    {
        0 => new VorbisFilterFloor(bits, codebooks),
        1 => new VorbisLineFloor(bits, codebooks),
        var kind => throw new InvalidDataException($"The Vorbis file has a floor of the unknown kind {kind}."),
    };

    protected static VorbisCodebook Book(VorbisCodebook[] codebooks, int index) =>
        index < codebooks.Length ? codebooks[index] : throw new InvalidDataException("A Vorbis floor names a codebook that is not there.");
}

/// <summary>Floor 0: the response of a filter, told by the angles of its line spectral pairs. No encoder of today writes it.</summary>
internal sealed class VorbisFilterFloor : VorbisFloor
{
    public const int MaximumOrder = 255;

    private readonly int _order;
    private readonly int _sampleRate;
    private readonly int _barkSteps;
    private readonly int _amplitudeBits;
    private readonly int _amplitudeOffset;
    private readonly VorbisCodebook[] _books;
    // The cosine for each line of the spectrum, for the two lengths of a block.
    private readonly Dictionary<int, float[]> _cosines = [];

    public VorbisFilterFloor(VorbisBits bits, VorbisCodebook[] codebooks)
    {
        _order = bits.Read(8);
        _sampleRate = bits.Read(16);
        _barkSteps = bits.Read(16);
        _amplitudeBits = bits.Read(6);
        _amplitudeOffset = bits.Read(8);
        _books = new VorbisCodebook[bits.Read(4) + 1];
        if (_order == 0 || _sampleRate == 0 || _barkSteps == 0) throw new InvalidDataException("A Vorbis floor has no order, rate or steps.");
        foreach (ref var book in _books.AsSpan())
        {
            book = Book(codebooks, bits.Read(8));
            if (!book.HasVectors) throw new InvalidDataException("A Vorbis floor uses a codebook without vectors.");
        }
    }

    public override bool Read(VorbisBits bits, VorbisFloorCurve curve)
    {
        // The format allows up to 63 bits, but the reference's decoder reads no more than 32 and ends the packet at more.
        if (_amplitudeBits > 32) bits.End();
        curve.Amplitude = bits.ReadUnsigned(Math.Min(_amplitudeBits, 32));
        if (bits.IsPastEnd || curve.Amplitude == 0) return false;
        var index = bits.Read(VorbisBits.Width(_books.Length));
        if (index >= _books.Length) return false;
        var last = 0f;
        for (var read = 0; read < _order;)
        {
            var entry = _books[index].Decode(bits);
            if (entry < 0) return false;
            var vector = _books[index].Vector(entry);
            for (var number = 0; number < vector.Length && read < _order; number++) curve.Angles[read++] = vector[number] + last;
            last = curve.Angles[read - 1];
        }
        return true;
    }

    public override void Apply(VorbisFloorCurve curve, Span<float> spectrum)
    {
        if (!_cosines.TryGetValue(spectrum.Length, out var cosines)) _cosines.Add(spectrum.Length, cosines = CreateCosines(spectrum.Length));
        Span<float> angles = stackalloc float[_order];
        for (var index = 0; index < _order; index++) angles[index] = MathF.Cos(curve.Angles[index]);
        var loudness = curve.Amplitude * _amplitudeOffset / (Math.Pow(2, _amplitudeBits) - 1);
        var (step, height) = (float.NaN, 0f);
        for (var line = 0; line < spectrum.Length; line++)
        {
            var cosine = cosines[line];
            // Lines side by side often share a step.
            if (cosine != step)
            {
                step = cosine;
                var (even, odd) = (1.0, 1.0);
                for (var index = 0; index < _order; index += 2) even *= 4 * Square(angles[index] - cosine);
                for (var index = 1; index < _order; index += 2) odd *= 4 * Square(angles[index] - cosine);
                var sum = _order % 2 != 0 ? odd * (1 - Square(cosine)) + even / 4 : odd * (1 - cosine) / 2 + even * (1 + cosine) / 2;
                height = (float)Math.Exp(0.11512925 * (loudness / Math.Sqrt(sum) - _amplitudeOffset));
            }
            spectrum[line] *= height;
        }
    }

    private static double Square(double value) => value * value;

    private float[] CreateCosines(int lines)
    {
        var cosines = new float[lines];
        var steps = _barkSteps / Bark(0.5 * _sampleRate);
        for (var line = 0; line < lines; line++)
            cosines[line] = (float)Math.Cos(Math.PI * Math.Min(_barkSteps - 1, Math.Floor(Bark((double)_sampleRate * line / (2 * lines)) * steps)) / _barkSteps);
        return cosines;
    }

    private static double Bark(double frequency) => 13.1 * Math.Atan(0.00074 * frequency) + 2.24 * Math.Atan(0.0000000185 * frequency * frequency) + 0.0001 * frequency;
}

/// <summary>Floor 1: lines from point to point, whose heights are steps of loudness.</summary>
internal sealed class VorbisLineFloor : VorbisFloor
{
    public const int MaximumPoints = 65;

    private static readonly int[] Ranges = [256, 128, 86, 64];
    private static readonly float[] Loudness = CreateLoudness();

    private readonly Class[] _partitions;
    private readonly int _multiplier;
    private readonly int[] _points;
    // The points from the lowest to the highest, and for each from the third on the nearest ones among those before it.
    private readonly int[] _order;
    private readonly int[] _lower;
    private readonly int[] _higher;

    /// <param name="Dimensions">The points of a partition of the class.</param>
    /// <param name="ChoiceBits">The bits that choose a book for each of them.</param>
    /// <param name="Choices">The book that holds the choices; null without a choice.</param>
    /// <param name="Books">The books to choose from; null for points that lie on the line.</param>
    private sealed record Class(int Dimensions, int ChoiceBits, VorbisCodebook? Choices, VorbisCodebook?[] Books);

    public VorbisLineFloor(VorbisBits bits, VorbisCodebook[] codebooks)
    {
        var partitions = new int[bits.Read(5)];
        foreach (ref var partition in partitions.AsSpan()) partition = bits.Read(4);
        var classes = new Class[partitions.Length == 0 ? 0 : partitions.Max() + 1];
        foreach (ref var item in classes.AsSpan())
        {
            var dimensions = bits.Read(3) + 1;
            var choiceBits = bits.Read(2);
            var choices = choiceBits == 0 ? null : Book(codebooks, bits.Read(8));
            var books = new VorbisCodebook?[1 << choiceBits];
            foreach (ref var book in books.AsSpan()) book = bits.Read(8) is var index and > 0 ? Book(codebooks, index - 1) : null;
            item = new(dimensions, choiceBits, choices, books);
        }
        _partitions = [.. partitions.Select(index => classes[index])];
        _multiplier = bits.Read(2) + 1;
        var width = bits.Read(4);
        var count = 2 + _partitions.Sum(static item => item.Dimensions);
        if (count > MaximumPoints) throw new InvalidDataException($"A Vorbis floor has more than {MaximumPoints} points.");
        _points = new int[count];
        _points[1] = 1 << width;
        for (var point = 2; point < count; point++) _points[point] = bits.Read(width);
        if (_points.Distinct().Count() != count) throw new InvalidDataException("A Vorbis floor has a point twice.");

        _order = [.. Enumerable.Range(0, count).OrderBy(point => _points[point])];
        _lower = new int[count];
        _higher = new int[count];
        for (var point = 2; point < count; point++)
        {
            (_lower[point], _higher[point]) = (0, 1);
            for (var other = 2; other < point; other++)
            {
                if (_points[other] < _points[point] && _points[other] > _points[_lower[point]]) _lower[point] = other;
                if (_points[other] > _points[point] && _points[other] < _points[_higher[point]]) _higher[point] = other;
            }
        }
    }

    public override bool Read(VorbisBits bits, VorbisFloorCurve curve)
    {
        if (!bits.ReadFlag()) return false;
        var range = Ranges[_multiplier - 1];
        var heights = curve.Heights;
        // Only a damaged file goes out of the range, here and below. As in the reference's decoder such a height counts for the points between, and only what is drawn is limited.
        heights[0] = bits.Read(VorbisBits.Width(range - 1));
        heights[1] = bits.Read(VorbisBits.Width(range - 1));
        var point = 2;
        foreach (var item in _partitions)
        {
            var choices = item.Choices?.Decode(bits) ?? 0;
            for (var dimension = 0; dimension < item.Dimensions; dimension++)
            {
                heights[point++] = item.Books[choices & (item.Books.Length - 1)]?.Decode(bits) ?? 0;
                choices >>= item.ChoiceBits;
            }
        }
        if (bits.IsPastEnd) return false;

        // What was read of a point tells how far it lies from the line between its neighbours: small numbers to both sides of it, larger ones where there is more room.
        var isCorner = curve.IsCorner;
        // The curve begins at the first point and ends at the second one.
        isCorner[1] = true;
        for (point = 2; point < _points.Length; point++)
        {
            var (lower, higher) = (_lower[point], _higher[point]);
            var line = HeightAt(_points[lower], heights[lower], _points[higher], heights[higher], _points[point]);
            var value = heights[point];
            isCorner[point] = value != 0;
            if (value == 0)
            {
                heights[point] = line;
                continue;
            }
            var (above, below) = (range - line, line);
            var height = value >= 2 * Math.Min(above, below) ? above > below ? value : range - 1 - value
                : (value & 1) != 0 ? line - (value + 1) / 2 : line + value / 2;
            // The reference's decoder keeps 15 bits, so that one below the range is far above it.
            heights[point] = height & 0x7FFF;
            // Its neighbours are corners of the curve then, also where they lie on a line.
            isCorner[lower] = isCorner[higher] = true;
        }
        return true;
    }

    public override void Apply(VorbisFloorCurve curve, Span<float> spectrum)
    {
        var (x, y) = (0, Drawn(curve.Heights[0]));
        for (var index = 1; index < _order.Length && x < spectrum.Length; index++)
        {
            var point = _order[index];
            if (!curve.IsCorner[point]) continue;
            var (nextX, nextY) = (_points[point], Drawn(curve.Heights[point]));
            MultiplyLine(x, y, nextX, nextY, spectrum);
            (x, y) = (nextX, nextY);
        }
        if (x < spectrum.Length) MultiplyLine(x, y, spectrum.Length, y, spectrum);
    }

    /// <summary>A height as a step of <see cref="Loudness"/>.</summary>
    private int Drawn(int height) => Math.Min(height * _multiplier, Loudness.Length - 1);

    private static int HeightAt(int x0, int y0, int x1, int y1, int x)
    {
        var distance = Math.Abs(y1 - y0) * (x - x0) / (x1 - x0);
        return y1 < y0 ? y0 - distance : y0 + distance;
    }

    /// <summary>The line in whole steps, as the format has it to the last one, without its end.</summary>
    private static void MultiplyLine(int x0, int y0, int x1, int y1, Span<float> spectrum)
    {
        var length = x1 - x0;
        var step = (y1 - y0) / length;
        var rest = Math.Abs(y1 - y0) - Math.Abs(step) * length;
        var further = y1 < y0 ? -1 : 1;
        var (y, error) = (y0, 0);
        for (var x = x0; x < Math.Min(x1, spectrum.Length); x++)
        {
            spectrum[x] *= Loudness[y];
            y += step;
            error += rest;
            if (error < length) continue;
            error -= length;
            y += further;
        }
    }

    /// <summary>140 decibels in 256 steps, up to 1.</summary>
    private static float[] CreateLoudness() => [.. Enumerable.Range(0, 256).Select(static step => (float)Math.Pow(10, (step - 255) * 140 / 256.0 / 20))];
}
