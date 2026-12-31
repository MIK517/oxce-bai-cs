using System.Buffers.Binary;
using Oxce.Formats.Audio;
using Oxce.TestSupport;
using Xunit;
using static Oxce.TestSupport.DlsTestFile;

namespace Oxce.UnitTests.Formats;

/// <summary>Files of DLS instruments, as Windows and macOS have one, made into a sound font (ADR 0057, "As built in S11b").</summary>
public sealed class DlsSoundFontTests
{
    private const int Rate = 44_100;

    // The generators of a sound font that a region has of its own.
    private const int Attenuation = 48;
    private const int FineTune = 52;
    private const int Mode = 54;

    [Theory]
    [InlineData(false, 16)]
    [InlineData(true, 16)]
    [InlineData(false, 8)]
    public void ItsInstrumentsPlayAtTheHeightOfTheirKeys(bool level2, int bits)
    {
        var file = new DlsTestFile { Level2 = level2 };
        // 8 bits have no sign.
        if (bits == 8) file.Waves[0] = file.Waves[0] with { Bits = 8, Data = [.. Tone().Chunk(2).Select(static sample => (byte)((sbyte)sample[1] + 128))] };
        var font = SoundFontBankTests.Load(file.ToArray());
        Assert.Equal("Made DLS", font.Name);
        // The high byte of each sample is all that 8 bits have.
        Assert.Equal(Tone().Chunk(2).Select(sample => (short)(sample[1] << 8 | (bits == 8 ? 0 : sample[0]))), Samples(file)[..SampleFrames]);
        // The program 1 and an octave more; the drums have a channel of their own.
        foreach (var (program, note, key, hertz) in new[] { (0, 0x90, 69, 441), (0, 0x90, 81, 882), (1, 0x90, 69, 882), (0, 0x99, 69, 441) })
            Assert.InRange(Hertz(Play(font, program, note, key)), hertz - 2, hertz + 2);
        Assert.True(Loudest(Play(font, 0, 0x90, 69), 0, 4_000) > 1_000);
    }

    /// <summary>The sample's own values hold for a region without any, and a region's replace them as a whole.</summary>
    [Fact]
    public void ARegionsTuningReplacesTheSamples()
    {
        var file = new DlsTestFile();
        file.Waves[0] = new(Tone(), Rate: 22_050, Tuning: Tune(69, 100, -6, Period, 2 * Period));
        file.Instruments[0] = new(0, 0, new Region { Keys = (0, 60) }, new Region { Keys = (61, 127), Tuning = Tune(40, -30, 3) });
        Assert.Equal([(69, 100, 150, 1), (40, -30, -75, 0)], Zones(file)[..2].Select(static zone => (zone[58], zone[FineTune], zone[Attenuation], zone[Mode])));
        // Half the rate and a semitone more.
        Assert.InRange(Hertz(Play(SoundFontBankTests.Load(file.ToArray()), 0, 0x90, 57)), 115, 119);

        // A key that there is not is the highest.
        file.Instruments[0] = new(0, 0, new Region { Tuning = Tune(200) });
        Assert.Equal(127, Zones(file)[0][58]);

        // Neither has any: DLS plays the key 60 as it is recorded.
        file.Waves[0] = new(Tone());
        file.Instruments[0] = new(0, 0, new Region());
        Assert.Equal((60, 0, 0, 0), (Zones(file)[0][58], Zones(file)[0][FineTune], Zones(file)[0][Attenuation], Zones(file)[0][Mode]));
    }

    [Fact]
    public void WithoutAnArticulationTheDefaultsOfDlsHold()
    {
        var zones = Zones(new DlsTestFile(), global: true);
        // An oscillator of 5 Hz after 10 ms, no times, the whole level held, and a semitone for each key.
        Assert.Equal([(21, -7_973), (22, -851), (23, -7_973), (24, -851), (6, 0), (13, 0), (17, 0), (34, -12_000), (36, -12_000), (40, 0), (37, 0), (38, -12_000), (26, -12_000), (28, -12_000), (32, 0), (29, 0), (30, -12_000), (7, 0)],
            zones[0].Select(static pair => (pair.Key, pair.Value)));
        Assert.Equal(100, zones[1][56]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachConnectionBecomesItsGenerator(bool ofRegion)
    {
        Connection[] connections =
        [
            new(0, 0x206, -1_000), new(2, 0x206, -640), new(0, 0x207, 2_400), new(3, 0x207, -1_280), new(0, 0x209, 1_000), new(0, 0x20A, 750),
            new(0, 0x30A, -500), new(0, 0x30B, 1_200), new(3, 0x30B, 256), new(0, 0x30D, 300), new(0, 0x30E, 400), new(5, 0x003, 700),
            new(0, 0x104, -1_200), new(0, 0x105, -2_400), new(1, 0x003, 50), new(1, 0x001, -30), new(0, 0x004, -250), new(3, 0x003, 6_400),
            // The wheel's, also as what scales the oscillator, and one that there is not.
            new(1, 0x003, 999, Control: 0x81), new(0x81, 0x004, 999), new(0, 0x500, 1),
        ];
        var region = new Region { Keys = (10, 20), Velocities = (5, 100), Group = 3, Tuning = Tune(40, 25), Articulation = ofRegion ? connections : null };
        var file = new DlsTestFile();
        file.Instruments[0] = new(0, 0, region) { Articulation = ofRegion ? [new(0, 0x004, 99), new(0, 0x206, 99)] : connections };
        var zones = Zones(file, global: true);
        // The times of the first envelope count to 96 dB in DLS and to 80 in the synthesizer, and the keys from 0 there and from 60 here.
        var expected = new (int Kind, int Value)[]
        {
            (21, -2_400), (22, -1_200), (23, -2_400), (24, -1_200), (6, 50), (13, 30), (17, -250),
            (34, -1_500), (36, 1_487), (40, 10), (37, 240), (38, 687),
            (26, 1_514), (28, 1_320), (32, -2), (29, 600), (30, 300), (7, 700),
        }.ToDictionary(static pair => pair.Kind, static pair => pair.Value);
        Assert.Equal(expected.OrderBy(static pair => pair.Key), zones[ofRegion ? 1 : 0].Where(pair => expected.ContainsKey(pair.Key)).OrderBy(static pair => pair.Key));
        // A pitch of half a semitone for each key counts from the key 0.
        Assert.Equal((10 | 20 << 8, 5 | 100 << 8, 3, 40, 50, 25 - 40 * 50), (zones[1][43], zones[1][44], zones[1][57], zones[1][58], zones[1][56], zones[1][FineTune]));
    }

    [Fact]
    public void ValuesBeyondASoundFontsAreItsLargest()
    {
        var file = new DlsTestFile();
        file.Instruments[0] = new(0, 0, new Region()) { Articulation = [new(0, 0x206, 30_000), new(0, 0x209, -32_768), new(0, 0x20A, -5_000), new(0, 0x004, 9_000), new(3, 0x003, -5), new(5, 0x003, -32_000)] };
        var zones = Zones(file, global: true);
        Assert.Equal((8_000, -12_000, 960, 500, -12_000), (zones[0][34], zones[0][38], zones[0][37], zones[0][17], zones[0][7]));
        Assert.Equal((0, -6_900), (zones[1][56], zones[1][FineTune]));
    }

    /// <summary>What the numbers above are for: the sound is as loud as the file asks.</summary>
    [Fact]
    public void TheGainTheFallAndTheHeldLevelAreHeard()
    {
        var plain = Loudest(Play(Connections()), 4_410, 2_000);
        var file = new DlsTestFile();
        file.Waves[0] = file.Waves[0] with { Tuning = Tune(69, decibels: -20 * Math.Log10(2), loopStart: Period, loopFrames: 2 * Period) };
        Assert.InRange(Loudest(Play(SoundFontBankTests.Load(file.ToArray())), 4_410, 2_000) / plain, 0.49, 0.51);

        // 96 dB in two seconds are 24 in half of one.
        var falling = Play(Connections(new(0, 0x207, 1_200), new(0, 0x20A, 0)));
        Assert.InRange(Loudest(falling, 26_460, 200) / Loudest(falling, 4_410, 200), 0.055, 0.072);
        // An eighth of the 96 dB less is a quarter.
        var held = Play(Connections(new(0, 0x207, -1_200), new(0, 0x20A, 875)));
        Assert.InRange(Loudest(held, 30_000, 2_000) / plain, 0.24, 0.26);

        static SoundFontBank Connections(params Connection[] connections)
        {
            var file = new DlsTestFile();
            file.Instruments[0] = file.Instruments[0] with { Articulation = connections };
            return SoundFontBankTests.Load(file.ToArray());
        }
    }

    /// <summary>A note lets the earlier one of its key and channel go, as if its key had been let go just before, unless its region says otherwise. The synthesizer alone holds both.</summary>
    [Theory]
    [InlineData(0x90, 0, 0, 0)]
    [InlineData(0x99, 0, 0, 2)]
    [InlineData(0x90, 8, 0, 3)]
    // An instrument that the file does not have, for which that of the bank 0 plays, or else the first one, and for the drums their first.
    [InlineData(0x90, 8, 1, 1)]
    [InlineData(0x90, 0, 5, 0)]
    [InlineData(0x99, 8, 5, 2)]
    public void ANoteLetsTheEarlierOneOfItsKeyGo(int note, int bank, int program, int played)
    {
        foreach (var overlaps in new[] { false, true })
        {
            var file = new DlsTestFile();
            file.Instruments.Add(new(0x0800, 0));
            // All regions that are not played have it the other way round.
            for (var at = 0; at < file.Instruments.Count; at++)
            {
                file.Instruments[at] = file.Instruments[at] with
                {
                    Regions = [new Region { Keys = (0, 60), Overlaps = !overlaps }, new Region { Keys = (61, 127), Overlaps = overlaps == (at == played) }],
                    Articulation = [new(0, 0x209, 0)],
                };
            }
            var (dls, plain) = Fonts(file);
            var channel = (byte)(note & 0xF);
            byte[] place = [0, (byte)(0xB0 | channel), 0, (byte)bank, 0, (byte)(0xC0 | channel), (byte)program];
            byte[] strike = [0, (byte)note, 69, 100], letGo = [0, (byte)(0x80 | channel), 69, 0];
            byte[] held = [.. place, 0, (byte)note, 69, 127, 20, 0xB0, 1, 0];
            var expected = PlayAll(plain, [.. held, .. letGo, .. strike]);
            var both = PlayAll(plain, [.. held, .. strike]);
            Assert.NotEqual(expected, both);
            Assert.Equal(overlaps ? both : expected, PlayAll(dls, [.. held, .. strike]));
            // One that was let go already fades on as it did, and other keys and channels are left alone, also by the loudness 0.
            foreach (var other in new byte[][] { [.. letGo, 5, 0xB0, 1, 0, .. strike], [0, (byte)note, 70, 100], [0, (byte)(note ^ 1), 69, 100], [0, (byte)note, 69, 0] })
                Assert.Equal(PlayAll(plain, [.. held, .. other]), PlayAll(dls, [.. held, .. other]));
        }
    }

    /// <summary>The earlier note fades by its own release, without a step that would click.</summary>
    [Fact]
    public void TheEarlierNoteFadesWithoutAStep()
    {
        var (dls, _) = Fonts(Fading());
        // Struck again after a tenth of a second, too softly to be heard.
        var left = PlayAll(dls, [0, 0x90, 69, 127, 20, 0x90, 69, 1]).Where(static (_, at) => at % 2 == 0).ToArray();
        const int again = Rate / 10;
        var before = left[(again - 2_000)..again];
        Assert.True(before.Max() > 1_000);
        Assert.InRange(left[again..(again + 500)].Max(), before.Max() * 0.9, before.Max() * 1.01);
        Assert.True(Step(left[again..(again + 2_000)]) <= Step(before) * 1.02);
        // Half a second of its second, of 80 dB or more.
        Assert.True(left[(again + Rate / 2)..(again + Rate / 2 + 500)].Max() < before.Max() / 50);

        static int Step(short[] samples) => Enumerable.Range(1, samples.Length - 1).Max(at => Math.Abs(samples[at] - samples[at - 1]));
    }

    /// <summary>The pedal holds a key that was let go, until it is lifted, as the synthesizer has it, but not one that is struck again.</summary>
    [Fact]
    public void ThePedalHoldsAllButTheNoteThatIsStruckAgain()
    {
        var (dls, plain) = Fonts(Fading());
        byte[] pedal = [0, 0xB0, 64, 64, 0, 0x90, 69, 127];
        byte[] held = [.. pedal, 20, 0x80, 69, 0];
        var kept = PlayAll(plain, held);
        Assert.True(Loudest(kept, 3 * Rate, 1_000) > 1_000);
        foreach (var script in new byte[][]
        {
            held, [.. pedal, 20, 0x90, 69, 0], [.. pedal, 20, 0xB0, 123, 0],
            // Lifted by its controller and by the one that resets all, for every way in which the key is let go; the second key stays held.
            [.. held, 0, 0x90, 127, 90, 20, 0xB0, 64, 63], [.. held, 0, 0x90, 60, 90, 20, 0xB0, 121, 0], [.. pedal, 0, 0x90, 127, 90, 20, 0xB0, 123, 0, 20, 0xB0, 64, 0],
            // Lifted while the key is down, and silence at once.
            [.. pedal, 20, 0xB0, 64, 0, 20, 0x80, 69, 0], [.. held, 20, 0xB0, 120, 0],
            // Another channel's pedal.
            [0, 0xB1, 64, 127, 0, 0x90, 69, 127, 20, 0x80, 69, 0],
        })
            Assert.Equal(PlayAll(plain, script), PlayAll(dls, script));
        Assert.NotEqual(kept, PlayAll(dls, [.. held, 20, 0xB0, 64, 0]));

        // Struck again, too softly to be heard, while the key is down and after it was let go.
        foreach (var script in new byte[][] { [.. pedal, 20, 0x90, 69, 1], [.. held, 0, 0x90, 69, 1] })
        {
            Assert.True(Loudest(PlayAll(plain, script), 3 * Rate, 1_000) > 1_000);
            Assert.True(Loudest(PlayAll(dls, script), 3 * Rate, 1_000) < 50);
        }
        // The new note is held by its key when the pedal is lifted.
        Assert.True(Loudest(PlayAll(dls, [.. held, 0, 0x90, 69, 127, 20, 0xB0, 64, 0]), 3 * Rate, 1_000) > 1_000);

        // A track that is repeated begins with the pedal up.
        using var source = MidiSource.Open(MidiTestFile.Make([0, 0x90, 69, 127, 20, 0x80, 69, 0, 0, 0xB0, 64, 127, .. MidiTestFile.End(600)]), dls);
        var samples = new short[2 * 3 * Rate];
        source.Read(samples);
        source.Rewind();
        source.Read(samples);
        Assert.True(Loudest(samples, 3 * Rate, 1_000) < 50);
    }

    /// <summary>Under the pedal, an earlier note whose region allows both stays until the key is let go again. A strike for which nothing sounds, as the instrument has no region for its loudness, leaves it to the pedal.</summary>
    [Fact]
    public void ThePedalHoldsAnEarlierNoteThatMaySoundWithTheNewOne()
    {
        var file = Fading();
        file.Instruments[0] = file.Instruments[0] with { Regions = [new Region { Overlaps = true, Velocities = (2, 127) }] };
        var (dls, plain) = Fonts(file);
        byte[] held = [0, 0xB0, 64, 64, 0, 0x90, 69, 127, 20, 0x80, 69, 0], lift = [20, 0xB0, 64, 0], letGo = [0, 0x80, 69, 0];
        // Too soft to be heard itself.
        byte[] both = [.. held, 0, 0x90, 69, 2, .. lift];
        Assert.True(Loudest(PlayAll(dls, both), 3 * Rate, 1_000) > 1_000);
        Assert.True(Loudest(PlayAll(plain, both), 3 * Rate, 1_000) < 50);
        Assert.True(Loudest(PlayAll(dls, [.. both, .. letGo]), 3 * Rate, 1_000) < 50);

        byte[] nothing = [.. held, 0, 0x90, 69, 1, .. lift];
        Assert.Equal(PlayAll(plain, nothing), PlayAll(dls, nothing));
        Assert.True(Loudest(PlayAll(dls, nothing), 3 * Rate, 1_000) < 50);
    }

    // A second to fade.
    private static DlsTestFile Fading()
    {
        var file = new DlsTestFile();
        file.Instruments[0] = file.Instruments[0] with { Articulation = [new(0, 0x209, 0)] };
        return file;
    }

    /// <summary>The instruments of a file, and the font made of it as any sound font is played, by the synthesizer's own rules.</summary>
    private static (SoundFontBank Dls, SoundFontBank Plain) Fonts(DlsTestFile file) =>
        (SoundFontBankTests.Load(file.ToArray()), SoundFontBankTests.Load(DlsSoundFont.Convert(file.ToArray()).Font));

    /// <summary>All samples of two seconds of the messages, without any echo.</summary>
    private static short[] PlayAll(SoundFontBank font, byte[] messages)
    {
        byte[] silent = [.. Enumerable.Range(0, 16).SelectMany(static channel => new byte[] { 0, (byte)(0xB0 | channel), 91, 0 })];
        using var source = MidiSource.Open(MidiTestFile.Make([.. silent, .. messages, .. MidiTestFile.End(600)]), font);
        var samples = new short[2 * 2 * Rate];
        Assert.Equal(samples.Length, source.Read(samples));
        return samples;
    }

    /// <summary>The synthesizer runs out of a loop that is shorter than its step, as <see cref="MidiSourceTests"/> shows, so such a loop is written several times.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(100)]
    [InlineData(255)]
    public void AShortLoopHoldsItsNoteAtTheHighestKey(int frames)
    {
        var file = new DlsTestFile();
        file.Waves[0] = file.Waves[0] with { Tuning = Tune(69, loopStart: Period, loopFrames: frames, loopKind: 1) };
        var font = SoundFontBankTests.Load(file.ToArray());
        Play(font, 0, 0x90, 127);
        if (frames == Period) Assert.InRange(Hertz(Play(font)), 439, 443);
        // Of the kind that goes on behind the loop when the key is let go.
        Assert.Equal(3, Zones(file)[0][Mode]);
        var (start, end, loopStart, loopEnd) = Heads(file)[0];
        var copies = (loopEnd - loopStart) / frames;
        Assert.Equal((0, Period, SampleFrames + (copies - 1) * frames), (start, loopStart, end));
        Assert.Equal(0, (loopEnd - loopStart) % frames);
        Assert.InRange(loopEnd - loopStart, DlsSoundFont.MinimumLoopFrames, DlsSoundFont.MinimumLoopFrames + frames - 1);
        var samples = Samples(file);
        var tone = Tone();
        // As far as the loop, each of its copies, and what lies behind it.
        for (var frame = 0; frame < end; frame++)
        {
            var from = frame < loopEnd ? frame < loopStart ? frame : loopStart + (frame - loopStart) % frames : frame - (copies - 1) * frames;
            Assert.Equal(BinaryPrimitives.ReadInt16LittleEndian(tone.AsSpan(2 * from)), samples[frame]);
        }
        Assert.All(samples[end..(end + 46)], static sample => Assert.Equal(0, sample));
    }

    [Fact]
    public void ASampleIsWrittenOnceForAllItsRegionsAndALongLoopAsItIs()
    {
        var file = new DlsTestFile();
        file.Waves[0] = new(Tone(1_000));
        file.Instruments.RemoveRange(1, 2);
        file.Instruments[0] = new(0, 0, new Region { Keys = (0, 9), Tuning = Tune(60, loopStart: 10, loopFrames: 256) }, new Region { Keys = (10, 19), Tuning = Tune(61, loopStart: 10, loopFrames: 256) },
            new Region { Keys = (20, 29), Tuning = Tune(60, loopStart: 700, loopFrames: 300) }, new Region { Keys = (30, 39) });
        Assert.Equal([0, 0, 1, 2], Zones(file).Select(static zone => zone[53]));
        Assert.Equal([(0, 1_000, 10, 266), (0, 1_000, 700, 1_000), (0, 1_000, 0, 0)], Heads(file)[..3]);
        Assert.Equal(1_046, Samples(file).Length);
    }

    /// <summary>The variations are told apart by the coarse number of the bank, of two with the same one the lower fine one is taken, and an instrument without regions is none.</summary>
    [Fact]
    public void AnInstrumentHasItsPlaceByTheCoarseBankAndTheProgram()
    {
        var file = new DlsTestFile();
        file.Instruments.Clear();
        file.Instruments.AddRange([new(0x0805, 3, new Region()) { Name = "fine" }, new(0x0800, 3, new Region()) { Name = "coarse\u00E9 with a name of more" }, new(Drums, 25, new Region()) { Name = "drums" }, new(0, 4) { Name = "empty" }]);
        Assert.Equal([("coarse? with a name", 8, 3), ("drums", 128, 25)], SoundFontBankTests.Load(file.ToArray()).Presets);
    }

    public static TheoryData<string, byte[]> Refused
    {
        get
        {
            byte[] region = Tune(60, loopStart: 300, loopFrames: 101);
            return new()
            {
                { "'RIFF'", [.. new DlsTestFile().ToArray()[..^2]] },
                { "'lins'", Riff([]) },
                { "'ptbl'", Riff(List("lins", List("ins ", Chunk("insh", new byte[12])))) },
                { "'insh'", Riff(List("lins", List("ins ", []))) },
                { "'insh'", Riff(List("lins", List("ins ", Chunk("insh", new byte[11])))) },
                { "'LIST'", Riff(Chunk("LIST", [1, 2, 3])) },
                { "'wvpl'", Twice("wvpl") },
                { "'rgnh'", Region(new() { Keys = (61, 60) }) },
                { "'rgnh'", Region(new() { Keys = (0, 128) }) },
                { "'rgnh'", Region(new() { Velocities = (61, 60) }) },
                { "'rgnh'", Region(new() { Velocities = (0, 128) }) },
                { "'wlnk'", Region(new(1)) },
                { "'wsmp'", Region(new() { Tuning = region }) },
                { "'wsmp'", Region(new() { Tuning = region[..^1] }) },
                { "'wsmp'", Region(new() { Tuning = region[..19] }) },
                { "'wsmp'", Region(new() { Tuning = [19, .. region[1..]] }) },
                { "'wsmp'", Region(new() { Tuning = Tune(60, loopStart: -1, loopFrames: 1) }) },
                { "'wsmp'", Region(new() { Tuning = Tune(60, loopStart: 1, loopFrames: -1) }) },
                { "not read: format 2,", Wave(static wave => wave with { Format = 2 }) },
                { "2 channels", Wave(static wave => wave with { Channels = 2 }) },
                { "24 bits", Wave(static wave => wave with { Bits = 24 }) },
                { " 0 Hz", Wave(static wave => wave with { Rate = 0 }) },
                { " 192001 Hz", Wave(static wave => wave with { Rate = 192_001 }) },
            };

            static byte[] Region(Region region)
            {
                var file = new DlsTestFile();
                file.Instruments[0] = new(0, 0, region);
                return file.ToArray();
            }

            static byte[] Wave(Func<Wave, Wave> change)
            {
                var file = new DlsTestFile();
                file.Waves[0] = change(file.Waves[0]);
                return file.ToArray();
            }

            static byte[] Twice(string kind)
            {
                var file = new DlsTestFile().ToArray();
                var at = file.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(kind)) - 8;
                var size = 8 + BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at + 4));
                return Riff([.. file[12..], .. file[at..(at + size)]]);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Refused))]
    public void ADamagedOrUnknownFileIsRefused(string reason, byte[] file) => Assert.Contains(reason, Assert.Throws<InvalidDataException>(() => SoundFontBankTests.Load(file)).Message, StringComparison.Ordinal);

    [Fact]
    public void WithoutAnyOfItsBytesOrWithAnotherOneItIsReadOrRefused()
    {
        var file = new DlsTestFile { Instruments = { [0] = new(0, 0, new Region { Articulation = [new(0, 0x206, 1)] }) } }.ToArray();
        for (var length = 0; length < file.Length; length++) Assert.Throws<InvalidDataException>(() => SoundFontBankTests.Load(file[..length]));

        var samples = file.AsSpan().IndexOf("data"u8) + 8;
        var midi = MidiTestFile.Make([0, 0x90, 69, 127, 0, 0x99, 100, 127, .. MidiTestFile.End(20)]);
        var (loaded, refused) = (0, 0);
        for (var at = 0; at < file.Length; at++)
        {
            if (at == samples) at += 2 * SampleFrames;
            foreach (var value in new byte[] { 0, 0x7F, 0xFF })
            {
                var changed = (byte[])file.Clone();
                changed[at] = value;
                try
                {
                    using var source = MidiSource.Open(midi, SoundFontBankTests.Load(changed));
                    source.Read(new short[2_000]);
                    loaded++;
                }
                catch (InvalidDataException)
                {
                    refused++;
                }
            }
        }
        Assert.True(loaded > 600 && refused > 300, $"{loaded} loaded, {refused} refused");
    }

    [Fact]
    public void AFileOfMoreThanTheLimitIsNotRead()
    {
        using var file = new LongStream(new DlsTestFile().ToArray());
        Assert.Contains("DLS file is larger than the limit of 64 MiB", Assert.Throws<InvalidDataException>(() => SoundFontBank.Load(file)).Message, StringComparison.Ordinal);
    }

    /// <summary>The file, the font made of it and the samples as the synthesizer has them, each once and at its size; 8 bits become 16.</summary>
    [Fact]
    public void ALargeFileTakesNoMoreMemoryThanItsSamplesNeed()
    {
        const int Size = 8 * 1024 * 1024;
        var file = new DlsTestFile();
        file.Waves[0] = new(new byte[Size], Bits: 8);
        file.Instruments.RemoveRange(1, 2);
        var bytes = file.ToArray();
        var before = GC.GetAllocatedBytesForCurrentThread();
        SoundFontBankTests.Load(bytes);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 5L * Size, 5L * Size + Size / 4);
    }

    /// <summary>Each region may ask for a copy of a long sample with a short loop of its own, so that a small file could fill the memory.</summary>
    [Fact]
    public void TheCopiesOfSamplesHaveALimit()
    {
        var file = new DlsTestFile();
        file.Waves[0] = new(new byte[8 * 1024 * 1024]);
        // 15 copies of 8 MiB are below 128, and the sixteenth is above it by the loop's.
        file.Instruments[0] = new(0, 0, [.. Enumerable.Range(0, 16).Select(static start => new Region { Keys = (start, start), Tuning = Tune(60, loopStart: start, loopFrames: 1) })]);
        file.Instruments.RemoveRange(1, 2);
        Assert.Contains("more than 128 MiB of samples", Assert.Throws<InvalidDataException>(() => DlsSoundFont.Convert(file.ToArray())).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MoreRegionsThanASoundFontCanCountAreRefused()
    {
        var file = new DlsTestFile();
        file.Instruments[0] = new(0, 0, [.. Enumerable.Repeat(new Region(), 7_300)]);
        Assert.Contains("more instruments, or parts of them,", Assert.Throws<InvalidDataException>(() => DlsSoundFont.Convert(file.ToArray())).Message, StringComparison.Ordinal);
    }

    // The left side of a note of a second, without its echo.
    private static short[] Play(SoundFontBank font, int program = 0, int note = 0x90, int key = 69)
    {
        using var source = MidiSource.Open(MidiTestFile.Make([0, (byte)(0xB0 | note & 0xF), 91, 0, 0, (byte)(0xC0 | note & 0xF), (byte)program, 0, (byte)note, (byte)key, 127, .. MidiTestFile.End(200)]), font);
        var samples = new short[2 * Rate];
        Assert.Equal(samples.Length, source.Read(samples));
        return [.. samples.Where(static (_, at) => at % 2 == 0)];
    }

    private static int Hertz(short[] samples) => Enumerable.Range(1, samples.Length - 1).Count(at => samples[at - 1] < 0 && samples[at] >= 0);

    private static double Loudest(short[] samples, int first, int count) => samples.AsSpan(first, count).ToArray().Max(static sample => Math.Abs((int)sample));

    // The generators of each zone of the instruments, with those for a whole instrument or without them.
    private static List<Dictionary<int, int>> Zones(DlsTestFile file, bool global = false)
    {
        var font = DlsSoundFont.Convert(file.ToArray()).Font;
        var (zones, generators) = (Part(font, "ibag"), Part(font, "igen"));
        var found = new List<Dictionary<int, int>>();
        for (var zone = 0; zone + 2 < zones.Length; zone += 2)
        {
            var list = new Dictionary<int, int>();
            for (var at = 2 * zones[zone]; at < 2 * zones[zone + 2]; at += 2) list.Add(generators[at], generators[at + 1]);
            if (global || list.ContainsKey(53)) found.Add(list);
        }
        return found;
    }

    private static List<(int Start, int End, int LoopStart, int LoopEnd)> Heads(DlsTestFile file)
    {
        var heads = Part(DlsSoundFont.Convert(file.ToArray()).Font, "shdr");
        return [.. Enumerable.Range(0, heads.Length / 23).Select(head => (Number(head, 0), Number(head, 1), Number(head, 2), Number(head, 3)))];

        int Number(int head, int number) => (ushort)heads[23 * head + 10 + 2 * number] | heads[23 * head + 11 + 2 * number] << 16;
    }

    private static short[] Samples(DlsTestFile file) => Part(DlsSoundFont.Convert(file.ToArray()).Font, "smpl");

    private static short[] Part(byte[] font, string id)
    {
        var at = font.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(id));
        return [.. font.AsSpan(at + 8, BinaryPrimitives.ReadInt32LittleEndian(font.AsSpan(at + 4))).ToArray().Chunk(2).Select(static pair => BinaryPrimitives.ReadInt16LittleEndian(pair))];
    }

    private sealed class LongStream(byte[] file) : MemoryStream(file)
    {
        public override long Length => DlsSoundFont.MaximumFileBytes + 1;
    }
}
