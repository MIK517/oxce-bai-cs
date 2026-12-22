using System.Reflection;
using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Api;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Globals;
using Oxce.Scripting.Runtime;
using Oxce.Scripting.Types;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleScriptWriteBindingTests;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S3: the write side of <c>BattleGame</c>, <c>GeoscapeGame</c>, <c>Country</c>, <c>RandomState</c>, <c>GeoscapeSoldier</c>, <c>RuleMod</c> and
/// <c>RuleSkill</c> (<c>SavedBattleGame::ScriptRegister</c>, <c>SavedGame.cpp:3486</c>, <c>Soldier::ScriptRegister</c>, <c>Mod::ScriptRegister</c>'s offsets,
/// <c>getRandomDamageScript</c>), each binding at its limits and with a null receiver.
/// </summary>
public sealed class BattleScriptGameWriteBindingTests
{
    private const string Tags = "\nextended:\n  tags:\n    BattleGame: {GAME_TAG: int}\n    GeoscapeGame: {GEO_TAG: int}\n    Country: {COUNTRY_TAG: int}\n" +
        "    GeoscapeSoldier: {SOLDIER_OWN: int}\n    RuleMod: {MOD_TAG: int}\n    RuleSkill: {RSKILL_TAG: int}\n" +
        "skills:\n  - type: SKILL_T\n" +
        "countries:\n  - type: COUNTRY_A\n    fundingBase: 100\n    fundingCap: 500\n    areas: [[35, 60, -20, 20]]\n";

    private static readonly ScriptApiCatalog Catalog = ReferenceScriptApiCatalog.Instance;

    private static Arena Make() => Flat(distance: 5, edit: static rules => rules + Tags);

    private static BattleScriptHost HostOf(Arena arena) => arena.Battle.ScriptHost ??= new BattleScriptHost(arena.Battle, arena.Campaign.ScriptTags);

    private static int TagIndex(Arena arena, string owner, string name)
    {
        var tags = arena.Campaign.Content.Tags;
        var type = tags.Types.Single(candidate => candidate.Name == owner).Id;
        return tags.Tags.Single(tag => tag.OwnerType == type && tag.Name == "Tag." + name).Index;
    }

    /// <summary>Calls the overload of a binding that takes <paramref name="count"/> script values (the receiver included), the way the VM does.</summary>
    private static ScriptRuntimeValue[] CallOverload(Arena arena, string name, int count, object? receiver, params object?[] arguments)
    {
        var declaration = Catalog.Bindings.First(binding => binding.Name == name && binding.Parameters.Count(static parameter => parameter.Type.Id != ScriptPrimitiveTypes.Separator) == count);
        Assert.True(BattleScriptBindings.TryGet(name, out var handler), name);
        var values = new ScriptRuntimeValue[count];
        values[0] = ScriptRuntimeValue.FromReference(receiver);
        for (var index = 0; index < arguments.Length; index++)
            values[1 + index] = arguments[index] switch { int scalar => ScriptRuntimeValue.FromScalar(scalar), string text => ScriptRuntimeValue.FromText(text), var other => ScriptRuntimeValue.FromReference(other) };
        handler(HostOf(arena), declaration, values);
        return values;
    }

    /// <summary>Runs a <c>createUnit</c> script on the arena's soldier with the battle as <c>battle_game</c>.</summary>
    private static void Run(Arena arena, string source)
    {
        var compiled = ScriptCompiler.Compile(source + " return;", ScriptParserDefinition.FromCatalog("createUnit"));
        Assert.True(compiled.Succeeded, "compile: " + string.Join("; ", compiled.Diagnostics.Select(static diagnostic => diagnostic.Message)));
        var script = new BattleScript(new BattleScriptRunner(arena.Campaign.ScriptTags), "createUnit", null, compiled.Program!);
        script.Inputs[BattleScriptRunner.InputIndex("createUnit", "unit")] = ScriptRuntimeValue.FromReference(arena.Soldier);
        script.Inputs[BattleScriptRunner.InputIndex("createUnit", "battle_game")] = ScriptRuntimeValue.FromReference(arena.Battle);
        script.Run(arena.Battle);
    }

    private static SoldierPersonalState PersonalOf(Arena arena) => arena.Battle.CampaignLink!.SoldierOf(arena.Soldier.SoldierId!.Value)!.Personal;

    // ---- randomness ----

    [Fact]
    public void TheBattleGamesDrawsComeFromTheBattlesStreamInCallOrderAndAlwaysDraw()
    {
        var arena = Make();
        var battle = arena.Battle;
        battle.Random = new SplitMix64RandomSource(11);
        var twin = new SplitMix64RandomSource(11);
        // RNG::percent draws for a chance of 0 and 100 too.
        foreach (var percent in new[] { 0, 50, 100, 37, -4, 250 })
            Assert.Equal(twin.NextInclusive(0, 99) < percent ? 1 : 0, CallOverload(arena, "BattleGame.randomChance", 2, battle, percent)[1].Scalar);
        Assert.Equal(twin.NextInclusive(3, 9), CallOverload(arena, "BattleGame.randomRange", 4, battle, 0, 3, 9)[1].Scalar);
        Assert.Equal(twin.NextInclusive(-5, -5), CallOverload(arena, "BattleGame.randomRange", 4, battle, 99, -5, -5)[1].Scalar);
        // An empty range answers 0 and draws nothing; a null game answers 0 and draws nothing.
        Assert.Equal(0, CallOverload(arena, "BattleGame.randomRange", 4, battle, 77, 9, 3)[1].Scalar);
        Assert.Equal(0, CallOverload(arena, "BattleGame.randomRange", 4, null, 77, 3, 9)[1].Scalar);
        Assert.Equal(0, CallOverload(arena, "BattleGame.randomChance", 2, null, 100)[1].Scalar);
        Assert.Equal(twin.NextInclusive(0, 99), battle.Random.NextInclusive(0, 99));
    }

    [Fact]
    public void TheRandomStateIsTheBattlesStreamAndItsRangesAreTheReferences()
    {
        var arena = Make();
        var battle = arena.Battle;
        battle.Random = new SplitMix64RandomSource(5);
        var twin = new SplitMix64RandomSource(5);
        var state = Call(arena, "GeoscapeGame.getRandomState", arena.Campaign)[1].Reference;
        Assert.IsType<BattleScriptRandom>(state);
        Assert.Same(state, Call(arena, "GeoscapeGame.getRandomState", arena.Campaign)[1].Reference);
        Assert.Null(Call(arena, "GeoscapeGame.getRandomState", null)[1].Reference);
        foreach (var percent in new[] { 0, 100, 40 })
            Assert.Equal(twin.NextInclusive(0, 99) < percent ? 1 : 0, CallOverload(arena, "RandomState.randomChance", 2, state, percent)[1].Scalar);
        Assert.Equal(twin.NextInclusive(2, 8), CallOverload(arena, "RandomState.randomRange", 4, state, 0, 2, 8)[1].Scalar);
        Assert.Equal(twin.NextInclusive(-6, 6), CallOverload(arena, "RandomState.randomRangeSymmetric", 3, state, 0, 6)[1].Scalar);
        Assert.Equal(twin.NextInclusive(0, 0), CallOverload(arena, "RandomState.randomRangeSymmetric", 3, state, 5, 0)[1].Scalar);
        // An empty range, a negative bound and a null state answer 0 and draw nothing.
        Assert.Equal(0, CallOverload(arena, "RandomState.randomRange", 4, state, 9, 5, 4)[1].Scalar);
        Assert.Equal(0, CallOverload(arena, "RandomState.randomRangeSymmetric", 3, state, 9, -1)[1].Scalar);
        Assert.Equal(0, CallOverload(arena, "RandomState.randomRange", 4, null, 9, 1, 4)[1].Scalar);
        Assert.Equal(0, CallOverload(arena, "RandomState.randomChance", 2, null, 100)[1].Scalar);
        Assert.Equal(twin.NextInclusive(0, 99), battle.Random.NextInclusive(0, 99));
    }

    [Fact]
    public void TheRandomDamageNeedsTheDamageTypeAndTheStateAndDrawsFromTheBattle()
    {
        var arena = Make();
        var damage = arena.Battle.OrderedInventoryOf(arena.Soldier).First().Rule.Damage;
        var state = Call(arena, "GeoscapeGame.getRandomState", arena.Campaign)[1].Reference;
        arena.Battle.Random = new SplitMix64RandomSource(8);
        var twin = new SplitMix64RandomSource(8);
        foreach (var power in new[] { 40, 100, 0 })
            Assert.Equal(damage.RandomDamage(power, arena.Rules.Campaign.Interception, twin), CallOverload(arena, "RuleDamageType.getRandomDamage", 4, damage, 999, power, state)[1].Scalar);
        Assert.Equal(0, CallOverload(arena, "RuleDamageType.getRandomDamage", 4, damage, 999, 40, null)[1].Scalar);
        Assert.Equal(0, CallOverload(arena, "RuleDamageType.getRandomDamage", 4, null, 999, 40, state)[1].Scalar);
        Assert.Equal(twin.NextInclusive(0, 99), arena.Battle.Random.NextInclusive(0, 99));
    }

    // ---- BattleGame ----

    [Fact]
    public void TheItemLevelsAreKeptWithinTheModsTableOnePastItsLastRow()
    {
        var arena = Make();
        var count = arena.Rules.Campaign.AlienItemLevels.Count;
        Assert.True(count > 0);
        foreach (var (written, expected) in new[] { (0, 0), (1, 1), (count, count), (count + 1, count), (-1, 0), (int.MinValue, 0), (int.MaxValue, count) })
        {
            CallOverload(arena, "BattleGame.setAlienItemLevel", 2, arena.Battle, written);
            Assert.True(expected == arena.Battle.AlienItemLevel, $"alien {written}");
            CallOverload(arena, "BattleGame.setReinforcementsItemLevel", 2, arena.Battle, written);
            Assert.True(expected == arena.Battle.ReinforcementsItemLevel, $"reinforcements {written}");
        }
        var revision = arena.Battle.Revision;
        CallOverload(arena, "BattleGame.setAlienItemLevel", 2, null, 1);
        CallOverload(arena, "BattleGame.setReinforcementsItemLevel", 2, null, 1);
        Assert.Equal(revision, arena.Battle.Revision);
        CallOverload(arena, "BattleGame.setAlienItemLevel", 2, arena.Battle, 0);
        Assert.True(arena.Battle.Revision > revision);
    }

    [Fact]
    public void ConcealingAUnitIsRefusedWhileAnotherFactionSeesItAndOtherwiseForgetsItEverywhere()
    {
        var arena = Make();
        var (soldier, alien) = (arena.Soldier, arena.Alien);
        Assert.True(soldier.HasVisibleUnit(alien));
        alien.TurnsSinceSpotted[(int)BattleFaction.Hostile] = 3;
        alien.TurnsLeftSpottedForSnipers[(int)BattleFaction.Hostile] = 2;
        alien.TurnsSinceSeenBy[(int)BattleFaction.Player] = 4;
        alien.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 5;
        var revision = arena.Battle.Revision;
        Assert.Equal(0, CallOverload(arena, "BattleGame.tryConcealUnit", 3, arena.Battle, alien, 1)[2].Scalar);
        Assert.Equal((3, 2, 4, revision), (alien.TurnsSinceSpotted[(int)BattleFaction.Hostile], alien.TurnsLeftSpottedForSnipers[(int)BattleFaction.Hostile], alien.TurnsSinceSeenBy[(int)BattleFaction.Player], arena.Battle.Revision));

        // Nobody sees it any more: every other faction loses track, its own keeps its count.
        foreach (var unit in arena.Battle.Units) unit.ClearVisibleUnits();
        Assert.Equal(1, CallOverload(arena, "BattleGame.tryConcealUnit", 3, arena.Battle, alien, 0)[2].Scalar);
        Assert.Equal((255, 0, 255, 5), (alien.TurnsSinceSpotted[(int)BattleFaction.Hostile], alien.TurnsLeftSpottedForSnipers[(int)BattleFaction.Hostile], alien.TurnsSinceSeenBy[(int)BattleFaction.Player], alien.TurnsSinceSeenBy[(int)BattleFaction.Hostile]));
        Assert.Equal(255, alien.TurnsSinceSeenBy[(int)BattleFaction.Neutral]);
        Assert.True(arena.Battle.Revision > revision);
        // A null game or unit answers 0.
        Assert.Equal(0, CallOverload(arena, "BattleGame.tryConcealUnit", 3, null, alien, 1)[2].Scalar);
        Assert.Equal(0, CallOverload(arena, "BattleGame.tryConcealUnit", 3, arena.Battle, null, 1)[2].Scalar);
    }

    [Fact]
    public void AFlashedMessageIsRaisedAsAnEventWithItsArgumentsAndAnOverloadOfEveryLength()
    {
        var arena = Make();
        arena.Battle.Events.Clear();
        for (var arguments = 0; arguments <= 4; arguments++)
        {
            var values = Enumerable.Range(1, arguments).Select(static index => (object?)(index * 10)).ToArray();
            CallOverload(arena, "BattleGame.flashMessage", 2 + arguments, arena.Battle, ["STR_KEY", .. values]);
            CallOverload(arena, "BattleGame.flashLongMessage", 2 + arguments, arena.Battle, ["STR_LONG", .. values]);
        }
        var flashed = arena.Battle.Events.Of<BattleMessageFlashed>();
        Assert.Equal(10, flashed.Count);
        for (var arguments = 0; arguments <= 4; arguments++)
        {
            var expected = Enumerable.Range(1, arguments).Select(static index => index * 10).ToArray();
            Assert.Equal(("STR_KEY", false), (flashed[2 * arguments].Message, flashed[2 * arguments].LongMessage));
            Assert.Equal(expected, flashed[2 * arguments].Arguments);
            Assert.Equal(("STR_LONG", true), (flashed[2 * arguments + 1].Message, flashed[2 * arguments + 1].LongMessage));
            Assert.Equal(expected, flashed[2 * arguments + 1].Arguments);
        }
        // A null game flashes nothing.
        CallOverload(arena, "BattleGame.flashMessage", 2, null, "STR_KEY");
        Assert.Equal(10, arena.Battle.Events.Of<BattleMessageFlashed>().Count);
    }

    // ---- the loops ----

    [Fact]
    public void TheUnitAndItemLoopsSkipWhatAScriptMustNotSee()
    {
        var arena = Make();
        var battle = arena.Battle;
        int Count(string source, Func<BattleUnit, bool> kept)
        {
            arena.Soldier.Morale = 0;
            Run(arena, source);
            Assert.Equal(battle.Units.Count(kept), arena.Soldier.Morale);
            return arena.Soldier.Morale;
        }
        const string All = "var int n; loop var u battle_game.getUnits.list; add n 1; end; unit.setMorale n;";
        static string ByFaction(BattleFaction faction) => $"var int n; loop var u battle_game.getUnits.byFaction.list {(int)faction}; add n 1; end; unit.setMorale n;";
        Assert.True(Count(All, static _ => true) >= 2);
        // A dead unit is skipped by both forms.
        arena.Alien.Status = BattleUnitStatus.Dead;
        Count(All, static unit => unit.Status != BattleUnitStatus.Dead);
        Assert.Equal(0, Count(ByFaction(BattleFaction.Hostile), static unit => unit.Faction == BattleFaction.Hostile && unit.Status != BattleUnitStatus.Dead));
        Count(ByFaction(BattleFaction.Player), static unit => unit.Faction == BattleFaction.Player && unit.Status != BattleUnitStatus.Dead);
        // So is a unit that is out of the game (and so are its items, which the item loop leaves out).
        arena.Alien.Status = BattleUnitStatus.Standing;
        var withAll = battle.Items.Count(item => !battle.OwnerIgnored(item));
        arena.Soldier.Status = BattleUnitStatus.IgnoreMe;
        var withoutSoldier = battle.Items.Count(item => !battle.OwnerIgnored(item));
        Assert.True(withoutSoldier < withAll, "the soldier carries items");
        Count(All, static unit => unit.Status != BattleUnitStatus.IgnoreMe);
        arena.Soldier.Morale = 0;
        Run(arena, "var int n; loop var i battle_game.getItems.list; add n 1; end; unit.setMorale n;");
        Assert.Equal(Math.Min(100, withoutSoldier), arena.Soldier.Morale);
        // Every unit out of the game: the loop never runs.
        foreach (var unit in battle.Units) unit.Status = BattleUnitStatus.IgnoreMe;
        arena.Soldier.Morale = 50;
        Run(arena, "var int n; loop var u battle_game.getUnits.list; add n 1; end; unit.setMorale n;");
        Assert.Equal(0, arena.Soldier.Morale);
    }

    [Fact]
    public void ALoopOfANullGameIsEmptyAndTheStepsAreTheReferences()
    {
        var arena = Make();
        var host = HostOf(arena);
        var list = Catalog.Bindings.First(static binding => binding.Name == "BattleGame.getUnits.list");
        Assert.True(BattleScriptBindings.TryGet("BattleGame.getUnits.init", out var init));
        Assert.True(BattleScriptBindings.TryGet("BattleGame.getUnits.list", out var step));
        var values = new ScriptRuntimeValue[4];
        values[0] = ScriptRuntimeValue.FromReference(null);
        values[1] = ScriptRuntimeValue.FromScalar(9);
        init(host, list, values);
        Assert.Equal((0, 0), (values[1].Scalar, values[2].Scalar));
        values[1] = ScriptRuntimeValue.FromScalar(9);
        values[3] = ScriptRuntimeValue.FromReference(arena.Soldier);
        step(host, list, values);
        Assert.Equal((0, 0), (values[1].Scalar, values[2].Scalar));
        Assert.Null(values[3].Reference);
        // The first step yields the first kept unit and moves to the next kept index; the counter stands at the size when none is left.
        arena.Battle.Units[0].Status = BattleUnitStatus.IgnoreMe;
        values = [ScriptRuntimeValue.FromReference(arena.Battle), default, default, default];
        init(host, list, values);
        Assert.Equal((1, arena.Battle.Units.Count), (values[1].Scalar, values[2].Scalar));
        step(host, list, values);
        Assert.Same(arena.Battle.Units[1], values[3].Reference);
        values[1] = ScriptRuntimeValue.FromScalar(arena.Battle.Units.Count);
        step(host, list, values);
        Assert.Null(values[3].Reference);
    }

    // ---- GeoscapeSoldier ----

    [Fact]
    public void TheSoldierStatWritersKeepTheirLimitsAndTheOthersAreTheCampaignsWrites()
    {
        var arena = Make();
        var soldier = HostOf(arena).Soldier(arena.Soldier)!;
        var stats = new (string Name, string Key)[]
        {
            ("Bravery", "bravery"), ("Firing", "firing"), ("Health", "health"), ("ManaPool", "mana"), ("Melee", "melee"), ("PsiSkill", "psiSkill"), ("PsiStrength", "psiStrength"),
            ("Reactions", "reactions"), ("Stamina", "stamina"), ("Strength", "strength"), ("Throwing", "throwing"), ("TimeUnits", "tu"),
        };
        foreach (var (name, key) in stats)
        {
            int Current() => PersonalOf(arena).CurrentStats.GetValueOrDefault(key);
            foreach (var (written, expected) in new[] { (30, 30), (0, 1), (-5, 1), (8000, 8000), (8001, 8000), (int.MaxValue, 8000), (int.MinValue, 1) })
            {
                Call(arena, "GeoscapeSoldier.Stats.set" + name, soldier, written);
                Assert.True(expected == Current(), $"set{name} {written}: {Current()}");
            }
            Call(arena, "GeoscapeSoldier.Stats.set" + name, soldier, 40);
            foreach (var (added, expected) in new[] { (5, 45), (-100, 1), (9000, 8000), (-9000, 1), (int.MaxValue, 8000), (int.MinValue, 1) })
            {
                Call(arena, "GeoscapeSoldier.Stats.set" + name, soldier, 40);
                Call(arena, "GeoscapeSoldier.Stats.add" + name, soldier, added);
                Assert.True(expected == Current(), $"add{name} {added}: {Current()}");
            }
            // The script's own pointer reads what it wrote.
            Assert.Equal(Current(), Read(arena, "GeoscapeSoldier.Stats.get" + name, soldier));
        }
        // The other counters are not below 0.
        foreach (var (name, read) in new (string, Func<SoldierPersonalState, float>)[]
                 {
                     ("setHealthMissing", static p => p.HealthMissing), ("setManaMissing", static p => p.ManaMissing), ("setWoundRecovery", static p => p.Recovery),
                 })
            foreach (var (written, expected) in new[] { (7, 7), (-3, 0), (0, 0) })
            {
                Call(arena, "GeoscapeSoldier." + name, soldier, written);
                Assert.True(expected == read(PersonalOf(arena)), $"{name} {written}");
            }
        // A null soldier writes nothing; a soldier without a campaign link writes nothing and does not throw.
        var revision = arena.Battle.Revision;
        Call(arena, "GeoscapeSoldier.Stats.setFiring", null, 12);
        Assert.Equal(revision, arena.Battle.Revision);
        var link = arena.Battle.CampaignLink;
        arena.Battle.CampaignLink = null;
        Call(arena, "GeoscapeSoldier.Stats.setFiring", soldier, 12);
        arena.Battle.CampaignLink = link;
        Assert.NotEqual(12, PersonalOf(arena).CurrentStats.GetValueOrDefault("firing"));
    }

    [Fact]
    public void AScriptsSoldierWritesReachTheCampaignAndTheScriptsPointerFollowsThem()
    {
        var arena = Make();
        Run(arena, "var ptre GeoscapeSoldier s; unit.getGeoscapeSoldier s; s.Stats.setFiring 61; s.setHealthMissing 9; s.Stats.addFiring 4; unit.setMorale 1; var int f; s.Stats.getFiring f; unit.setStun f;");
        var personal = PersonalOf(arena);
        Assert.Equal((65, 9f), (personal.CurrentStats["firing"], personal.HealthMissing));
        Assert.Equal(65, arena.Soldier.StunLevel);
    }

    [Fact]
    public void ASoldiersTagAndStatAreSavedRestoredAndReadBack()
    {
        var arena = Make();
        var soldier = HostOf(arena).Soldier(arena.Soldier)!;
        var tag = TagIndex(arena, "GeoscapeSoldier", "SOLDIER_OWN");
        Assert.Empty(PersonalOf(arena).ScriptValues);
        Call(arena, "GeoscapeSoldier.setTag", soldier, tag, 17);
        Call(arena, "GeoscapeSoldier.Stats.setReactions", soldier, 77);
        Assert.Equal(17, Read(arena, "GeoscapeSoldier.getTag", soldier, tag));
        Assert.Equal(17, Assert.Single(PersonalOf(arena).ScriptValues).Value);
        // A tag index no tag has writes nothing.
        Call(arena, "GeoscapeSoldier.setTag", soldier, 9999, 5);
        Assert.Single(PersonalOf(arena).ScriptValues);

        // The campaign's snapshot and the save file both carry the values; the loaded soldier's tag and stat are read back through a fresh host.
        var snapshot = arena.Campaign.Capture();
        var restored = CampaignState.Restore(snapshot, arena.Campaign.Content, new SplitMix64RandomSource(3), TerrainFiles(Terrain));
        var loadedBattle = Battle(restored);
        var loadedUnit = loadedBattle.Units.Single(unit => unit.Id == arena.Soldier.Id);
        var loaded = arena with { Campaign = restored, Battle = loadedBattle, Soldier = loadedUnit, Alien = loadedBattle.Units.Single(unit => unit.Id == arena.Alien.Id) };
        var loadedSoldier = HostOf(loaded).Soldier(loadedUnit)!;
        Assert.Equal(17, Read(loaded, "GeoscapeSoldier.getTag", loadedSoldier, tag));
        Assert.Equal(77, Read(loaded, "GeoscapeSoldier.Stats.getReactions", loadedSoldier));

        var text = Oxce.Savegames.Oxce.OxceSaveAdapter.EmitNewCampaign(snapshot);
        Assert.Contains("SOLDIER_OWN: 17", text);
        var options = new Oxce.Savegames.Oxce.OxceSaveLoadOptions(arena.Campaign.Identity.MasterId, arena.Campaign.Identity.ActiveMods.ToHashSet(StringComparer.Ordinal))
        {
            BattleTerrainFiles = TerrainFiles(Terrain),
        };
        var reloaded = Oxce.Savegames.Oxce.OxceSaveAdapter.Load(text, "soldier.sav", arena.Campaign.Content, new SplitMix64RandomSource(5), options).Campaign;
        var reloadedBattle = Battle(reloaded);
        var again = arena with { Campaign = reloaded, Battle = reloadedBattle, Soldier = reloadedBattle.Units.Single(unit => unit.Id == arena.Soldier.Id) };
        Assert.Equal(17, Read(again, "GeoscapeSoldier.getTag", HostOf(again).Soldier(again.Soldier)!, tag));
    }

    [Fact]
    public void ASoldiersSavedTagTheContentLacksIsDroppedOnLoad()
    {
        var arena = Make();
        var tag = TagIndex(arena, "GeoscapeSoldier", "SOLDIER_OWN");
        Call(arena, "GeoscapeSoldier.setTag", HostOf(arena).Soldier(arena.Soldier)!, tag, 17);
        var text = Oxce.Savegames.Oxce.OxceSaveAdapter.EmitNewCampaign(arena.Campaign.Capture());
        var edited = System.Text.RegularExpressions.Regex.Replace(text, @"^(\s*)SOLDIER_OWN: 17", "$1GONE_TAG: 3\n$1SOLDIER_OWN: 17", System.Text.RegularExpressions.RegexOptions.Multiline);
        Assert.Contains("GONE_TAG: 3", edited);
        var options = new Oxce.Savegames.Oxce.OxceSaveLoadOptions(arena.Campaign.Identity.MasterId, arena.Campaign.Identity.ActiveMods.ToHashSet(StringComparer.Ordinal))
        {
            BattleTerrainFiles = TerrainFiles(Terrain),
        };
        var reloaded = Oxce.Savegames.Oxce.OxceSaveAdapter.Load(edited, "soldier.sav", arena.Campaign.Content, new SplitMix64RandomSource(5), options).Campaign;
        var reloadedBattle = Battle(reloaded);
        var again = arena with { Campaign = reloaded, Battle = reloadedBattle, Soldier = reloadedBattle.Units.Single(unit => unit.Id == arena.Soldier.Id) };
        Assert.Equal(17, Read(again, "GeoscapeSoldier.getTag", HostOf(again).Soldier(again.Soldier)!, tag));
        Assert.Single(PersonalOf(again).ScriptValues);
    }

    [Fact]
    public void AFlashFromACompiledScriptReachesTheViewersOnceTheBriefingIsConfirmedAndDoesNotChangeTheBattle()
    {
        var arena = Make();
        arena.Battle.Events.Clear();
        arena.Battle.Phase = BattlePhase.Briefing;
        Run(arena, "battle_game.flashMessage \"STR_BRIEFING\" 7;");
        Assert.Empty(arena.Battle.Events.Of<BattleMessageFlashed>());
        arena.Battle.Phase = BattlePhase.InProgress;
        var revision = arena.Battle.Revision;
        Run(arena, "battle_game.flashMessage \"STR_KEY\" 7; battle_game.flashLongMessage \"STR_LONG\" 1 2;");
        var flashed = arena.Battle.Events.Of<BattleMessageFlashed>();
        Assert.Equal([("STR_KEY", false, 1), ("STR_LONG", true, 2)], flashed.Select(static message => (message.Message, message.LongMessage, message.Arguments.Count)).ToArray());
        Assert.Equal(7, Assert.Single(flashed[0].Arguments));
        Assert.Equal(revision, arena.Battle.Revision);
    }

    [Fact]
    public void ATrialCopyTakesSoldierAndCampaignWritesWithoutEffect()
    {
        var arena = Make();
        arena.Campaign.BattleTerrainFiles = TerrainFiles(Terrain);
        var battles = arena.Campaign.GetQuery<IBattleQuery>() as CampaignBattles ?? throw new InvalidOperationException("no battles");
        var trial = typeof(CampaignBattles).GetMethod("TrialRefusal", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var soldierTag = TagIndex(arena, "GeoscapeSoldier", "SOLDIER_OWN");
        var geoTag = TagIndex(arena, "GeoscapeGame", "GEO_TAG");
        var countryTag = TagIndex(arena, "Country", "COUNTRY_TAG");
        var ran = false;
        var run = new Func<BattleState, CampaignReason?>(scratch =>
        {
            ran = true;
            var copy = new Arena(arena.Campaign, scratch, scratch.Units.Single(unit => unit.Id == arena.Soldier.Id), arena.Alien, arena.Rules);
            var host = new BattleScriptHost(scratch, arena.Campaign.ScriptTags);
            scratch.ScriptHost = host;
            var soldier = host.Soldier(copy.Soldier)!;
            Call(copy, "GeoscapeSoldier.Stats.setFiring", soldier, 99);
            Call(copy, "GeoscapeSoldier.setTag", soldier, soldierTag, 5);
            Call(copy, "GeoscapeGame.setTag", scratch.CampaignLink!.Campaign, geoTag, 6);
            Call(copy, "Country.setTag", scratch.CampaignLink.Campaign!.CountryStates[0], countryTag, 7);
            // The content's table is the live battle's too, so the copy's mod and skill writes are dropped.
            Assert.True(arena.Rules.Skills.TryGet("SKILL_T", out var skillId));
            Call(copy, "RuleMod.setTag", arena.Rules, TagIndex(arena, "RuleMod", "MOD_TAG"), 9);
            Call(copy, "RuleSkill.setTag", arena.Rules.Skills[skillId].Value, TagIndex(arena, "RuleSkill", "RSKILL_TAG"), 9);
            // The copy's own values are written (a battle value is the copy's), the campaign's are not.
            Call(copy, "BattleGame.setTag", scratch, TagIndex(arena, "BattleGame", "GAME_TAG"), 8);
            Assert.Equal(8, Read(copy, "BattleGame.getTag", scratch, TagIndex(arena, "BattleGame", "GAME_TAG")));
            return null;
        });
        var firing = PersonalOf(arena).CurrentStats.GetValueOrDefault("firing");
        trial.Invoke(battles, [arena.Battle, run]);
        Assert.True(ran);
        Assert.Equal(firing, PersonalOf(arena).CurrentStats.GetValueOrDefault("firing"));
        Assert.Empty(PersonalOf(arena).ScriptValues);
        Assert.Equal(0, Read(arena, "GeoscapeGame.getTag", arena.Campaign, geoTag));
        Assert.Equal(0, Read(arena, "Country.getTag", arena.Campaign.CountryStates[0], countryTag));
        Assert.Equal(0, arena.Campaign.ScriptTags.ModValue("Tag.MOD_TAG"));
        Assert.Equal(0, Read(arena, "RuleSkill.getTag", arena.Rules.Skills[arena.Rules.Skills.TryGet("SKILL_T", out var skillRule) ? skillRule : default].Value, TagIndex(arena, "RuleSkill", "RSKILL_TAG")));
        Assert.Empty(arena.Battle.ScriptValues?.Capture() ?? []);
    }

    // ---- tags of the game, the countries and the rules ----

    [Fact]
    public void TheGameTheBattleTheCountryAndTheRulesTagsAreWrittenWhereTheyLive()
    {
        var arena = Make();
        var campaign = arena.Campaign;
        var host = HostOf(arena);
        var (gameTag, geoTag, countryTag, modTag, skillTag) = (TagIndex(arena, "BattleGame", "GAME_TAG"), TagIndex(arena, "GeoscapeGame", "GEO_TAG"), TagIndex(arena, "Country", "COUNTRY_TAG"),
            TagIndex(arena, "RuleMod", "MOD_TAG"), TagIndex(arena, "RuleSkill", "RSKILL_TAG"));
        Assert.True(arena.Rules.Skills.TryGet("SKILL_T", out var skillId));
        var skill = arena.Rules.Skills[skillId].Value;
        var country = campaign.CountryStates[0];

        Assert.Empty(arena.Battle.ScriptValues?.Capture() ?? []);
        Call(arena, "BattleGame.setTag", arena.Battle, gameTag, 3);
        Call(arena, "GeoscapeGame.setTag", campaign, geoTag, 4);
        Call(arena, "Country.setTag", country, countryTag, 5);
        Call(arena, "RuleMod.setTag", arena.Rules, modTag, 6);
        Call(arena, "RuleSkill.setTag", skill, skillTag, 7);
        Assert.Equal((3, 4, 5, 6, 7), (Read(arena, "BattleGame.getTag", arena.Battle, gameTag), Read(arena, "GeoscapeGame.getTag", campaign, geoTag),
            Read(arena, "Country.getTag", country, countryTag), Read(arena, "RuleMod.getTag", arena.Rules, modTag), Read(arena, "RuleSkill.getTag", skill, skillTag)));
        // The battle's, the game's and the country's values are saved; the mod's and the skill's live with the host's table (as the reference's Mod's do), so a load that
        // is given it and the next battle read them, and a table made afresh does not.
        var restored = CampaignState.Restore(campaign.Capture(), campaign.Content, new SplitMix64RandomSource(3), TerrainFiles(Terrain), scriptTags: campaign.ScriptTags);
        var loadedBattle = Battle(restored);
        var loaded = arena with { Campaign = restored, Battle = loadedBattle, Soldier = loadedBattle.Units.Single(unit => unit.Id == arena.Soldier.Id) };
        Assert.Equal(3, Read(loaded, "BattleGame.getTag", loadedBattle, gameTag));
        Assert.Equal(4, Read(loaded, "GeoscapeGame.getTag", restored, geoTag));
        Assert.Equal(5, Read(loaded, "Country.getTag", restored.CountryStates[0], countryTag));
        Assert.Equal(6, Read(loaded, "RuleMod.getTag", loaded.Rules, modTag));
        Assert.Equal(7, Read(loaded, "RuleSkill.getTag", skill, skillTag));
        Assert.Equal(0, new ScriptTagTable(campaign.Content).ModValue("Tag.MOD_TAG"));
        Assert.Same(campaign.ScriptTags, restored.ScriptTags);
        Assert.Equal(6, host.Tags!.ModValue("Tag.MOD_TAG"));
        // A tag index no tag has, and a null receiver, write nothing.
        var revision = arena.Battle.Revision;
        foreach (var (name, receiver) in new (string, object?)[] { ("BattleGame.setTag", arena.Battle), ("GeoscapeGame.setTag", campaign), ("Country.setTag", country), ("RuleMod.setTag", arena.Rules), ("RuleSkill.setTag", skill) })
            Call(arena, name, receiver, 9999, 1);
        foreach (var (name, tag) in new[] { ("BattleGame.setTag", gameTag), ("GeoscapeGame.setTag", geoTag), ("Country.setTag", countryTag), ("RuleMod.setTag", modTag), ("RuleSkill.setTag", skillTag) })
            Call(arena, name, null, tag, 1);
        Assert.Equal(revision, arena.Battle.Revision);
        Assert.Equal(3, Read(arena, "BattleGame.getTag", arena.Battle, gameTag));
    }

    [Fact]
    public void TwoHostsWithATableEachOverOneContentShareNoWrite()
    {
        // ADR 0055: the table is the host's. A host that restores the campaign with its own table, and one that is given none, start from the rules' values.
        var arena = Make();
        var content = arena.Campaign.Content;
        var modTag = TagIndex(arena, "RuleMod", "MOD_TAG");
        Call(arena, "RuleMod.setTag", arena.Rules, modTag, 6);
        var table = new ScriptTagTable(content);
        foreach (var given in new[] { table, null })
        {
            var other = CampaignState.Restore(arena.Campaign.Capture(), content, new SplitMix64RandomSource(3), TerrainFiles(Terrain), scriptTags: given);
            Assert.True(given is null ? !ReferenceEquals(other.ScriptTags, arena.Campaign.ScriptTags) : ReferenceEquals(other.ScriptTags, given));
            var hosted = arena with { Campaign = other, Battle = Battle(other) };
            Assert.Equal(0, Read(hosted, "RuleMod.getTag", hosted.Rules, modTag));
            Call(hosted, "RuleMod.setTag", hosted.Rules, modTag, 9);
            Assert.Equal((6, 9), (Read(arena, "RuleMod.getTag", arena.Rules, modTag), Read(hosted, "RuleMod.getTag", hosted.Rules, modTag)));
        }
        // The staged tick's shadow is of the same host.
        Assert.Same(arena.Campaign.ScriptTags, arena.Campaign.CreateShadow(withoutBattle: true).ScriptTags);
        // Rule objects are the content's own: a table of other content would answer for none of them.
        Assert.Throws<ArgumentException>(() => CampaignState.Restore(arena.Campaign.Capture(), content, new SplitMix64RandomSource(3), TerrainFiles(Terrain),
            scriptTags: new ScriptTagTable(Make().Campaign.Content)));
    }

    [Fact]
    public void AGeneratedAndARestoredBattlesScriptsUseTheCampaignsTable()
    {
        var arena = Flat(distance: 5, edit: static rules => rules + Tags.Replace("extended:\n",
            "extended:\n  scripts:\n    visibilityUnit:\n      - new: seen\n        offset: 1\n        code: |\n          return current_visibility visibility_mode;\n", StringComparison.Ordinal));
        Assert.Same(arena.Campaign.ScriptTags, arena.Battle.ScriptHost!.Tags);
        var restored = CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new SplitMix64RandomSource(3), TerrainFiles(Terrain), scriptTags: arena.Campaign.ScriptTags);
        Assert.Same(arena.Campaign.ScriptTags, Battle(restored).ScriptHost!.Tags);
    }

    // ---- RuleMod's offsets ----

    private static readonly (string Name, string Set, bool Sound)[] Offsets =
    [
        ("getSoundOffsetBattle", "BATTLE.CAT", true), ("getSoundOffsetGeo", "GEO.CAT", true), ("getSpriteOffsetBasebits", "BASEBITS.PCK", false),
        ("getSpriteOffsetBigobs", "BIGOBS.PCK", false), ("getSpriteOffsetFloorob", "FLOOROB.PCK", false), ("getSpriteOffsetHandob", "HANDOB.PCK", false),
        ("getSpriteOffsetHit", "HIT.PCK", false), ("getSpriteOffsetSmoke", "SMOKE.PCK", false),
    ];

    [Fact]
    public void AnIndexAtOrAboveTheSetsSharedCountMovesIntoTheNamedModsRange()
    {
        var builder = new ScriptTagCatalogBuilder();
        builder.SetRuleListNames(["base", "addon", "patch"]);
        var catalog = builder.Build();
        var offsets = new Dictionary<string, int> { ["base"] = 0, ["addon"] = 3000, ["patch"] = 5000 };
        var sounds = new Dictionary<string, int> { ["BATTLE.CAT"] = 10, ["GEO.CAT"] = 2 };
        var sprites = new Dictionary<string, int> { ["HIT.PCK"] = 4, ["SMOKE.PCK"] = 0 };
        int Offset(string set, bool sound, int index, int mod) => BattleScriptBindings.RuntimeIndex(catalog, sound ? sounds : sprites, offsets, set, index, mod);
        // A sound or sprite of the shared range stays, whatever mod is named.
        Assert.Equal((9, 3, -1), (Offset("BATTLE.CAT", true, 9, 1), Offset("HIT.PCK", false, 3, 2), Offset("SMOKE.PCK", false, -1, 2)));
        // At the shared count it moves by the named mod's offset: the load order's, not the count's.
        Assert.Equal((3010, 5004, 5000, 2), (Offset("BATTLE.CAT", true, 10, 1), Offset("HIT.PCK", false, 4, 2), Offset("SMOKE.PCK", false, 0, 2), Offset("GEO.CAT", true, 2, 0)));
        Assert.Equal((13, 3017), (Offset("GEO.CAT", true, 13, 0), Offset("GEO.CAT", true, 17, 1)));
        // A set with no shared count shares nothing; a value no mod has is added as it stands.
        Assert.Equal((7, 1005, 3), (Offset("NO_SUCH.SET", false, 7, 0), Offset("HIT.PCK", false, 5, 1000), Offset("HIT.PCK", false, 4, -1)));
    }

    [Fact]
    public void EachOffsetBindingMovesAnIndexOfItsOwnSetByTheNamedModsOffset()
    {
        var builder = new ScriptTagCatalogBuilder();
        builder.SetRuleListNames(["base", "addon"]);
        var catalog = builder.Build();
        var offsets = new Dictionary<string, int> { ["base"] = 0, ["addon"] = 3000 };
        // Every set has its own shared count, so an index that is shared in one set and not in the next tells a swapped name.
        var sounds = new Dictionary<string, int> { ["BATTLE.CAT"] = 10, ["GEO.CAT"] = 20 };
        var sprites = new Dictionary<string, int> { ["BASEBITS.PCK"] = 30, ["BIGOBS.PCK"] = 40, ["FLOOROB.PCK"] = 50, ["HANDOB.PCK"] = 60, ["HIT.PCK"] = 70, ["SMOKE.PCK"] = 80 };
        Assert.Equal(Offsets.Select(static offset => offset.Name).Order(), BattleScriptBindings.OffsetSets.Keys.Order());
        foreach (var (name, set, sound) in Offsets)
        {
            var shared = (sound ? sounds : sprites)[set];
            Assert.Equal(shared - 1, BattleScriptBindings.OffsetOf(name, catalog, sounds, sprites, offsets, shared - 1, 1));
            Assert.Equal(shared + 3000, BattleScriptBindings.OffsetOf(name, catalog, sounds, sprites, offsets, shared, 1));
            // The same index is shared in the sets whose count is above it.
            Assert.Equal(5, BattleScriptBindings.OffsetOf(name, catalog, sounds, sprites, offsets, 5, 1));
        }
        // A mod the content has no offset for adds its index, as a plain integer.
        Assert.Equal(11, BattleScriptBindings.RuntimeIndex(catalog, sounds, new Dictionary<string, int>(), "BATTLE.CAT", 10, 1));
    }

    [Fact]
    public void TheOffsetBindingsMoveAnIndexByTheModAndNeedTheRulesAndTheTags()
    {
        var arena = Make();
        foreach (var (name, _, _) in Offsets)
        {
            // The test content has one mod, whose offset is 0: its index changes nothing; a value no mod has is added as it stands.
            Assert.Equal(5000, Call(arena, "RuleMod." + name, arena.Rules, 5000, 0)[1].Scalar);
            Assert.Equal(6000, Call(arena, "RuleMod." + name, arena.Rules, 5000, 1000)[1].Scalar);
            Assert.Equal(4000, Call(arena, "RuleMod." + name, arena.Rules, 5000, -1000)[1].Scalar);
            // Null rules, and a host with no content tables, leave the index as it is.
            Assert.Equal(5000, Call(arena, "RuleMod." + name, null, 5000, 1000)[1].Scalar);
        }
        var bare = new BattleScriptHost(arena.Battle);
        var declaration = Catalog.Bindings.First(static binding => binding.Name == "RuleMod.getSoundOffsetBattle");
        Assert.True(BattleScriptBindings.TryGet(declaration.Name, out var handler));
        var values = new[] { ScriptRuntimeValue.FromReference(arena.Rules), ScriptRuntimeValue.FromScalar(5000), ScriptRuntimeValue.FromScalar(1000) };
        handler(bare, declaration, values);
        Assert.Equal(5000, values[1].Scalar);
    }

    // ---- coverage ----

    [Fact]
    public void EveryEditableBindingOfTheGameReceiversAndTheRandomDamageIsBound()
    {
        var owners = new[] { "BattleGame", "GeoscapeGame", "Country", "RandomState", "GeoscapeSoldier", "RuleMod", "RuleSkill" };
        var editable = Catalog.Bindings.Where(binding => binding.Parameters.Count > 0 && binding.Parameters[0].Type.IsEditableReference &&
            Catalog.TryGetType(binding.Parameters[0].Type.Id, out var owner) && owners.Contains(owner!.Name)).ToArray();
        Assert.NotEmpty(editable);
        var unbound = editable.Where(static binding => !BattleScriptBindings.IsBound(binding) && !ScriptCompiler.ReferenceUncallableBindings.Contains(binding.Name))
            .Select(static binding => binding.Name).Distinct().ToArray();
        // The battle screen's own reads are unbound (sprite parsers only); no write is.
        Assert.Empty(unbound);
        Assert.True(BattleScriptBindings.IsBound(Catalog.Bindings.First(static binding => binding.Name == "RuleDamageType.getRandomDamage")));
        foreach (var name in new[] { "BattleGame.randomChance", "BattleGame.randomRange", "BattleGame.setAlienItemLevel", "BattleGame.setReinforcementsItemLevel", "BattleGame.tryConcealUnit",
                     "BattleGame.flashMessage", "BattleGame.flashLongMessage", "BattleGame.getUnits.list", "BattleGame.getUnits.byFaction.list", "BattleGame.getItems.list", "GeoscapeGame.getRandomState",
                     "RandomState.randomChance", "RandomState.randomRange", "RandomState.randomRangeSymmetric", "GeoscapeSoldier.setTag", "RuleMod.setTag", "RuleSkill.setTag", "Country.setTag",
                     "GeoscapeGame.setTag", "BattleGame.setTag", "GeoscapeSoldier.setHealthMissing", "GeoscapeSoldier.setManaMissing", "GeoscapeSoldier.setWoundRecovery" })
            Assert.True(BattleScriptBindings.TryGet(name, out _), name);
        foreach (var (name, _, _) in Offsets) Assert.True(BattleScriptBindings.TryGet("RuleMod." + name, out _), name);
    }
}
