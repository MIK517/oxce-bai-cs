using Oxce.Core.Diagnostics;
using Oxce.Core.Random;
using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Contracts;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 3's acceptance: a UFO, a TFTD and a Rosigma battle of the private corpus played for two turns on the battlescape's own screen, through a session, and drawn from the
/// installation's sprites: walking, shooting, throwing, blasts at the turn's end that open walls, deaths, the aliens' turns, and the save. After every batch of events the model that the
/// screen draws equals the host's next view. Only the end of the turn is a key press: the walk and the priming go through the view model, the shots and throws are commands sent to the
/// session, and the screen shows what they do.
/// </summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public abstract class PrivateBattleScreenPlayTests(string family, string save, bool wall = false, int autoSteps = int.MaxValue)
{
    [Fact]
    public void TwoTurnsAreDrawnAndTheirModelIsTheHostsView()
    {
        var path = Path.Combine([TestFixtures.RepositoryPath("fixtures", "private", "saves"), .. family.Split('/'), "battlescape", save]);
        var (content, options) = BattleOracleTests.PrivateContent(family);
        var loaded = OxceSaveAdapter.LoadFile(path, content, new SplitMix64RandomSource(1), options);
        var (campaign, battle) = (loaded.Campaign, BattleScenario.Battle(loaded.Campaign));
        var context = PrivateBattleGenerationTests.Context(campaign, options.ActiveMods.Contains("xcom2"));
        var reported = new DiagnosticCollector();
        context.Layer.Diagnostics = reported;
        if (wall) PutWalls(context, battle);
        Assert.True(context.Open());
        var screen = Shown(context);
        Assert.NotNull(BattleAcceptanceDriver.Walk(context, battle));
        Shown(context);

        var (walls, dead, turn) = (Walls(battle), Dead(battle), battle.Turn);
        var (shots, throws) = (0, 0);
        for (var played = 0; played < 2; played++)
        {
            foreach (var id in context.Model.Selection!.SelectableUnitIds.ToList())
            {
                if (battle.Units.Single(unit => unit.Id == id) is not { IsOut: false } soldier || !context.Model.Select(id)) continue;
                if (throws < 6 && Throws(context, battle, soldier)) throws++;
                else if (Shoots(context, battle, soldier)) shots++;
                Shown(context);
            }
            BattleTestSupport.Press(context, 8);
            Assert.Same(screen, Shown(context));
            Assert.Equal((BattleFaction.Player, turn + played + 1, null), (battle.Side, battle.Turn, battle.PendingOutcome));
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"{family} {save}: {shots} shots, {throws} throws, {walls - Walls(battle)} walls, {Dead(battle) - dead} deaths");
        Assert.True(shots > 0 && throws > 0, $"{shots} shots, {throws} throws");
        Assert.True(Walls(battle) < walls, "No wall was opened.");
        Assert.True(Dead(battle) > dead, "Nobody died.");
        // The screen has compared the two itself when each turn opened.
        Assert.Empty(reported.Snapshot().Select(static report => report.Message));
        Assert.Null(campaign.QuerySaveRefusal());
        var again = OxceSaveAdapter.Load(OxceSaveAdapter.EmitLoadedCampaign(campaign.Capture(), loaded.Source), save, content, new SplitMix64RandomSource(1), options).Campaign;
        Assert.Equal(battle.Turn, BattleScenario.Battle(again).Turn);
        var reopened = PrivateBattleGenerationTests.Context(again, options.ActiveMods.Contains("xcom2"));
        Assert.True(reopened.Open());
        Shown(reopened);
    }

    /// <summary>
    /// <c>autoCombat</c> on this client: X-COM's turn is played with no other press than that of the turns' windows, up to the player's next turn, and the model is the host's view then. With <c>autoSteps</c> the AI is
    /// switched off after that many steps instead, as a Rosigma turn takes minutes and the aliens win in the TFTD battle's, and the player goes on himself.
    /// </summary>
    [Fact]
    public void TheAiPlaysATurnAndTheModelIsTheHostsView()
    {
        var (content, options) = BattleOracleTests.PrivateContent(family);
        var campaign = OxceSaveAdapter.LoadFile(BattleOracleTests.SavePath(family, save), content, new SplitMix64RandomSource(1), options).Campaign;
        var battle = BattleScenario.Battle(campaign);
        var context = PrivateBattleGenerationTests.Context(campaign, options.ActiveMods.Contains("xcom2"));
        var reported = new DiagnosticCollector();
        context.Layer.Diagnostics = reported;
        Assert.True(context.Open());
        var screen = Shown(context);
        var (turn, steps) = (battle.Turn, 0);
        var before = battle.Units.ToDictionary(static unit => unit.Id, static unit => (unit.Position, unit.TimeUnits));
        context.Layer.Ui.SetAutoCombat(true);
        for (var guard = 0; guard < 20000 && steps < autoSteps && (battle.Turn == turn || context.Screens.Top != screen); guard++)
        {
            BattleTestSupport.Step(context);
            if (context.Screens.Top != screen) BattleTestSupport.Press(context, 13);
            // This session answers at once, and the screen takes the answer at the next tick.
            if (context.Model.AutoCombatOpen) steps++;
        }
        TestContext.Current.TestOutputHelper?.WriteLine($"{family} {save}: {steps} steps");
        context.Layer.Ui.SetAutoCombat(false);
        Assert.Same(screen, Shown(context));
        Assert.Equal((BattleFaction.Player, autoSteps == int.MaxValue ? turn + 1 : turn, null), (battle.Side, battle.Turn, battle.PendingOutcome));
        Assert.Contains(battle.Units, unit => unit.Faction == BattleFaction.Player && before[unit.Id] is var was && unit.Position != was.Position);
        // The battle is the player's again.
        BattleTestSupport.Step(context);
        Assert.False(battle.AutoCombatView(BattleViewer.LocalPlayer)!.On);
        Assert.NotNull(BattleAcceptanceDriver.Walk(context, battle));
        Shown(context);
        Assert.Empty(reported.Snapshot().Select(static report => report.Message));
        Assert.Null(campaign.QuerySaveRefusal());
    }

    /// <summary>What is left to show is played and drawn, the windows over it closed, and the model is then what the host tells.</summary>
    private static BattlescapeState Shown(BattleUiContext context)
    {
        BattleTestSupport.Run(context);
        for (var guard = 0; guard < 50 && context.Screens.Top is not BattlescapeState; guard++) BattleTestSupport.Press(context, 13);
        var screen = PrivateBattleGenerationTests.AssertDrawn(context);
        var differences = screen.Map.Model.Take(BattlePresentationModel.From(context.Queries)!);
        Assert.True(differences.IsEmpty, $"The model is not the view: {differences}");
        return screen;
    }

    /// <summary>A grenade that the soldier carries, in a hand and armed for the turn's end, thrown at a wall that can break.</summary>
    private static bool Throws(BattleUiContext context, BattleState battle, BattleUnit soldier)
    {
        var model = context.Model;
        foreach (var grenade in battle.InventoryOf(soldier).Where(item => BattleAcceptanceCombat.IsGrenade(battle, item)).ToList())
        {
            if (BattleAcceptanceCombat.HandWithGrenade(context, battle, soldier, grenade, out _) is not { } right) continue;
            model.PrimeTurns = 0;
            if (!model.OpenMenu(right) || !model.Choose(BattleAimKind.Prime))
            {
                model.CancelAim();
                continue;
            }
            foreach (var target in Near(context, battle, soldier).Where(position => Wall(battle, position) is { Armor: < 255 }).Take(40))
                if (Fires(context, new Attack(soldier.Id, grenade.Id, BattleAimKind.Throw, Target: target))) return true;
        }
        return false;
    }

    /// <summary>A shot at an enemy in sight, or at a tile with a wall.</summary>
    private static bool Shoots(BattleUiContext context, BattleState battle, BattleUnit soldier)
    {
        var model = context.Model;
        foreach (var right in new[] { true, false })
        {
            if (!model.OpenMenu(right) || model.Menu is not { Usable: true } menu
                || new[] { BattleAimKind.AutoShot, BattleAimKind.SnapShot, BattleAimKind.AimedShot }.Cast<BattleAimKind?>().FirstOrDefault(kind => menu.Items.Any(line => line.Kind == kind)) is not { } kind)
            {
                model.CancelAim();
                continue;
            }
            model.CancelAim();
            var enemies = battle.Units.Where(static unit => unit is { Faction: BattleFaction.Hostile, IsOut: false, Position: not null } && unit.IsSpottedBy(BattleFaction.Player)).Select(static unit => unit.Position!.Value);
            foreach (var (target, force) in enemies.Select(static at => (at, false)).Concat(Near(context, battle, soldier).Where(position => Wall(battle, position) is not null).Take(10).Select(static at => (at, true))))
                if (Fires(context, new Attack(soldier.Id, menu.ItemId, kind, Target: target, ForceFire: force))) return true;
        }
        return false;
    }

    private static bool Fires(BattleUiContext context, Attack attack) => context.Commands.Execute(attack).Events.OfType<UnitFired>().Any();

    /// <summary>The free tiles that the player knows three to nine away on the soldier's level, the nearest first.</summary>
    private static IEnumerable<BattlePosition> Near(BattleUiContext context, BattleState battle, BattleUnit soldier) => soldier.Position is not { } at ? [] :
        (context.Queries.QueryLevel(at.Z)?.Tiles ?? []).Where(static tile => tile.UnitId is null).Select(static tile => tile.Position)
            .Where(position => Math.Max(Math.Abs(position.X - at.X), Math.Abs(position.Y - at.Y)) is >= 3 and <= 9)
            .OrderBy(position => Math.Max(Math.Abs(position.X - at.X), Math.Abs(position.Y - at.Y))).ThenBy(static position => position.X).ThenBy(static position => position.Y);

    /// <summary>
    /// The save's soldiers with a grenade have only their craft's hull in reach, which nothing breaks: the map's weakest wall that leaves nothing behind is put on some of the free tiles around them, before the screen opens.
    /// </summary>
    private static void PutWalls(BattleUiContext context, BattleState battle)
    {
        var map = battle.Map;
        var weakest = Enumerable.Range(0, map.TileCount).Where(tile => map.MapData(tile, BattleTilePart.WestWall) is { DieMcd: 0 }).MinBy(tile => map.MapData(tile, BattleTilePart.WestWall)!.Armor);
        var (id, set) = map.Part(weakest, BattleTilePart.WestWall);
        foreach (var soldier in battle.Units.Where(static unit => unit is { Faction: BattleFaction.Player, IsOut: false }))
            foreach (var at in Near(context, battle, soldier).Where(position => Wall(battle, position) is null).Skip(20).Where(static (_, index) => index % 10 == 0).Take(3).ToList())
                map.SetPart(map.TileAt(at.X, at.Y, at.Z), BattleTilePart.WestWall, id, set);
    }

    private static BattleMapData? Wall(BattleState battle, BattlePosition at) => battle.Map.TileAt(at.X, at.Y, at.Z) is >= 0 and var tile
        ? battle.Map.MapData(tile, BattleTilePart.WestWall) ?? battle.Map.MapData(tile, BattleTilePart.NorthWall) : null;

    private static int Walls(BattleState battle) => Enumerable.Range(0, battle.Map.TileCount).Sum(tile =>
        (battle.Map.MapData(tile, BattleTilePart.WestWall) is null ? 0 : 1) + (battle.Map.MapData(tile, BattleTilePart.NorthWall) is null ? 0 : 1));

    private static int Dead(BattleState battle) => battle.Units.Count(static unit => unit.Status == BattleUnitStatus.Dead);
}

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleScreenUfoTests() : PrivateBattleScreenPlayTests("vanilla-ufo", "battlescape 2.sav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleScreenTftdTests() : PrivateBattleScreenPlayTests("vanilla-tftd", "battlescape 2.sav", wall: true, autoSteps: 20);

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleScreenRosigmaTests() : PrivateBattleScreenPlayTests("modded/rosigma", "battlescape 1.sav", autoSteps: 40);
