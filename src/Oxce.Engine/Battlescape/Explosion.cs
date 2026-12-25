using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>The reference's <c>Explosion</c>: one sprite of an impact at a voxel, a frame at each call once its delay is over.</summary>
public sealed class Explosion(BattlePosition voxel, BattleImpactKind kind, int sprite, int frames, int delay = 0)
{
    private int _delay = delay;
    private int _shown;

    public BattlePosition Voxel => voxel;

    public BattleImpactKind Kind => kind;

    /// <summary>Explosion::getCurrentFrame: the frame in the set of its kind, or -1 before it starts.</summary>
    public int Frame => _delay > 0 ? -1 : sprite + _shown;

    /// <summary>Explosion::animate.</summary>
    /// <returns>Whether there is more of it to show.</returns>
    public bool Animate()
    {
        if (_delay > 0)
        {
            _delay--;
            return true;
        }
        return ++_shown < frames;
    }
}
