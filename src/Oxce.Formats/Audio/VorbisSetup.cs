namespace Oxce.Formats.Audio;

/// <summary>The first header of a Vorbis stream (Vorbis I, section 4.2.2).</summary>
/// <param name="ShortBlock">The samples of a short block, half of which are lines of its spectrum.</param>
internal sealed record VorbisFormat(int Channels, int SampleRate, int ShortBlock, int LongBlock)
{
    public static VorbisFormat Read(OggPacket packet)
    {
        var bits = VorbisSetup.Open(packet, 1);
        var version = bits.ReadUnsigned(32);
        if (version != 0) throw new InvalidDataException($"The Vorbis file has the unknown version {version}.");
        var (channels, rate) = (bits.Read(8), bits.ReadUnsigned(32));
        // Three bit rates, which nothing here needs.
        bits.Skip(96);
        var (shorter, longer) = (bits.Read(4), bits.Read(4));
        if (!bits.ReadFlag()) throw new InvalidDataException("The Vorbis file's first header is damaged.");
        if (channels is < 1 or > PcmAudioSource.MaximumChannels || rate is < 1 or > PcmAudioSource.MaximumSampleRate) throw new InvalidDataException($"The Vorbis file has {channels} channels and {rate} Hz, which is outside supported bounds.");
        if (shorter < 6 || longer > 13 || shorter > longer) throw new InvalidDataException("The Vorbis file has blocks of a length that the format does not allow.");
        return new(channels, (int)rate, 1 << shorter, 1 << longer);
    }
}

/// <summary>Which floor and which residue the channels have (Vorbis I, section 4.2.4).</summary>
/// <param name="Couplings">The pairs of channels that hold a magnitude and an angle, in the order in which they were coupled.</param>
/// <param name="Groups">The group of each channel.</param>
internal sealed record VorbisMapping((int Magnitude, int Angle)[] Couplings, int[] Groups, (VorbisFloor Floor, VorbisResidue Residue)[] Submaps);

/// <summary>The third header of a Vorbis stream: all that is needed to decode its packets (Vorbis I, section 4.2.4).</summary>
internal sealed class VorbisSetup
{
    private readonly (bool IsLong, VorbisMapping Mapping)[] _modes;

    /// <exception cref="InvalidDataException">The header is damaged or larger than the limits.</exception>
    public VorbisSetup(OggPacket packet, VorbisFormat format, VorbisCodebookBudget budget)
    {
        var bits = Open(packet, 5);
        var codebooks = ReadAll(bits, 8, () => new VorbisCodebook(bits, budget));
        // Reserved for transforms that nobody has added.
        ReadAll(bits, 6, () => bits.Read(16) == 0 ? 0 : throw new InvalidDataException("The Vorbis file has an unknown transform."));
        var floors = ReadAll(bits, 6, () => VorbisFloor.Create(bits, codebooks));
        var residues = ReadAll(bits, 6, () => new VorbisResidue(bits, codebooks));
        var mappings = ReadAll(bits, 6, () => ReadMapping(bits, format.Channels, floors, residues));
        _modes = ReadAll(bits, 6, () =>
        {
            var isLong = bits.ReadFlag();
            if (bits.ReadUnsigned(32) != 0) throw new InvalidDataException("The Vorbis file has an unknown window or transform.");
            return (isLong, Get(mappings, bits.Read(8), "mapping"));
        });
        if (!bits.ReadFlag()) throw new InvalidDataException("The Vorbis file's third header is cut.");
    }

    /// <summary>The kind of an audio packet, which is the first that it tells; null for a packet that is none.</summary>
    public (bool IsLong, VorbisMapping Mapping)? ReadMode(VorbisBits bits)
    {
        if (bits.ReadFlag()) return null;
        var mode = bits.Read(VorbisBits.Width(_modes.Length - 1));
        return bits.IsPastEnd || mode >= _modes.Length ? null : _modes[mode];
    }

    /// <summary>The bits of a header behind its number and the format's name.</summary>
    public static VorbisBits Open(OggPacket packet, byte number)
    {
        ReadOnlySpan<byte> start = [number, .. "vorbis"u8];
        if (!packet.Data.AsSpan(0, packet.Length).StartsWith(start)) throw new InvalidDataException("A header of the Vorbis file is missing.");
        var bits = new VorbisBits(packet.Data, packet.Length);
        bits.Skip(8 * start.Length);
        return bits;
    }

    /// <summary>A list behind the number of its items less one. One that is cut is refused at the first item that lacks a bit.</summary>
    private static T[] ReadAll<T>(VorbisBits bits, int width, Func<T> read)
    {
        var items = new T[bits.Read(width) + 1];
        foreach (ref var item in items.AsSpan())
        {
            item = read();
            if (bits.IsPastEnd) throw new InvalidDataException("The Vorbis file's third header is cut.");
        }
        return items;
    }

    internal static T Get<T>(T[] items, int index, string name) => index < items.Length ? items[index] : throw new InvalidDataException($"The Vorbis file names a {name} that is not there.");

    private static VorbisMapping ReadMapping(VorbisBits bits, int channels, VorbisFloor[] floors, VorbisResidue[] residues)
    {
        if (bits.Read(16) is var kind and not 0) throw new InvalidDataException($"The Vorbis file has a mapping of the unknown kind {kind}.");
        var submaps = new (VorbisFloor, VorbisResidue)[bits.ReadFlag() ? bits.Read(4) + 1 : 1];
        var couplings = new (int Magnitude, int Angle)[bits.ReadFlag() ? bits.Read(8) + 1 : 0];
        var width = VorbisBits.Width(channels - 1);
        foreach (ref var coupling in couplings.AsSpan())
        {
            coupling = (bits.Read(width), bits.Read(width));
            if (coupling.Magnitude == coupling.Angle || coupling.Magnitude >= channels || coupling.Angle >= channels) throw new InvalidDataException("The Vorbis file couples channels that it does not have.");
        }
        if (bits.Read(2) != 0) throw new InvalidDataException("A Vorbis mapping is damaged.");
        var groups = new int[channels];
        foreach (ref var group in groups.AsSpan())
        {
            if (submaps.Length > 1) group = bits.Read(4);
            if (group >= submaps.Length) throw new InvalidDataException("A Vorbis mapping is damaged.");
        }
        foreach (ref var submap in submaps.AsSpan())
        {
            // Reserved as the transforms are.
            bits.Skip(8);
            submap = (Get(floors, bits.Read(8), "floor"), Get(residues, bits.Read(8), "residue"));
        }
        return new(couplings, groups, submaps);
    }
}

/// <summary>The fine lines of the spectrum (Vorbis I, section 8). The lines are cut into partitions, each of a class that names the codebooks whose vectors are added up in up to eight passes.</summary>
internal sealed class VorbisResidue
{
    private const int Passes = 8;

    private readonly int _kind;
    private readonly int _begin;
    private readonly int _end;
    private readonly int _partitionLines;
    private readonly int _classes;
    // What the classes of as many partitions as an entry has can be together.
    private readonly long _combinations = 1;
    private readonly VorbisCodebook _classBook;
    // For each class one for each pass.
    private readonly VorbisCodebook?[] _books;
    private readonly int _passes;

    // For each partition of each channel, one channel behind the other.
    private int[] _found = [];
    private float[] _interleaved = [];
    private int[] _entries = [];

    public VorbisResidue(VorbisBits bits, VorbisCodebook[] codebooks)
    {
        _kind = bits.Read(16);
        if (_kind > 2) throw new InvalidDataException($"The Vorbis file has a residue of the unknown kind {_kind}.");
        _begin = bits.Read(24);
        _end = bits.Read(24);
        _partitionLines = bits.Read(24) + 1;
        _classes = bits.Read(6) + 1;
        _classBook = VorbisSetup.Get(codebooks, bits.Read(8), "codebook");
        for (var dimension = 0; dimension < _classBook.Dimensions && _classes > 1; dimension++)
        {
            _combinations *= _classes;
            if (_combinations > _classBook.Entries) throw new InvalidDataException("A Vorbis residue has a codebook with too few entries for its classes.");
        }
        var passes = new int[_classes];
        foreach (ref var used in passes.AsSpan())
        {
            used = bits.Read(3);
            if (bits.ReadFlag()) used |= bits.Read(5) << 3;
        }
        _books = new VorbisCodebook?[_classes * Passes];
        for (var index = 0; index < _books.Length; index++)
        {
            if ((passes[index / Passes] >> index % Passes & 1) == 0) continue;
            var book = VorbisSetup.Get(codebooks, bits.Read(8), "codebook");
            if (!book.HasVectors) throw new InvalidDataException("A Vorbis residue uses a codebook without vectors.");
            _books[index] = book;
            _passes = Math.Max(_passes, index % Passes + 1);
        }
    }

    /// <summary>Adds the residue to the spectra of a group of channels. Where the packet ends the rest is left out, as an encoder may intend.</summary>
    /// <param name="spectra">The channels of the group.</param>
    /// <param name="isSilent">The channels that the packet holds nothing of.</param>
    /// <param name="lines">The lines of each spectrum.</param>
    public void Decode(VorbisBits bits, ReadOnlySpan<float[]> spectra, ReadOnlySpan<bool> isSilent, int lines)
    {
        if (!isSilent.Contains(false)) return;
        if (_kind != 2)
        {
            DecodeChannels(bits, spectra, isSilent, lines);
            return;
        }
        // All channels as one, line by line.
        var channels = spectra.Length;
        if (_interleaved.Length < lines * channels) _interleaved = new float[lines * channels];
        var all = _interleaved.AsSpan(0, lines * channels);
        all.Clear();
        DecodeChannels(bits, [_interleaved], [false], all.Length);
        for (var channel = 0; channel < channels; channel++)
        {
            var spectrum = spectra[channel].AsSpan(0, lines);
            for (var line = 0; line < spectrum.Length; line++) spectrum[line] = all[line * channels + channel];
        }
    }

    private void DecodeChannels(VorbisBits bits, ReadOnlySpan<float[]> spectra, ReadOnlySpan<bool> isSilent, int lines)
    {
        var begin = Math.Min(_begin, lines);
        var partitions = Math.Max(Math.Min(_end, lines) - begin, 0) / _partitionLines;
        if (_found.Length < partitions * spectra.Length) _found = new int[partitions * spectra.Length];
        // Of a residue without any pass the reference's decoder reads no classes either, though the specification does.
        for (var pass = 0; pass < _passes; pass++)
        {
            for (var partition = 0; partition < partitions; partition++)
            {
                // The classes of several partitions are one entry.
                if (pass == 0 && partition % _classBook.Dimensions == 0)
                {
                    for (var channel = 0; channel < spectra.Length; channel++)
                        if (!isSilent[channel] && !ReadClasses(bits, _found.AsSpan(channel * partitions + partition, Math.Min(_classBook.Dimensions, partitions - partition)))) return;
                }
                for (var channel = 0; channel < spectra.Length; channel++)
                {
                    if (isSilent[channel] || _books[_found[channel * partitions + partition] * Passes + pass] is not { } book) continue;
                    if (!Add(bits, book, spectra[channel].AsSpan(begin + partition * _partitionLines, _partitionLines))) return;
                }
            }
        }
    }

    private bool ReadClasses(VorbisBits bits, Span<int> classes)
    {
        var entry = _classBook.Decode(bits);
        // One that stands for no classes ends the packet, as in the reference's decoder.
        if (entry < 0 || entry >= _combinations) return false;
        // The last partition's is the lowest digit, also of those behind the spectrum's end. A codebook of 65,535 dimensions, for one class, has the entry 0 alone.
        for (var index = _classBook.Dimensions - 1; index >= classes.Length && entry > 0; index--) entry /= _classes;
        for (var index = classes.Length - 1; index >= 0; index--)
        {
            classes[index] = entry % _classes;
            entry /= _classes;
        }
        return true;
    }

    private bool Add(VorbisBits bits, VorbisCodebook book, Span<float> partition)
    {
        if (_kind == 0) return AddApart(bits, book, partition);
        for (var rest = partition; rest.Length > 0; rest = rest[Math.Min(book.Dimensions, rest.Length)..])
        {
            var entry = book.Decode(bits);
            if (entry < 0) return false;
            var vector = book.Vector(entry);
            for (var number = 0; number < Math.Min(vector.Length, rest.Length); number++) rest[number] += vector[number];
        }
        return true;
    }

    /// <summary>Of kind 0 a vector's numbers lie apart, so that all vectors together fill the partition. One that the packet does not hold whole is left out, as in the reference's decoder.</summary>
    private bool AddApart(VorbisBits bits, VorbisCodebook book, Span<float> partition)
    {
        var count = partition.Length / book.Dimensions;
        if (_entries.Length < count) _entries = new int[count];
        var entries = _entries.AsSpan(0, count);
        foreach (ref var entry in entries)
        {
            entry = book.Decode(bits);
            if (entry < 0) return false;
        }
        for (var start = 0; start < count; start++)
        {
            var vector = book.Vector(entries[start]);
            for (var number = 0; number < vector.Length; number++) partition[start + number * count] += vector[number];
        }
        return true;
    }
}
