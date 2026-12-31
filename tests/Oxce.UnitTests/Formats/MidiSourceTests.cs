using Oxce.Formats.Audio;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Formats;

/// <summary>MIDI files read by <see cref="MidiSequence"/> and played by <see cref="MidiSource"/> with a made font.</summary>
public sealed class MidiSourceTests
{
    private const int Rate = 44_100;

    [Fact]
    public void MessagesAreTimedByTheTempoOverAllTracksInTheirOrder()
    {
        // 100 ticks in a quarter: 220.5 frames a tick, then half as many from the tick 10 on, which the first track tells the second too.
        var sequence = Parse(MidiTestFile.Make(
            [10, 0xFF, 0x51, 3, 0x03, 0xD0, 0x90, 0, 0x91, 60, 1, .. MidiTestFile.End(0)],
            [4, 0xC2, 5, 6, 0x92, 60, 2, 10, 0x82, 60, 0, .. MidiTestFile.End(20)]));
        Assert.Equal([new(882, 0xC2, 5, 0), new(2205, 0x91, 60, 1), new(2205, 0x92, 60, 2), new(3307, 0x82, 60, 0)], sequence.Events);
        Assert.Equal(2205 + 30 * 441 / 4, sequence.Frames);
    }

    [Theory]
    // Frames of a film in a second and ticks in each: 25 * 40, 24 * 2, 30 * 10 and 29.97 * 10.
    [InlineData(0xE728, 100, 4_410)]
    [InlineData(0xE802, 100, 91_875)]
    [InlineData(0xE20A, 100, 14_700)]
    [InlineData(0xE30A, 100, 14_714)]
    [InlineData(1, 1, 22_050)]
    public void TheUnitOfTimeIsAQuarterOrAFilms(int division, int ticks, long frames)
    {
        // A tempo changes nothing for a film.
        byte[] tempo = division > 0x7FFF ? [0, 0xFF, 0x51, 3, 1, 0, 0] : [];
        Assert.Equal(frames, Parse(MidiTestFile.Make(0, division, [.. tempo, .. MidiTestFile.End(ticks)])).Frames);
    }

    [Fact]
    public void AStatusStaysAndWhatIsNoMessageForAChannelIsPassedOver()
    {
        var file = MidiTestFile.Make([0, 0x90, 1, 2, 0, 3, 4, 0, 0xF0, 2, 9, 0xF7, 0, 5, 6, 0, 0xFF, 1, 2, 0x90, 0x90, 0, 7, 8, 0, 0xD0, 9, 0, 10, 0, 0xF7, 1, 1, 0, 0xE1, 11, 12]);
        Assert.Equal([(0x90, 1, 2), (0x90, 3, 4), (0x90, 5, 6), (0x90, 7, 8), (0xD0, 9, 0), (0xD0, 10, 0), (0xE1, 11, 12)], Messages(file));
        // Other parts before and behind the tracks, a longer head, and what lies behind the end of a track.
        byte[] odd = [.. "MThd"u8, 0, 0, 0, 7, 0, 0, 0, 1, 0, 100, 99, .. MidiTestFile.Chunk("XFIH", [1, 2, 3]), .. MidiTestFile.Chunk("MTrk", [0, 0x90, 1, 2, .. MidiTestFile.End(0), 0xFF]), 1];
        Assert.Equal([(0x90, 1, 2)], Messages(odd));

        static IEnumerable<(int, int, int)> Messages(byte[] file) => Parse(file).Events.Select(static message => ((int)message.Status, (int)message.Data1, (int)message.Data2));
    }

    public static TheoryData<string, byte[]> Damaged => new()
    {
        { "no MIDI file", [.. "RIFF"u8, 0, 0, 0, 0] },
        { "cut", [.. "MThd"u8, 0, 0, 0] },
        { "cut", [.. "MThd"u8, 0, 0, 0, 4, 0, 1, 0, 0] },
        { "cut", MidiTestFile.Make([0, 0x90, 60, 1])[..^1] },
        { "cut", [.. MidiTestFile.Make()[..11], 1, 0, 100] },
        { "cut", MidiTestFile.Make([0]) },
        { "cut", MidiTestFile.Make([0, 0x90, 60]) },
        { "cut", MidiTestFile.Make([0, 0xF0, 0xFF, 0xFF, 0xFF, 0x7F]) },
        { "cut", [.. "MThd"u8, 0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0, 0, 1] },
        { "format 2", MidiTestFile.Make(2, 100, MidiTestFile.End(0)) },
        { "unit of time", MidiTestFile.Make(1, 0, MidiTestFile.End(0)) },
        { "unit of time", MidiTestFile.Make(1, 0xE700, MidiTestFile.End(0)) },
        { "wrong tempo", MidiTestFile.Make([0, 0xFF, 0x51, 3, 0, 0, 0]) },
        { "wrong tempo", MidiTestFile.Make([0, 0xFF, 0x51, 2, 1, 0]) },
        { "unknown message", MidiTestFile.Make([0, 60, 1]) },
        { "unknown message", MidiTestFile.Make([0, 0xF1, 1]) },
        { "wrong value", MidiTestFile.Make([0, 0x90, 0x80, 1]) },
        { "wrong value", MidiTestFile.Make([0, 0x90, 1, 0x80]) },
        { "more than four bytes", MidiTestFile.Make([0x80, 0x80, 0x80, 0x80, 0, 0x90, 1, 1]) },
        { "limit", new byte[MidiSequence.MaximumFileBytes + 1] },
    };

    [Theory]
    [MemberData(nameof(Damaged))]
    public void ADamagedFileIsRefused(string reason, byte[] file) => Assert.Contains(reason, Assert.Throws<InvalidDataException>(() => Parse(file)).Message, StringComparison.Ordinal);

    [Fact]
    public void ANoteSoundsFromItsTimeAtItsHeightAndTheTrackEndsWithItsLastTick()
    {
        // The key 69 from the tick 20 to the end at 220; the program 1 and the drums are an octave higher.
        foreach (var (program, note, hertz) in new[] { (0, 0x90, 441), (1, 0x90, 882), (0, 0x99, 882) })
        {
            using var source = Open(MidiTestFile.Make([0, 0xC0, (byte)program, 20, (byte)note, 69, 127, .. MidiTestFile.End(200)]));
            Assert.Equal((Rate, 2, 4, false, true), (source.SampleRate, source.Channels, source.Scale, source.HasOwnVolume, source.IsSynthesized));
            var left = Left(source, out var frames);
            // 48,510 frames in whole blocks.
            Assert.Equal(48_512, frames);
            Assert.All(left[..4_416], static sample => Assert.Equal(0, sample));
            Assert.True(left[4_500..5_500].Max() > 500);
            // The first block has the messages of its beginning.
            using var early = Open(MidiTestFile.Make([0, 0x90, 69, 127, .. MidiTestFile.End(20)]));
            Assert.Contains(Left(early, out _)[..64], static sample => sample != 0);
            var second = left[4_410..48_510];
            Assert.InRange(Enumerable.Range(1, second.Length - 1).Count(at => second[at - 1] < 0 && second[at] >= 0), hertz - 2, hertz + 2);
        }
    }

    /// <summary>In any pieces, as the mixer's thread asks for them.</summary>
    [Fact]
    public void PiecesGiveTheSameSamples()
    {
        var file = MidiTestFile.Make([0, 0x90, 69, 127, 5, 0x91, 60, 90, .. MidiTestFile.End(30)]);
        using var whole = Open(file);
        using var pieces = Open(file);
        var expected = All(whole);
        var got = new List<short>();
        var piece = new short[2 * 77];
        int read;
        do
        {
            read = pieces.Read(piece);
            got.AddRange(piece[..read]);
        }
        while (read == piece.Length);
        Assert.Equal(expected, got);
        Assert.Equal(0, whole.Read(piece));
    }

    /// <summary>What a track does to its channels is gone when it is repeated, and the held note goes on into the beginning and fades.</summary>
    [Fact]
    public void ARepeatedTrackStartsWithFreshChannelsAndTheOldNotesFade()
    {
        // A note without an end is let go at the repeat; the pedal, too, would hold it.
        byte[] note = [60, 0xE0, 0, 96, 0, 0x90, 69, 127, 40, 0x80, 69, 0];
        byte[] changes = [0, 0xB0, 7, 1, 0, 0xB0, 10, 0, 0, 0xB0, 11, 1, 0, 0xC0, 1, 0, 0xE0, 0, 0, 0, 0xB0, 91, 127, 0, 0xB0, 101, 0, 0, 0xB0, 100, 1, 0, 0xB0, 6, 0, 0, 0xB0, 100, 2, 0, 0xB0, 6, 0, 0, 0xB0, 100, 0, 0, 0xB0, 6, 24];
        using var source = Open(MidiTestFile.Make([.. note, .. changes, .. MidiTestFile.End(1_200)]));
        var first = All(source);
        source.Rewind();
        var second = All(source);
        Assert.Equal(first.Length, second.Length);
        var difference = first.Zip(second, static (one, other) => Math.Abs(one - other)).Max();
        Assert.True(difference < first.Max() / 50, $"{difference} of {first.Max()}");

        // An instrument that takes two seconds to fade.
        var font = new SoundFontTestFile();
        font.SetInstruments([[[new(SoundFontTestFile.Release, 1_200), new(SoundFontTestFile.SampleModes, 1), new(SoundFontTestFile.Sample, 0)]], [[new(SoundFontTestFile.Sample, 0)]]]);
        using var held = MidiSource.Open(MidiTestFile.Make([0x84, 0, 0xB0, 64, 127, 0, 0x90, 69, 127, .. MidiTestFile.End(10)]), SoundFontBankTests.Load(font.ToArray()));
        var before = All(held);
        Assert.All(before[..200_000], static sample => Assert.Equal(0, sample));
        held.Rewind();
        var again = All(held);
        Assert.True(again[..400].Max() > 100);
        // 0.1 s behind the repeat, where the echo alone is weaker.
        Assert.True(again[8_000..8_800].Max() > before.Max() / 3, $"{again[8_000..8_800].Max()} of {before.Max()}");
        Assert.True(again[180_000..200_000].Max() < again[..400].Max() / 50, $"{again[180_000..200_000].Max()} of {again[..400].Max()}");
    }

    /// <summary>SF2 has no rule for a key that is struck again: both notes sound, as if each were alone.</summary>
    [Fact]
    public void AFontKeepsBothNotesOfAKeyThatIsStruckAgain()
    {
        byte[] first = [0, 0x90, 69, 127], second = [20, 0x90, 69, 100];
        var both = Play([.. first, .. second]);
        var sum = Play([.. first, 20, 0xB0, 1, 0]).Zip(Play(second), static (one, other) => one + other).ToArray();
        Assert.True(both[20_000..].Max() > 1_000);
        // Each of the three is rounded.
        Assert.InRange(both.Zip(sum, static (one, other) => Math.Abs(one - other)).Max(), 0, 3);

        static short[] Play(byte[] messages)
        {
            using var source = Open(MidiTestFile.Make([.. messages, .. MidiTestFile.End(100)]));
            return All(source);
        }
    }

    /// <summary>Files for GS and XG choose parameters that the synthesizer does not know. Their values are not those of the range of the bend, which was chosen before.</summary>
    [Fact]
    public void AParameterThatIsNotRegisteredLeavesTheRangeOfTheBend()
    {
        byte[] chosen = [0, 0xB0, 101, 0, 0, 0xB0, 100, 0], two = [0, 0xB0, 6, 2], wide = [0, 0xB0, 6, 12, 0, 0xB0, 38, 50];
        byte[] note = [0, 0xE0, 0, 96, 0, 0x90, 69, 127];
        var expected = Play([.. chosen, .. two, .. note]);
        Assert.NotEqual(expected, Play([.. chosen, .. two, .. wide, .. note]));
        foreach (var controller in new byte[] { 98, 99 })
        {
            byte[] other = [0, 0xB0, controller, 1];
            Assert.Equal(expected, Play([.. chosen, .. two, .. other, .. wide, .. note]));
            // A registered one that is chosen again has its values again, and another channel has nothing to do with it.
            Assert.Equal(expected, Play([.. chosen, .. wide, .. other, .. chosen, .. two, 0, 0xB0, 38, 0, .. note]));
            Assert.Equal(expected, Play([.. chosen, 0, 0xB1, controller, 1, .. two, .. note]));
        }

        static short[] Play(byte[] messages)
        {
            using var source = Open(MidiTestFile.Make([.. messages, .. MidiTestFile.End(20)]));
            return All(source);
        }
    }

    [Fact]
    public void MoreMessagesThanATimeCanHoldEndTheTrack()
    {
        var most = MidiSource.MaximumMessages;
        // So many at once, and then a block's worth in each block: 64 frames are less than a tick here.
        using (var source = Open(Repeated(most, 0))) All(source);
        using (var source = Open(Repeated(most + 1, 0))) AssertRefused(source, "too many messages at once");
        // Four blocks give back 256.
        using (var source = Open(Repeated(most, 2 * 256))) AssertRefused(source, "too many messages at once");
        using (var source = Open(Repeated(most, 2 * 128))) All(source);

        // Behind them two more groups, each a tick later, which is 3 blocks at least.
        static byte[] Repeated(int first, int behind) => MidiTestFile.Make([.. Group(first, 0), .. Group(behind / 2, 1), .. Group(behind / 2, 1), .. MidiTestFile.End(10)]);

        static byte[] Group(int count, byte ticks) => [.. Enumerable.Range(0, count).SelectMany(at => new byte[] { at == 0 ? ticks : (byte)0, 0xB0, 1, 1 })];
    }

    [Fact]
    public void AnInstrumentThatCannotPlayANoteEndsTheTrack()
    {
        // A loop of one frame, which a high note leaves behind until the samples end.
        using var source = MidiSource.Open(MidiTestFile.Make([0, 0x90, 127, 127, .. MidiTestFile.End(200)]), SoundFontBankTests.Load(new SoundFontTestFile(loopFrames: 1).ToArray()));
        AssertRefused(source, "cannot play a note");
    }

    private static void AssertRefused(MidiSource source, string reason) => Assert.Contains(reason, Assert.Throws<InvalidDataException>(() => All(source)).Message, StringComparison.Ordinal);

    private static MidiSequence Parse(byte[] file) => MidiSequence.Parse(file, Rate);

    private static MidiSource Open(byte[] file) => MidiSource.Open(file, SoundFontBankTests.Load(new SoundFontTestFile().ToArray()));

    private static short[] Left(MidiSource source, out int frames)
    {
        var all = All(source);
        frames = all.Length / 2;
        return [.. all.Where(static (_, at) => at % 2 == 0)];
    }

    private static short[] All(MidiSource source)
    {
        var samples = new List<short>();
        var piece = new short[2 * 4_096];
        int read;
        do
        {
            read = source.Read(piece);
            samples.AddRange(piece[..read]);
        }
        while (read == piece.Length);
        return [.. samples];
    }
}
