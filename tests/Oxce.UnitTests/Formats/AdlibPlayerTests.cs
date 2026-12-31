using Oxce.Formats.Audio;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Formats;

/// <summary>The player of the AdLib tracks (<c>adlplayer.cpp</c>).</summary>
public sealed class AdlibPlayerTests
{
    /// <summary>
    /// Six made tracks through the reference's own player and chips (<c>fixtures/reference-probes/opl/adlib_player_probe.cpp</c>, <c>tools/capture-adlib-player-reference.ps1</c>): of both formats, with all commands, subtracks,
    /// choruses, bends and more notes than there are channels, some with an end and some that repeat. The first hash of 500 ticks that differs tells where the port leaves the reference.
    /// </summary>
    [Fact]
    public void TheChipsAreAsTheReferencesPlayerLeavesThemAfterEachTick()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("adlib-player");
        var starts = new List<int>();
        foreach (var track in TestFixtures.Rows(oracle.RootElement, "tracks"))
        {
            var expected = track.GetProperty("hashes").EnumerateArray().Select(static hash => hash.GetString()!).ToArray();
            Assert.Equal(12, expected.Length);
            var actual = OplStateHash.Play(Convert.FromHexString(track.GetProperty("bytes").GetString()!), track.GetProperty("normalization").GetSingle(), 6000, 1, 500);
            Assert.Equal(expected, actual.Hashes);
            Assert.Equal(track.GetProperty("starts").GetInt32(), actual.Starts);
            starts.Add(actual.Starts);
        }
        Assert.Contains(1, starts);
        Assert.Contains(starts, static count => count > 1);
    }

    [Fact]
    public void ATrackThatIsOverLeavesItsLastNotesAndStartsAgainOnlyWhenItIsAskedTo()
    {
        var again = false;
        using var source = OplSource.Open(AdlibTestTrack.Ending, 1, () => again);
        using var silent = OplSource.Open(AdlibTestTrack.Ending, 1);
        // 150 * 0.4 of 70 for a step: 117 ticks for 100 steps.
        for (var index = 0; index < 300; index++) Assert.Equal(Tick(silent), Tick(source));
        // The reference lets no key go at the end.
        Assert.Contains(Tick(silent), static sample => Math.Abs((int)sample) > 1_000);
        Tick(source);
        again = true;
        Assert.NotEqual(Tick(silent), Tick(source));
        // Once more only when it is over again.
        var player = new CountingPlayer { TicksToEnd = 3 };
        using var counted = new OplSource(player, () => again);
        for (var index = 0; index < 7; index++) Tick(counted);
        Assert.Equal((3, 1), (player.Starts, player.Ticks));
        again = false;
        for (var index = 0; index < 7; index++) Tick(counted);
        Assert.Equal((3, 8), (player.Starts, player.Ticks));

        static short[] Tick(OplSource source)
        {
            var samples = new short[2 * OplSource.TickFrames];
            Assert.Equal(samples.Length, source.Read(samples));
            return samples;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATracksEndIsNotItsLoop(bool loops)
    {
        var player = new AdlibPlayer(loops ? AdlibTestTrack.Looping : AdlibTestTrack.Ending, 1);
        var (left, right) = (new OplChip(), new OplChip());
        player.Start(left, right);
        for (var tick = 0; tick < 100; tick++) player.Tick(left, right);
        Assert.False(player.IsOver);
        for (var tick = 0; tick < 100; tick++) player.Tick(left, right);
        Assert.Equal(!loops, player.IsOver);
        player.Start(left, right);
        Assert.False(player.IsOver);
    }

    /// <summary>The volume of a rule goes into the level of each note, 0 for the loudest.</summary>
    [Theory]
    [InlineData(1f, 1)]
    [InlineData(0.5f, 32)]
    [InlineData(0f, 63)]
    public void TheNormalizationIsTheLevelOfTheCarrier(float normalization, int level)
    {
        var player = new AdlibPlayer(AdlibTestTrack.Ending, normalization);
        var (left, right) = (new OplChip(), new OplChip());
        player.Start(left, right);
        var silent = left.Channels[0].Carrier.TotalLevel;
        player.Tick(left, right);
        player.Tick(left, right);
        var chip = new OplChip();
        chip.Write(0x43, (byte)level);
        Assert.Equal((chip.Channels[0].Carrier.TotalLevel, chip.Channels[0].Carrier.TotalLevel), (left.Channels[0].Carrier.TotalLevel, right.Channels[0].Carrier.TotalLevel));
        chip.Write(0x43, 0x3F);
        Assert.Equal(chip.Channels[0].Carrier.TotalLevel, silent);
        // The right side is a little higher.
        Assert.InRange(right.Channels[0].PhaseStep, left.Channels[0].PhaseStep + 1, left.Channels[0].PhaseStep * 101 / 100);
    }

    /// <summary>The reference reads on behind the track and its tables, or never comes back.</summary>
    [Theory]
    [InlineData("too many commands", "0 A0 0 0 A0 0 0 FE 0 0")]
    [InlineData("too many commands", "0 C0 7E 1")]
    [InlineData("subtrack that it does not have", "0 FE 3 0")]
    [InlineData("too long", "0 A0 0 80 80 80 80 80 0")]
    [InlineData("a note that there is not", "0 B0 7 7F 0 90 0 7F 1")]
    [InlineData("a note that there is not", "0 B0 7 7F 0 90 6D 7F 1")]
    [InlineData("a note that there is not", "0 B0 7 7F 0 E0 0 0 90 1 7F 1")]
    [InlineData("an instrument that there is not", "0 B0 7 7F 0 B0 7E 0 0 90 3C 7F 1")]
    [InlineData("an instrument that there is not", "0 B0 7E 11 0 E0 0 1")]
    [InlineData("is cut", "0 B0 7 7F 0 C0 40 0 90 3C 7F 1")]
    [InlineData("is cut", "0 A0")]
    public void WhatLiesOutsideTheTrackOrNeverEndsIsRefused(string message, string commands)
    {
        // The first subtrack calls itself, the second one goes back at once to a loop.
        var track = AdlibTestTrack.Make([[0, 0xFE, 0, 0], [0, 0xFD]], [[.. commands.Split(' ').Select(static value => Convert.ToByte(value, 16))]]);
        using var source = OplSource.Open(track, 1);
        Assert.Contains(message, Assert.Throws<InvalidDataException>(() => source.Read(new short[2 * 5 * OplSource.TickFrames])).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NotesAtTheEndsOfTheTablesAreNone()
    {
        // The highest one, the lowest one, and the lowest one that can be bent down.
        using var source = OplSource.Open(AdlibTestTrack.Make([0, 0xB0, 7, 127, 0, 0x90, 108, 127, 0, 0x90, 1, 127, 0, 0xE0, 0, 0, 0x90, 2, 127, 0xFF, 0x7F]), 1);
        var samples = new short[2 * 5 * OplSource.TickFrames];
        Assert.Equal(samples.Length, source.Read(samples));
        Assert.Contains(samples, static sample => sample != 0);
    }

    /// <summary>In the highest octave a note that is bent up far cannot be raised into the next one, so both sides have the same.</summary>
    [Fact]
    public void TheHighestNoteIsTheSameOnBothSides()
    {
        var chips = Play([0, 0xB0, 7, 127, 0, 0xE0, 80, 0, 0x90, 108, 127, 1]);
        Assert.Equal((0x1C00 | 0x2AE + 5 * 64, 0x1C00 | 0x2AE + 5 * 64), (chips.Left.Channels[0].Frequency, chips.Right.Channels[0].Frequency));
        Assert.True(chips.Right.Channels[0].IsKeyOn);
    }

    /// <summary>A tempo of 0 is none: the note of the next step is played.</summary>
    [Fact]
    public void ATempoOfZeroChangesNothing()
    {
        var chips = Play([0, 0xB0, 7, 127, 0, 0xB0, 0, 0, 1, 0x90, 60, 127, 1], 3);
        Assert.True(chips.Left.Channels[0].IsKeyOn);
    }

    /// <summary>A delay of five bytes is the longest that is played, here one of a single step.</summary>
    [Fact]
    public void ADelayOfFiveBytesIsPlayed()
    {
        byte[] instrument = [0, 0xB0, 7, 127, 0x80, 0x80, 0x80, 0x80, 1, 0x90, 60, 127, 1];
        Assert.False(Play(instrument).Left.Channels[0].IsKeyOn);
        Assert.True(Play(instrument, 3).Left.Channels[0].IsKeyOn);
    }

    /// <summary>The first byte is the length of the title up to 56, and above that the tempo of a track without one.</summary>
    [Fact]
    public void ATitleHasAtMost56Bytes()
    {
        byte[] titled = [56, .. new byte[56], .. AdlibTestTrack.Make([0, 0xB0, 7, 127, 0, 0x90, 60, 127, 1]).AsSpan(1)];
        Assert.True(PlayTrack(titled, 1).Left.Channels[0].IsKeyOn);
        // No samples, no subtracks and one instrument, whose note takes its sample from what lies there.
        byte[] untitled = [57, 0, 0, 1, 40, 0, 0, 0, 0, 0xB0, 7, 127, 0, 0x90, 60, 127, 1, .. new byte[27]];
        Assert.True(PlayTrack(untitled, 1).Left.Channels[0].IsKeyOn);
    }

    private static (OplChip Left, OplChip Right) Play(byte[] instrument, int ticks = 1) => PlayTrack(AdlibTestTrack.Make(instrument), ticks);

    private static (OplChip Left, OplChip Right) PlayTrack(byte[] track, int ticks)
    {
        var player = new AdlibPlayer(track, 1);
        var (left, right) = (new OplChip(), new OplChip());
        player.Start(left, right);
        for (var tick = 0; tick < ticks; tick++) player.Tick(left, right);
        return (left, right);
    }

    /// <summary>The first instrument repeats the track and the second one ends it in the same step: the instruments are gone through once more, so the note that was let go sounds again and stays.</summary>
    [Fact]
    public void ATrackThatRepeatsAndEndsInOneStepBeginsItsNotesOnceMore()
    {
        var player = new AdlibPlayer(AdlibTestTrack.Make([0, 0xB0, 7, 0x7F, 0, 0x90, 0x3C, 0x7F, 5, 0x80, 0x3C, 0, 0, 0xC0, 0x7E, 1], [5, 0xFF]), 1);
        var (left, right) = (new OplChip(), new OplChip());
        player.Start(left, right);
        for (var tick = 0; tick < 30; tick++) player.Tick(left, right);
        Assert.Equal((true, true, true), (player.IsOver, left.Channels[0].IsKeyOn, right.Channels[0].IsKeyOn));
    }

    [Fact]
    public void ATrackWhoseListsAreCutOrTooLongIsNotOpened()
    {
        var track = AdlibTestTrack.Make([[0, 0xFD]], [[0, 0xFF], [0, 0xFF]]);
        // The last command is read only when it is played, and behind the end of the file no other instrument is looked for (each has 7 bytes).
        foreach (var length in Enumerable.Range(0, track.Length - 1).Except([track.Length - 8, track.Length - 7])) Assert.Throws<InvalidDataException>(() => OplSource.Open(track.AsMemory(0, length), 1));
        foreach (var length in new[] { track.Length - 8, track.Length - 7, track.Length - 1 })
        {
            using var opened = OplSource.Open(track.AsMemory(0, length), 1);
        }
        // Without a title the tempo comes first, and each instrument has the next number.
        byte[] old = [150, 0, 0, 16, .. Enumerable.Repeat(new byte[] { 6, 0, 0, 0, 0, 0xFF }, 17).SelectMany(static part => part)];
        using (OplSource.Open(old, 1))
        {
        }
        old[3] = 17;
        // More are counted than there are: the end of the file is met before the 17th, which alone has no place.
        using (OplSource.Open(old.AsMemory(0, old.Length - 6), 1))
        {
        }
        Assert.Contains("too many instruments", Assert.Throws<InvalidDataException>(() => OplSource.Open(old, 1)).Message, StringComparison.Ordinal);
        byte[] many = [150, 0, 129, .. Enumerable.Repeat(new byte[] { 4, 0, 0, 0 }, 129).SelectMany(static part => part), 0];
        Assert.Contains("too many subtracks", Assert.Throws<InvalidDataException>(() => OplSource.Open(many, 1)).Message, StringComparison.Ordinal);
    }

    private sealed class CountingPlayer : IOplPlayer
    {
        public int TicksToEnd { get; init; }

        public int Starts { get; private set; }

        /// <summary>The ticks since the last start.</summary>
        public int Ticks { get; private set; }

        public bool IsOver => Ticks >= TicksToEnd;

        public void Start(OplChip left, OplChip right) => (Starts, Ticks) = (Starts + 1, 0);

        public void Tick(OplChip left, OplChip right) => Ticks++;
    }
}
