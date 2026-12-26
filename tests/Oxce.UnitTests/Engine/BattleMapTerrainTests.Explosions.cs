using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Contracts;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The impacts of <c>Map::drawTerrain</c> (<c>Explosion</c>, <c>ExplosionBState</c>; Phase 8 branch 3 S21).</summary>
public sealed partial class BattleMapTerrainTests
{
    private static BattleImpactLook Impact(BattleImpactKind kind, int sprite = 2, int frames = 3, int power = 0) => new(kind, sprite, frames, 50, power);

    /// <summary>A hit is its voxel in the middle of a sprite of the smoke, a strike's is lower, and a blast is centred.</summary>
    [Theory]
    [InlineData(BattleImpactKind.Hit, "SMOKE.PCK", 15, 15)]
    [InlineData(BattleImpactKind.Strike, "HIT.PCK", 15, 25)]
    [InlineData(BattleImpactKind.Blast, "X1.PCK", 64, 32)]
    public void AnImpactIsDrawnFromItsOwnSetAtItsVoxelOverTheMap(BattleImpactKind kind, string set, int left, int top)
    {
        var map = NewMap();
        BattlePosition at = new(24, 24, 12);
        map.Explode(at, Impact(kind));
        Assert.Equal(at, Assert.Single(map.Explosions).Voxel);
        for (var frame = 2; frame < 5; frame++)
        {
            Assert.Equal(frame, map.Explosions[0].Frame);
            AssertFlies(map, new Drawn(Sprites.Value.Set(set).Frame(frame)!, at, CenterX: left, CenterY: top));
            Assert.Equal(frame < 4, map.AnimateExplosions());
        }
        AssertFlies(map);
    }

    [Fact]
    public void AnImpactIsDrawnOnEveryLevelInFullLightInTheNightVisionsColour()
    {
        var map = NewMap();
        BattlePosition at = new(24, 24, 24 * 2 + 5);
        map.NightVisionColor = 5;
        map.Explode(at, Impact(BattleImpactKind.Hit));
        // The camera shows the lowest level alone.
        AssertFlies(map, new Drawn(Sprites.Value.Set("SMOKE.PCK").Frame(2)!, at, 0, 5, 15, 15));
        map.Init();
        Assert.Empty(map.Explosions);
        AssertFlies(map);
    }

    /// <summary>A blast's sprites wait their delay without being drawn, and a frame that the set does not have is nothing.</summary>
    [Fact]
    public void TheSpritesOfABlastBeginOneAfterTheOther()
    {
        var map = NewMap();
        var look = Impact(BattleImpactKind.Blast, sprite: 0, frames: 2, power: 40);
        map.Explode(new(24, 24, 12), look);
        Assert.Equal(look.Sprites, map.Explosions.Count);
        Assert.All(map.Explosions, sprite => Assert.InRange(sprite.Voxel.X, 24 - look.Spread, 24 + look.Spread));
        var calls = 0;
        do
        {
            var shown = map.Explosions.Where(static sprite => sprite.Frame >= 0).ToArray();
            AssertFlies(map, [.. shown.Select(static sprite => new Drawn(Sprites.Value.Set("X1.PCK").Frame(sprite.Frame)!, sprite.Voxel, CenterX: 64, CenterY: 32))]);
            calls++;
        } while (map.AnimateExplosions());
        Assert.Equal(look.DelayOf(look.Sprites - 1) + 2, calls);
        map.Explode(new(24, 24, 12), Impact(BattleImpactKind.Hit, sprite: 24));
        AssertFlies(map);
    }
}
