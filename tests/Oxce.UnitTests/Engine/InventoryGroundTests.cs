using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Contracts;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>Phase 8 branch 4 S6: <c>Inventory::arrangeGround</c> on a ground of 4x3 cells.</summary>
public sealed class InventoryGroundTests
{
    private static BattleInventoryItemView Item(int id, string type, int width, int height, int? pile = null) =>
        new(id, type, "STR_GROUND", 0, 0, width, height, -1, 0, [], false) { StackItemId = pile ?? id };

    private static InventoryGround Arranged(IReadOnlyList<BattleInventoryItemView> items, Func<BattleInventoryItemView, bool>? isFound = null, string order = "ABCDE", int slotsX = 4)
    {
        var ground = new InventoryGround(slotsX, 3);
        ground.Arrange(items, type => order.IndexOf(type, StringComparison.Ordinal), isFound ?? (static _ => true));
        return ground;
    }

    private static (int X, int Y)?[] Places(InventoryGround ground, params int[] items) => [.. items.Select(ground.PlaceOf)];

    [Fact]
    public void TypesGoByTheListsOrderAndPilesShareAPlaceAndNoItemLiesAcrossTwoPages()
    {
        // The guns came first, but the clips are first in the list.
        var ground = Arranged([Item(1, "B", 2, 3), Item(2, "A", 1, 1), Item(3, "B", 2, 3), Item(4, "A", 1, 1, pile: 2), Item(5, "C", 1, 1)]);
        Assert.Equal([(0, 0), (0, 0), (1, 0), (4, 0), (6, 0)], Places(ground, 2, 4, 1, 3, 5));
        Assert.Equal((7, 1, 2), (ground.Width, ground.Page, ground.Pages));
    }

    [Fact]
    public void AColumnIsFilledBeforeTheNextAndTypesOfTheSamePlaceInTheListKeepTheTilesOrder()
    {
        var ground = Arranged([Item(1, "C", 1, 2), Item(2, "B", 1, 1), Item(3, "A", 1, 1), Item(4, "D", 1, 2)], order: "");
        Assert.Equal([(0, 0), (0, 2), (1, 0), (1, 1)], Places(ground, 1, 2, 3, 4));
    }

    /// <summary>A place is looked for from half a page before the last column taken, and never left of where one of the size was found.</summary>
    [Fact]
    public void AGapFarToTheLeftStaysFree()
    {
        // Tall ones leave the lowest row free in the columns 0 to 3; a small one goes back by two columns alone.
        var ground = Arranged([Item(1, "A", 1, 2), Item(2, "A", 1, 2), Item(3, "A", 1, 2), Item(4, "A", 1, 2), Item(5, "B", 1, 1), Item(6, "B", 1, 1), Item(7, "B", 1, 1)]);
        Assert.Equal([(0, 0), (1, 0), (2, 0), (3, 0), (2, 2), (3, 2), (4, 0)], Places(ground, 1, 2, 3, 4, 5, 6, 7));
    }

    [Fact]
    public void WhatHasNoWidthOrIsNotFoundHasNoPlaceAndEndsItsType()
    {
        BattleInventoryItemView[] items = [Item(1, "A", 0, 1), Item(2, "B", 1, 1), Item(3, "B", 1, 1), Item(4, "B", 1, 1), Item(5, "C", 1, 1)];
        var ground = Arranged(items, static item => item.ItemId != 3);
        // The fourth would be found, but comes after one of its type that is not.
        Assert.Equal([null, (0, 0), null, null, (0, 1)], Places(ground, 1, 2, 3, 4, 5));
        Assert.True(ground.Knows(items));
        Assert.False(ground.Knows([.. items, Item(6, "C", 1, 1)]));
        // What left is forgotten, and would need a new place.
        Assert.True(ground.Knows(items[..4]));
        Assert.False(ground.Knows(items));
    }

    [Fact]
    public void ThePagesGoRound()
    {
        var ground = Arranged([Item(1, "A", 4, 3), Item(2, "A", 4, 3), Item(3, "B", 1, 1)]);
        Assert.Equal((9, 3), (ground.Width, ground.Pages));
        Assert.Equal([4, 8, 0], Turned(1, 3));
        Assert.Equal([8, 4, 0], Turned(-1, 3));
        Assert.Equal([0], Turned(0, 1));
        ground.Turn(1);
        ground.Reset();
        Assert.Equal(1, ground.Page);
        // Items that fill a page have an empty one after it.
        ground = Arranged([Item(1, "A", 4, 3)]);
        Assert.Equal(2, ground.Pages);
        Assert.Equal([4, 0], Turned(1, 2));
        // Nothing at all is on one page.
        ground = Arranged([]);
        Assert.Equal((0, 1), (ground.Width, ground.Pages));
        Assert.Equal([0], Turned(1, 1));

        int[] Turned(int step, int times) => [.. Enumerable.Range(0, times).Select(_ =>
        {
            ground.Turn(step);
            return ground.Offset;
        })];
    }

    /// <summary>The reference looks for such a place for ever.</summary>
    [Fact]
    public void AnItemLargerThanThePageTakesAWholeOne()
    {
        var ground = Arranged([Item(1, "A", 1, 1), Item(2, "B", 6, 5), Item(3, "C", 1, 1)]);
        Assert.Equal([(0, 0), (4, 0), (8, 0)], Places(ground, 1, 2, 3));
        // A ground at the screen's edge has a column still.
        ground = Arranged([Item(1, "A", 2, 1), Item(2, "B", 1, 3)], slotsX: 0);
        Assert.Equal([(0, 0), (1, 0)], Places(ground, 1, 2));
    }
}
