using System.Globalization;
using Oxce.Formats.Audio;

namespace Oxce.TestSupport;

/// <summary>FNV-1a over the bytes of numbers, and over all of a chip's state, as <c>opl_state_probe.cpp</c> has them.</summary>
internal sealed class OplStateHash
{
    private ulong _value = 14695981039346656037UL;

    public void Add(params ReadOnlySpan<int> values)
    {
        foreach (var value in values)
        {
            for (var shift = 0; shift < 32; shift += 8) _value = unchecked((_value ^ (byte)(value >> shift)) * 1099511628211UL);
        }
    }

    public void Add(OplChip chip)
    {
        foreach (var channel in chip.Channels)
        {
            Add(channel.IsAdditive ? 1 : 0, channel.FeedbackShift, channel.Feedback.Last, channel.Feedback.Before);
            Add(channel.Frequency, channel.KeyCode, (int)channel.PhaseStep, channel.KeyLevel, channel.IsKeyOn ? 1 : 0);
            foreach (var slot in new[] { channel.Modulator, channel.Carrier })
            {
                Add(slot.TotalLevel, slot.KeyedLevel, slot.KeyLevelShift, slot.KeyRateShift, slot.KeyRate, (int)slot.Multiple);
                Add(slot.Holds ? 1 : 0, slot.HasTremolo ? 1 : 0, slot.HasVibrato ? 1 : 0, slot.Wave);
                Add(slot.SustainLevel, slot.AttackStep, slot.DecayStep, slot.ReleaseStep);
                Add(unchecked((int)slot.Phase), unchecked((int)slot.PhaseStep), (int)slot.EnvelopePhase, slot.Envelope, slot.EnvelopeEnd, slot.EnvelopeStep);
            }
        }
        Add(chip.Rhythm, chip.IsTremoloDeep ? 1 : 0, chip.IsVibratoDeep ? 1 : 0, chip.SelectsWaves ? 1 : 0);
        Add(chip.TimerSteps.First, chip.TimerSteps.Second, chip.TimersRun.First ? 1 : 0, chip.TimersRun.Second ? 1 : 0, chip.StatusMask, chip.Status);
    }

    public override string ToString() => _value.ToString("X16", CultureInfo.InvariantCulture);

    /// <summary>
    /// <c>adlib_player_probe.cpp</c>'s <c>run</c>: a track's ticks with five samples behind each, and the state of both chips after some of them. A track that is over starts again, on chips that still sound.
    /// </summary>
    public static (string[] Hashes, int Starts) Play(ReadOnlyMemory<byte> track, float normalization, int ticks, int every, int pieces)
    {
        var hash = new OplStateHash();
        var hashes = new List<string>();
        OplChip[] chips = [new(), new()];
        var player = new AdlibPlayer(track, normalization);
        player.Start(chips[0], chips[1]);
        foreach (var chip in chips) hash.Add(chip);
        var starts = 1;
        for (var tick = 1; tick <= ticks; tick++)
        {
            if (player.IsOver)
            {
                player.Start(chips[0], chips[1]);
                starts++;
            }
            player.Tick(chips[0], chips[1]);
            for (var sample = 0; sample < 5; sample++)
            {
                // The probe's volume of 1 is a float, which rounds what is loud.
                foreach (var chip in chips) hash.Add((int)(float)chip.Step());
            }
            if (tick % every == 0)
            {
                foreach (var chip in chips) hash.Add(chip);
            }
            if (tick % pieces == 0) hashes.Add(hash.ToString());
        }
        return ([.. hashes], starts);
    }
}
