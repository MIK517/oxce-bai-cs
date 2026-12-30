using MeltySynth;

namespace Oxce.Formats.Audio;

/// <summary>
/// The channels of a synthesizer that plays the instruments of a DLS file, where a key that is struck again lets its earlier note go (ADR 0057, "As built in S11b"). The synthesizer has no such rule, and its hold pedal would keep the earlier note too,
/// so the pedal is held here, and the synthesizer hears of a key that is let go only when nothing holds it any more.
/// </summary>
internal sealed class DlsChannels(Synthesizer synthesizer, SoundFontBank font)
{
    private const int DrumChannel = 9;
    private const int DrumBank = 128;

    private readonly Channel[] _channels = [.. Enumerable.Range(0, synthesizer.ChannelCount).Select(static channel => new Channel { Bank = channel == DrumChannel ? DrumBank : 0 })];

    /// <summary>Passes a message on, as <see cref="Synthesizer.ProcessMidiMessage"/> takes it.</summary>
    public void Send(int channel, int command, int data1, int data2)
    {
        ref var state = ref _channels[channel];
        switch (command)
        {
            case 0x80 or 0x90 when command == 0x80 || data2 == 0:
                if (state.Pedal)
                {
                    state.LetGo |= UInt128.One << data1;
                    return;
                }
                break;
            case 0x90:
                // A strike for which nothing sounds leaves the earlier note as it is.
                if (font.EndsEarlierNotes(state.Bank, state.Program, data1, data2) is not { } ends) break;
                if (ends) synthesizer.NoteOff(channel, data1);
                // The pedal up must not let the new note go. An earlier one that may sound with it stays as long.
                state.LetGo &= ~(UInt128.One << data1);
                break;
            case 0xB0 when data1 == 0:
                state.Bank = data2 + (channel == DrumChannel ? DrumBank : 0);
                break;
            case 0xB0 when data1 == 64:
                if (data2 >= 64) state.Pedal = true;
                else LiftPedal(channel);
                return;
            // All controllers as at the start.
            case 0xB0 when data1 == 121:
                LiftPedal(channel);
                break;
            // All keys let go.
            case 0xB0 when data1 == 123 && state.Pedal:
                state.LetGo = UInt128.MaxValue;
                return;
            case 0xC0:
                state.Program = data1;
                break;
        }
        synthesizer.ProcessMidiMessage(channel, command, data1, data2);
    }

    private void LiftPedal(int channel)
    {
        ref var state = ref _channels[channel];
        state.Pedal = false;
        for (; state.LetGo != 0; state.LetGo &= state.LetGo - 1) synthesizer.NoteOff(channel, (int)UInt128.TrailingZeroCount(state.LetGo));
    }

    private struct Channel
    {
        public int Bank;
        public int Program;
        public bool Pedal;

        // The keys that were let go while the pedal is down.
        public UInt128 LetGo;
    }
}
