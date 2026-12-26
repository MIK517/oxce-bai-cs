using Oxce.Core.Random;
using Oxce.Gameplay.Contracts;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>The impacts of Map::drawTerrain (<c>_explosions</c>), drawn over the whole map. The reference has the flash before a blast turned off (Map::setBlastFlash), and so has the port none.</summary>
public sealed partial class Map
{
    /// <summary>Where the voxel of a hit is in its sprite, and that of a melee or psi attack.</summary>
    private const int HitCenterX = 15, HitCenterY = 15, StrikeCenterY = 25;

    private readonly List<Explosion> _explosions = [];
    private BattleSpriteSet? _blastSprites, _strikeSprites;

    /// <summary>Map::getExplosions.</summary>
    public IReadOnlyList<Explosion> Explosions => _explosions;

    /// <summary>Shows an impact (ExplosionBState::init): a hit has one sprite; a blast has many, which the client scatters around its center.</summary>
    public void Explode(BattlePosition center, BattleImpactLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        for (var index = 0; index < look.Sprites; index++)
        {
            var voxel = look.Kind != BattleImpactKind.Blast ? center
                : center with { X = center.X + Seedless.NextInclusive(-look.Spread, look.Spread), Y = center.Y + Seedless.NextInclusive(-look.Spread, look.Spread) };
            _explosions.Add(new Explosion(voxel, look.Kind, look.Sprite, look.Frames, look.DelayOf(index)));
        }
    }

    /// <summary>The next frame of each impact (ExplosionBState::think).</summary>
    /// <returns>Whether something is left to show.</returns>
    public bool AnimateExplosions()
    {
        _explosions.RemoveAll(static explosion => !explosion.Animate());
        return _explosions.Count != 0;
    }

    /// <summary>Takes the impacts away.</summary>
    public void EndExplosions() => _explosions.Clear();

    private void DrawExplosions(IndexedSurface surface)
    {
        foreach (var explosion in _explosions)
        {
            if (explosion.Frame < 0) continue;
            var set = explosion.Kind switch
            {
                BattleImpactKind.Blast => _blastSprites ??= _sprites.Set("X1.PCK"),
                BattleImpactKind.Strike => _strikeSprites ??= _sprites.Set("HIT.PCK"),
                _ => _smokeSprites ??= _sprites.Set("SMOKE.PCK"),
            };
            if (set.Frame(explosion.Frame) is not { } sprite) continue;
            var (x, y) = Camera.ConvertVoxelToScreen(explosion.Voxel);
            var (left, top) = explosion.Kind switch
            {
                BattleImpactKind.Blast => (sprite.Width / 2, sprite.Height / 2),
                BattleImpactKind.Strike => (HitCenterX, StrikeCenterY),
                _ => (HitCenterX, HitCenterY),
            };
            surface.BlitShaded(sprite, x - left, y - top, 0, replacementColorGroup: ColorGroup(NightVisionColor));
        }
    }
}
