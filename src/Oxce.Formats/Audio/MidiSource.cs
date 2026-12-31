using MeltySynth;

namespace Oxce.Formats.Audio;

/// <summary>
/// MIDI music, a <c>.mid</c> file or an entry of <c>GM.CAT</c>, played with the instruments of a sound font, where the reference leaves it to the system's synthesizer or Timidity. When it is repeated, what still sounds fades into the new beginning.
/// </summary>
public sealed class MidiSource : PcmAudioSource
{
    /// <summary>The frames between two looks for messages, 1.5 ms.</summary>
    internal const int BlockFrames = 64;

    /// <summary>The messages that may be due at once, and what each block gives back of them: 44,100 in a second. A cable has about 1,000.</summary>
    internal const int MaximumMessages = 4_096;

    internal const int BlockMessages = 64;

    private const int Rate = 44_100;

    // Many loud notes together are louder than a sample can be. Two bits are given for them, as in OplSource.
    private const int LouderBy = 4;

    // The state in which the synthesizer makes a channel: controllers, volume, pan, reverb, chorus, bank, the ranges of the bend and of the two tunings.
    private static readonly (byte Controller, byte Value)[] ChannelStart =
        [(121, 0), (0, 0), (7, 100), (39, 0), (10, 64), (42, 0), (91, 40), (93, 0), (101, 0), (100, 0), (6, 2), (38, 0), (100, 1), (6, 64), (38, 0), (100, 2), (6, 64), (101, 127), (100, 127)];

    private readonly MidiSequence _sequence;
    private readonly Synthesizer _synthesizer;

    // Of the instruments of a DLS file only.
    private readonly DlsChannels? _dls;
    private readonly float[] _left = new float[BlockFrames];
    private readonly float[] _right = new float[BlockFrames];

    // The channels that chose a parameter of GS or XG (NRPN) after their last registered one. MeltySynth does not know these and would take their values for the registered one, such as the range of the bend.
    private int _withOtherParameter;
    private int _inBlock = BlockFrames;
    private int _next;
    private int _credit = MaximumMessages;
    private long _frame;

    private MidiSource(MidiSequence sequence, SoundFontBank font)
    {
        _sequence = sequence;
        _synthesizer = new Synthesizer(font.Font, new SynthesizerSettings(Rate) { BlockSize = BlockFrames });
        if (font.IsDls) _dls = new DlsChannels(_synthesizer, font);
    }

    /// <param name="midi">The whole file.</param>
    /// <param name="font">The instruments.</param>
    /// <exception cref="InvalidDataException">The file is damaged or of a kind that is not played.</exception>
    public static MidiSource Open(ReadOnlySpan<byte> midi, SoundFontBank font)
    {
        ArgumentNullException.ThrowIfNull(font);
        return new MidiSource(MidiSequence.Parse(midi, Rate), font);
    }

    public override int SampleRate => Rate;

    public override int Channels => 2;

    public override bool IsSynthesized => true;

    public override int Scale => LouderBy;

    public override int Read(Span<short> destination)
    {
        for (var at = 0; at < destination.Length; at += 2)
        {
            if (_inBlock == BlockFrames)
            {
                if (_frame >= _sequence.Frames) return at;
                NextBlock();
            }
            destination[at] = Sample(_left[_inBlock]);
            destination[at + 1] = Sample(_right[_inBlock]);
            _inBlock++;
        }
        return destination.Length;
    }

    public override void Rewind()
    {
        (_frame, _next, _inBlock) = (0, 0, BlockFrames);
        _synthesizer.NoteOffAll(immediate: false);
        for (var channel = 0; channel < _synthesizer.ChannelCount; channel++)
        {
            foreach (var (controller, value) in ChannelStart) Send(channel, 0xB0, controller, value);
            Send(channel, 0xC0, 0, 0);
        }
    }

    private void NextBlock()
    {
        _credit = Math.Min(MaximumMessages, _credit + BlockMessages);
        try
        {
            for (; _next < _sequence.Events.Length && _sequence.Events[_next] is var due && due.Frame <= _frame; _next++)
            {
                // Each note costs time, also one that is over at once, so a small file could hold its thread. SoundFontBank bounds what one costs.
                if (_credit-- == 0) throw new InvalidDataException("The MIDI track has too many messages at once.");
                Send(due.Status & 0x0F, due.Status & 0xF0, due.Data1, due.Data2);
            }
            _synthesizer.Render(_left, _right);
        }
        catch (Exception error) when (error is IndexOutOfRangeException or ArgumentException)
        {
            // MeltySynth trusts the loops of the samples. A note that is too high for its loop runs through the samples behind it, and only fails here at the end of them all (ADR 0057).
            throw new InvalidDataException("The sound font has an instrument that cannot play a note of the track.", error);
        }
        _frame += BlockFrames;
        _inBlock = 0;
    }

    private void Send(int channel, int command, int data1, int data2)
    {
        if (command == 0xB0)
        {
            var bit = 1 << channel;
            if (data1 is 98 or 99) _withOtherParameter |= bit;
            else if (data1 is 100 or 101) _withOtherParameter &= ~bit;
            else if (data1 is 6 or 38 && (_withOtherParameter & bit) != 0) return;
        }
        if (_dls is null) _synthesizer.ProcessMidiMessage(channel, command, data1, data2);
        else _dls.Send(channel, command, data1, data2);
    }

    private static short Sample(float value) => (short)Math.Clamp(value * (32_768f / LouderBy), short.MinValue, short.MaxValue);
}
