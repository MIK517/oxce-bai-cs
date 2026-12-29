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

/// <summary>One of the chip's channels, two operators with one frequency (<c>OPL_CH</c>).</summary>
internal sealed class OplChannel
{
    public OplOperator Modulator { get; } = new();
    public OplOperator Carrier { get; } = new();

    /// <summary>Whether the modulator is heard beside the carrier, instead of bending its wave (<c>CON</c>).</summary>
    public bool IsAdditive { get; private set; }

    /// <summary>How far the modulator's own last outputs are shifted before they bend its wave (<c>FB</c>); 0 for not at all.</summary>
    public int FeedbackShift { get; private set; }

    /// <summary>The modulator's last output and the one before it (<c>op1_out</c>).</summary>
    public (int Last, int Before) Feedback { get; set; }

    /// <summary>The octave in bits 10 to 12 and the frequency's number below it (<c>block_fnum</c>).</summary>
    public int Frequency { get; private set; }

    /// <summary>The octave and the highest bit of the frequency's number (<c>kcode</c>).</summary>
    public int KeyCode { get; private set; }

    /// <summary><c>fc</c>.</summary>
    public uint PhaseStep { get; private set; }

    /// <summary><c>ksl_base</c>.</summary>
    public int KeyLevel { get; private set; }

    public bool IsKeyOn { get; private set; }

    public void SetFrequency(int frequency)
    {
        Frequency = frequency;
        KeyLevel = OplTables.KeyLevels[frequency >> 6];
        PhaseStep = OplTables.PhaseSteps[frequency & 0x3FF] >> (7 - (frequency >> 10));
        KeyCode = frequency >> 9;
        Modulator.FollowKey(this);
        Carrier.FollowKey(this);
    }

    public void SetKey(bool on)
    {
        if (IsKeyOn == on) return;
        IsKeyOn = on;
        PressKey(on);
    }

    /// <summary>Both operators' keys, also those of the bass drum, which has no key of the channel.</summary>
    public void PressKey(bool on)
    {
        if (on)
        {
            Feedback = default;
            Modulator.KeyOn();
            Carrier.KeyOn();
        }
        else
        {
            Modulator.KeyOff();
            Carrier.KeyOff();
        }
    }

    public void SetConnection(byte value)
    {
        var feedback = value >> 1 & 7;
        FeedbackShift = feedback != 0 ? 9 - feedback : 0;
        IsAdditive = (value & 1) != 0;
    }
}

/// <summary>
/// The state of a YM3812, the sound chip of an AdLib card, as the reference's <c>fmopl</c> emulates it, with 12 channels instead of the real one's 9. The reference builds it without the parts of the Y8950, and
/// so without the register 0x08: its composite mode and its split of the keyboard do not exist. Nobody listens for the timers there either, so they only have their registers and flags.
/// </summary>
internal sealed class OplChip
{
    public const int ChannelCount = 12;

    /// <summary>The status when the first timer has run out, when the second one has, and when either was asked for (the interrupt).</summary>
    public const byte FirstTimerFlag = 0x40, SecondTimerFlag = 0x20, InterruptFlag = 0x80;

    private const byte RhythmFlag = 0x20;

    private readonly OplChannel[] _channels = [.. Enumerable.Range(0, ChannelCount).Select(static _ => new OplChannel())];
    private byte _status;

    public OplChip() => Reset();

    public ReadOnlySpan<OplChannel> Channels => _channels;

    /// <summary>The rhythm's register: whether the channels 6 to 8 are five instruments (0x20), and their keys.</summary>
    public byte Rhythm { get; private set; }

    /// <summary>Whether <see cref="Rhythm"/> gives the last three of the real chip's channels to the instruments.</summary>
    public bool IsRhythmOn => (Rhythm & RhythmFlag) != 0;

    /// <summary>Whether the second half of <see cref="OplTables.Tremolo"/> and of <see cref="OplTables.Vibrato"/> is used.</summary>
    public bool IsTremoloDeep { get; private set; }
    public bool IsVibratoDeep { get; private set; }

    /// <summary>Whether the registers of the waves count (<c>wavesel</c>).</summary>
    public bool SelectsWaves { get; private set; }

    /// <summary>The time of each timer in steps of 72 clocks (<c>T</c>), and whether it runs (<c>st</c>).</summary>
    public (int First, int Second) TimerSteps { get; private set; }
    public (bool First, bool Second) TimersRun { get; private set; }

    /// <summary>The flags that set the interrupt (<c>statusmask</c>).</summary>
    public byte StatusMask { get; private set; }

    /// <summary>What the status port gives (<c>OPLRead</c>).</summary>
    public byte Status => (byte)(_status & (StatusMask | InterruptFlag));

    /// <summary><c>OPLResetChip</c>.</summary>
    public void Reset()
    {
        ClearStatus(0x7F);
        for (var register = 1; register <= 4; register++) Write((byte)register, 0);
        for (var register = 0xFF; register >= 0x20; register--) Write((byte)register, 0);
        foreach (var channel in _channels)
        {
            channel.Modulator.Silence();
            channel.Carrier.Silence();
        }
    }

    /// <summary><c>OPLWriteReg</c>. A register that the chip does not have is passed over.</summary>
    public void Write(byte register, byte value)
    {
        switch (register & 0xE0)
        {
            case 0x00:
                WriteControl(register, value);
                break;
            case 0x20:
                if (Find(register, out var channel) is { } multiplied) multiplied.SetMultiple(value, channel);
                break;
            case 0x40:
                if (Find(register, out channel) is { } levelled) levelled.SetLevel(value, channel);
                break;
            case 0x60:
                Find(register, out _)?.SetAttackAndDecay(value);
                break;
            case 0x80:
                Find(register, out _)?.SetSustainAndRelease(value);
                break;
            case 0xA0:
                if (register == 0xBD) WriteRhythm(value);
                else if ((register & 0x0F) < ChannelCount) WriteFrequency(_channels[register & 0x0F], (register & 0x10) != 0, value);
                break;
            case 0xC0:
                if ((register & 0x0F) < ChannelCount) _channels[register & 0x0F].SetConnection(value);
                break;
            default:
                if (SelectsWaves && Find(register, out _) is { } waved) waved.Wave = value & 3;
                break;
        }
    }

    /// <summary><c>OPLTimerOver</c>: a timer has run out.</summary>
    public void EndTimer(bool second) => SetStatus(second ? SecondTimerFlag : FirstTimerFlag);

    private void WriteControl(byte register, byte value)
    {
        switch (register)
        {
            case 0x01:
                SelectsWaves = (value & 0x20) != 0;
                if (SelectsWaves) break;
                foreach (var channel in _channels) channel.Modulator.Wave = channel.Carrier.Wave = 0;
                break;
            case 0x02:
                TimerSteps = ((256 - value) * 4, TimerSteps.Second);
                break;
            case 0x03:
                TimerSteps = (TimerSteps.First, (256 - value) * 16);
                break;
            case 0x04 when (value & 0x80) != 0:
                ClearStatus(0x7F);
                break;
            case 0x04:
                ClearStatus((byte)(value & 0x78));
                StatusMask = (byte)(~value & 0x78 | 1);
                SetStatus(0);
                TimersRun = ((value & 1) != 0, (value & 2) != 0);
                break;
        }
    }

    // The keys of the instruments count only while the rhythm is on, and a change that came with its end is not made up for later.
    private void WriteRhythm(byte value)
    {
        var changed = Rhythm ^ value;
        (IsTremoloDeep, IsVibratoDeep) = ((value & 0x80) != 0, (value & 0x40) != 0);
        Rhythm = (byte)(value & 0x3F);
        if (!IsRhythmOn) return;
        if ((changed & 0x10) != 0) _channels[6].PressKey((value & 0x10) != 0);
        Press(0x08, _channels[7].Carrier);
        Press(0x04, _channels[8].Modulator);
        Press(0x02, _channels[8].Carrier);
        Press(0x01, _channels[7].Modulator);

        void Press(int key, OplOperator instrument)
        {
            if ((changed & key) == 0) return;
            if ((value & key) != 0) instrument.KeyOn();
            else instrument.KeyOff();
        }
    }

    // The key first, so that an envelope that starts has the old frequency's step.
    private static void WriteFrequency(OplChannel channel, bool upper, byte value)
    {
        if (upper) channel.SetKey((value & 0x20) != 0);
        channel.SetFrequency(upper ? (value & 0x1F) << 8 | channel.Frequency & 0xFF : channel.Frequency & 0x1F00 | value);
    }

    // slot_array: in each eight registers three modulators and their three carriers.
    private OplOperator? Find(byte register, out OplChannel channel)
    {
        var (group, place) = (register >> 3 & 3, register & 7);
        channel = _channels[group * 3 + place % 3];
        return place >= 6 ? null : place < 3 ? channel.Modulator : channel.Carrier;
    }

    // OPL_STATUS_SET and OPL_STATUS_RESET.
    private void SetStatus(byte flags)
    {
        _status |= flags;
        if ((_status & StatusMask) != 0) _status |= InterruptFlag;
    }

    private void ClearStatus(byte flags)
    {
        _status &= (byte)~flags;
        if ((_status & StatusMask) == 0) _status &= 0x7F;
    }
}
