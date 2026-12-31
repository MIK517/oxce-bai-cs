// Port to C# of adlplayer.cpp of OpenXcom Extended (src/Engine/Adlib), the "X-COM Adlib Player by Volutar".
//
// Copyright 2010-2016 OpenXcom Developers.
// Ported to C# and changed for OXCE .NET in 2026
//
// OpenXcom is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License as published by the Free
// Software Foundation, either version 3 of the License, or (at your option) any later version.
//
// OpenXcom is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of MERCHANTABILITY or
// FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License along with OpenXcom. If not, see <http://www.gnu.org/licenses/>.

using System.Buffers.Binary;

namespace Oxce.Formats.Audio;

/// <summary>
/// Plays a track of <c>ADLIB.CAT</c> (<c>adlplayer.cpp</c>): 16 instruments, each a row of notes and commands with the ticks between them, that share the 12 channels of the chips. The right chip plays each note a little higher.
/// The track may be a mod's: whatever it wants to read outside its own bytes or the player's tables is an <see cref="InvalidDataException"/>, where the reference reads on.
/// </summary>
internal sealed class AdlibPlayer : IOplPlayer
{
    /// <summary>The commands that all instruments together may have in one tick, so that a track that never waits cannot hold its thread.</summary>
    internal const int MaximumCommandsInTick = 4_096;

    private const int InstrumentCount = 16, MaximumSubtracks = 128, SampleBytes = 24, NoteCount = 9 * 12;

    /// <summary>What a tick with this tempo or more needs to play one step of the track (<c>adl_gv_tempo_inc</c>).</summary>
    private const int TempoStep = 70;

    // adl_gv_freq_table: the lowest octave, and the one that all others have.
    private static ReadOnlySpan<short> LowestFrequencies => [0x0B5, 0x0C0, 0x0CC, 0x0D8, 0x0E5, 0x0F2, 0x101, 0x110, 0x120, 0x131, 0x143, 0x157];
    private static ReadOnlySpan<short> Frequencies => [0x16B, 0x181, 0x198, 0x1B0, 0x1CA, 0x1E5, 0x202, 0x220, 0x241, 0x263, 0x287, 0x2AE];

    // adl_gv_detune_table, the same in each octave.
    private static ReadOnlySpan<byte> BendSteps => [3, 3, 3, 3, 4, 4, 4, 4, 4, 5, 5, 5];

    // adl_gv_instr_order.
    private static ReadOnlySpan<byte> InstrumentOrder => [0, 1, 2, 3, 4, 5, 6, 7, 8, 10, 11, 12, 13, 14, 15, 9];

    // adl_gv_operators1: where the registers of a channel's modulator are; its carrier's are 3 further.
    private static ReadOnlySpan<byte> Operators => [0, 1, 2, 8, 9, 10, 16, 17, 18, 24, 25, 26];

    private readonly ReadOnlyMemory<byte> _track;
    private readonly int _firstTempo;
    private readonly int _samples;
    private readonly int[] _subtracks;
    private readonly int _volume;
    private readonly Channel[] _channels = [.. Enumerable.Range(0, OplChip.ChannelCount).Select(static _ => new Channel())];
    private readonly Instrument[] _instruments = [.. Enumerable.Range(0, InstrumentCount).Select(static _ => new Instrument())];
    // The last values of the registers, as they were meant (iFMReg) and as the right chip has them (iTweakedFMReg).
    private readonly byte[] _registers = new byte[256];
    private readonly byte[] _rightRegisters = new byte[256];
    private int _tempo;
    private int _untilStep;
    private int _commands;

    /// <param name="track">The entry of the CAT file (<c>init_music_data</c>).</param>
    /// <param name="normalization">The rule's: how loud the notes are, 1 for the player's loudest (<c>func_set_music_volume</c>). It is no gain on the samples.</param>
    /// <exception cref="InvalidDataException">The track's lists do not lie inside it.</exception>
    public AdlibPlayer(ReadOnlyMemory<byte> track, float normalization)
    {
        _track = track;
        _volume = (int)(127 * normalization);
        // A track of the newer format has a title before the tempo.
        var titled = ByteAt(0) <= 56;
        var at = titled ? ByteAt(0) + 1 : 0;
        _firstTempo = (int)(ByteAt(at++) * 0.4);
        _samples = at + 1;
        at += ByteAt(at) * SampleBytes + 1;
        var subtracks = ByteAt(at++);
        if (subtracks > MaximumSubtracks) throw new InvalidDataException("The AdLib track has too many subtracks.");
        _subtracks = new int[subtracks];
        for (var index = 0; index < subtracks; index++)
        {
            _subtracks[index] = at + 4;
            at += LengthAt(at);
        }
        var instruments = ByteAt(at++);
        // The reference looks for the end behind each instrument only, so a track may count more of them than it has.
        for (var index = 0; index < instruments && (index == 0 || at < track.Length); index++)
        {
            if (!titled && index == InstrumentCount) throw new InvalidDataException("The AdLib track has too many instruments.");
            if (titled) _instruments[Math.Min((int)ByteAt(at + 4), InstrumentCount - 1)].Start = at + 5;
            else _instruments[index].Start = at + 4;
            at += LengthAt(at);
        }
    }

    public bool IsOver { get; private set; }

    /// <summary><c>func_setup_music</c>. What the instruments were told last stays, as there: their samples, their volumes and the command that a note without one repeats.</summary>
    public void Start(OplChip left, OplChip right)
    {
        var chips = new Chips(left, right);
        ResetChannels(chips);
        StartInstruments();
        for (var register = 1; register < 0xF5; register++) Write(chips, register, 0);
        Write(chips, 0x04, 0x60);
        Write(chips, 0x04, 0x80);
        Write(chips, 0x01, 0x20);
        Write(chips, 0xA8, 0x01);
        Write(chips, 0x08, 0x40);
        // Both slow oscillators at their deepest.
        Write(chips, 0xBD, 0xC0);
        ResetChannels(chips);
        (_tempo, _untilStep) = (_firstTempo, _firstTempo);
        IsOver = false;
        // func_set_music_volume, which AdlibMusic::play calls next.
        for (var channel = 0; channel < _channels.Length; channel++) SetLevel(chips, channel, unchecked(_channels[channel].Volume * _volume >> 7));
    }

    /// <summary><c>func_play_tick</c>, without the fade that only the videos ask for.</summary>
    public void Tick(OplChip left, OplChip right)
    {
        if (IsOver) return;
        _untilStep -= _tempo;
        if (_untilStep > 0) return;
        _untilStep += TempoStep;
        _commands = 0;
        var chips = new Chips(left, right);
        bool again;
        do
        {
            again = false;
            foreach (var index in InstrumentOrder)
            {
                var instrument = _instruments[index];
                if (instrument.Position == 0) continue;
                if (instrument.Delay == 0)
                {
                    instrument.Delay = Play(chips, index, ref again);
                    if (IsOver) break;
                }
                instrument.Delay = unchecked(instrument.Delay - 1);
            }
            if (!again && !IsOver) break;
            StartInstruments();
            ClearChannels();
        }
        while (again);
    }

    // init_music.
    private void StartInstruments()
    {
        foreach (var instrument in _instruments)
        {
            (instrument.Bend, instrument.Chorus) = (0, 0);
            (instrument.Position, instrument.Delay) = (instrument.Start, 0);
            if (instrument.Start != 0) instrument.Delay = ReadNumber(ref instrument.Position);
        }
    }

    // decode_op: the instrument's commands until it has to wait, and for how many steps.
    private int Play(Chips chips, int index, ref bool again)
    {
        var instrument = _instruments[index];
        ref var at = ref instrument.Position;
        int delay;
        do
        {
            if (++_commands > MaximumCommandsInTick) throw new InvalidDataException("The AdLib track has too many commands without a delay.");
            var command = ByteAt(at++);
            if (command == 0xFE)
            {
                var subtrack = ByteAt(at++);
                if (subtrack >= _subtracks.Length) throw new InvalidDataException("The AdLib track calls a subtrack that it does not have.");
                (instrument.Return, at) = (at, _subtracks[subtrack]);
            }
            else if (command == 0xFD)
            {
                if (instrument.Return != 0) (at, instrument.Return) = (instrument.Return, 0);
            }
            else if (command == 0xFF)
            {
                IsOver = true;
                return 0;
            }
            else
            {
                if (command >= 0x80)
                {
                    instrument.Command = command;
                    command = ByteAt(at++);
                }
                // What is no command is the first value of the last one again. A second command in its place is passed over.
                if (command < 0x80) Do(chips, index, command, ref at, ref again);
            }
            delay = ReadNumber(ref at);
        }
        while (delay == 0);
        return delay;
    }

    private void Do(Chips chips, int index, int value, ref int at, ref bool again)
    {
        var instrument = _instruments[index];
        switch (instrument.Command & 0xF0)
        {
            case 0x80:
            case 0x90:
                var strength = ByteAt(at++);
                if ((instrument.Command & 0xF0) == 0x80 || strength == 0)
                {
                    StopNote(chips, value, index);
                    if (instrument.Chorus != 0) StopNote(chips, value, instrument.Chorus);
                    break;
                }
                var volume = strength * instrument.Volume >> 7;
                if (instrument.Chorus != 0 && Array.Exists(_channels, static channel => channel.Note == 0))
                {
                    var chorus = ChorusOf(instrument);
                    (chorus.Sample, chorus.Bend) = (instrument.Sample, unchecked((short)(instrument.Bend - 1)));
                    PlayNote(chips, value, volume, instrument.Chorus);
                }
                PlayNote(chips, value, volume, index);
                break;
            case 0xB0:
                var setting = ByteAt(at++);
                if (value == 0 && setting != 0) _tempo = (int)(setting * 0.8);
                else if (value == 7) instrument.Volume = setting;
                else if (value == 0x7E) instrument.Chorus = unchecked((byte)(setting - 1));
                else if (value == 0x7F) instrument.Chorus = 0;
                break;
            case 0xC0:
                if (value == 0x7E) again = true;
                else instrument.Sample = value;
                break;
            case 0xE0:
                Bend(chips, index, value - 16);
                if (instrument.Chorus != 0)
                {
                    ChorusOf(instrument);
                    Bend(chips, instrument.Chorus, value - 17);
                }
                break;
        }
    }

    // The chorus is the instrument that plays each note along, a little lower.
    private Instrument ChorusOf(Instrument instrument) =>
        instrument.Chorus < InstrumentCount ? _instruments[instrument.Chorus] : throw new InvalidDataException("The AdLib track names an instrument that there is not.");

    // adlib_play_note. The notes are counted from 1 in a track.
    private void PlayNote(Chips chips, int value, int volume, int index)
    {
        if (volume == 0)
        {
            StopNote(chips, value, index);
            return;
        }
        var instrument = _instruments[index];
        var note = value - 1;
        var frequency = FrequencyOf(note, instrument.Bend);
        volume = Math.Min(volume, 127);
        var number = TakeChannel();
        var channel = _channels[number];
        var isSameSample = channel.Sample == instrument.Sample;
        (channel.Sample, channel.Volume, channel.Note, channel.Instrument) = (instrument.Sample, volume, note, index);
        var at = Operators[number];
        // The track's number of samples is not asked for; what lies behind them counts as one too.
        var sample = _samples + instrument.Sample * SampleBytes;
        if (!isSameSample)
        {
            Write(chips, 0x20 + at, ByteAt(sample));
            Write(chips, 0x23 + at, ByteAt(sample + 1));
            var level = ByteAt(sample + 2);
            Write(chips, 0x40 + at, ~level & 0x3F | level & 0xC0);
        }
        // The key of the last note goes up first.
        Write(chips, 0xB0 + number, channel.KeyRegister);
        Write(chips, 0x43 + at, ~unchecked(_volume * volume >> 8) & 0x3F);
        if (!isSameSample)
        {
            Write(chips, 0x60 + at, ByteAt(sample + 4));
            Write(chips, 0x63 + at, ByteAt(sample + 5));
            Write(chips, 0x80 + at, ByteAt(sample + 6));
            Write(chips, 0x83 + at, ByteAt(sample + 7));
            Write(chips, 0xE0 + at, ByteAt(sample + 8));
            Write(chips, 0xE3 + at, ByteAt(sample + 9));
            Write(chips, 0xC0 + number, ByteAt(sample + 10) ^ 1);
        }
        Write(chips, 0xA0 + number, frequency & 0xFF);
        channel.KeyRegister = unchecked((byte)(frequency >> 8 | OctaveOf(note) << 2));
        Write(chips, 0xB0 + number, channel.KeyRegister | 0x20);
    }

    private void StopNote(Chips chips, int value, int index)
    {
        for (var number = 0; number < _channels.Length; number++)
        {
            var channel = _channels[number];
            if (channel.Note != value - 1 || channel.Instrument != index) continue;
            channel.Note = 0;
            Write(chips, 0xB0 + number, channel.KeyRegister);
        }
    }

    // adlib_get_unused_channel: the first one without a note, or the one whose note is the oldest.
    private int TakeChannel()
    {
        foreach (var channel in _channels) channel.Age++;
        var taken = Array.FindIndex(_channels, static channel => channel.Note == 0);
        if (taken < 0)
        {
            taken = 0;
            for (var number = 1; number < _channels.Length; number++)
                if (_channels[number].Age > _channels[taken].Age) taken = number;
        }
        _channels[taken].Age = 0;
        return taken;
    }

    // adlib_set_instrument_pitch, of the notes that sound too.
    private void Bend(Chips chips, int index, int bend)
    {
        _instruments[index].Bend = (short)bend;
        for (var number = 0; number < _channels.Length; number++)
        {
            var channel = _channels[number];
            if (channel.Note == 0 || channel.Instrument != index) continue;
            var frequency = FrequencyOf(channel.Note, bend);
            Write(chips, 0xA0 + number, frequency & 0xFF);
            channel.KeyRegister = (byte)(frequency >> 8 & 3 | OctaveOf(channel.Note) << 2);
            Write(chips, 0xB0 + number, channel.KeyRegister | 0x20);
        }
    }

    // get_pitched_freq_instr.
    private static int FrequencyOf(int note, int bend)
    {
        // A note that is bent down takes the step of the one below.
        var step = bend < 0 ? note - 1 : note;
        if (step < 0 || note >= NoteCount) throw new InvalidDataException("The AdLib track has a note that there is not.");
        return (note < 12 ? LowestFrequencies : Frequencies)[note % 12] + BendSteps[step % 12] * bend;
    }

    private static int OctaveOf(int note) => Math.Max(0, note / 12 - 1);

    private void ClearChannels()
    {
        foreach (var channel in _channels) (channel.Sample, channel.Note) = (Channel.NoSample, 0);
    }

    // adlib_reset_channels.
    private void ResetChannels(Chips chips)
    {
        ClearChannels();
        for (var channel = 0; channel < _channels.Length; channel++)
        {
            Write(chips, 0xB0 + channel, 0);
            SetLevel(chips, channel, 0);
        }
    }

    // adlib_set_amplitude.
    private void SetLevel(Chips chips, int channel, int level) => Write(chips, 0x43 + Operators[channel], ~(level >> 1) & 0x3F);

    // adlib_reg. The right chip has no tremolo, no vibrato and only two waves for its carriers.
    private void Write(Chips chips, int register, int value)
    {
        chips.Left.Write((byte)register, (byte)value);
        var other = Raise(register, (byte)value, out var right);
        if (register is >= 0x20 and <= 0x3F) right &= 0x3F;
        // slot_array's odd slots, the carriers, and its places without a slot, which take no wave.
        else if (register is >= 0xE0 and <= 0xFC && (register & 7) >= 3) right &= 2;
        chips.Right.Write((byte)register, right);
        if (other is { } written) chips.Right.Write(written, _rightRegisters[written]);
    }

    // Transpose: the notes of the right chip are a 128th higher. Its octave may be another one then, so that a write of one half of a frequency can need one of the other half too.
    private byte? Raise(int register, byte value, out byte right)
    {
        _registers[register] = value;
        _rightRegisters[register] = right = value;
        var channel = register & 0x0F;
        if (register >> 4 is not (0xA or 0xB) || channel >= OplChip.ChannelCount) return null;
        var (low, high) = (0xA0 + channel, 0xB0 + channel);
        var (block, number) = Raise(_registers[high] >> 2 & 7, (_registers[high] & 3) << 8 | _registers[low]);
        var rightLow = (byte)number;
        var rightHigh = (byte)(_registers[high] & 0xE0 | block << 2 | number >> 8);
        if (register == high)
        {
            _rightRegisters[high] = right = rightHigh;
            if (_rightRegisters[low] == rightLow) return null;
            _rightRegisters[low] = rightLow;
            return (byte)low;
        }
        _rightRegisters[low] = right = rightLow;
        // While no note sounds the next one's key will bring it.
        if ((rightHigh & 0x20) == 0 || _rightRegisters[high] == rightHigh) return null;
        _rightRegisters[high] = rightHigh;
        return (byte)high;
    }

    private static (int Block, int Number) Raise(int block, int number)
    {
        const int Limit = 32;
        var frequency = 49716.0 * number / (1 << 20 - block);
        var raised = NumberIn(block);
        if (raised is <= 1023 - Limit and >= Limit) return (block, (int)raised);
        var other = raised < Limit ? block - 1 : block + 1;
        // At either end of the octaves the note stays as it is.
        if (other is < 0 or > 7) return (block, number);
        return (other, (int)NumberIn(other));

        double NumberIn(int octave) => (frequency + frequency / 128.0) / (49716.0 / (1 << 20 - octave));
    }

    // get_numseq: seven bits in each byte, the highest first. Those of more than 32 bits are refused, as one could be as long as the track.
    private int ReadNumber(ref int at)
    {
        var value = 0;
        for (var length = 0; length < 5; length++)
        {
            var next = ByteAt(at++);
            value = unchecked((value << 7) + (next & 0x7F));
            if (next < 0x80) return value;
        }
        throw new InvalidDataException("The AdLib track has a delay that is too long.");
    }

    private byte ByteAt(int at) => at < _track.Length ? _track.Span[at] : throw new InvalidDataException("The AdLib track is cut.");

    private int LengthAt(int at) =>
        at + sizeof(ushort) <= _track.Length ? BinaryPrimitives.ReadUInt16LittleEndian(_track.Span[at..]) : throw new InvalidDataException("The AdLib track is cut.");

    private readonly record struct Chips(OplChip Left, OplChip Right);

    /// <summary><c>struc_adlib_channels</c>.</summary>
    private sealed class Channel
    {
        public const int NoSample = 0xFF;

        /// <summary>The note, 0 for none, though the lowest one has this number too: it leaves its channel free.</summary>
        public int Note { get; set; }

        public int Instrument { get; set; }

        /// <summary>The sample whose registers are written, <see cref="NoSample"/> for none.</summary>
        public int Sample { get; set; }

        /// <summary>The last note's register 0xB0 without its key (<c>hifreq</c>).</summary>
        public byte KeyRegister { get; set; }

        public int Volume { get; set; }

        /// <summary>The notes that were played since its own (<c>duration</c>).</summary>
        public int Age { get; set; }
    }

    /// <summary><c>struc_instruments</c>.</summary>
    private sealed class Instrument
    {
        /// <summary>Where its commands begin in the track, 0 for an instrument that it does not have.</summary>
        public int Start;

        public int Position;

        /// <summary>Where a subtrack goes back to, 0 outside of one.</summary>
        public int Return;

        /// <summary>The steps until its next command.</summary>
        public int Delay;

        public byte Command;
        public int Sample;
        public byte Volume;
        public short Bend;

        /// <summary>The instrument that plays along, 0 for none.</summary>
        public byte Chorus;
    }
}
