using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>An item's picture of <c>BIGOBS.PCK</c>, as a hand of the panel and the inventory show it: its scripts choose the frame and the colours.</summary>
internal sealed class BigItemSprite(BattleSprites sprites, IBattleSceneScripts scripts)
{
    /// <summary>RuleInventory's <c>SLOT_W</c> and <c>SLOT_H</c>, <c>HAND_W</c> and <c>HAND_H</c>: a cell's pixels, and a hand's cells.</summary>
    public const int CellSize = 16, HandCellsAcross = 2, HandCellsDown = 3;

    /// <summary>The frame of <c>SCANG.DAT</c> of a red dot, the mark of a primed grenade.</summary>
    public const int Dot = 6;

    // blitNShade's newBaseColor 32: a group beyond the palette's 16, which a byte cuts to the last.
    private const int DisabledFuseGroup = 15;

    /// <summary>The <c>Pulsate</c> of <c>drawItem</c> and <c>drawItems</c>: the shades of a mark by the animation's frame.</summary>
    private static ReadOnlySpan<byte> Pulse => [0, 1, 2, 3, 4, 3, 2, 1];

    public static int PulseAt(int frame) => Pulse[frame % Pulse.Length];

    /// <summary>RuleItem::getHandSpriteOffX and getHandSpriteOffY: the item in the middle of a hand.</summary>
    public static (int X, int Y) HandOffset(RuntimeHandItemLook look) => ((HandCellsAcross - look.Width) * CellSize / 2, (HandCellsDown - look.Height) * CellSize / 2);

    /// <summary>Draws the item; false for one without a picture.</summary>
    public bool Draw(IndexedSurface target, int id, string type, int x, int y, int frame)
    {
        if (Sprite(id, type, frame) is not { } sprite) return false;
        ItemSprite.Blit(target, sprite, x, y, new SurfaceRegion(0, 0, target.Width, target.Height), scripts.ItemColors(id, type, (int)DrawnPart.ItemInventory, frame, 0));
        return true;
    }

    /// <summary>The mark of a primed grenade, in another colour when its fuse does not run.</summary>
    public void DrawPrimed(IndexedSurface target, int x, int y, int frame, bool fuseEnabled) =>
        target.BlitShaded(ScannerFrame(Dot), x, y, PulseAt(frame), replacementColorGroup: fuseEnabled ? -1 : DisabledFuseGroup);

    public IndexedSurface ScannerFrame(int frame) => sprites.Set("SCANG.DAT").Frame(frame) ?? throw new InvalidOperationException($"Image {frame} missing in 'SCANG.DAT'");

    /// <summary>BattleItem::getBigSprite: the rule's own frame where the script's does not exist.</summary>
    private IndexedSurface? Sprite(int id, string type, int frame)
    {
        var usualFrame = sprites.HandItem(type).BigSprite;
        if (usualFrame == -1) return null;
        var set = sprites.Set("BIGOBS.PCK");
        var usual = set.Frame(usualFrame) ?? throw new InvalidOperationException($"Image missing in 'BIGOBS.PCK' for item '{type}'");
        return set.Frame(scripts.ItemSprite(id, type, usualFrame, 0, (int)DrawnPart.ItemInventory, frame, 0)) ?? usual;
    }
}
