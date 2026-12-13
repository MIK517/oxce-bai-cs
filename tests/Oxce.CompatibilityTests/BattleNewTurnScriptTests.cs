using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleDamageTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S8: the new-turn scripts (<c>newTurnUnit</c> on the armor, <c>newTurnItem</c> on the item's rules, with the global events around them), run by
/// <c>SavedBattleGame::newTurnUpdateScripts</c> at the first turn and at each side change, on the flat duel of the damage tests (the alien wears SMALL_VEHICLE_ARMOR).
/// </summary>
public sealed class BattleNewTurnScriptTests
{
    private const string VehicleArmor = "  - type: SMALL_VEHICLE_ARMOR\n    size: 1\n";

    private static Func<string, string> ArmorScripts(string scripts) =>
        rules => Replaced(rules, VehicleArmor, VehicleArmor + "    scripts:\n      newTurnUnit: |\n        " + scripts + " return;\n");

    private static string Events(string parser, params (string Body, int Offset)[] events) =>
        $"extended:\n  scripts:\n    {parser}:\n" + string.Concat(events.Select((entry, index) =>
            $"      - new: global-{parser}-{index}\n        offset: {entry.Offset}\n        code: |\n          {entry.Body} return;\n"));

    /// <summary>Morale as a record of what the script read: ten times the side plus the turn.</summary>
    private const string Record = "var int n; set n side; mul n 10; add n turn; unit.setMorale n;";

    private static BattleTurnEnd End(Arena arena, BattleFaction side)
    {
        arena.Battle.Side = side;
        arena.Battle.Events.Drain();
        return arena.Battle.EndTurn(BattleRestoreCampaign.From(arena.Campaign));
    }

    [Fact]
    public void AnArmorsScriptRunsAtEachSidesChangeWithTheTurnAndTheSideWhoseTurnBegins()
    {
        var arena = Duel(more: ArmorScripts(Record));
        Assert.IsType<BattleScriptHooks>(arena.Battle.Hooks);
        var turn = arena.Battle.Turn;
        End(arena, BattleFaction.Player);
        Assert.Equal(10 + turn, arena.Alien.Morale);
        End(arena, BattleFaction.Hostile);
        Assert.Equal(20 + turn, arena.Alien.Morale);
        End(arena, BattleFaction.Neutral);
        Assert.Equal(turn + 1, arena.Alien.Morale);
        // The soldier's armor has no script.
        Assert.NotEqual(turn + 1, arena.Soldier.Morale);
    }

    [Fact]
    public void AUnitOutOfTheGameRunsNoScript()
    {
        var arena = Duel(more: ArmorScripts("unit.setMorale 33;"));
        arena.Alien.Status = BattleUnitStatus.IgnoreMe;
        arena.Alien.Morale = 80;
        End(arena, BattleFaction.Player);
        Assert.Equal(80, arena.Alien.Morale);
        // One that is only unconscious still runs it.
        arena.Alien.Status = BattleUnitStatus.Unconscious;
        arena.Alien.StunLevel = 500;
        End(arena, BattleFaction.Player);
        Assert.Equal(33, arena.Alien.Morale);
    }

    [Fact]
    public void AnItemsScriptRunsForItemsWhoseOwnerIsInPlayAndForGroundItems()
    {
        // The gun the soldier carries writes its owner's morale, the clip on the ground its own ammunition (the clip's size is at least nine).
        const string Gun = "scripts:\n  newTurnItem: |\n    var int n; var ptre BattleUnit o; set n side; mul n 4; add n turn; item.getOwner o; o.setMorale n; return;";
        const string Clip = "clipSize: 50\nscripts:\n  newTurnItem: |\n    var int n; set n side; mul n 4; add n turn; item.setAmmoQuantity n; return;";
        var arena = Duel(gun: Gun, clip: Clip);
        var turn = arena.Battle.Turn;
        var ground = new BattleItem(arena.Battle.TakeItemId(), "CLIP") { AmmoQuantity = 1 };
        arena.Battle.AddItemOnTile(ground, new BattlePosition(14, 14, 0));
        End(arena, BattleFaction.Hostile);
        Assert.Equal(8 + turn, ground.AmmoQuantity);
        Assert.Equal(8 + turn, arena.Soldier.Morale);
        // The owner out of the game: its items are skipped, the ground's are not.
        arena.Soldier.Status = BattleUnitStatus.IgnoreMe;
        arena.Soldier.Morale = 77;
        End(arena, BattleFaction.Player);
        Assert.Equal(4 + turn, ground.AmmoQuantity);
        Assert.Equal(77, arena.Soldier.Morale);
    }

    [Fact]
    public void TheGlobalEventsRunAroundTheArmorsScriptAndAloneForAnArmorWithNone()
    {
        // A positive offset runs after the armor's script, a negative one before it.
        var arena = Duel(more: ArmorScripts("unit.addMorale 10;"), global: Events("newTurnUnit", ("unit.setMorale 1;", -1), ("unit.addMorale 3;", 1)));
        End(arena, BattleFaction.Player);
        // The alien: the event before (1), the armor's script (11), the event after (14); any other order ends elsewhere (4 or 10).
        Assert.Equal(14, arena.Alien.Morale);
        // The soldier has no script of its own: both events run on it, the one before first (1), then the one after (4).
        Assert.Equal(4, arena.Soldier.Morale);
        // A positive offset runs after the armor script: the event, not the armor, decides.
        arena = Duel(more: ArmorScripts("unit.setMorale 5;"), global: Events("newTurnUnit", ("unit.setMorale 1;", 1)));
        End(arena, BattleFaction.Player);
        Assert.Equal(1, arena.Alien.Morale);
    }

    [Fact]
    public void TheUnitsRunBeforeTheItemsAndBothBeforeTheWakeUp()
    {
        // The soldier's own gun writes its owner's morale after the global unit event wrote it: the item's value wins.
        const string Gun = "scripts:\n  newTurnItem: |\n    var ptre BattleUnit o; item.getOwner o; o.setMorale 50; return;";
        var arena = Duel(gun: Gun, global: Events("newTurnUnit", ("unit.setMorale 5;", 1)));
        End(arena, BattleFaction.Player);
        Assert.Equal(50, arena.Soldier.Morale);
        // An unconscious unit whose script clears its stun wakes up in the same turn change: the scripts run before the wake-up check.
        arena = Duel(more: ArmorScripts("unit.setStun 0;"));
        arena.Alien.Status = BattleUnitStatus.Unconscious;
        arena.Alien.StunLevel = 500;
        End(arena, BattleFaction.Player);
        Assert.NotEqual(BattleUnitStatus.Unconscious, arena.Alien.Status);
    }

    [Fact]
    public void AScriptThatTakesAUnitOutEndsItsCasualtyInTheTurnEnd()
    {
        // (Turn 1 passes: the first turn runs the script too.)
        var arena = Duel(more: ArmorScripts("if eq turn 2; unit.setHealth 0; end;"));
        Assert.False(arena.Alien.IsOut);
        var end = End(arena, BattleFaction.Neutral);
        Assert.Contains(end.Casualties, casualty => casualty.UnitId == arena.Alien.Id);
        Assert.True(arena.Alien.IsOut);
    }

    [Fact]
    public void TheFirstTurnRunsTheScriptsWithTurnOneAndTheSideOfXcom()
    {
        // The duel's briefing is confirmed and its first turn started: the record is turn 1, side 0.
        var arena = Duel(more: ArmorScripts(Record));
        Assert.Equal(1, arena.Alien.Morale);
        Assert.IsType<BattleScriptHooks>(arena.Battle.Hooks);
    }

    [Fact]
    public void AScriptedBattleSavedAndLoadedPlaysTheNextTurnsLikeTheNeverSavedBattle()
    {
        var control = Duel(more: ArmorScripts(Record));
        var restored = CampaignState.Restore(control.Campaign.Capture(), control.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), BattleStartTests.TerrainFiles(Terrain));
        var loaded = BattleStartTests.Battle(restored);
        Assert.IsType<BattleScriptHooks>(loaded.Hooks);
        var reloaded = control with { Campaign = restored, Battle = loaded, Soldier = loaded.Units.Single(unit => unit.Id == control.Soldier.Id), Alien = loaded.Units.Single(unit => unit.Id == control.Alien.Id) };
        foreach (var side in new[] { BattleFaction.Player, BattleFaction.Hostile, BattleFaction.Neutral })
        {
            End(control, side);
            End(reloaded, side);
            Assert.Equal(control.Alien.Morale, reloaded.Alien.Morale);
            Assert.Equal(control.Battle.Turn, reloaded.Battle.Turn);
        }
        Assert.Equal(2, reloaded.Alien.Morale);
    }
}
