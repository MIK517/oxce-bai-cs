using System.Diagnostics;
using System.Globalization;
using Oxce.Engine.Audio;
using Oxce.Formats.Audio;

namespace Oxce.Benchmarks;

/// <summary>
/// What the sound costs in a process that has just started, which BenchmarkDotNet's warm-up hides: the buffers of the mixer with every voice in use, as the device asks for them from the first one on, and with
/// <c>--midi font folder</c> the pieces of the folder's MIDI files with that font (an SF2 or a DLS file).
/// </summary>
public static class AudioProfiler
{
    private const int BufferFrames = 1_024;

    public static int Run(string[] args)
    {
        if (args is ["--midi", var font, var folder]) return Midi(font, folder);
        if (args is []) foreach (var rate in new[] { 22_050, 48_000 }) Callback(rate);
        else throw new ArgumentException("Usage: --audio-profile [--midi <font.sf2|font.dls> <folder>]");
        return 0;
    }

    private static void Callback(int rate)
    {
        var buffer = TimeSpan.FromSeconds(BufferFrames / (double)rate);
        using var mixer = new ManagedAudioMixer(rate);
        var samples = new short[2 * 4_096];
        for (var index = 0; index < samples.Length; index++) samples[index] = (short)((index * 17 % 20_000) - 10_000);
        var clip = new PcmAudioClip(samples, 11_025, channels: 2);
        AudioBus[] buses = [.. Enumerable.Repeat(AudioBus.Effects, ManagedAudioMixer.DefaultMaximumEffectVoices), .. Enumerable.Repeat(AudioBus.UserInterface, ManagedAudioMixer.InterfaceVoices), AudioBus.Ambient, AudioBus.UnitResponse];
        foreach (var bus in buses) mixer.Play(clip, new AudioPlaybackOptions(bus, LoopCount: -1, Gain: 0.05f, Pan: 0.5f));
        var track = new StreamedAudio(new Noise(), loopCount: -1);
        using var music = mixer.PlayStream(track, AudioBus.Music);
        var destination = new short[2 * BufferFrames];
        // The device asks at its own pace, by which the runtime compiles the code again.
        var first = Take(43, pause: true);
        Take(500, pause: true);
        var later = Take(5_000, pause: false);
        Print($"Callback at {rate} Hz, {buses.Length} voices and a track, the first second", first, buffer);
        Print($"Callback at {rate} Hz, {buses.Length} voices and a track, after 12 s", later, buffer);

        TimeSpan[] Take(int count, bool pause)
        {
            var times = new TimeSpan[count];
            for (var call = 0; call < count; call++)
            {
                while (track.Fill()) { }
                var start = Stopwatch.GetTimestamp();
                mixer.Mix(destination);
                times[call] = Stopwatch.GetElapsedTime(start);
                if (pause) Thread.Sleep(buffer);
            }
            return times;
        }
    }

    private static int Midi(string font, string folder)
    {
        SoundFontBank bank;
        using (var file = File.OpenRead(font)) bank = SoundFontBank.Load(file);
        var times = new List<TimeSpan>();
        var piece = new short[2 * StreamedAudio.PieceFrames];
        var rate = 0;
        foreach (var path in Directory.EnumerateFiles(folder).Where(static path => path.EndsWith(".mid", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase))
        {
            using var source = MidiSource.Open(File.ReadAllBytes(path), bank);
            rate = source.SampleRate;
            for (var read = piece.Length; read == piece.Length;)
            {
                var start = Stopwatch.GetTimestamp();
                read = source.Read(piece);
                times.Add(Stopwatch.GetElapsedTime(start));
            }
        }
        if (times.Count == 0)
        {
            Console.Error.WriteLine($"No MIDI files (*.mid) in {folder}.");
            return 1;
        }
        Print($"MIDI with {bank.Name}, {times.Count} pieces", [.. times], TimeSpan.FromSeconds(StreamedAudio.PieceFrames / (double)rate));
        return 0;
    }

    private static void Print(string what, TimeSpan[] times, TimeSpan available)
    {
        Array.Sort(times);
        double At(double part) => times[(int)Math.Ceiling(times.Length * part) - 1].TotalMilliseconds;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{what}: median {At(0.5):F3} ms, 99% {At(0.99):F3} ms ({At(0.99) / available.TotalMilliseconds:P1} of {available.TotalMilliseconds:F1} ms), 99.9% {At(0.999):F3} ms, slowest {At(1):F3} ms"));
    }

    private sealed class Noise : PcmAudioSource
    {
        private int _next;

        public override int SampleRate => 44_100;

        public override int Channels => 2;

        public override int Read(Span<short> destination)
        {
            for (var index = 0; index < destination.Length; index++) destination[index] = (short)(_next = (_next * 31 + 7) % 10_000);
            return destination.Length;
        }

        public override void Rewind() => _next = 0;
    }
}
