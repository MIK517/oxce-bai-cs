using Oxce.Gameplay.Contracts;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// <c>UnitBodyPartEx</c>, as the scripts are told what is drawn (<c>blit_part</c>). A tile of a large unit adds its number to the first of its kind.
/// </summary>
internal enum DrawnPart
{
    Torso = 1,
    RightArm = 2,
    LeftArm = 3,
    Legs = 6,
    Collapsing = 7,
    ItemRightHand = 8,
    ItemLeftHand = 9,
    ItemFloor = 10,
    ItemInventory = 11,
    LargeTorso = 12,
    LargePropulsion = 16,
    LargeTurret = 20,
}

/// <summary>The reference's <c>ItemSprite</c>: an item on a floor, whose scripts choose its frame of <c>FLOOROB.PCK</c> and its colours.</summary>
public sealed class ItemSprite(BattleSprites sprites, IBattleSceneScripts scripts)
{
    /// <summary>The shade of a shadow: black.</summary>
    private const int ShadowShade = 16;

    /// <summary>ItemSprite::draw.</summary>
    public void Draw(IndexedSurface target, int itemId, string itemType, int x, int y, int shade, int animationFrame)
    {
        if (Frame(itemId, itemType, shade, animationFrame) is not { } sprite) return;
        Blit(target, sprite, x, y, new SurfaceRegion(0, 0, target.Width, target.Height), scripts.ItemColors(itemId, itemType, (int)DrawnPart.ItemFloor, animationFrame, shade));
    }

    /// <summary>ItemSprite::drawShadow, of an item that flies.</summary>
    public void DrawShadow(IndexedSurface target, int itemId, string itemType, int x, int y, int animationFrame)
    {
        if (Frame(itemId, itemType, ShadowShade, animationFrame) is { } sprite) target.BlitShaded(sprite, x, y, ShadowShade);
    }

    /// <summary>BattleItem::getFloorSprite: the rule's own frame where the script's does not exist.</summary>
    private IndexedSurface? Frame(int itemId, string itemType, int shade, int animationFrame)
    {
        if (sprites.FloorItem(itemType) is not { } usual) return null;
        var frame = scripts.ItemSprite(itemId, itemType, sprites.FloorItemFrame(itemType), 0, (int)DrawnPart.ItemFloor, animationFrame, shade);
        return sprites.FindFloorItem(frame) ?? usual;
    }

    /// <summary><c>ScriptWorkerBlit::executeBlit</c>: the sprite's pixels in the colours of its script, inside the mask.</summary>
    public static void Blit(IndexedSurface target, IndexedSurface sprite, int x, int y, SurfaceRegion mask, BattlePixelColors colors)
    {
        var part = mask.Intersect(new SurfaceRegion(0, 0, target.Width, target.Height)).Intersect(new SurfaceRegion(x, y, x + sprite.Width, y + sprite.Height));
        if (part.IsEmpty) return;
        for (var row = part.Top; row < part.Bottom; row++)
        {
            var source = sprite.GetRow(row - y)[(part.Left - x)..(part.Right - x)];
            var under = target.GetRow(row)[part.Left..part.Right];
            for (var column = 0; column < source.Length; column++)
                if (source[column] != 0) under[column] = colors[source[column], under[column]];
        }
    }
}
