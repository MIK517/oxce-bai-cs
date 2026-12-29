// Port to C# of a part of fmopl.c, the software implementation of an FM sound generator, version 0.37a.
//
// Copyright (C) 1999,2000 Tatsuyuki Satoh , MultiArcadeMachineEmurator development
// Modified version for X-COM (increased polyphony) by Volutar
// Ported to C# and changed for OXCE .NET in 2026
//
// The version that this was ported from (src/Engine/Adlib/fmopl.cpp of OpenXcom Extended) is a fork of the MAME one, relicensed under the LGPL.
//
// This library is free software; you can redistribute it and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation; either version 2.1 of the License, or (at your option) any later version.
//
// This library is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of MERCHANTABILITY or
// FITNESS FOR A PARTICULAR PURPOSE. See the GNU Lesser General Public License for more details.
//
// You should have received a copy of the GNU Lesser General Public License along with this library; if not, write to the Free Software Foundation, Inc.,
// 51 Franklin Street, Fifth Floor, Boston, MA 02110-1301 USA

namespace Oxce.Formats.Audio;

/// <summary>What an envelope is doing (<c>evm</c>).</summary>
internal enum OplEnvelopePhase : byte
{
    /// <summary>The release after the key, and the end.</summary>
    Release,

    /// <summary>The decay, and the level that is held after it.</summary>
    Decay,
    Attack,
}

/// <summary>One of the two operators of a channel, a wave with an envelope (<c>OPL_SLOT</c>).</summary>
internal sealed class OplOperator
{
    private int _attackRate;
    private int _decayRate;
    private int _releaseRate;

    // ---- the registers ----

    /// <summary>The level that the register sets (<c>TL</c>), and with the key's part (<c>TLL</c>).</summary>
    public int TotalLevel { get; private set; }
    public int KeyedLevel { get; private set; }

    /// <summary>How far the channel's part of the level is shifted (<c>ksl</c>); 31 leaves nothing of it.</summary>
    public int KeyLevelShift { get; private set; }

    /// <summary>How far the key's code is shifted for the envelope's rates (<c>KSR</c>), and what that gives (<c>ksr</c>).</summary>
    public int KeyRateShift { get; private set; }
    public int KeyRate { get; private set; }

    /// <summary><c>mul</c>.</summary>
    public uint Multiple { get; private set; }

    /// <summary>Whether the level after the decay is held until the key is released (<c>eg_typ</c>).</summary>
    public bool Holds { get; private set; }
    public bool HasTremolo { get; private set; }
    public bool HasVibrato { get; private set; }

    /// <summary>The number of the wave in <see cref="OplTables.Waves"/>.</summary>
    public int Wave { get; set; }

    /// <summary>The envelope's counter where the decay ends (<c>SL</c>).</summary>
    public int SustainLevel { get; private set; }

    public int AttackStep { get; private set; }
    public int DecayStep { get; private set; }
    public int ReleaseStep { get; private set; }

    // ---- the state ----

    /// <summary>The phase of the wave, of which the upper 11 of the lower 24 bits count (<c>Cnt</c>), and its step for each sample (<c>Incr</c>).</summary>
    public uint Phase { get; private set; }
    public uint PhaseStep { get; private set; }

    public OplEnvelopePhase EnvelopePhase { get; private set; }

    /// <summary>The envelope's counter (<c>evc</c>), where its phase ends (<c>eve</c>) and its step for each sample (<c>evs</c>).</summary>
    public int Envelope { get; private set; }
    public int EnvelopeEnd { get; private set; }
    public int EnvelopeStep { get; private set; }

    /// <summary><c>set_mul</c>, the registers 0x20 to 0x35.</summary>
    public void SetMultiple(byte value, OplChannel channel)
    {
        Multiple = OplTables.Multiples[value & 0x0F];
        KeyRateShift = (value & 0x10) != 0 ? 0 : 2;
        Holds = (value & 0x20) != 0;
        HasVibrato = (value & 0x40) != 0;
        HasTremolo = (value & 0x80) != 0;
        FollowKey(channel);
    }

    /// <summary><c>set_ksl_tl</c>, the registers 0x40 to 0x55: steps of 0.75 dB.</summary>
    public void SetLevel(byte value, OplChannel channel)
    {
        var shift = value >> 6;
        KeyLevelShift = shift != 0 ? 3 - shift : 31;
        TotalLevel = (value & 0x3F) * 32;
        KeyedLevel = TotalLevel + (channel.KeyLevel >> KeyLevelShift);
    }

    /// <summary><c>set_ar_dr</c>, the registers 0x60 to 0x75.</summary>
    public void SetAttackAndDecay(byte value)
    {
        (_attackRate, _decayRate) = (value >> 4, value & 0x0F);
        FollowRates();
        if (EnvelopePhase == OplEnvelopePhase.Attack) EnvelopeStep = AttackStep;
        if (EnvelopePhase == OplEnvelopePhase.Decay) EnvelopeStep = DecayStep;
    }

    /// <summary><c>set_sl_rr</c>, the registers 0x80 to 0x95.</summary>
    public void SetSustainAndRelease(byte value)
    {
        SustainLevel = OplTables.SustainLevels[value >> 4];
        if (EnvelopePhase == OplEnvelopePhase.Decay) EnvelopeEnd = SustainLevel;
        _releaseRate = value & 0x0F;
        FollowRates();
        if (EnvelopePhase == OplEnvelopePhase.Release) EnvelopeStep = ReleaseStep;
    }

    /// <summary><c>CALC_FCSLOT</c>: what depends on the channel's frequency. An envelope that runs keeps its step.</summary>
    public void FollowKey(OplChannel channel)
    {
        PhaseStep = channel.PhaseStep * Multiple;
        KeyRate = channel.KeyCode >> KeyRateShift;
        FollowRates();
        KeyedLevel = TotalLevel + (channel.KeyLevel >> KeyLevelShift);
    }

    /// <summary><c>OPL_KEYON</c>.</summary>
    public void KeyOn()
    {
        Phase = 0;
        EnvelopePhase = OplEnvelopePhase.Attack;
        (Envelope, EnvelopeEnd, EnvelopeStep) = (0, OplTables.EnvelopeDecay, AttackStep);
    }

    /// <summary><c>OPL_KEYOFF</c>: a release out of the attack goes on from the level that is heard.</summary>
    public void KeyOff()
    {
        if (EnvelopePhase == OplEnvelopePhase.Release) return;
        EnvelopePhase = OplEnvelopePhase.Release;
        if ((Envelope & OplTables.EnvelopeDecay) == 0)
            Envelope = (OplTables.EnvelopeLevels[Envelope >> OplTables.EnvelopeBits] << OplTables.EnvelopeBits) + OplTables.EnvelopeDecay;
        (EnvelopeEnd, EnvelopeStep) = (OplTables.EnvelopeOff, ReleaseStep);
    }

    /// <summary>The operators' part of <c>OPLResetChip</c>: silent, but the phase of the envelope stays, so that a rhythm instrument whose key was down is not released.</summary>
    public void Silence() => (Envelope, EnvelopeEnd, EnvelopeStep) = (OplTables.EnvelopeOff, OplTables.EnvelopeOff + 1, 0);

    /// <summary><c>OPL_CALC_SLOT</c>: the next sample's level, 0 for the loudest; from the last level on nothing is heard.</summary>
    public int StepEnvelope(int tremolo)
    {
        Envelope += EnvelopeStep;
        if (Envelope >= EnvelopeEnd)
        {
            switch (EnvelopePhase)
            {
                case OplEnvelopePhase.Attack:
                    EnvelopePhase = OplEnvelopePhase.Decay;
                    (Envelope, EnvelopeEnd, EnvelopeStep) = (OplTables.EnvelopeDecay, SustainLevel, DecayStep);
                    break;
                case OplEnvelopePhase.Decay:
                    (Envelope, EnvelopeEnd, EnvelopeStep) = (SustainLevel, OplTables.EnvelopeOff, 0);
                    if (Holds) break;
                    EnvelopePhase = OplEnvelopePhase.Release;
                    EnvelopeStep = ReleaseStep;
                    break;
                default:
                    (Envelope, EnvelopeEnd, EnvelopeStep) = (OplTables.EnvelopeOff, OplTables.EnvelopeOff + 1, 0);
                    break;
            }
        }
        return KeyedLevel + OplTables.EnvelopeLevels[Envelope >> OplTables.EnvelopeBits] + (HasTremolo ? tremolo : 0);
    }

    /// <summary>The phase of the next sample. With the vibrato the product is cut to 32 bits, as in the reference.</summary>
    public void StepPhase(int vibrato) => StepPhase(vibrato, PhaseStep);

    /// <summary>The same by another step than the operator's own, as three of the rhythm's instruments take it.</summary>
    public void StepPhase(int vibrato, uint step) => Phase = unchecked(Phase + (HasVibrato ? step * (uint)vibrato / OplTables.EvenVibrato : step));

    /// <summary><c>OP_OUT</c>: the wave at the phase, bent by another output, at a level that is heard.</summary>
    public int Output(int level, int bend)
    {
        var step = unchecked(Phase + (uint)bend) / ((1 << 24) / OplTables.WaveSteps) & (OplTables.WaveSteps - 1);
        return OplTables.Outputs[OplTables.Waves[Wave * OplTables.WaveSteps + (int)step] + level];
    }

    // The rate 0 stands still, but for the release, which the key makes faster also then.
    private void FollowRates()
    {
        AttackStep = _attackRate == 0 ? 0 : OplTables.AttackSteps[_attackRate * 4 + KeyRate];
        DecayStep = _decayRate == 0 ? 0 : OplTables.DecaySteps[_decayRate * 4 + KeyRate];
        ReleaseStep = OplTables.DecaySteps[_releaseRate * 4 + KeyRate];
    }
}
