using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary><c>ScannerView</c>: the 19 by 19 tiles around the unit, a blob for each unit that moved, larger the more it did, and the arrow of the way that the unit faces.</summary>
public sealed class ScannerView : InteractiveSurface
{
    private const int CellSize = 8, Reach = 9, FirstArrow = 7;

    private readonly BattleSpriteSet _sprites;
    private readonly ItemScanned _scan;
    private readonly BattlePosition? _origin;

    /// <summary>0 or 1.</summary>
    private int _frame;

    /// <param name="sprites">The battle's sprites.</param>
    /// <param name="scan">The blobs and the way that the unit faces.</param>
    /// <param name="origin">Where the unit is, the middle of the view.</param>
    /// <param name="width">The size.</param>
    /// <param name="height">The size.</param>
    /// <param name="x">The place.</param>
    /// <param name="y">The place.</param>
    internal ScannerView(BattleSprites sprites, ItemScanned scan, BattlePosition? origin, int width, int height, int x, int y)
        : base(width, height, x, y)
    {
        (_sprites, _scan, _origin) = (sprites.Set("DETBLOB.DAT"), scan, origin);
        Invalidate();
    }

    /// <summary>ScannerView::animate.</summary>
    internal void Animate()
    {
        _frame = 1 - _frame;
        Invalidate();
    }

    public override void Draw()
    {
        base.Draw();
        if (_origin is { } origin)
            for (var index = 0; index < _scan.Blips.Count; index++)
            {
                var blip = _scan.Blips[index];
                Blit(blip.Frame + _frame, blip.Position.X - origin.X, blip.Position.Y - origin.Y);
            }
        Blit(FirstArrow + _scan.Direction, 0, 0);
    }

    private void Blit(int frame, int across, int down)
    {
        if (_sprites.Frame(frame) is { } picture) Buffer?.BlitShaded(picture, (Reach + across) * CellSize - CellSize / 2, (Reach + down) * CellSize - CellSize / 2, 0);
    }
}
