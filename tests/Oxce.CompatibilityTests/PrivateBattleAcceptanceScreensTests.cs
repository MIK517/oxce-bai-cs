using Oxce.Core.Random;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.PrivateBattleGenerationTests;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 4's acceptance: a landing of a UFO, a TFTD and a Rosigma campaign played on the reference's screens by keys and clicks, from the briefing to the geoscape. A soldier is equipped before the mission by
/// hand, by the automatic equipment, a copied template, a global and a personal layout, which are the same after a save and a load; in the battle the inventory costs what its labels say; the AI plays two turns of X-COM's by
/// <c>autoCombat</c>, stopped between two of its actions, where the player goes on himself; no view tells of a unit that its side does not see; the battle is won and debriefed. Only the aliens' deaths at the end are the test's.
/// </summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public abstract class PrivateBattleAcceptanceScreensTests(string family, string save, bool dispatch = true, bool stock = false)
{
    private const string Hand = "STR_RIGHT_HAND", Ground = "STR_GROUND";
    private const uint Enter = 13, Escape = 27, Next = 9, EndTurn = 8, SaveLayout = 0x4000003e, LoadLayout = 0x40000042;

    [Fact]
    public void ALandingIsEquippedPlayedByTheAiWonAndDebriefedOnTheReferencesScreens()
    {
        CampaignState.FiveSecondShare = CampaignState.RealModFiveSecondShare;
        WithFamily(TestFixtures.RequirePrivateInstallation(), family, loaded =>
        {
            var campaign = LoadSave(loaded, family, save);
            Assert.NotNull(RunToDeployment(campaign, dispatch).Request);
            var battle = Start(campaign);
            if (stock) PutMore(battle);
            var context = Opened(loaded, campaign);
            Assert.True(context.Open("Target", "Craft"));
            ScreenHarness.LayerTop<BriefingState>(context.Screens);
            Press(context, Enter);
            Equip(loaded, campaign, context);
            Press(context, Escape);
            Assert.IsType<NextTurnState>(context.Screens.Top);
            Press(context, Escape);
            var screen = AssertDrawn(context);
            AssertOtherSidesSeeOnlyTheirOwn(campaign, battle);
            PayForAMove(context, battle, screen);
            PlayedByTheAi(campaign, context, battle, screen);
            Win(campaign, context, battle);
        });
    }

    private static BattleUiContext Opened(LoadedFamily loaded, CampaignState campaign)
    {
        var context = Context(campaign, loaded.Options.ActiveMods.Contains("xcom2"));
        context.After = new(campaign.GetQuery<IContainmentQuery>()!, campaign.GetQuery<ICampaignEventWindowQuery>()!, static _ => "Base", static _ => { }, loaded.Content.RuntimeRules, static () => null);
        return context;
    }

    /// <summary>The save's craft has one weapon with its clip only: more of what lies in it.</summary>
    private static void PutMore(BattleState battle)
    {
        var soldiers = battle.Units.Where(static unit => unit.Faction == BattleFaction.Player).Select(static unit => unit.Id).ToHashSet();
        var held = battle.Items.Where(item => item.OwnerUnitId is { } owner && soldiers.Contains(owner) && !battle.RequiredRules.BattleItem(item.ItemType).Fixed).ToList();
        var loaded = battle.Items.Where(item => held.Any(weapon => weapon.AmmoSlots.Contains(item.Id)));
        foreach (var type in held.Concat(loaded).Select(static item => item.ItemType).Distinct().ToList())
            for (var count = 0; count < 4; count++)
            {
                var more = BattleState.ConstructItem(battle.RequiredRules, battle.TakeItemId(), type);
                more.Slot = Ground;
                battle.AddItem(more);
                battle.AddToTile(more, battle.CraftInventoryTile!.Value);
            }
        battle.MarkChanged();
    }

    // ---- before the battle ----

    private static void Equip(LoadedFamily loaded, CampaignState campaign, BattleUiContext context)
    {
        var screen = Assert.IsType<InventoryState>(context.Screens.Top);
        Press(context, 'x');
        Assert.Empty(Carried(screen));
        // By hand.
        Assert.True(screen.Items.View!.Ground.Any(item => Moves(context, screen, item, Hand)), "Nothing on the ground fits into a hand.");
        Assert.Contains(Carried(screen), static item => item.Contains(Hand, StringComparison.Ordinal));
        // What the first soldier has by the automatic equipment, on another by the copied template: all of it, or a warning and a part.
        Press(context, 'z');
        var (first, equipped) = (screen.Items.View.UnitId, Carried(screen));
        Assert.True(equipped.Length > 1, "The automatic equipment has given nothing.");
        Press(context, 'c');
        Press(context, Next);
        Press(context, 'x');
        Press(context, 'v');
        var (second, copied) = (screen.Items.View.UnitId, Carried(screen));
        Assert.NotEqual(first, second);
        Assert.NotEmpty(copied);
        Assert.True(screen.Items.Warning.Length == 0 ? equipped.SequenceEqual(copied) : copied.Length < equipped.Length, $"{string.Join("; ", copied)} for {string.Join("; ", equipped)}: {screen.Items.Warning}");

        // A global layout, by its windows, and the soldier's own.
        Press(context, SaveLayout);
        ClickRow(context, Grown<InventorySaveState>(context).List, 1);
        Press(context, '7');
        Press(context, Enter);
        Assert.Same(screen, context.Screens.Top);
        Press(context, 's');
        Assert.Equal("STR_PERSONAL_EQUIPMENT_SAVED", screen.Items.Warning);
        Restored(context, screen, copied);

        // And the same after a save and a load.
        Assert.Null(campaign.QuerySaveRefusal());
        Assert.True(Sources.TryGetValue(campaign, out var source));
        var again = OxceSaveAdapter.Load(OxceSaveAdapter.EmitLoadedCampaign(campaign.Capture(), source), "layouts.sav", loaded.Content, new SplitMix64RandomSource(17),
            loaded.Options with { BattleTerrainFiles = loaded.Files }).Campaign;
        Assert.Equivalent(campaign.Capture().GlobalEquipmentLayouts, again.Capture().GlobalEquipmentLayouts, strict: true);
        var other = Opened(loaded, again);
        Assert.True(other.Open());
        if (other.Screens.Top is BriefingState) Press(other, Enter);
        var reopened = Assert.IsType<InventoryState>(other.Screens.Top);
        for (var guard = 0; guard < 50 && reopened.Items.View!.UnitId != second; guard++) Press(other, Next);
        Assert.Equivalent(context.Queries.QueryPersonalInventoryLayout(second), other.Queries.QueryPersonalInventoryLayout(second), strict: true);
        Restored(other, reopened, copied);
    }

    /// <summary>The unit's items come back by the global layout and by its own.</summary>
    private static void Restored(BattleUiContext context, InventoryState screen, string[] expected)
    {
        Press(context, 'x');
        Assert.Empty(Carried(screen));
        Press(context, LoadLayout);
        ClickRow(context, Grown<InventoryLoadState>(context).List, 1);
        Run(context);
        Assert.Same(screen, context.Screens.Top);
        Assert.Equal(expected, Carried(screen));
        Press(context, 'x');
        Assert.Empty(Carried(screen));
        Press(context, 'l');
        Assert.Equal(expected, Carried(screen));
    }

    private static string[] Carried(InventoryState screen) => [.. screen.Items.View!.Carried.Where(static item => !item.Fixed)
        .Select(static item => $"{item.ItemType} {item.Slot} {item.SlotX},{item.SlotY} [{string.Join(',', item.LoadedAmmo)}]").Order(StringComparer.Ordinal)];

    // ---- in the battle ----

    private static void PayForAMove(BattleUiContext context, BattleState battle, BattlescapeState screen)
    {
        foreach (var id in context.Model.Selection!.SelectableUnitIds.ToList())
        {
            Assert.True(context.Model.Select(id));
            Press(context, 'i');
            var inventory = Assert.IsType<InventoryState>(context.Screens.Top);
            var soldier = battle.Units.Single(unit => unit.Id == id);
            Assert.Equal((id, soldier.TimeUnits), (inventory.Items.View!.UnitId, inventory.Items.View.TimeUnits));
            var before = soldier.TimeUnits;
            // The label over the held item tells what the ground costs.
            var moved = inventory.Items.View.Carried.FirstOrDefault(item => !item.Fixed && item.MoveCosts.GetValueOrDefault(Ground) is > 0 and var cost && cost <= before && Moves(context, inventory, item, Ground));
            Press(context, Escape);
            Assert.Same(screen, context.Screens.Top);
            if (moved is null) continue;
            Assert.Equal(before - moved.MoveCosts[Ground], soldier.TimeUnits);
            var item = battle.Items.Single(item => item.Id == moved.ItemId);
            Assert.Equal((null, BattleState.TileOf(soldier)), (item.OwnerUnitId, item.Tile));
            Assert.Contains(moved.ItemId, screen.Map.Model.Take(BattlePresentationModel.From(context.Queries)!).IsEmpty ? battle.Items.Select(static item => item.Id) : []);
            return;
        }
        Assert.Fail("No soldier could put anything down.");
    }

    private static void PlayedByTheAi(CampaignState campaign, BattleUiContext context, BattleState battle, BattlescapeState screen)
    {
        var turn = battle.Turn;
        var steps = 0;
        context.Layer.Ui.SetAutoCombat(true);
        for (var guard = 0; guard < 60000 && (Shown() != (BattleFaction.Player, turn + 2) || context.Screens.Top != screen || screen.IsPlaying); guard++)
        {
            Step(context);
            if (context.Screens.Top != screen) Press(context, Enter);
            Assert.Null(battle.PendingOutcome);
            // The session answers at once, and the screen takes the answer at the next step.
            if (!context.Model.AutoCombatOpen || ++steps != 4) continue;
            // Between two of its actions the player takes over, and gives the rest of the turn back.
            context.Layer.Ui.SetAutoCombat(false);
            Run(context);
            Step(context);
            Assert.False(battle.AutoCombatView(BattleViewer.LocalPlayer)!.On);
            Assert.Equal((BattleFaction.Player, turn), (battle.Side, battle.Turn));
            Assert.NotNull(BattleAcceptanceDriver.Walk(context, battle));
            Run(context);
            AssertOtherSidesSeeOnlyTheirOwn(campaign, battle);
            context.Layer.Ui.SetAutoCombat(true);
        }
        context.Layer.Ui.SetAutoCombat(false);
        Run(context);
        TestContext.Current.TestOutputHelper?.WriteLine($"{steps} steps, {battle.Units.Count(static unit => unit is { Faction: BattleFaction.Player, IsOut: false })} soldiers left");
        Assert.True(steps > 4, $"{steps} steps");
        Assert.Equal((BattleFaction.Player, turn + 2), (battle.Side, battle.Turn));
        var differences = screen.Map.Model.Take(BattlePresentationModel.From(context.Queries)!);
        Assert.True(differences.IsEmpty, $"The model is not the view: {differences}");
        AssertOtherSidesSeeOnlyTheirOwn(campaign, battle);
        foreach (var hidden in battle.Units.Where(unit => unit.Faction == BattleFaction.Hostile && !unit.IsOut && !unit.IsVisibleToPlayer(battle.RequiredRules)))
            Assert.Equal((null, null, null), (context.Queries.QueryUnitInfo(hidden.Id), context.Queries.QueryAlienInventory(hidden.Id), context.Queries.QueryInventory(hidden.Id)));

        (BattleFaction, int) Shown() => (screen.Map.Model.Side, screen.Map.Model.Turn);
    }

    private static void Win(CampaignState campaign, BattleUiContext context, BattleState battle)
    {
        // Those under mind control are aliens again when the turn ends, and a script or a rule may put a new alien in the place of a dead one: then once more in the next turn.
        for (var turn = 0; turn < 4 && campaign.Capture().Battle is not null && battle.PendingOutcome is null; turn++)
        {
            for (var guard = 0; guard < 60000 && turn > 0 && (context.Screens.Top is not BattlescapeState { IsPlaying: false } screen || screen.Map.Model.Side != BattleFaction.Player); guard++)
            {
                Step(context);
                if (context.Screens.Top is not BattlescapeState) Press(context, Enter);
            }
            foreach (var alien in battle.Units.Where(static unit => !unit.IsOut && (unit.Faction == BattleFaction.Hostile || unit.OriginalFaction == BattleFaction.Hostile)))
                (alien.Status, alien.KilledBy) = (BattleUnitStatus.Dead, (int)BattleFaction.Player);
            Press(context, EndTurn);
        }
        Assert.True(battle.PendingOutcome is not null || campaign.Capture().Battle is null, "The battle goes on.");
        var shown = new List<string>();
        for (var guard = 0; guard < 200 && context.Screens.Top is { } top; guard++)
        {
            if (shown.LastOrDefault() != top.GetType().Name) shown.Add(top.GetType().Name);
            if (top is DebriefingState debriefing) Assert.True(debriefing.Surfaces.Count > 5);
            Press(context, Enter);
        }
        TestContext.Current.TestOutputHelper?.WriteLine(string.Join(", ", shown));
        Assert.Contains(nameof(DebriefingState), shown);
        Assert.Null(context.Screens.Top);
        Assert.Null(campaign.Capture().Battle);
        // The geoscape goes on.
        Assert.DoesNotContain(campaign.Execute(new AdvanceCampaignTime(1)).Events, static raised => raised is CampaignActionBlocked);
    }

    // ---- the pointer ----

    /// <summary>Takes the item and puts it where a place of the section is free for it.</summary>
    private static bool Moves(BattleUiContext context, InventoryState screen, BattleInventoryItemView item, string section)
    {
        var items = screen.Items;
        var from = item.Slot == Ground ? items.Ground.PlaceOf(item.ItemId) is { } place ? Cell(items, Ground, place.X, place.Y) : null : Cell(items, item.Slot, item.SlotX, item.SlotY);
        if (item.Fixed || from is not { } at) return false;
        Click(context, at.X, at.Y);
        if (items.HeldItem?.ItemId != item.ItemId) return false;
        foreach (var to in section == Hand ? [Cell(items, Hand, 0, 0)] : Enumerable.Range(0, items.Ground.SlotsX).Select(x => items.Ground.CanLie(item, x, 0, items.View!.Ground) ? Cell(items, Ground, x, 0) : null))
        {
            if (to is not { } target) continue;
            // The item is put down by its middle, and into a hand anywhere on it.
            var (width, height) = section == Hand ? (2, 3) : (item.Width, item.Height);
            Click(context, target.X - 4 + width * 8, target.Y - 4 + height * 8);
            if (items.HeldItem is null) return items.View!.Carried.Any(carried => carried.ItemId == item.ItemId && carried.Slot == section) || section == Ground;
        }
        Click(context, at.X, at.Y, InteractiveSurface.RightButton);
        return false;
    }

    /// <summary>The middle of a cell on the screen; null while it is not shown.</summary>
    private static (int X, int Y)? Cell(Inventory items, string section, int x, int y)
    {
        for (var down = 0; down < ScreenContext.OriginalHeight; down++)
            for (var across = 0; across < ScreenContext.OriginalWidth; across++)
                if (items.CellAt(across, down) == (section, x, y)) return (items.X + across + 4, items.Y + down + 4);
        return null;
    }

    private static void ClickRow(BattleUiContext context, TextList list, int row) => Click(context, list.X + 20, list.GetRowY(row) + 2);

    private static void Click(BattleUiContext context, int x, int y, byte button = 1)
    {
        var press = ScreenHarness.LayerPress(context.Layer, x, y) with { PointerButton = button };
        context.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, press.X, press.Y, 1, 1, 0));
        context.Screens.HandleInput(press);
        context.Screens.HandleInput(press with { Kind = GameInputEventKind.PointerReleased, PointerButtons = 0 });
        Step(context);
    }

    /// <summary>The window that has opened, grown to its size.</summary>
    private static T Grown<T>(BattleUiContext context)
        where T : ScreenState
    {
        for (var step = 0; step < 40; step++) Step(context);
        return Assert.IsType<T>(context.Screens.Top);
    }
}

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleAcceptanceScreensUfoTests() : PrivateBattleAcceptanceScreensTests("vanilla-ufo", "Begining.sav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleAcceptanceScreensTftdTests() : PrivateBattleAcceptanceScreensTests("vanilla-tftd", "IronMode.sav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleAcceptanceScreensRosigmaTests() : PrivateBattleAcceptanceScreensTests("modded/rosigma", "Early.sav", dispatch: false, stock: true);
