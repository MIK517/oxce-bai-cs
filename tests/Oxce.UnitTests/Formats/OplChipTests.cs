using System.Globalization;
using Oxce.Core.Random;
using Oxce.Formats.Audio;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Formats;

/// <summary>The state of the AdLib chip. The tests with the manifest <c>opl-state</c> compare all of it, and the output, with the reference's own fmopl.cpp; the others say what some of it means.</summary>
public sealed class OplChipTests
{
    private const int Decay = OplTables.EnvelopeDecay, Off = OplTables.EnvelopeOff;

    [Fact]
    public void TheTablesAreTheReferences()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("opl-state");
        var expected = oracle.RootElement.GetProperty("tables").EnumerateObject().ToDictionary(static table => table.Name, static table => table.Value.GetString());
        var actual = new Dictionary<string, string?>
        {
            ["attackSteps"] = HashOf(OplTables.AttackSteps),
            ["decaySteps"] = HashOf(OplTables.DecaySteps),
            ["phaseSteps"] = HashOf(OplTables.PhaseSteps.Select(static step => (int)step)),
            ["keyLevels"] = HashOf(OplTables.KeyLevels),
            ["sustainLevels"] = HashOf(OplTables.SustainLevels),
            ["multiples"] = HashOf(OplTables.Multiples.ToArray().Select(static multiple => (int)multiple)),
            ["outputs"] = HashOf(OplTables.Outputs),
            ["waves"] = HashOf(OplTables.Waves),
            ["envelopeLevels"] = HashOf(OplTables.EnvelopeLevels),
            ["tremolo"] = HashOf(OplTables.Tremolo),
            ["vibrato"] = HashOf(OplTables.Vibrato),
        };
        Assert.Equal(expected, actual);
        Assert.Equal((oracle.RootElement.GetProperty("tremoloStep").GetInt32(), oracle.RootElement.GetProperty("vibratoStep").GetInt32()), (OplTables.TremoloStep, OplTables.VibratoStep));

        static string HashOf(IEnumerable<int> values)
        {
            var hash = new Hash();
            foreach (var value in values) hash.Add(value);
            return hash.ToString();
        }
    }

    /// <summary>
    /// The hashes are of the reference's chip, driven by <c>fixtures/reference-probes/opl/opl_state_probe.cpp</c> through the writes, resets, timers and samples that <see cref="Drive"/> makes
    /// (<c>tools/capture-opl-state-reference.ps1</c>). One chip goes through all runs, as there. The first hash of 500 steps that differs tells where the port leaves the reference.
    /// </summary>
    [Fact]
    public void TheStateIsTheReferencesAfterEachWrite()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("opl-state");
        var chip = new OplChip();
        foreach (var run in TestFixtures.Rows(oracle.RootElement, "runs"))
        {
            var expected = run.GetProperty("hashes").EnumerateArray().Select(static hash => hash.GetString()!).ToArray();
            Assert.Equal(10, expected.Length);
            Assert.Equal(expected, Drive(chip, run.GetProperty("seed").GetUInt32(), expected.Length * 500, 500));
        }
    }

    private static List<string> Drive(OplChip chip, uint seed, int steps, int pieces)
    {
        var random = new ProbeRandom { State = seed };
        var hash = new Hash();
        var hashes = new List<string>();
        Feed();
        chip.Reset();
        Add(hash, chip);
        for (var step = 1; step <= steps; step++)
        {
            Feed();
            var other = Next(200);
            if (other == 0) chip.Reset();
            else if (other < 8) chip.EndTimer((other & 1) != 0);
            else
            {
                var register = Register(random, Next(16));
                chip.Write((byte)register, (byte)Next(256));
            }
            Add(hash, chip);
            var tremolo = OplTables.Tremolo[Next(2 * OplTables.OscillatorSteps)];
            var vibrato = OplTables.Vibrato[Next(2 * OplTables.OscillatorSteps)];
            var samples = Next(10) == 0 ? 1500 : Next(30);
            foreach (var channel in chip.Channels)
            {
                for (var sample = 0; sample < samples; sample++)
                {
                    Step(channel.Modulator, tremolo, vibrato);
                    Step(channel.Carrier, tremolo, vibrato);
                }
            }
            var heard = chip.Channels[Next(OplChip.ChannelCount)];
            hash.Add((Next(2) == 0 ? heard.Modulator : heard.Carrier).StepEnvelope(tremolo));
            if (step % pieces == 0) hashes.Add(hash.ToString());
        }
        return hashes;

        // What a key that goes down clears, and nothing else that is compared here uses.
        void Feed()
        {
            for (var index = 0; index < OplChip.ChannelCount; index++) chip.Channels[index].Feedback = (index + 1, -index - 1);
        }

        int Next(int bound) => random.Next(bound);
    }

    private static int Register(ProbeRandom random, int kind) => kind switch
    {
        0 => random.Next(256),
        1 => 1 + random.Next(4),
        2 or 3 => 0xA0 + random.Next(12),
        4 or 5 or 6 or 7 => 0xB0 + random.Next(12),
        8 or 9 => 0xBD,
        10 => 0x20 + random.Next(32),
        11 => 0x40 + random.Next(32),
        12 => 0x60 + random.Next(32),
        13 => 0x80 + random.Next(32),
        14 => 0xC0 + random.Next(12),
        _ => 0xE0 + random.Next(32),
    };

    /// <summary>Every sample of two chips that take turns, as the probe's <c>play</c> has them, and all of their state.</summary>
    [Fact]
    public void TheOutputIsTheReferencesAtEverySample()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("opl-state");
        var random = new ProbeRandom();
        OplChip[] chips = [new(random), new(random)];
        foreach (var run in TestFixtures.Rows(oracle.RootElement, "output"))
        {
            var expected = run.GetProperty("hashes").EnumerateArray().Select(static hash => hash.GetString()!).ToArray();
            Assert.Equal(10, expected.Length);
            random.State = run.GetProperty("seed").GetUInt32();
            Assert.Equal(expected, Play(chips, random, expected.Length * 100, 100));
        }
    }

    private static List<string> Play(OplChip[] chips, ProbeRandom random, int steps, int pieces)
    {
        var hash = new Hash();
        var hashes = new List<string>();
        foreach (var chip in chips) chip.Reset();
        for (var step = 1; step <= steps; step++)
        {
            foreach (var chip in chips)
            {
                for (var writes = random.Next(12); writes > 0; writes--)
                {
                    var register = Register(random, random.Next(16));
                    chip.Write((byte)register, (byte)random.Next(256));
                }
            }
            var samples = random.Next(10) == 0 ? 3000 : random.Next(300);
            for (var sample = 0; sample < samples; sample++)
            {
                // The reference multiplies with a volume of 1, a float, which rounds what is loud.
                foreach (var chip in chips) hash.Add((int)(float)chip.Step());
            }
            foreach (var chip in chips) Add(hash, chip);
            if (step % pieces == 0) hashes.Add(hash.ToString());
        }
        return hashes;
    }

    private static void Step(OplOperator slot, int tremolo, int vibrato)
    {
        // What is not heard keeps its phase.
        if (slot.StepEnvelope(tremolo) < OplTables.LevelSteps - 1) slot.StepPhase(vibrato);
    }

    private static void Add(Hash hash, OplChip chip)
    {
        foreach (var channel in chip.Channels)
        {
            hash.Add(channel.IsAdditive ? 1 : 0, channel.FeedbackShift, channel.Feedback.Last, channel.Feedback.Before);
            hash.Add(channel.Frequency, channel.KeyCode, (int)channel.PhaseStep, channel.KeyLevel, channel.IsKeyOn ? 1 : 0);
            foreach (var slot in new[] { channel.Modulator, channel.Carrier })
            {
                hash.Add(slot.TotalLevel, slot.KeyedLevel, slot.KeyLevelShift, slot.KeyRateShift, slot.KeyRate, (int)slot.Multiple);
                hash.Add(slot.Holds ? 1 : 0, slot.HasTremolo ? 1 : 0, slot.HasVibrato ? 1 : 0, slot.Wave);
                hash.Add(slot.SustainLevel, slot.AttackStep, slot.DecayStep, slot.ReleaseStep);
                hash.Add(unchecked((int)slot.Phase), unchecked((int)slot.PhaseStep), (int)slot.EnvelopePhase, slot.Envelope, slot.EnvelopeEnd, slot.EnvelopeStep);
            }
        }
        hash.Add(chip.Rhythm, chip.IsTremoloDeep ? 1 : 0, chip.IsVibratoDeep ? 1 : 0, chip.SelectsWaves ? 1 : 0);
        hash.Add(chip.TimerSteps.First, chip.TimerSteps.Second, chip.TimersRun.First ? 1 : 0, chip.TimersRun.Second ? 1 : 0, chip.StatusMask, chip.Status);
    }

    [Fact]
    public void ANoteGoesThroughItsEnvelope()
    {
        var chip = Note(0xF0, 0x20);
        var carrier = chip.Channels[0].Carrier;
        Assert.Equal((OplEnvelopePhase.Attack, 0), (carrier.EnvelopePhase, carrier.Envelope));
        // The fastest attack takes two samples.
        Assert.Equal((0, 0), (carrier.StepEnvelope(0), carrier.StepEnvelope(0)));
        Assert.Equal((OplEnvelopePhase.Decay, Decay), (carrier.EnvelopePhase, carrier.Envelope));
        chip.Write(0x63, 0xFF);
        while (carrier.EnvelopeStep != 0) carrier.StepEnvelope(0);
        // Held at 2 times 3 dB, 128 levels each, until the key is released.
        Assert.Equal((OplEnvelopePhase.Decay, 256), (carrier.EnvelopePhase, carrier.StepEnvelope(0)));
        chip.Write(0xB0, 0x10);
        Assert.Equal((OplEnvelopePhase.Release, Off), (carrier.EnvelopePhase, carrier.EnvelopeEnd));
        while (carrier.EnvelopeStep != 0) carrier.StepEnvelope(0);
        Assert.Equal((Off, 4095), (carrier.Envelope, carrier.StepEnvelope(0)));
    }

    [Fact]
    public void AKeyReleasedInTheAttackGoesOnFromTheLevelThatIsHeard()
    {
        var chip = Note(0x10, 0x20);
        var carrier = chip.Channels[0].Carrier;
        var level = 0;
        for (var sample = 0; sample < 5000; sample++) level = carrier.StepEnvelope(0);
        Assert.Equal(OplEnvelopePhase.Attack, carrier.EnvelopePhase);
        Assert.InRange(level, 1, 4094);
        chip.Write(0xB0, 0x10);
        Assert.Equal(Decay + (level << OplTables.EnvelopeBits), carrier.Envelope);
    }

    /// <summary>The highest rate with the highest key reads one behind the reference's table, where a 0 lies.</summary>
    [Theory]
    [InlineData(0x1D, Decay - 1)]
    [InlineData(0x1F, 0)]
    public void TheHighestRateStandsStillWithTheHighestKey(byte key, int step)
    {
        var chip = new OplChip();
        chip.Write(0x20, 0x10);
        chip.Write(0x60, 0xF0);
        chip.Write(0xB0, key);
        Assert.Equal((key >> 1, step), (chip.Channels[0].Modulator.KeyRate, chip.Channels[0].Modulator.AttackStep));
    }

    [Fact]
    public void TheTimersOnlyRaiseTheirFlags()
    {
        var chip = new OplChip();
        chip.Write(2, 0xFF);
        chip.Write(3, 0xFE);
        chip.Write(4, 0x43);
        Assert.Equal(((4, 32), (true, true), 0), (chip.TimerSteps, chip.TimersRun, chip.Status));
        // The first one is masked: its flag is not told and raises no interrupt.
        chip.EndTimer(second: false);
        Assert.Equal(0, chip.Status);
        chip.EndTimer(second: true);
        Assert.Equal(OplChip.SecondTimerFlag | OplChip.InterruptFlag, chip.Status);
        chip.Write(4, 0x80);
        Assert.Equal((0, (true, true)), (chip.Status, chip.TimersRun));
    }

    /// <summary>The rhythm that ends releases no instrument, and neither does a reset.</summary>
    [Fact]
    public void AnInstrumentIsReleasedOnlyWhileTheRhythmIsOn()
    {
        var chip = new OplChip();
        var snare = chip.Channels[7].Carrier;
        chip.Write(0xBD, 0x08);
        Assert.Equal(OplEnvelopePhase.Release, snare.EnvelopePhase);
        chip.Write(0xBD, 0x20);
        chip.Write(0xBD, 0x28);
        Assert.Equal((OplEnvelopePhase.Attack, false), (snare.EnvelopePhase, chip.Channels[7].IsKeyOn));
        chip.Write(0xBD, 0x00);
        Assert.Equal((OplEnvelopePhase.Attack, false), (snare.EnvelopePhase, chip.IsRhythmOn));
        chip.Reset();
        Assert.Equal((OplEnvelopePhase.Attack, Off, 0), (snare.EnvelopePhase, snare.Envelope, snare.EnvelopeStep));
    }

    [Fact]
    public void TwoChipsShareNoState()
    {
        var (first, second) = (new OplChip(), new OplChip());
        var (fresh, untouched) = (new Hash(), new Hash());
        Add(fresh, second);
        for (var register = 0; register < 256; register++) first.Write((byte)register, 0xFF);
        Add(untouched, second);
        Assert.Equal(fresh.ToString(), untouched.ToString());
    }

    /// <summary>The first channel's key is on in the middle of the range, its carrier with these registers for attack and decay, sustain and release, and a level that is held.</summary>
    private static OplChip Note(byte attackAndDecay, byte sustainAndRelease)
    {
        var chip = new OplChip();
        chip.Write(0x23, 0x21);
        chip.Write(0x63, attackAndDecay);
        chip.Write(0x83, (byte)(sustainAndRelease | 0x0F));
        chip.Write(0xA0, 0x44);
        chip.Write(0xB0, 0x32);
        return chip;
    }

    /// <summary>The probe's numbers, which are the noise of its rhythm too.</summary>
    private sealed class ProbeRandom : IRandomSource
    {
        public uint State { get; set; }

        public int Next(int bound)
        {
            State = unchecked(State * 1103515245 + 12345);
            return (int)((State >> 8) % (uint)bound);
        }

        public int NextExclusive(int exclusiveMaximum) => Next(exclusiveMaximum);

        public int NextInclusive(int minimum, int maximum) => minimum + Next(maximum - minimum + 1);

        public double NextUnit() => throw new NotSupportedException();
    }

    /// <summary>FNV-1a over the numbers' bytes, as in the probe.</summary>
    private sealed class Hash
    {
        private ulong _value = 14695981039346656037UL;

        public void Add(params ReadOnlySpan<int> values)
        {
            foreach (var value in values)
            {
                for (var shift = 0; shift < 32; shift += 8) _value = unchecked((_value ^ (byte)(value >> shift)) * 1099511628211UL);
            }
        }

        public override string ToString() => _value.ToString("X16", CultureInfo.InvariantCulture);
    }
}
