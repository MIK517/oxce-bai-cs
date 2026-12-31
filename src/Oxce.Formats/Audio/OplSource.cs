using Oxce.Core.Random;

namespace Oxce.Formats.Audio;

/// <summary>What writes the notes of a track into the two chips of an <see cref="OplSource"/> (<c>adlplayer.cpp</c>).</summary>
internal interface IOplPlayer
{
    /// <summary>Whether the track has come to its end; its ticks do nothing then (<c>func_is_music_playing</c>).</summary>
    bool IsOver { get; }

    /// <summary>The track from its beginning, on silent chips, or when <see cref="OplSource.Read"/> starts it again on chips that may still sound (<c>func_setup_music</c>).</summary>
    void Start(OplChip left, OplChip right);

    /// <summary>The next of the track's equal steps (<c>func_play_tick</c>).</summary>
    void Tick(OplChip left, OplChip right);
}

/// <summary>
/// AdLib music (<c>AdlibMusic.cpp</c>): one chip for each side, and a tick of the player before each 629 frames. It has no end of its own: what the last notes of a track that is over leave behind goes on, mostly silence, unless the track is to start again. The volume is left to whoever plays it, see <see cref="Scale"/>.
/// </summary>
public sealed class OplSource : PcmAudioSource
{
    /// <summary>The frames of a tick at 44,100 Hz (<c>delayRates</c>).</summary>
    internal const int TickFrames = 629;

    // Two bits of a sample are given for it. The original tracks reach 1.9 times the loudest sample.
    private const int ScaleShift = 2;

    private readonly IOplPlayer _player;
    private readonly OplChip _left;
    private readonly OplChip _right;
    private readonly Func<bool>? _startsAgain;
    private int _framesToTick;

    internal OplSource(IOplPlayer player, Func<bool>? startsAgain = null)
    {
        (_player, _startsAgain) = (player, startsAgain);
        // One noise that both draw from, so that the two sides have not the same.
        var noise = new SplitMix64RandomSource(0);
        (_left, _right) = (new OplChip(noise), new OplChip(noise));
        _player.Start(_left, _right);
    }

    /// <summary>A track of <c>ADLIB.CAT</c> or <c>AINTRO.CAT</c>.</summary>
    /// <param name="track">The whole entry of the file.</param>
    /// <param name="normalization">How loud its notes are, from its <c>musics</c> rule.</param>
    /// <param name="startsAgain">Asked while the track is over, on the thread that reads: whether it starts again (<c>Options::musicAlwaysLoop</c>). Most tracks repeat by themselves.</param>
    /// <exception cref="InvalidDataException">The track is damaged where it begins; <see cref="Read"/> tells of what lies further on.</exception>
    public static OplSource Open(ReadOnlyMemory<byte> track, float normalization, Func<bool>? startsAgain = null) => new(new AdlibPlayer(track, normalization), startsAgain);

    public override int SampleRate => OplTables.SampleRate;

    public override int Channels => 2;

    /// <summary>The reference multiplies the sum of all channels with the volume before it limits it to a sample, so the sum has to be told beyond that.</summary>
    public override int Scale => 1 << ScaleShift;

    public override bool HasOwnVolume => true;

    public override bool IsSynthesized => true;

    public override int Read(Span<short> destination)
    {
        for (var at = 0; at < destination.Length; at += 2)
        {
            if (_framesToTick == 0)
            {
                if (_player.IsOver && _startsAgain?.Invoke() == true) _player.Start(_left, _right);
                _player.Tick(_left, _right);
                _framesToTick = TickFrames;
            }
            _framesToTick--;
            destination[at] = Sample(_left);
            destination[at + 1] = Sample(_right);
        }
        return destination.Length;
    }

    public override void Rewind()
    {
        _framesToTick = 0;
        _player.Start(_left, _right);
    }

    private static short Sample(OplChip chip) => (short)Math.Clamp(chip.Step() >> OplChip.OutputShift + ScaleShift, short.MinValue, short.MaxValue);
}
