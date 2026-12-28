using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Engine.Battlescape;

/// <summary>The sections of an inventory on the screen of 320x200, as the inventory and the alien's inventory have them.</summary>
internal static class InventoryGrid
{
    public const int CellSize = BigItemSprite.CellSize;
    public const int HandWidth = BigItemSprite.HandCellsAcross * CellSize, HandHeight = BigItemSprite.HandCellsDown * CellSize;

    /// <summary>The sections by their ID, the order in which <c>Mod::getInventories</c> has them.</summary>
    public static RuntimeInventorySectionLook[] ById(IReadOnlyList<RuntimeInventorySectionLook> sections) => [.. sections.OrderBy(static section => section.Id, StringComparer.Ordinal)];

    /// <summary>getSlotInPosition: the first section at a place and the cell of it; null for none.</summary>
    /// <param name="sections">The sections by their ID.</param>
    /// <param name="x">The place.</param>
    /// <param name="y">The place.</param>
    public static (RuntimeInventorySectionLook Section, int X, int Y)? CellAt(RuntimeInventorySectionLook[] sections, int x, int y)
    {
        foreach (var section in sections)
        {
            var (left, top) = (x - section.X, y - section.Y);
            switch (section.Type)
            {
                case RuntimeBattleInventory.Hand:
                    if (left is >= 0 and < HandWidth && top is >= 0 and < HandHeight) return (section, 0, 0);
                    break;
                case RuntimeBattleInventory.Ground:
                    if (left >= 0 && top >= 0 && x < ScreenContext.OriginalWidth && y < ScreenContext.OriginalHeight) return (section, left / CellSize, top / CellSize);
                    break;
                default:
                    foreach (var cell in section.Cells)
                        if (left >= cell.X * CellSize && left < (cell.X + 1) * CellSize && top >= cell.Y * CellSize && top < (cell.Y + 1) * CellSize) return (section, cell.X, cell.Y);
                    break;
            }
        }
        return null;
    }

    /// <summary>The border of a cell or a hand (<c>drawGrid</c>).</summary>
    public static void DrawFrame(Surface grid, int x, int y, int width, int height, byte color)
    {
        // SDL_FillRect cuts the rectangle at the surface's edges before the inner one is taken from it: the ground's last cells keep their border there, and so does a hand that a mod moves over an edge.
        var (right, bottom) = (Math.Min(x + width, grid.Width), Math.Min(y + height, grid.Height));
        (x, y) = (Math.Max(x, 0), Math.Max(y, 0));
        if (right <= x || bottom <= y) return;
        grid.DrawRect(x, y, right - x, bottom - y, color);
        grid.DrawRect(x + 1, y + 1, right - x - 2, bottom - y - 2, 0);
    }
}
