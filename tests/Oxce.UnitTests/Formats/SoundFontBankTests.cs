using System.Buffers.Binary;
using Oxce.Formats.Audio;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Formats;

/// <summary>What of a sound font's file is refused before and after MeltySynth reads it (ADR 0057, "The package reviewed in S11").</summary>
public sealed class SoundFontBankTests
{
    [Fact]
    public void AFontHasItsNameAndWithoutAnyOfItsBytesItIsRefused()
    {
        var file = new SoundFontTestFile().ToArray();
        Assert.Equal("Made font", Load(file).Name);
        for (var length = 0; length < file.Length; length++) Assert.Throws<InvalidDataException>(() => Load(file[..length]));
    }

    /// <summary>MeltySynth goes back over such a size and reads the same part again for ever.</summary>
    [Fact]
    public void ASizeThatLeadsBackIsRefused()
    {
        var font = new SoundFontTestFile();
        font.Parts["sm24"] = [1, 2, 3, 4];
        Load(font.ToArray());
        AssertDamaged(With(font.ToArray(), "sm24", 4, 0xF8, 0xFF, 0xFF, 0xFF), "sm24");
        AssertDamaged(With(font.ToArray(), "pmod", 4, 0xF6, 0xFF, 0xFF, 0xFF), "pmod");
        // Into the next list, which is inside the file.
        AssertDamaged(With(font.ToArray(), "sm24", 4, 6, 0, 0, 0), "sm24");
        AssertDamaged(With(font.ToArray(), "INAM", 4, 9, 0, 0, 0), "INAM");
    }

    [Fact]
    public void AVersionOfAnotherSizeATwicePartAndAnUnknownOneAreRefused()
    {
        foreach (var id in new[] { "ifil", "iver" })
        {
            var font = new SoundFontTestFile();
            font.Parts[id] = [2, 0];
            AssertDamaged(font.ToArray(), id);
        }
        var twice = new SoundFontTestFile();
        twice.Parts["INAM"] = [];
        twice.Parts["IENG"] = [];
        AssertDamaged(With(twice.ToArray(), "IENG", 0, (byte)'I', (byte)'N', (byte)'A', (byte)'M'), "INAM");
        // By MeltySynth itself.
        twice.Parts["IXXX"] = [];
        Assert.Contains("unknown ID", Assert.Throws<InvalidDataException>(() => Load(twice.ToArray())).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("RIFF")]
    [InlineData("sfbk")]
    [InlineData("LIST")]
    [InlineData("INFO")]
    [InlineData("sdta")]
    [InlineData("pdta")]
    public void AnotherFileOrOrderIsRefused(string id) =>
        Assert.Throws<InvalidDataException>(() => Load(With(new SoundFontTestFile().ToArray(), id, 0, (byte)'x')));

    /// <summary>Each part's entries tell where theirs of the next one begin. Falling ones would overlap, up to billions of zones in a small file.</summary>
    [Theory]
    [InlineData("phdr", 24, 38)]
    [InlineData("inst", 20, 22)]
    [InlineData("pbag", 0, 4)]
    [InlineData("ibag", 0, 4)]
    public void PartsThatOverlapAreRefused(string id, int offset, int entryBytes)
    {
        var font = new SoundFontTestFile();
        BinaryPrimitives.WriteUInt16LittleEndian(font.Parts[id].AsSpan(offset), 9);
        AssertDamaged(font.ToArray(), id);
        // Also in the last pair, whose second entry only ends the list.
        font = new SoundFontTestFile();
        BinaryPrimitives.WriteUInt16LittleEndian(font.Parts[id].AsSpan(font.Parts[id].Length - entryBytes + offset), 0);
        AssertDamaged(font.ToArray(), id);
    }

    [Fact]
    public void AZoneHasALimitOfGeneratorsAndAPresetOneOfRegions()
    {
        SoundFontTestFile.Generator[] zone = [new(SoundFontTestFile.SampleModes, 1), new(SoundFontTestFile.Sample, 0)];
        var font = new SoundFontTestFile();
        font.SetInstruments([[[.. Enumerable.Repeat(zone[0], 255), zone[1]]], [zone]]);
        Load(font.ToArray());
        font.SetInstruments([[[.. Enumerable.Repeat(zone[0], 256), zone[1]]], [zone]]);
        AssertDamaged(font.ToArray(), "ibag");

        font = new SoundFontTestFile();
        // Each for a key and a loudness of its own.
        font.SetInstruments([[.. Enumerable.Range(0, 128).Select(key => new[] { new SoundFontTestFile.Generator(SoundFontTestFile.Keys, SoundFontTestFile.Range(key, key)), zone[0], zone[1] })], [zone]]);
        var regions = Enumerable.Range(0, 128).Select(static velocity => new SoundFontTestFile.Generator[]
            { new(SoundFontTestFile.Velocities, SoundFontTestFile.Range(velocity, velocity)), new(SoundFontTestFile.Instrument, 0) }).ToArray();
        font.SetPresets([regions]);
        Load(font.ToArray());
        font.SetPresets([[.. regions, [new(SoundFontTestFile.Instrument, 1)]]]);
        Assert.Contains("more than 16384 regions", Assert.Throws<InvalidDataException>(() => Load(font.ToArray())).Message, StringComparison.Ordinal);

        // Those of an instrument without any count too, as each is looked at for a note.
        font.SetInstruments([[[zone[0]]], [zone]]);
        SoundFontTestFile.Generator[] silent = [new(SoundFontTestFile.Instrument, 0)];
        font.SetPresets([[.. Enumerable.Repeat(silent, 16_384)]]);
        Load(font.ToArray());
        font.SetPresets([[.. Enumerable.Repeat(silent, 16_385)]]);
        Assert.Contains("more than 16384 regions", Assert.Throws<InvalidDataException>(() => Load(font.ToArray())).Message, StringComparison.Ordinal);
    }

    /// <summary>A note starts a voice for each region that covers it, so that a font with many of them could hold its thread for half a minute with the notes that a track may have at once.</summary>
    [Theory]
    // The regions for the keys and loudnesses 0 to the first end, and as many for those from the second on.
    [InlineData(64, 127, 128, true)]
    [InlineData(65, 127, 128, false)]
    [InlineData(64, 60, 61, true)]
    [InlineData(33, 61, 61, false)]
    [InlineData(32, 61, 61, true)]
    [InlineData(65, 0, 128, false)]
    [InlineData(65, 200, 128, false)]
    public void ANoteHasALimitOfRegions(int count, int firstEnd, int secondStart, bool plays)
    {
        foreach (var kind in new[] { SoundFontTestFile.Keys, SoundFontTestFile.Velocities })
        {
            SoundFontTestFile.Generator[][] ranges = [.. Enumerable.Repeat(Zone(kind, 0, firstEnd), count), .. Enumerable.Repeat(Zone(kind, secondStart, 127), count)];
            // In an instrument.
            var font = new SoundFontTestFile();
            font.SetInstruments([[.. ranges.Select(static range => new[] { range[0], new(SoundFontTestFile.Sample, 0) })], [[new(SoundFontTestFile.Sample, 0)]]]);
            Check(font);
            // And in a preset.
            font = new SoundFontTestFile();
            font.SetPresets([[.. ranges.Select(static range => new[] { range[0], new(SoundFontTestFile.Instrument, 0) })]]);
            Check(font);
        }

        static SoundFontTestFile.Generator[] Zone(ushort kind, int low, int high) => [new(kind, SoundFontTestFile.Range(low, high))];

        void Check(SoundFontTestFile font)
        {
            if (plays) Load(font.ToArray());
            else Assert.Contains("more than 64 regions for one note", Assert.Throws<InvalidDataException>(() => Load(font.ToArray())).Message, StringComparison.Ordinal);
        }
    }

    /// <summary>Regions for keys or loudnesses that no note has, and those whose ends are the wrong way round, start no voice and hide no others.</summary>
    [Fact]
    public void ARegionThatNoNoteReachesDoesNotCount()
    {
        foreach (var kind in new[] { SoundFontTestFile.Keys, SoundFontTestFile.Velocities })
        {
            foreach (var (low, high) in new[] { (128, 255), (200, 255), (100, 20), (255, 0) })
            {
                var unreached = Enumerable.Repeat(new SoundFontTestFile.Generator[] { new(kind, SoundFontTestFile.Range(low, high)), new(SoundFontTestFile.Sample, 0) }, 65);
                SoundFontTestFile.Generator[] all = [new(SoundFontTestFile.Sample, 0)];
                var font = new SoundFontTestFile();
                font.SetInstruments([[.. unreached, .. Enumerable.Repeat(all, 64)], [all]]);
                Load(font.ToArray());
                font.SetInstruments([[.. unreached, .. Enumerable.Repeat(all, 65)], [all]]);
                Assert.Throws<InvalidDataException>(() => Load(font.ToArray()));
            }
        }
    }

    /// <summary>Each region of a preset starts all of its instrument's.</summary>
    [Theory]
    [InlineData(8, 8, true)]
    [InlineData(5, 13, false)]
    public void TheRegionsOfAPresetAndOfItsInstrumentMultiply(int ofPreset, int ofInstrument, bool plays)
    {
        var font = new SoundFontTestFile();
        font.SetInstruments([[.. Enumerable.Repeat(new SoundFontTestFile.Generator[] { new(SoundFontTestFile.Sample, 0) }, ofInstrument)], [[new(SoundFontTestFile.Sample, 0)]]]);
        font.SetPresets([[.. Enumerable.Repeat(new SoundFontTestFile.Generator[] { new(SoundFontTestFile.Instrument, 0) }, ofPreset)]]);
        if (plays) Load(font.ToArray());
        else Assert.Contains("more than 64 regions for one note", Assert.Throws<InvalidDataException>(() => Load(font.ToArray())).Message, StringComparison.Ordinal);
    }

    /// <summary>A drum kit whose preset has a region for each drum and no ranges, as the keys stand in the instruments: a note starts the two voices of one drum.</summary>
    [Theory]
    [InlineData(128, 2, true)]
    [InlineData(1, 64, true)]
    [InlineData(1, 65, false)]
    public void OnlyTheRegionsThatOneNoteReachesCount(int drums, int voices, bool plays)
    {
        foreach (var kind in new[] { SoundFontTestFile.Keys, SoundFontTestFile.Velocities })
        {
            var font = new SoundFontTestFile();
            font.SetInstruments([.. Enumerable.Range(0, drums).Select(drum => Enumerable.Repeat(new SoundFontTestFile.Generator[] { new(kind, SoundFontTestFile.Range(drum, drum)), new(SoundFontTestFile.Sample, 0) }, voices).ToArray())]);
            font.SetPresets([[.. Enumerable.Range(0, drums).Select(static drum => new SoundFontTestFile.Generator[] { new(SoundFontTestFile.Instrument, (short)drum) })]]);
            if (plays) Load(font.ToArray());
            else Assert.Contains("more than 64 regions for one note", Assert.Throws<InvalidDataException>(() => Load(font.ToArray())).Message, StringComparison.Ordinal);
        }
    }

    /// <summary>A region that a preset cuts to a range which its instrument's do not have starts nothing.</summary>
    [Theory]
    [InlineData(0, 59, true)]
    [InlineData(0, 60, false)]
    [InlineData(61, 127, false)]
    [InlineData(62, 127, true)]
    public void ARegionOfAPresetTakesOnlyWhatItsInstrumentHasThere(int low, int high, bool plays)
    {
        // 65 voices for the keys, or the loudnesses, 60 and 61.
        foreach (var kind in new[] { SoundFontTestFile.Keys, SoundFontTestFile.Velocities })
        {
            var font = new SoundFontTestFile();
            font.SetInstruments([[.. Enumerable.Repeat(new SoundFontTestFile.Generator[] { new(kind, SoundFontTestFile.Range(60, 61)), new(SoundFontTestFile.Sample, 0) }, 65)]]);
            font.SetPresets([[[new(kind, SoundFontTestFile.Range(low, high)), new(SoundFontTestFile.Instrument, 0)]]]);
            if (plays) Load(font.ToArray());
            else Assert.Throws<InvalidDataException>(() => Load(font.ToArray()));
        }
    }

    /// <summary>Many presets may share one large instrument, each of which would be compared with every key.</summary>
    [Fact]
    public void WhatAllPresetsHaveToCompareHasALimit()
    {
        // The presets take none of the instrument's regions, as their keys are others.
        var font = new SoundFontTestFile();
        font.SetInstruments([[.. Enumerable.Repeat(new SoundFontTestFile.Generator[] { new(SoundFontTestFile.Keys, SoundFontTestFile.Range(0, 63)), new(SoundFontTestFile.Sample, 0) }, 8_192)]]);
        SoundFontTestFile.Generator[][] preset = [[new(SoundFontTestFile.Keys, SoundFontTestFile.Range(64, 127)), new(SoundFontTestFile.Instrument, 0)]];
        font.SetPresets([.. Enumerable.Repeat(preset, 128)]);
        Load(font.ToArray());
        font.SetPresets([.. Enumerable.Repeat(preset, 129)]);
        Assert.Contains("more than 1048576 regions to compare", Assert.Throws<InvalidDataException>(() => Load(font.ToArray())).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFontOfMoreThanTheLimitIsNotRead()
    {
        using var file = new LongStream(new SoundFontTestFile().ToArray());
        Assert.Contains("limit of 256 MiB", Assert.Throws<InvalidDataException>(() => SoundFontBank.Load(file)).Message, StringComparison.Ordinal);
    }

    /// <summary>Whatever a byte of the lists is, the font plays, or it or the track is refused.</summary>
    [Fact]
    public void AnyChangedByteOfTheListsIsReadOrRefused()
    {
        var file = new SoundFontTestFile().ToArray();
        var midi = MidiTestFile.Make([0, 0x90, 69, 127, 0, 0x99, 100, 127, .. MidiTestFile.End(20)]);
        var samples = new short[2 * 1_000];
        var (loaded, refused) = (0, 0);
        for (var at = Find(file, "pdta"); at < file.Length; at++)
        {
            foreach (var value in new byte[] { 0, 0x7F, 0xFF })
            {
                var changed = (byte[])file.Clone();
                changed[at] = value;
                try
                {
                    using var source = MidiSource.Open(midi, Load(changed));
                    source.Read(samples);
                    loaded++;
                }
                catch (InvalidDataException)
                {
                    refused++;
                }
            }
        }
        Assert.True(loaded > 600 && refused > 100, $"{loaded} loaded, {refused} refused");
    }

    internal static SoundFontBank Load(byte[] file)
    {
        using var stream = new MemoryStream(file, writable: false);
        return SoundFontBank.Load(stream);
    }

    private static void AssertDamaged(byte[] file, string id) => Assert.Equal($"The sound font is damaged in its part '{id}'.", Assert.Throws<InvalidDataException>(() => Load(file)).Message);

    private static byte[] With(byte[] file, string id, int offset, params byte[] bytes)
    {
        bytes.CopyTo(file.AsSpan(Find(file, id) + offset));
        return file;
    }

    private static int Find(byte[] file, string id) => file.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(id));

    private sealed class LongStream(byte[] file) : MemoryStream(file)
    {
        public override long Length => SoundFontBank.MaximumFileBytes + 1;
    }
}
