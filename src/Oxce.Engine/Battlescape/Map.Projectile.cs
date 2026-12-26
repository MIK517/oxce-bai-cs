using Oxce.Gameplay.Contracts;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>What of Map::drawTerrain and Map::animate shows a shot or a throw: the projectile with its shadow, the camera that goes with it, and the vapour.</summary>
public sealed partial class Map
{
    /// <summary>Map::BULLET_SPRITES: the particles of a bullet, each a voxel behind the one before it.</summary>
    private const int BulletSprites = 35;

    /// <summary>The shade of a shadow: black.</summary>
    private const int ShadowShade = 16;

    /// <summary>Where the voxel of a thrown item is in its sprite.</summary>
    private const int ItemCenterX = 16, ItemCenterY = 26;

    private readonly VaporClouds _vapor;
    private readonly Action<Projectile> _leaveVapor;
    private bool _launched, _smoothing;

    /// <summary>The corners of the box of tiles that hold the projectile, from the lowest to the highest (<c>bulletLowX</c> and the others).</summary>
    private BattlePosition _low, _high;

    /// <summary>Map::getProjectile.</summary>
    public Projectile? Projectile { get; private set; }

    /// <summary>The particles of vapour that are drawn.</summary>
    public int VaporCount => _vapor.Count;

    /// <summary>Map::setProjectile, also for a flight of which the side sees nothing. The camera follows it unless the weapon or a held Alt says no.</summary>
    public Projectile Launch(UnitFired shot)
    {
        var options = Context.Ui;
        _launched = options.SmoothCamera;
        var (speed, follows) = shot.Look is { } look ? (look.SpeedAt(options.FireSpeed, options.ThrownSpeed), look.CameraFollows)
            : (shot.Unseen!.SpeedAt(options.FireSpeed, options.ThrownSpeed), shot.Unseen.CameraFollows);
        return Projectile = new Projectile(shot, speed, follows && !Model.Screen.Alt, _leaveVapor);
    }

    /// <summary>The projectile is gone. <paramref name="resetsCamera"/> is Map::resetCameraSmoothing.</summary>
    public void EndFlight(bool resetsCamera)
    {
        Projectile = null;
        if (resetsCamera) _smoothing = false;
    }

    /// <summary>The tiles that the parts of the projectile are on, before a frame is drawn.</summary>
    private void MeasureProjectile()
    {
        if (Projectile is not { IsSeen: true } projectile) return;
        // A thrown item is measured at the next voxel of its way alone, as the first particle of a bullet.
        _low = _high = Projectile.TileOf(projectile.PositionAt(1));
        if (projectile.Look.ItemType.Length != 0) return;
        for (var part = 0; part < BulletSprites; part++)
        {
            if (!projectile.IsSeenAt(1 - part)) continue;
            var tile = Projectile.TileOf(projectile.PositionAt(1 - part));
            _low = new(Math.Min(_low.X, tile.X), Math.Min(_low.Y, tile.Y), Math.Min(_low.Z, tile.Z));
            _high = new(Math.Max(_high.X, tile.X), Math.Max(_high.Y, tile.Y), Math.Max(_high.Z, tile.Z));
        }
    }

    /// <summary>
    /// Map::drawTerrain's camera: it shows the projectile's level, and when the projectile leaves the screen the map jumps by one, or with battleSmoothCamera keeps the projectile in the middle from then on.
    /// </summary>
    private void FollowProjectile(IndexedSurface surface)
    {
        if (Projectile is not { CameraFollows: true, IsSeen: true } projectile) return;
        var (width, height) = (surface.Width, Height - IconHeight);
        if (Camera.MapOffset.Z != _high.Z) Camera.MapOffset = Camera.MapOffset with { Z = _high.Z };
        var (x, y) = Camera.ConvertVoxelToScreen(projectile.Position);
        if (!Context.Ui.SmoothCamera)
        {
            while (true)
            {
                if (x < 0) Camera.JumpXY(width, 0);
                else if (x > width) Camera.JumpXY(-width, 0);
                else if (y < 0) Camera.JumpXY(0, height);
                else if (y > height) Camera.JumpXY(0, -height);
                else return;
                (x, y) = Camera.ConvertVoxelToScreen(projectile.Position);
            }
        }
        if (_launched)
        {
            _launched = false;
            if (Leaves())
            {
                Camera.CenterOnPosition(_low with { Z = _high.Z }, redraw: false);
                (x, y) = Camera.ConvertVoxelToScreen(projectile.Position);
            }
        }
        if (_smoothing) Camera.JumpXY(width / 2 - x, height / 2 - y);
        else _smoothing = Leaves();

        bool Leaves() => x < 1 || x > width - 1 || y < 1 || y > height - 1;
    }

    /// <summary>The part of the projectile that is over a tile: a thrown item, or a bullet's particles, each after its shadow.</summary>
    private void DrawProjectile(IndexedSurface surface, BattlePosition at, int tileShade)
    {
        var projectile = Projectile!;
        var look = projectile.Look;
        if (look.ItemType.Length != 0)
        {
            var (voxel, cover) = (projectile.Position, projectile.CoverAt(0));
            var shadow = voxel with { Z = cover.ShadowZ };
            if (cover.ShadowShown && IsOver(shadow))
            {
                var (x, y) = Camera.ConvertVoxelToScreen(shadow);
                _itemSprite.DrawShadow(surface, projectile.ItemId, look.ItemType, x - ItemCenterX, y - ItemCenterY, _animationFrame);
            }
            if (cover.Shown && IsOver(voxel))
            {
                var (x, y) = Camera.ConvertVoxelToScreen(voxel);
                _itemSprite.Draw(surface, projectile.ItemId, look.ItemType, x - ItemCenterX, y - ItemCenterY, tileShade, _animationFrame);
            }
            return;
        }
        if (look.Sprite == -1 || at.X < _low.X || at.X > _high.X || at.Y < _low.Y || at.Y > _high.Y) return;
        for (var index = 0; index < BulletSprites; index++)
        {
            var part = look.Reversed ? BulletSprites - 1 - index : index;
            if (!projectile.IsSeenAt(1 - part)) continue;
            var voxel = projectile.PositionAt(1 - part);
            var tile = Projectile.TileOf(voxel);
            if (tile.X != at.X || tile.Y != at.Y) continue;
            var cover = projectile.CoverAt(1 - part);
            if (cover.ShadowShown && cover.ShadowZ / Projectile.LevelHeight == at.Z) DrawBullet(surface, look.Sprite + part, voxel with { Z = cover.ShadowZ }, ShadowShade);
            if (cover.Shown && tile.Z == at.Z) DrawBullet(surface, look.Sprite + part, voxel, 0);
        }

        // The tiles behind its own draw an item too, as it is wider than a tile and still shows where its own tile is off the screen.
        bool IsOver(BattlePosition voxel)
        {
            var tile = Projectile.TileOf(voxel);
            return tile.X - at.X is 0 or 1 && tile.Y - at.Y is 0 or 1 && tile.Z == at.Z;
        }
    }

    private void DrawBullet(IndexedSurface surface, int frame, BattlePosition voxel, int shade)
    {
        if (Projectiles?.Frame(frame) is not { } sprite) return;
        var (x, y) = Camera.ConvertVoxelToScreen(voxel);
        surface.BlitShaded(sprite, x - sprite.Width / 2, y - sprite.Height / 2, shade, replacementColorGroup: ColorGroup(NightVisionColor));
    }

    /// <summary>The vapour over a tile: what is in its back half before the unit, what is in its front half after the smoke. The highest level that is shown has all that is above it, too.</summary>
    private void DrawVapor(IndexedSurface surface, BattlePosition at, int x, int y, bool front, bool topLayer)
    {
        var first = at.Z * VaporParticle.LayersOfLevel + (front ? 1 : 0);
        var particles = _vapor.At(at.X, at.Y, first, front && topLayer ? int.MaxValue : first + 1);
        if (particles.IsEmpty || _sprites.Transparencies(Model.Depth) is not { } table) return;
        x += _spriteWidth / 2;
        y += _spriteHeight - _spriteWidth / 2 + at.Z * Projectile.LevelHeight;
        foreach (ref readonly var particle in particles)
        {
            var colors = table.Colors(particle.Color, particle.Opacity);
            var (left, top) = (x + particle.OffsetX, y + particle.OffsetY);
            // The pixels in the order in which a smaller particle loses them: the upper left, the lower left, the upper right.
            for (int pixel = particle.Size; pixel < 4; pixel++)
            {
                var (across, down) = (left + (pixel >> 1), top + (pixel & 1));
                if ((uint)across >= (uint)surface.Width || (uint)down >= (uint)surface.Height) continue;
                ref var color = ref surface.GetRow(down)[across];
                color = colors[color];
            }
        }
    }
}
