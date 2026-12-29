using Oxce.Core.Random;

namespace Oxce.Formats.Audio;

/// <summary>What writes the notes of a track into the two chips of an <see cref="OplSource"/> (<c>adlplayer.cpp</c>).</summary>
internal interface IOplPlayer
{
    /// <summary>The track from its beginning, on silent chips, or after a <see cref="OplSource.Rewind"/> on chips that may still sound (<c>func_setup_music</c>).</summary>
    void Start(OplChip left, OplChip right);

    /// <summary>The next of the track's equal steps (<c>func_play_tick</c>).</summary>
    void Tick(OplChip left, OplChip right);
}

/// <summary>
/// AdLib music (<c>AdlibMusic.cpp</c>): one chip for each side, and a tick of the player before each 629 frames. It has no end of its own: a track that is over goes on as silence. The volume is left to whoever plays it, see <see cref="Scale"/>.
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
    private int _framesToTick;

    internal OplSource(IOplPlayer player)
    {
        _player = player;
        // One noise that both draw from, so that the two sides have not the same.
        var noise = new SplitMix64RandomSource(0);
        (_left, _right) = (new OplChip(noise), new OplChip(noise));
        _player.Start(_left, _right);
    }

    public override int SampleRate => OplTables.SampleRate;

    public override int Channels => 2;

    /// <summary>The reference multiplies the sum of all channels with the volume before it limits it to a sample, so the sum has to be told beyond that.</summary>
    public override int Scale => 1 << ScaleShift;

    public override bool HasOwnVolume => true;

    public override int Read(Span<short> destination)
    {
        for (var at = 0; at < destination.Length; at += 2)
        {
            if (_framesToTick == 0)
            {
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
