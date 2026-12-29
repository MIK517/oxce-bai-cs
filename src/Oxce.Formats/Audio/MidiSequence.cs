using System.Buffers.Binary;

namespace Oxce.Formats.Audio;

/// <summary>A message for one channel.</summary>
/// <param name="Frame">The sample frame at which it is due.</param>
internal readonly record struct MidiEvent(long Frame, byte Status, byte Data1, byte Data2);

/// <summary>A standard MIDI file with the messages of all tracks in their order, timed in sample frames.</summary>
internal sealed class MidiSequence
{
    public const int MaximumFileBytes = GmCatMusicCodec.DefaultMaximumMidiBytes;

    private const int DefaultTempo = 500_000;

    private MidiSequence(MidiEvent[] events, long frames) => (Events, Frames) = (events, frames);

    public MidiEvent[] Events { get; }

    /// <summary>The length, by the track that ends last.</summary>
    public long Frames { get; }

    /// <exception cref="InvalidDataException">The file is damaged, too large or of a kind that is not played.</exception>
    public static MidiSequence Parse(ReadOnlySpan<byte> file, int sampleRate)
    {
        if (file.Length > MaximumFileBytes) throw new InvalidDataException($"The MIDI file is larger than the limit of {MaximumFileBytes} bytes.");
        if (!file.StartsWith("MThd"u8)) throw new InvalidDataException("The file is no MIDI file.");
        var chunks = new Reader(file);
        chunks.Take(4);
        var header = new Reader(chunks.TakeChunk());
        var (kind, count, division) = (header.Big16(), header.Big16(), header.Big16());
        // The tracks of the third kind are songs of their own.
        if (kind > 1) throw new InvalidDataException($"MIDI files of format {kind} are not played.");
        var messages = new List<Message>();
        long endTick = 0;
        for (var track = 0; track < count;)
        {
            var isTrack = chunks.Take(4).SequenceEqual("MTrk"u8);
            var data = chunks.TakeChunk();
            // Others may be there and are nothing to a player.
            if (!isTrack) continue;
            endTick = Math.Max(endTick, ReadTrack(new Reader(data), messages));
            track++;
        }
        return Time(messages, endTick, division, sampleRate);
    }

    private static long ReadTrack(Reader track, List<Message> messages)
    {
        long tick = 0;
        var status = 0;
        // A track without its end message ends with its bytes.
        while (!track.IsAtEnd)
        {
            tick += track.Variable();
            var first = track.Byte();
            if (first == 0xFF)
            {
                var type = track.Byte();
                var data = track.Take(track.Variable());
                if (type == 0x2F) break;
                if (type != 0x51) continue;
                if (data.Length != 3 || (data[0] << 16 | data[1] << 8 | data[2]) is not (var tempo and not 0)) throw new InvalidDataException("The MIDI file has a wrong tempo.");
                messages.Add(new Message(tick, 0, 0, 0, tempo));
                continue;
            }
            if (first is 0xF0 or 0xF7)
            {
                track.Take(track.Variable());
                continue;
            }
            // The status stays also over the messages above, which some files rely on.
            var isStatus = first >= 0x80;
            if (isStatus) status = first;
            if (status is 0 or > 0xEF) throw new InvalidDataException("The MIDI file has an unknown message.");
            var data1 = isStatus ? track.Data() : (byte)first;
            var data2 = (status & 0xE0) == 0xC0 ? (byte)0 : track.Data();
            messages.Add(new Message(tick, (byte)status, data1, data2, 0));
        }
        return tick;
    }

    private static MidiSequence Time(List<Message> messages, long endTick, int division, int sampleRate)
    {
        // The highest bit tells of frames of a film in a second, negative, and ticks in a frame, which no tempo changes.
        var film = (division & 0x8000) != 0;
        var ticksInUnit = film ? -(sbyte)(division >> 8) * (division & 0xFF) : division;
        if (ticksInUnit <= 0) throw new InvalidDataException("The MIDI file has no unit of time.");
        // 29 stands for 30 frames with some left out, which are 29.97.
        var filmTicks = film && division >> 8 == 0xE3 ? ticksInUnit * 29.97 / 29 : ticksInUnit;
        var framesInTick = film ? sampleRate / filmTicks : FramesInTick(DefaultTempo);
        var events = new List<MidiEvent>(messages.Count);
        long tempoTick = 0;
        double tempoFrame = 0;
        // Stable: at the same tick the first track's come first.
        foreach (var message in messages.OrderBy(static message => message.Tick))
        {
            if (message.Tempo == 0)
            {
                events.Add(new MidiEvent((long)FrameOf(message.Tick), message.Status, message.Data1, message.Data2));
            }
            else if (!film)
            {
                (tempoFrame, tempoTick) = (FrameOf(message.Tick), message.Tick);
                framesInTick = FramesInTick(message.Tempo);
            }
        }
        return new MidiSequence([.. events], (long)FrameOf(endTick));

        double FramesInTick(int tempo) => tempo * (double)sampleRate / (1_000_000.0 * ticksInUnit);

        double FrameOf(long tick) => tempoFrame + (tick - tempoTick) * framesInTick;
    }

    /// <param name="Tempo">The microseconds of a quarter from here on; 0 for a message for a channel.</param>
    private readonly record struct Message(long Tick, byte Status, byte Data1, byte Data2, int Tempo);

    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        private ReadOnlySpan<byte> _rest = data;

        public readonly bool IsAtEnd => _rest.IsEmpty;

        public ReadOnlySpan<byte> Take(int count)
        {
            if (count > _rest.Length) throw new InvalidDataException("The MIDI file is cut.");
            var taken = _rest[..count];
            _rest = _rest[count..];
            return taken;
        }

        public ReadOnlySpan<byte> TakeChunk() => Take((int)Math.Min(int.MaxValue, BinaryPrimitives.ReadUInt32BigEndian(Take(4))));

        public int Big16() => BinaryPrimitives.ReadUInt16BigEndian(Take(2));

        public int Byte() => Take(1)[0];

        public byte Data() => Byte() is var value and < 0x80 ? (byte)value : throw new InvalidDataException("The MIDI file has a wrong value.");

        public int Variable()
        {
            var value = 0;
            for (var count = 0; count < 4; count++)
            {
                var next = Byte();
                value = value << 7 | next & 0x7F;
                if (next < 0x80) return value;
            }
            throw new InvalidDataException("The MIDI file has a number of more than four bytes.");
        }
    }
}
