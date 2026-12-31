using Oxce.Engine.Audio;
using Oxce.Formats.Audio;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Formats;

/// <summary>AdLib music as a source (<c>AdlibMusic.cpp</c>), with a test's writes for a player.</summary>
public sealed class OplSourceTests
{
    [Fact]
    public void ATickComesBeforeEach629FramesHoweverTheyAreRead()
    {
        var whole = new MadePlayer();
        using var source = new OplSource(whole);
        Assert.Equal((44_100, 2, 4, true, true), (source.SampleRate, source.Channels, source.Scale, source.HasOwnVolume, source.IsSynthesized));
        Assert.Equal((1, 0), (whole.Starts, whole.Ticks));
        var expected = new short[2 * (2 * OplSource.TickFrames + 1)];
        Assert.Equal(2 * 2 * 629, source.Read(expected.AsSpan(0, 2 * 2 * 629)));
        Assert.Equal(2, whole.Ticks);
        Assert.Equal(2, source.Read(expected.AsSpan(2 * 2 * 629)));
        Assert.Equal(3, whole.Ticks);

        using var pieces = new OplSource(new MadePlayer());
        var actual = new short[expected.Length];
        for (var at = 0; at < actual.Length; at += 2 * 100) pieces.Read(actual.AsSpan(at, Math.Min(2 * 100, actual.Length - at)));
        Assert.Equal(expected, actual);
        // The note of the second tick is on the left alone.
        Assert.All(expected.Take(2 * 629), static sample => Assert.Equal(0, sample));
        Assert.Contains(expected.Where(static (_, index) => index % 2 == 0), static sample => sample != 0);
        Assert.All(expected.Where(static (_, index) => index % 2 != 0), static sample => Assert.Equal(0, sample));
    }

    [Fact]
    public void ARewindStartsThePlayerAgainWithATickAtOnce()
    {
        var player = new MadePlayer();
        using var source = new OplSource(player);
        source.Read(new short[2 * 10]);
        source.Rewind();
        Assert.Equal((2, 0), (player.Starts, player.Ticks));
        source.Read(new short[2]);
        Assert.Equal(1, player.Ticks);
    }

    /// <summary>
    /// Six loud notes at the option's 96, from the reference's <c>YM3812UpdateOne</c>: it multiplies before it limits, so what is louder than a sample is heard whole where the volume makes it softer. The port loses two bits of a sample on the way.
    /// </summary>
    [Fact]
    public void LoudNotesAreHeardAtALowerVolumeAsInTheReference()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("opl-state");
        var expected = TestFixtures.Rows(oracle.RootElement, "heard").Select(static sample => sample.GetInt32()).ToArray();
        var gain = AudioVolumeCurve.ToGain(96);
        // Some are cut by the limit, and some would be if it came before the volume.
        Assert.Contains(expected, static sample => sample is short.MaxValue or short.MinValue);
        Assert.Contains(expected, sample => Math.Abs(sample) < short.MaxValue && Math.Abs(sample) > short.MaxValue * gain + 1);

        using var mixer = new ManagedAudioMixer(OplTables.SampleRate);
        mixer.SetBusGain(AudioBus.Music, gain);
        var audio = new StreamedAudio(new OplSource(new LoudPlayer()));
        audio.Fill();
        mixer.PlayStream(audio, AudioBus.Music);
        var heard = new short[2 * 2000];
        mixer.Mix(heard);
        audio.Stop();
        var actual = Enumerable.Range(0, 2000).Where(static frame => frame % 13 == 0).SelectMany(frame => new int[] { heard[2 * frame], heard[2 * frame + 1] }).ToArray();
        Assert.Equal(expected.Length, actual.Length);
        for (var index = 0; index < expected.Length; index++) Assert.InRange(actual[index], expected[index] - 3, expected[index] + 3);
    }

    /// <summary>Only what is louder than four times the loudest sample is cut before the volume, and it does not wrap to the other sign (<c>Limit</c>).</summary>
    [Fact]
    public void ASumBeyondTheScaleIsCutAtTheLimitsOfASample()
    {
        using var source = new OplSource(new LimitPlayer());
        var samples = new short[2 * 1000];
        source.Read(samples);
        for (var side = 0; side < 2; side++)
        {
            var heard = samples.Where((_, index) => index % 2 == side).ToArray();
            Assert.Contains(short.MaxValue, heard);
            Assert.Contains(short.MinValue, heard);
            Assert.All(heard.Zip(heard.Skip(1)), static pair => Assert.InRange(Math.Abs(pair.First - pair.Second), 0, 20_000));
        }
    }

    /// <summary>The reference's tracks share their chips, and the last notes of one can be left in the next.</summary>
    [Fact]
    public void ANewTrackStartsOnSilentChipsWhateverPlayedBefore()
    {
        using var last = new OplSource(new LoudPlayer());
        var samples = new short[2 * 100];
        last.Read(samples);
        Assert.Contains(samples, static sample => sample != 0);
        using var next = new OplSource(new MadePlayer());
        next.Read(samples);
        Assert.All(samples, static sample => Assert.Equal(0, sample));
    }

    /// <summary>The two sides do not have the same noise.</summary>
    [Fact]
    public void TheSidesDrawTheirNoiseFromOneRow()
    {
        using var source = new OplSource(new MadePlayer { Rhythm = true });
        var samples = new short[2 * 3 * 629];
        source.Read(samples);
        Assert.Contains(Enumerable.Range(0, samples.Length / 2), frame => samples[2 * frame] != samples[2 * frame + 1]);
    }

    private static void Note(OplChip chip, int channel, int at, byte modulatorLevel, byte carrierLevel, byte connection, byte frequency)
    {
        foreach (var (register, value) in new (int, byte)[]
        {
            (0x20, 0x21), (0x40, modulatorLevel), (0x60, 0xF0), (0x80, 0x0F), (0x23, 0x21), (0x43, carrierLevel), (0x63, 0xF0), (0x83, 0x0F),
        }) chip.Write((byte)(register + at), value);
        chip.Write((byte)(0xC0 + channel), connection);
        chip.Write((byte)(0xA0 + channel), frequency);
        chip.Write((byte)(0xB0 + channel), 0x32);
    }

    private sealed class MadePlayer : IOplPlayer
    {
        public bool IsOver => false;

        public int Starts { get; private set; }

        /// <summary>The ticks since the last start.</summary>
        public int Ticks { get; private set; }

        public bool Rhythm { get; init; }

        public void Start(OplChip left, OplChip right)
        {
            Starts++;
            Ticks = 0;
        }

        public void Tick(OplChip left, OplChip right)
        {
            Ticks++;
            if (Rhythm && Ticks == 1)
            {
                foreach (var chip in new[] { left, right })
                {
                    Note(chip, 7, 0x11, 0, 0, 0, 0x44);
                    chip.Write(0xBD, 0x28);
                }
            }
            else if (Ticks == 2 && !Rhythm)
            {
                Note(left, 0, 0, 0x18, 0, 0, 0x44);
            }
        }
    }

    /// <summary>Both operators of all nine channels at their loudest and in step: 18 times the loudest sample.</summary>
    private sealed class LimitPlayer : IOplPlayer
    {
        public bool IsOver => false;

        public void Start(OplChip left, OplChip right)
        {
            foreach (var chip in new[] { left, right })
            {
                for (var channel = 0; channel < OplChip.HeardChannels; channel++) Note(chip, channel, channel / 3 * 8 + channel % 3, 0, 0, 1, 0x44);
            }
        }

        public void Tick(OplChip left, OplChip right)
        {
        }
    }

    /// <summary>The probe's <c>hear</c>.</summary>
    private sealed class LoudPlayer : IOplPlayer
    {
        public bool IsOver => false;

        public void Start(OplChip left, OplChip right)
        {
            for (var channel = 0; channel < 6; channel++)
            {
                var at = channel < 3 ? channel : channel + 5;
                Note(left, channel, at, 0x18, 0x06, 0x08, (byte)(40 * channel));
                Note(right, channel, at, 0x18, 0x06, 0x08, (byte)(40 * channel + 7));
            }
        }

        public void Tick(OplChip left, OplChip right)
        {
        }
    }
}
