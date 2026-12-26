using System.Globalization;
using Oxce.Core.Random;
using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Scripting.Api;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Globals;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleSideFollower;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The presentation scripts over the client's model (ADR 0055, "Presentation scripts", Phase 8 branch 3 S12). Each program is the script of an armor or item of its own, run over the arena's units and items, and compared with the
/// same program over the live battle (<see cref="BattleLiveScripts"/>).
/// </summary>
public sealed class BattlePresentationScriptTests
{
    private const string Tags = "\nextended:\n  tags:\n    BattleGame: {GAME_TAG: int}\n    GeoscapeGame: {GEO_TAG: int}\n    BattleUnit: {UNIT_A: int, UNIT_B: int}\n    BattleItem: {ITEM_TAG: int}\n" +
        "    RuleArmor: {ARMOR_TAG: int}\n    RuleItem: {RITEM_TAG: int}\n    RuleMod: {MOD_TAG: int}\n    GeoscapeSoldier: {SOLDIER_TAG: int}\n    RuleSoldier: {RSOLDIER_TAG: int}\n";
    private const string Research = "research:\n  - name: RES_DONE\n    cost: 1\n  - name: RES_OPEN\n    cost: 1\n";

    private static string Block(IEnumerable<(string Owner, string Parser, string Code)> programs) => string.Concat(programs.Select(static program =>
        $"  - type: {program.Owner}\n" + (program.Parser.EndsWith("UnitSprite", StringComparison.Ordinal) ? "    corpseBattle: [CORPSE]\n    corpseGeo: CORPSE\n    loftempsSet: [0]\n" : "") + $"    scripts:\n      {program.Parser}: |\n        {program.Code}\n"));

    /// <summary>The arena with these programs, each the only one of a new armor or item, and what the mod adds besides.</summary>
    internal static Arena Scripted((string Owner, string Parser, string Code)[] programs, string more = "", string suit = "")
    {
        var arena = Duel(gun: "tags: {RITEM_TAG: 31}", soldierExtra: "    tags: {ARMOR_TAG: 21}\n" + suit + Block(programs.Where(static program => program.Parser.EndsWith("UnitSprite", StringComparison.Ordinal))),
            more: rules => (Block(programs.Where(static program => !program.Parser.EndsWith("UnitSprite", StringComparison.Ordinal))) is { Length: > 0 } items
                ? BattleTestSupport.Replaced(rules, "  - type: CLIP\n", items + "  - type: CLIP\n") : rules) + Tags + more + Research);
        return Shared(arena);
    }

    internal static (BattleSceneScripts Scripts, BattlePresentationModel Model, List<string> Warnings, BattlePresentationScripts Content) Over(Arena arena, BattleFaction side = BattleFaction.Player)
    {
        var warnings = new List<string>();
        var content = new BattlePresentationScripts(arena.Campaign.ScriptTags, warnings.Add);
        var viewer = new BattleViewer(side);
        var battle = arena.Battle;
        var model = new BattlePresentationModel(viewer, battle.Overview(viewer), Enumerable.Range(0, battle.Height).Select(level => battle.LevelView(viewer, level)!), battle.ItemViews(viewer), battle.DarkTerrain(viewer),
            battle.ScriptValuesView(viewer));
        return ((BattleSceneScripts)content.Over(model), model, warnings, content);
    }

    private static void SetTag(Arena arena, Action<ScriptValueState> give, string type, string tag, int value)
    {
        var tags = arena.Campaign.Content.Tags;
        var values = new ScriptValueState(tags, tags.Types.Single(candidate => candidate.Name == type).Id);
        values.Set("Tag." + tag, value);
        give(values);
    }

    private static readonly Dictionary<string, (string Unit, string Item)> Preludes = new()
    {
        ["BattleUnit"] = ("var ptr BattleUnit o; set o unit;", "var ptr BattleUnit o; item.getOwner o;"),
        ["BattleItem"] = ("var ptr BattleItem o; unit.getRightHandWeapon o;", "var ptr BattleItem o; set o item;"),
        ["BattleGame"] = ("var ptr BattleGame o; set o battle_game;", "var ptr BattleGame o; set o battle_game;"),
        ["GeoscapeGame"] = ("var ptr GeoscapeGame o; battle_game.getGeoscapeGame o;", "var ptr GeoscapeGame o; battle_game.getGeoscapeGame o;"),
        ["GeoscapeSoldier"] = ("var ptr GeoscapeSoldier o; unit.getGeoscapeSoldier o;", ""),
        ["Time"] = ("var ptr GeoscapeGame g; var ptr Time o; battle_game.getGeoscapeGame g; g.getTime o;", ""),
        ["Tile"] = ("var ptr Tile o; battle_game.getTile o 10 10 0;", ""),
    };

    /// <summary>The getters with arguments, by the text after the result; a second form has the argument in a register.</summary>
    private static readonly Dictionary<string, string[]> WithArguments = new()
    {
        ["BattleUnit.getArmor"] = ["2", "n"],
        ["BattleUnit.getArmorMax"] = ["2", "n"],
        ["BattleUnit.getFatalwounds"] = ["1", "n"],
        ["BattleUnit.getFatalwoundsMax"] = ["1", "n"],
        ["BattleUnit.getMaxViewDistance"] = ["20 5 1"],
        ["BattleUnit.getTag"] = ["Tag.UNIT_A", "Tag.ARMOR_TAG", "t"],
        ["BattleItem.getTag"] = ["Tag.ITEM_TAG", "Tag.RITEM_TAG"],
        ["BattleGame.getTag"] = ["Tag.GAME_TAG"],
        ["GeoscapeGame.getTag"] = ["Tag.GEO_TAG"],
        ["GeoscapeSoldier.getTag"] = ["Tag.SOLDIER_TAG", "Tag.RSOLDIER_TAG"],
        ["Tile.getDistanceTile"] = ["far"],
        ["Tile.getDistanceVoxel"] = ["far"],
        ["BattleItem.getAmmoForSlot"] = ["0", "n"],
        ["BattleItem.getAmmoForAction"] = ["7", "n"],
        ["BattleUnit.getSpecialItem"] = ["0"],
    };

    /// <summary>What the client does not know, so that a program that calls it is not run; no program of the private mods does.</summary>
    private static readonly string[] NotKnown =
    [
        "BattleItem.getActionCost.getTimeUnits", "BattleItem.getMoveToCost", "BattleUnit.getMaxViewDistanceAtDark", "BattleUnit.getMaxViewDistanceAtDay", "Tile.getFloorSpecialTileType", "Tile.getObjectSpecialTileType",
        "BattleUnit.getInventoryItem", "BattleUnit.getInventoryItem.list", "BattleUnit.getSpecialItem.list", "BattleUnit.reduceByBravery", "BattleUnit.reduceByResistance",
        "Country.getCurrentActivityAlien", "Country.getCurrentActivityXcom", "Country.getCurrentFunding", "Country.getPact", "Country.getRuleCountry", "Country.getTag", "GeoscapeGame.getCountries.list",
    ];

    [Fact]
    public void EveryGetterAnswersFromTheViewsWhatItDoesOverTheBattle()
    {
        var catalog = ReferenceScriptApiCatalog.Instance;
        string TypeOf(ScriptBindingDeclaration binding, int parameter) => catalog.Types.FirstOrDefault(type => type.Id == binding.Parameters[parameter].Type.Id)?.Name ?? "int";
        var programs = new List<(string Owner, string Parser, string Code)>();
        var names = new Dictionary<string, string>();
        var ofItems = BattleScriptBindings.Reachable(catalog, "recolorItemSprite").Select(static binding => binding.Name).ToHashSet();
        var left = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var binding in BattleScriptBindings.Reachable(catalog, "recolorUnitSprite").Where(static binding => !binding.Name.StartsWith("Rule", StringComparison.Ordinal)))
        {
            var type = binding.Name.Split('.')[0];
            if (!Preludes.TryGetValue(type, out var prelude) || binding.Name is "BattleUnit.getRecolor" or "BattleUnit.getPosition" or "Tile.getPosition" || NotKnown.Contains(binding.Name) || binding.Parameters.Count > 2 && !WithArguments.ContainsKey(binding.Name))
            {
                left.Add(binding.Name);
                continue;
            }
            var result = TypeOf(binding, 1);
            var tag = binding.Parameters.Count == 3 ? TypeOf(binding, 2) : "";
            foreach (var argument in WithArguments.GetValueOrDefault(binding.Name, [""]))
            {
                if (tag.EndsWith(".Tag", StringComparison.Ordinal) && argument.StartsWith("Tag.", StringComparison.Ordinal) &&
                    arenaTagOwner(argument) != tag) continue;
                if (argument == "t" && tag != "BattleUnit.Tag") continue;
                var call = $"o.{binding.Name[(type.Length + 1)..]} r {argument};".Replace(" ;", ";", StringComparison.Ordinal);
                // An object that a getter names shows by what it says of itself.
                var asked = result switch
                {
                    "BattleUnit" or "BattleItem" or "GeoscapeSoldier" => $"var ptr {result} p; {call.Replace(" r", " p", StringComparison.Ordinal)} set new_pixel 199; if neq p null; p.getId new_pixel; add new_pixel 20; end;",
                    "RuleArmor" or "RuleItem" or "RuleSoldier" or "RuleUnit" or "RuleInventory" or "GeoscapeGame" or "Time" or "Tile" => $"var ptr {result} p; {call.Replace(" r", " p", StringComparison.Ordinal)} set new_pixel 199; if neq p null; set new_pixel 8; end;",
                    _ => $"var int r; {call} set new_pixel r;",
                };
                var more = argument switch { "n" => "var int n 2; ", "t" => "var BattleUnit.Tag t; set t Tag.UNIT_B; ", "far" => "var ptr Tile far; battle_game.getTile far 13 14 0; ", _ => "" };
                var owner = "S" + programs.Count.ToString(CultureInfo.InvariantCulture);
                programs.Add((owner, "recolorUnitSprite", Code(prelude.Unit)));
                names[owner] = $"{binding.Name} {argument}".Trim();
                if (prelude.Item.Length == 0 || argument is "far" or "t" || !ofItems.Contains(binding.Name)) continue;
                programs.Add(("I" + owner, "recolorItemSprite", Code(prelude.Item)));
                names["I" + owner] = "item: " + names[owner];

                // The declarations come before the statements.
                string Code(string start) => string.Join(' ', $"{start} {more}{asked} return new_pixel;".Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .OrderBy(static statement => !statement.StartsWith("var ", StringComparison.Ordinal)).Select(static statement => statement + ";"));
            }
        }
        Assert.Equal("", string.Join(' ', NotKnown.Except(left)));
        // The others are in the programs of these tests: what the private battles compare too.
        Assert.Equal("BattleGame.getTile BattleUnit.getPosition BattleUnit.getRecolor GeoscapeGame.isResearched Position.addX Position.addY Position.addZ Position.getX Position.getY Position.getZ Position.setX Position.setY " +
            "Position.setZ Tile.getPosition add add_burn_shade mul muldiv set sub", string.Join(' ', left.Except(NotKnown)));
        programs.Add(("PLACE", "recolorUnitSprite", "var ptr Tile t; var Position p; var Position q; var int r; unit.getPosition p; battle_game.getTile t 13 14 0; t.getPosition q; add p q; p.addX 3; p.addY 5; p.addZ 1; mul p 2; sub p q; muldiv p 3 2; " +
            "p.getX new_pixel; p.getY r; add new_pixel r; p.getZ r; add new_pixel r; set q 4 6 8; q.setX 5; q.setY 7; q.setZ 9; mul p q; p.getZ r; add new_pixel r; return new_pixel;"));
        programs.Add(("RECOLOR", "recolorUnitSprite", "set new_pixel 34; unit.getRecolor new_pixel; return new_pixel;"));
        (names["PLACE"], names["RECOLOR"]) = ("places", "recolours");

        var arena = Scripted([.. programs]);
        var battle = arena.Battle;
        var (_, gun, clip) = Shot(arena);
        SetTag(arena, values => arena.Soldier.ScriptValues = values, "BattleUnit", "UNIT_A", 11);
        arena.Soldier.ScriptValues!.Set("Tag.UNIT_B", 12);
        SetTag(arena, values => arena.Alien.ScriptValues = values, "BattleUnit", "UNIT_A", 13);
        SetTag(arena, values => gun.ScriptValues = values, "BattleItem", "ITEM_TAG", 14);
        SetTag(arena, values => battle.ScriptValues = values, "BattleGame", "GAME_TAG", 15);
        (arena.Soldier.Kneeled, arena.Soldier.Fire, arena.Soldier.StunLevel, arena.Soldier.Morale, arena.Soldier.DirectionTurret) = (true, 3, 5, 44, 5);
        arena.Soldier.SetFatalWounds(BattleUnit.BodyPartTorso, 2);
        (gun.FuseTimer, gun.HealQuantity, gun.PainKillerQuantity, gun.StimulantQuantity, gun.PreviousOwnerUnitId) = (4, 5, 6, 8, arena.Alien.Id);
        (battle.AlienItemLevel, battle.ReinforcementsItemLevel, battle.Depth) = (2, 3, 1);
        (arena.Soldier.Rank, arena.Soldier.RankIntUnified, arena.Soldier.Aggression, arena.Soldier.Floating) = (2, 3, 4, true);
        arena.Soldier.Stats = new BattleUnitStats(51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62);
        arena.Soldier.Experience = new BattleUnitStats(0, 0, 0, 1, 2, 3, 4, 5, 6, 8, 9, 10);
        arena.Soldier.SetCurrentArmor(2, 17);
        arena.Soldier.SetFatalWounds(2, 4);
        battle.GlobalShade = 11;
        arena.Relight();
        battle.Field.SetFire(arena.Tile(10, 10), 3);
        battle.Field.SetSmoke(arena.Tile(10, 10), 6);
        var (scripts, model, warnings, content) = Over(arena);
        Assert.Empty(warnings);
        var live = new BattleLiveScripts(battle, content);
        var telling = new HashSet<string>();
        foreach (var (owner, parser, _) in programs)
            foreach (var drawn in parser == "recolorUnitSprite" ? new object[] { arena.Soldier, arena.Alien } : [gun, clip])
            {
                model.Screen = new BattleScreenState(5);
                var expected = live.Run(parser, owner, drawn, 200, 78, 0, 5, 0);
                var actual = drawn is BattleUnit unit ? scripts.UnitColors(owner, unit.Id, 0, 5, 0, 0)[200, 78] : scripts.ItemColors(owner, ((BattleItem)drawn).Id, ((BattleItem)drawn).ItemType, 0, 5, 0)[200, 78];
                Assert.True((expected == 0 ? 78 : (byte)expected) == actual, $"{names[owner]} for {(drawn as BattleUnit)?.Faction}: the battle {expected}, the views {actual}");
                if (expected is not (0 or 199)) telling.Add(names[owner]);
            }
        Assert.True(telling.Count > 200, $"Only {telling.Count} getters had something to say.");
        Assert.Empty(new HashSet<string> { "BattleUnit.getTag t", "BattleUnit.getArmor n", "BattleUnit.getGeoscapeSoldier", "BattleItem.getAmmoItem", "item: BattleItem.getOwner", "item: BattleUnit.getTag Tag.UNIT_A", "BattleItem.getTag Tag.RITEM_TAG", "BattleGame.getTag Tag.GAME_TAG", "Tile.getUnit", "Tile.getSmoke",
            "BattleUnit.getRightHandWeapon", "BattleUnit.getArmor 2", "BattleUnit.getFatalwounds n", "BattleItem.getHealQuantity", "BattleItem.getPreviousOwner", "BattleItem.getAmmoForSlot 0", "BattleUnit.Exp.getFiring",
            "BattleUnit.Stats.getPsiSkill", "BattleGame.getAlienItemLevel", "GeoscapeSoldier.getId", "BattleUnit.getTileShade", "places", "recolours" }.Except(telling));

        static string arenaTagOwner(string tag) => Tags.Split('\n').First(line => line.Contains(tag[4..], StringComparison.Ordinal)).Trim().Split(':')[0] + ".Tag";
    }

    [Fact]
    public void AProgramThatAsksWhatTheClientDoesNotKnowIsNamedAndItsDefaultRuns()
    {
        const string Bad = "var ptr RuleResearch topic; var ptr RuleArmor armor; var ptr GeoscapeGame game; var int r; battle_game.getGeoscapeGame game; ";
        var arena = Scripted(
        [
            ("SPECIAL", "selectUnitSprite", "var ptr Tile t; battle_game.getTile t 1 1 0; t.getFloorSpecialTileType sprite_index; return sprite_index;"),
            ("TOPIC", "selectUnitSprite", Bad + "unit.getRuleArmor armor; armor.getRequiredResearch topic; game.isResearched r topic; return r;"),
            ("KNOWN", "selectUnitSprite", Bad + "rules.getRuleResearch topic \"RES_DONE\"; game.isResearched r topic; add r 40; return r;"),
        ], more: "  scripts:\n    selectUnitSprite:\n      - new: first\n        offset: -1\n        code: |\n          add sprite_index 1000; return sprite_index;\n      - new: second\n        offset: 1\n        code: |\n" +
            "          var int r; unit.reduceByBravery r; return r;\n      - new: third\n        offset: 2\n        code: |\n          mul sprite_index 2; return sprite_index;\n");
        var (scripts, _, warnings, content) = Over(arena);
        Assert.Equal(3, warnings.Count);
        Assert.Contains(warnings, static text => text.Contains("selectUnitSprite script of SPECIAL", StringComparison.Ordinal) && text.Contains("Tile.getFloorSpecialTileType", StringComparison.Ordinal));
        Assert.Contains(warnings, static text => text.Contains("script of TOPIC", StringComparison.Ordinal) && text.Contains("RuleArmor.getRequiredResearch", StringComparison.Ordinal));
        Assert.Contains(warnings, static text => text.Contains("'second'", StringComparison.Ordinal) && text.Contains("BattleUnit.reduceByBravery", StringComparison.Ordinal));
        Assert.Equal(["RES_DONE"], content.Fields.Topics);
        // The other events run around the default: (20 + 1000 + 3) * 2.
        Assert.Equal(2046, scripts.UnitSprite("SPECIAL", arena.Soldier.Id, 20, 3, 0, 0, 0));
        Assert.Equal(80, scripts.UnitSprite("KNOWN", arena.Soldier.Id, 20, 3, 0, 0, 0));
        // A unit that the viewer is not shown has no script.
        Assert.Equal(23, scripts.UnitSprite(99999, 20, 3, 0, 0, 0));
    }

    [Fact]
    public void AProgramThatFailsIsReplacedByItsDefaultOnce()
    {
        const string Loop = "loop var i 100000000; add new_pixel 1; end; return new_pixel;";
        var arena = Scripted([("ENDLESS", "recolorUnitSprite", "if eq old_pixel 300; return 1; end; " + Loop), ("DIVIDES", "selectUnitSprite", "set sprite_index 50; div sprite_index 0; set sprite_index 60; return sprite_index;")]);
        var (scripts, _, warnings, content) = Over(arena);
        // The default: the shade alone.
        Assert.Equal(0x23, scripts.UnitColors("ENDLESS", arena.Alien.Id, 0, 0, 3, 0)[0x20, 9]);
        Assert.Equal(0x24, scripts.UnitColors("ENDLESS", arena.Alien.Id, 1, 0, 3, 0)[0x21, 9]);
        Assert.Contains("recolorUnitSprite script of ENDLESS failed", Assert.Single(warnings), StringComparison.Ordinal);
        // Another scene over the content knows it already.
        var (again, _, _, _) = Over(arena);
        Assert.Null(content.ProgramOf("recolorUnitSprite", "ENDLESS"));
        // An invalid operation ends the program as in the reference, and is no failure.
        Assert.Equal(50, again.UnitSprite("DIVIDES", arena.Soldier.Id, 1, 1, 0, 0, 0));
    }

    /// <summary>The reference runs each program of a chain on its own (<c>ScriptWorker::execute</c>): one that fails takes no other with it, and an event's failure is the event's, not that of the armor it ran for.</summary>
    [Fact]
    public void AnEventThatFailsIsNamedOnceAndTheOtherProgramsStay()
    {
        const string Forever = "loop var i 100000000; add sprite_index 1; end; return sprite_index;";
        const string ForeverPixel = "loop var i 100000000; add new_pixel 1; end; return new_pixel;";
        var arena = Scripted(
        [
            ("ONE", "selectUnitSprite", "add sprite_index 5; return sprite_index;"), ("TWO", "selectUnitSprite", "add sprite_index 7; return sprite_index;"), ("HANGS", "selectUnitSprite", Forever),
            ("PAINT", "recolorUnitSprite", "add new_pixel 1; return new_pixel;"),
        ], more: "  scripts:\n    selectUnitSprite:\n      - new: early\n        offset: -2\n        code: |\n          add sprite_index 100; return sprite_index;\n      - new: hangs\n        offset: -1\n        code: |\n          " + Forever +
            "\n      - new: late\n        offset: 1.5\n        code: |\n          mul sprite_index 2; return sprite_index;\n      - new: later\n        offset: 2\n        code: |\n          " + Forever +
            "\n    recolorUnitSprite:\n      - new: never\n        offset: 1\n        code: |\n          " + ForeverPixel + "\n      - new: over\n        offset: 2\n        code: |\n          add new_pixel old_pixel; return new_pixel;\n");
        var (scripts, model, warnings, content) = Over(arena);
        var other = (BattleSceneScripts)content.Over(model);
        var id = arena.Soldier.Id;
        Assert.Equal((20 + 100 + 5) * 2, scripts.UnitSprite("ONE", id, 20, 3, 0, 0, 0));
        Assert.Equal(2, warnings.Count);
        Assert.Contains("global selectUnitSprite script 'hangs' at offset ", warnings[0], StringComparison.Ordinal);
        Assert.Contains("global selectUnitSprite script 'later' at offset ", warnings[1], StringComparison.Ordinal);
        // Neither another armor nor another scene runs into them again.
        Assert.Equal((20 + 100 + 7) * 2, scripts.UnitSprite("TWO", id, 20, 3, 0, 0, 0));
        Assert.Equal((20 + 100 + 5) * 2, other.UnitSprite("ONE", id, 20, 3, 0, 0, 0));
        Assert.Equal(2, warnings.Count);
        // An owner's program that fails has its default between the events that are left.
        Assert.Equal((20 + 100 + 3) * 2, scripts.UnitSprite("HANGS", id, 20, 3, 0, 0, 0));
        Assert.Equal((20 + 100 + 3) * 2, other.UnitSprite("HANGS", id, 20, 3, 0, 0, 0));
        Assert.Contains("selectUnitSprite script of HANGS failed", warnings[2], StringComparison.Ordinal);
        Assert.Equal(3, warnings.Count);
        // What is left of a colour's programs still tells the pixels under the sprite apart.
        var colors = scripts.UnitColors("PAINT", id, 0, 0, 0, 0);
        Assert.Equal((16, 26, 16), ((int)colors[5, 10], (int)colors[5, 20], (int)colors[5, 10]));
        Assert.Contains("'never'", warnings[3], StringComparison.Ordinal);
        Assert.Equal(4, warnings.Count);
    }

    /// <summary>A failure takes the program's colours from every unit's table, not only from that of the unit it failed for.</summary>
    [Fact]
    public void AFailedProgramsColoursAreForgottenForAllUnits()
    {
        var arena = Scripted([("SOMETIMES", "recolorUnitSprite", "unit.getRecolor new_pixel; if eq new_pixel 33; loop var i 100000000; add new_pixel 1; end; end; return 99;")]);
        var (scripts, _, warnings, _) = Over(arena);
        Assert.Equal(99, scripts.UnitColors("SOMETIMES", arena.Soldier.Id, 0, 0, 3, 0)[0x20, 9]);
        Assert.Equal(0x24, scripts.UnitColors("SOMETIMES", arena.Alien.Id, 0, 0, 3, 0)[0x21, 9]);
        Assert.Single(warnings);
        Assert.Equal(0x23, scripts.UnitColors("SOMETIMES", arena.Soldier.Id, 0, 0, 3, 0)[0x20, 9]);
    }

    /// <summary>A handler that throws (a rule that is missing, a scene that has no answer) is a failure of the program, not of the frame.</summary>
    [Fact]
    public void AHandlerThatThrowsFailsItsProgramAlone()
    {
        var arena = Scripted([("ASKS", "selectUnitSprite", "var int r; battle_game.getTurn r; add sprite_index r; return sprite_index;"), ("FINE", "selectUnitSprite", "add sprite_index 9; return sprite_index;")]);
        var (_, model, warnings, content) = Over(arena);
        var scene = System.Reflection.DispatchProxy.Create<IBattleScriptScene, SceneWithoutTurn>();
        ((SceneWithoutTurn)(object)scene).Scene = model;
        var scripts = (BattleSceneScripts)content.Over(scene);
        Assert.Equal(23, scripts.UnitSprite("ASKS", arena.Soldier.Id, 20, 3, 0, 0, 0));
        Assert.Equal(29, scripts.UnitSprite("FINE", arena.Soldier.Id, 20, 3, 0, 0, 0));
        Assert.EndsWith("selectUnitSprite script of ASKS failed and is replaced by its default: No turn.", Assert.Single(warnings), StringComparison.Ordinal);
        Assert.Equal(23, scripts.UnitSprite("ASKS", arena.Soldier.Id, 20, 3, 0, 0, 0));
        Assert.Single(warnings);
    }

    /// <summary><c>isStandingScript</c>: the status is <c>STATUS_STANDING</c> alone, so neither a panic that waits for its turn nor any motion stands.</summary>
    [Fact]
    public void AUnitThatPanicsOrTurnsDoesNotStand()
    {
        const string Code = "var int r; unit.isStanding r; add r 40; return r;";
        var arena = Scripted([("STANDS", "recolorUnitSprite", Code), ("BODY", "recolorItemSprite", "var int r; var ptr BattleUnit u; item.getBattleUnit u; u.isStanding r; add r 40; return r;")]);
        var alien = arena.Alien;
        arena.See();
        foreach (var status in new[] { BattleUnitStatus.Panicking, BattleUnitStatus.Berserk, BattleUnitStatus.Collapsing, BattleUnitStatus.Standing })
        {
            // It is told when the answer changes; the follower compares the client's model with the next view.
            var stood = alien.StandsOrActs;
            Assert.Equal(stood == (status == BattleUnitStatus.Standing) ? 0 : 1, Follow(arena, _ => alien.Status = status).OfType<BattleScriptValuesChanged>().Count(static values => values.Side == BattleFaction.Player));
            var (scripts, model, _, content) = Over(arena);
            var expected = new BattleLiveScripts(arena.Battle, content).Run("recolorUnitSprite", "STANDS", alien, 5, 0, 0, 0, 0);
            Assert.Equal(status == BattleUnitStatus.Standing ? 41 : 40, expected);
            Assert.Equal(expected, scripts.UnitColors("STANDS", alien.Id, 0, 0, 0, 0)[5, 0]);
            foreach (var motion in Enum.GetValues<BattleMotion>())
            {
                model.SetMotion(alien.Id, new BattleUnitMotion(motion));
                Assert.Equal(motion == BattleMotion.None ? expected : 40, scripts.UnitColors("STANDS", alien.Id, 0, 0, 0, 0)[5, 0]);
            }
        }
        // An action's status between two events is the client's to show: the host tells nothing of it.
        Assert.DoesNotContain(Follow(arena, _ => alien.Status = BattleUnitStatus.Walking), static raised => raised is BattleScriptValuesChanged);
        alien.Status = BattleUnitStatus.Standing;
        Follow(arena, battle =>
        {
            alien.Health = 0;
            battle.CheckForCasualties(null, default);
        });
        var body = arena.Battle.Items.First(item => item.CorpseUnitId == alien.Id);
        Assert.Equal(40, Over(arena).Scripts.ItemColors("BODY", body.Id, body.ItemType, 0, 0, 0)[5, 0]);
    }

    /// <summary>A table over destinations has a page for each that was met, and one that starts anew takes the old pages again.</summary>
    [Fact]
    public void ATableOfColoursHoldsOnlyThePagesItNeeds()
    {
        var arena = Scripted([("OVER", "recolorUnitSprite", "add new_pixel old_pixel; add new_pixel anim_frame; return new_pixel;")]);
        var (scripts, _, _, _) = Over(arena);
        for (var frame = 0; frame < 8; frame++)
            foreach (var unit in new[] { arena.Soldier.Id, arena.Alien.Id })
            {
                var colors = scripts.UnitColors("OVER", unit, 0, frame, 0, 0);
                for (var source = 1; source < 50; source++)
                    foreach (var destination in new byte[] { 10, 20, 100 }) Assert.Equal(source + destination + frame, colors[(byte)source, destination]);
            }
        // Three pages of the destinations and the one that says which colours have them, for both units, as the script looks at neither.
        Assert.Equal(4, scripts.ColorPages.Made);
    }

    /// <summary>
    /// A colour that is kept is the one that its program would give now, whatever of the frame, the pixel under it and neither the program mixes, on its own and between two events: random programs over random frames, shades, parts,
    /// burns and pixels, each asked for again and again, against the same programs run anew for every pixel.
    /// </summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void AKeptColourIsTheOneThatItsProgramGivesNow(ulong seed, bool events)
    {
        var random = new SplitMix64RandomSource(seed);
        var programs = Enumerable.Range(0, 40).Select(number => ($"MIX{number}", "recolorUnitSprite", Program())).ToArray();
        var arena = Scripted(programs, more: !events ? "" : $"  scripts:\n    recolorUnitSprite:\n      - new: before\n        offset: -1\n        code: |\n          {Program()}\n      - new: after\n        offset: 1\n        code: |\n          {Program()}\n");
        var (scripts, _, warnings, content) = Over(arena);
        var live = new BattleLiveScripts(arena.Battle, content);
        var (id, kept, changed) = (arena.Soldier.Id, new Dictionary<(int, int, int, int, int, int), int>(), 0);
        // Few values of each, so that most colours are met more than once; the frame goes on as an animation's does.
        for (var frame = 0; frame < 12; frame++)
            foreach (var (owner, _, _) in programs)
                for (var draw = 0; draw < 4; draw++)
                {
                    var (shade, part, burn) = (Pick(3) * 5, Pick(2), Pick(2) * 6);
                    var colors = scripts.UnitColors(owner, id, part, frame % 8, shade, burn);
                    for (var pixel = 0; pixel < 24; pixel++)
                    {
                        var (source, under) = (1 + Pick(6) * 41, Pick(4) * 50);
                        var expected = live.Run("recolorUnitSprite", owner, arena.Soldier, source, under, part, frame % 8, shade, burn);
                        var color = colors[(byte)source, (byte)under];
                        Assert.True(color == (expected == 0 ? under : (byte)expected), $"{owner}, frame {frame % 8}, shade {shade}, part {part}, burn {burn}: pixel {source} over {under} is {color}, not {expected}: {programs.Single(program => program.Item1 == owner).Item3}");
                        var key = (Array.FindIndex(programs, program => program.Item1 == owner), shade, part, burn, source, under);
                        if (kept.TryGetValue(key, out var before) && before != expected) changed++;
                        kept[key] = expected;
                    }
                }
        Assert.Empty(warnings);
        // The programs do look at the frame.
        Assert.True(changed > 1000, $"{changed} colours changed with the frame");

        int Pick(int count) => random.NextExclusive(count);

        string Value() => Pick(9) switch { 0 => "anim_frame", 1 => "old_pixel", 2 => "shade", 3 => "blit_part", 4 => "burn", 5 => "new_pixel", 6 => "a", 7 => "b", _ => (Pick(9) + 1).ToString(CultureInfo.InvariantCulture) };

        string Register() => Pick(4) switch { 0 => "a", 1 => "b", _ => "new_pixel" };

        string Condition(int depth) => depth > 0 && Pick(3) == 0 ? $"{(Pick(2) == 0 ? "and" : "or")} {Condition(0)} {Condition(0)}" : $"{(Pick(4) switch { 0 => "eq", 1 => "neq", 2 => "lt", _ => "ge" })} {Value()} {Value()}";

        string Statement(int depth) => Pick(depth > 0 ? 14 : 11) switch
        {
            0 or 1 or 2 => $"add {Register()} {Value()};",
            3 => $"set {Register()} {Value()};",
            4 => $"sub {Register()} {Value()};",
            5 => "swap a new_pixel;",
            6 => $"clear {(Pick(2) == 0 ? "a" : "b")};",
            7 => "battle_game.getAnimFrame b;",
            // The divisor is a value of its own that is never 0.
            8 => $"set d {Value()}; limit_lower d 1; {(Pick(2) == 0 ? "div" : "mod")} {Register()} d;",
            9 => $"set d {Value()}; limit_lower d 1; muldiv {Register()} {Value()} d;",
            10 => $"get_shade a {Register()};",
            11 => $"if {Condition(1)}; return {Value()}; end;",
            _ => $"if {Condition(1)}; {Statement(depth - 1)} else; {Statement(depth - 1)} end;",
        };

        string Program() => $"var int a 3; var int b 7; var int d; {string.Join(' ', Enumerable.Range(0, 2 + Pick(5)).Select(_ => Statement(2)))} return new_pixel;";
    }

    /// <summary>A frame's scripts read the rules' tags while the host's worker runs (ADR 0043, rule 3), so the table that they read is one that no write changes.</summary>
    [Fact]
    public void AScriptsWriteToASkillsTagLeavesTheTableThatFramesRead()
    {
        var arena = Shared(Flat(edit: static rules => rules + "\nskills:\n  - type: SKILL_GIVEN\n    tags: {SKILL_TAG: 4}\n  - type: SKILL_BARE\n\nextended:\n  tags:\n    RuleSkill: {SKILL_TAG: int}\n"));
        var tags = arena.Campaign.ScriptTags;
        var skills = arena.Rules.Skills;
        var (given, bare) = (skills[skills.GetRequired("SKILL_GIVEN")].Value, skills[skills.GetRequired("SKILL_BARE")].Value);
        tags.SetSkillValue(given, "Tag.SKILL_TAG", 7);
        tags.SetSkillValue(bare, "Tag.SKILL_TAG", 8);
        Assert.Equal((7, 8), (tags.RuleValue(given, "Tag.SKILL_TAG"), tags.RuleValue(bare, "Tag.SKILL_TAG")));
        Assert.Equal(4, tags.RuleTags[given]["Tag.SKILL_TAG"]);
        Assert.False(tags.RuleTags.ContainsKey(bare));
    }

    /// <summary>No script gets a skill it may write to (the reference's are all const), so the binding of the write reaches nothing but null, and the client reads a skill's tag from the content.</summary>
    [Fact]
    public void ASkillsTagIsTheContentsAsNoScriptCanWriteOne()
    {
        var catalog = ReferenceScriptApiCatalog.Instance;
        Assert.True(catalog.TryGetType("RuleSkill", out var skill));
        Assert.DoesNotContain(catalog.Parsers.SelectMany(static parser => parser.Inputs.Concat(parser.Outputs)), register => register.Type.Id == skill!.Id && register.Type.IsEditableReference);
        Assert.Equal("RuleSkill.setTag", string.Join(' ', catalog.Bindings.Where(binding => binding.Parameters.Any(parameter => parameter.Type.Id == skill!.Id && parameter.Type.IsEditableReference)).Select(static binding => binding.Name)));
        var arena = Scripted([("SKILLED", "selectUnitSprite", "var ptr RuleSkill s; var int r; rules.getRuleSkill s \"SKILL_GIVEN\"; s.getTag r Tag.SKILL_TAG; add sprite_index r; return sprite_index;")],
            more: "    RuleSkill: {SKILL_TAG: int}\nskills:\n  - type: SKILL_GIVEN\n    tags: {SKILL_TAG: 4}\n    scripts:\n      skillUseUnit: |\n        var ptre RuleSkill s; s.setTag Tag.SKILL_TAG 5; return continue_action spend_tu;\n");
        var (scripts, _, warnings, _) = Over(arena);
        Assert.Equal(24, scripts.UnitSprite("SKILLED", arena.Soldier.Id, 20, 3, 0, 0, 0));
        Assert.Empty(warnings);
    }

    [Fact]
    public void APixelIsLeftForZeroAndWrapsAsAByte()
    {
        var arena = Scripted(
        [
            ("ZERO", "recolorUnitSprite", "if eq new_pixel 1; return 0; end; if eq new_pixel 2; return 256; end; if eq new_pixel 3; return 258; end; return new_pixel;"),
            ("MIX", "recolorUnitSprite", "add new_pixel old_pixel; return new_pixel;"),
            ("BURNS", "recolorUnitSprite", "add_burn_shade new_pixel burn shade; return new_pixel;"),
        ]);
        var (scripts, _, _, _) = Over(arena);
        var id = arena.Soldier.Id;
        var colors = scripts.UnitColors("ZERO", id, 0, 0, 0, 0);
        Assert.Equal((90, 0, 2, 4), ((int)colors[1, 90], (int)colors[2, 90], (int)colors[3, 90], (int)colors[4, 90]));
        colors = scripts.UnitColors("MIX", id, 0, 0, 0, 0);
        Assert.Equal((15, 25, 15), ((int)colors[5, 10], (int)colors[5, 20], (int)colors[5, 10]));
        foreach (var (burn, shade) in new[] { (0, 0), (0, 5), (4, 0), (12, 3), (26, 0), (40, 2) })
        {
            colors = scripts.UnitColors("BURNS", id, 0, 0, shade, burn);
            for (var pixel = 1; pixel < 256; pixel++) Assert.Equal(BattleLiveScripts.BurnShade(pixel, burn, shade), colors[(byte)pixel, 0]);
        }
    }

    /// <summary>A table is kept until something that its script looks at changes, and not longer.</summary>
    [Fact]
    public void WhatAScriptLooksAtChangesItsColours()
    {
        string Body(string read) => $"var int r; {read} set new_pixel r; return new_pixel;";
        var arena = Scripted(
        [
            ("ALT", "recolorUnitSprite", Body("battle_game.isAltPressed r;")),
            ("CTRL", "recolorUnitSprite", Body("battle_game.isCtrlPressed r;")),
            ("SHIFT", "recolorUnitSprite", Body("battle_game.isShiftPressed r;")),
            ("DEBUG", "recolorUnitSprite", Body("battle_game.getDebugVisionMode r;")),
            ("NIGHT", "recolorUnitSprite", Body("battle_game.isNightVisionEnabled r;")),
            ("COLOR", "recolorUnitSprite", Body("battle_game.getNightVisionColor r;")),
            ("SELECTED", "recolorUnitSprite", Body("var ptr BattleUnit u; battle_game.getSelectedUnit u; if neq u null; set r 9; end;")),
            ("FRAME", "recolorUnitSprite", Body("set r anim_frame;")),
            ("GAMEFRAME", "recolorUnitSprite", Body("battle_game.getAnimFrame r;")),
            ("PART", "recolorUnitSprite", Body("set r blit_part;")),
            ("WALKS", "recolorUnitSprite", Body("unit.isWalking r; if eq r 1; unit.getWalkingPhase r; end;")),
            ("AIMS", "recolorUnitSprite", Body("unit.isAiming r;")),
            ("FALLS", "recolorUnitSprite", Body("unit.isCollapsing r;")),
            ("FLIES", "recolorUnitSprite", Body("unit.isFlying r;")),
            ("STANDS", "recolorUnitSprite", Body("unit.isStanding r;")),
            ("ABOVE", "recolorUnitSprite", Body("unit.isFloorAbove r;")),
            ("EXHALES", "recolorUnitSprite", Body("unit.getBreathExhaleFrame r;")),
            ("INHALES", "recolorUnitSprite", Body("unit.getBreathInhaleFrame r;")),
            ("TURN", "recolorUnitSprite", Body("battle_game.getTurn r;")),
            ("HEALTH", "recolorUnitSprite", Body("unit.getHealth r;")),
            ("DIRECTION", "recolorUnitSprite", Body("unit.getDirection r;")),
        ]);
        var (scripts, model, warnings, _) = Over(arena);
        Assert.Empty(warnings);
        var id = arena.Soldier.Id;
        int Color(string owner, int frame = 0, int part = 0) => scripts.UnitColors(owner, id, part, frame, 0, 0)[50, 70];
        void Screen(string owner, BattleScreenState state, int expected)
        {
            model.Screen = default;
            Assert.Equal(70, Color(owner));
            model.Screen = state;
            Assert.Equal(expected, Color(owner));
        }
        Screen("ALT", new(0, Alt: true), 1);
        Screen("CTRL", new(0, Ctrl: true), 1);
        Screen("SHIFT", new(0, Shift: true), 1);
        Screen("DEBUG", new(0, DebugVision: 2), 2);
        Screen("NIGHT", new(0, NightVision: true), 1);
        Screen("COLOR", new(0, NightVisionColor: 8), 8);
        model.Screen = new(0);
        Assert.Equal(70, Color("SELECTED"));
        model.Screen = new(0, SelectedUnitId: id);
        Assert.Equal(9, Color("SELECTED"));
        Assert.Equal((3, 4, 3, 4), (Color("FRAME", 3), Color("FRAME", 4), Color("GAMEFRAME", 3), Color("GAMEFRAME", 4)));
        Assert.Equal((3, 4), (Color("PART", part: 3), Color("PART", part: 4)));

        void Moves(string owner, BattleUnitMotion motion, int expected, int rest = 70)
        {
            model.SetMotion(id, BattleUnitMotion.Rest);
            Assert.Equal(rest, Color(owner));
            model.SetMotion(id, motion);
            Assert.Equal(expected, Color(owner));
        }
        Moves("WALKS", new(BattleMotion.Walking, 5), 5);
        Moves("AIMS", new(BattleMotion.Aiming), 1);
        Moves("FALLS", new(BattleMotion.Collapsing), 1);
        Moves("FLIES", new(BattleMotion.Flying), 1);
        Moves("STANDS", new(BattleMotion.Walking), 70, rest: 1);
        Moves("ABOVE", new(BattleMotion.None, FloorAbove: true), 1);
        Moves("EXHALES", new(BattleMotion.None, BreathExhaleFrame: 6), 6, rest: 255);
        Moves("INHALES", new(BattleMotion.None, BreathInhaleFrame: 7), 7, rest: 255);
        model.SetMotion(id, BattleUnitMotion.Rest);

        Assert.Equal((1, 100, 2), (Color("TURN"), Color("HEALTH"), Color("DIRECTION")));
        foreach (var raised in Follow(arena, battle =>
        {
            battle.Side = BattleFaction.Player;
            arena.Soldier.Health = 61;
            arena.Soldier.SetDirection(5);
        }).Append(new BattleSideChanged(4, BattleFaction.Player))) model.Apply(raised);
        Assert.Equal((4, 61, 5), (Color("TURN"), Color("HEALTH"), Color("DIRECTION")));
    }

    /// <summary>The air has a shade where the side knows its floor, though no view: Tile.getShade and getTileShade read it as Tile::getShade does.</summary>
    [Fact]
    public void TheShadeOfATileWithoutAViewIsWhatTheSideWasTold()
    {
        var arena = Scripted([("TILE", "recolorUnitSprite", "var int r; var ptr Tile t; battle_game.getTile t 3 3 0; t.getShade r; set new_pixel r; return new_pixel;"),
            ("STANDS", "recolorUnitSprite", "var int r; unit.getTileShade r; set new_pixel r; return new_pixel;")]);
        var (scripts, model, warnings, _) = Over(arena);
        Assert.Empty(warnings);
        var (id, air) = (arena.Soldier.Id, new BattlePosition(3, 3, 0));
        int Color(string owner) => scripts.UnitColors(owner, id, 0, 0, 0, 0)[50, 70];
        model.Apply(new BattleSightChanged(BattleFaction.Player, [], [model.Units[id] with { Position = air }], []));
        foreach (var shade in new[] { 9, 4 })
        {
            model.Apply(new BattleSightChanged(BattleFaction.Player, [], [], []) { BareTiles = [new(air, new(true, true, 1, Shade: shade))] });
            Assert.Null(((IBattleScriptScene)model).Tile(air));
            Assert.Equal((shade, shade), (Color("TILE"), Color("STANDS")));
        }
    }

    /// <summary>SavedBattleGame::getSelectedUnit: nobody from the change of the side on (endTurn), then the unit that handleAI is at, of which the side knows only one that it sees, until it is out (UnitDieBState's clearUnitSelection).</summary>
    [Fact]
    public void TheSelectedUnitOfAnotherSidesTurnIsTheOneThatTheAiPlays()
    {
        var arena = Scripted([("SELECTED", "recolorUnitSprite", "var int r 50; var ptr BattleUnit u; battle_game.getSelectedUnit u; if neq u null; u.getFaction r; add r 9; end; set new_pixel r; return new_pixel;")]);
        arena.See();
        var (scripts, model, warnings, _) = Over(arena);
        Assert.Empty(warnings);
        var id = arena.Soldier.Id;
        int Color() => scripts.UnitColors("SELECTED", id, 0, 0, 0, 0)[50, 70];
        model.Screen = new(0, SelectedUnitId: id);
        Assert.Equal(9, Color());
        model.Apply(new BattleSideChanged(1, BattleFaction.Hostile));
        Assert.Equal(50, Color());
        model.Apply(new AiUnitSelected(arena.Alien.Id, BattleFaction.Hostile, 0, false));
        Assert.Equal(10, Color());
        model.Apply(new BattleUnitsChanged(BattleFaction.Player, [model.Units[arena.Alien.Id] with { IsOut = true, Position = null }]));
        Assert.Equal(50, Color());
        model.Apply(new AiUnitSelected(-1, BattleFaction.Hostile, 0, false));
        Assert.Equal(50, Color());
        model.Apply(new BattleSideChanged(2, BattleFaction.Player));
        Assert.Equal(9, Color());
    }

    /// <summary>A phase of a walk or a breath asks again only for the colours of programs that look at a motion.</summary>
    [Fact]
    public void AMotionAsksAgainOnlyForTheColoursThatItCanChange()
    {
        var there = Duel().Alien.Position!.Value;
        var arena = Scripted(
        [
            ("PLAIN", "recolorUnitSprite", "var int r; battle_game.getTurn r; return new_pixel;"),
            ("OWN", "recolorUnitSprite", "var int r; battle_game.getTurn r; unit.getWalkingPhase r; set new_pixel r; return new_pixel;"),
            ("OTHER", "recolorUnitSprite", $"var int r; var ptr Tile t; var ptr BattleUnit u; battle_game.getTurn r; battle_game.getTile t {there.X} {there.Y} {there.Z}; t.getUnit u; u.getWalkingPhase r; set new_pixel r; return new_pixel;"),
            ("STANDS", "recolorUnitSprite", $"var int r; var ptr Tile t; var ptr BattleUnit u; battle_game.getTurn r; battle_game.getTile t {there.X} {there.Y} {there.Z}; t.getUnit u; u.isStanding r; add r 30; set new_pixel r; return new_pixel;"),
        ]);
        arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, true);
        var (_, model, warnings, content) = Over(arena);
        var proxy = System.Reflection.DispatchProxy.Create<IBattleScriptScene, SceneThatCounts>();
        var counted = (SceneThatCounts)(object)proxy;
        counted.Scene = model;
        var scripts = (BattleSceneScripts)content.Over(proxy);
        var (soldier, alien) = (arena.Soldier.Id, arena.Alien.Id);
        (int Color, int Runs) Ask(string owner)
        {
            counted.Turns = 0;
            var color = scripts.UnitColors(owner, soldier, 0, 0, 0, 0)[50, 70];
            return (color, counted.Turns);
        }
        Assert.Equal([(50, 1), (70, 1), (70, 1), (31, 1)], Colors());
        Assert.Equal([(50, 0), (70, 0), (70, 0), (31, 0)], Colors());
        model.SetMotion(alien, new BattleUnitMotion(BattleMotion.Walking, 3));
        Assert.Equal([(50, 0), (70, 1), (3, 1), (30, 1)], Colors());
        model.SetMotion(soldier, new BattleUnitMotion(BattleMotion.Walking, 5));
        Assert.Equal([(50, 0), (5, 1), (3, 1), (30, 1)], Colors());
        // Any other change of the battle may change them all.
        model.Apply(new BattleSideChanged(4, BattleFaction.Player));
        Assert.Equal([(50, 1), (5, 1), (3, 1), (30, 1)], Colors());
        Assert.Empty(warnings);

        (int, int)[] Colors() => [Ask("PLAIN"), Ask("OWN"), Ask("OTHER"), Ask("STANDS")];
    }

    /// <summary>The follower compares the values of the model with the view's after every command.</summary>
    [Fact]
    public void TheValuesAreToldWhenTheyChangeAndToTheSideThatSeesThem()
    {
        (string, string, string)[] programs =
        [
            ("U", "recolorUnitSprite", "var int r; unit.getTag r Tag.UNIT_A; add new_pixel r; unit.getMorale r; battle_game.getTag r Tag.GAME_TAG; return new_pixel;"),
            ("I", "recolorItemSprite", "var int r; var ptr BattleUnit u; item.getAmmoQuantity r; item.getTag r Tag.ITEM_TAG; item.getBattleUnit u; u.getMorale r; return new_pixel;"),
        ];
        var arena = Scripted(programs);
        var (soldier, alien) = (arena.Soldier, arena.Alien);
        var (_, gun, clip) = Shot(arena, alien);
        arena.See();
        BattleScriptValuesChanged[] Told(Action<BattleState> rule, BattleFaction side = BattleFaction.Player) =>
            [.. Follow(arena, rule).OfType<BattleScriptValuesChanged>().Where(values => values.Side == side)];

        // The morale of an alien that is seen, and the rounds of the weapon in its hand, which no other view has.
        Assert.Contains(33, Assert.Single(Assert.Single(Told(_ => alien.Morale = 33)).Units).Values);
        Assert.Equal((clip.Id, true), Assert.Single(Assert.Single(Told(_ => clip.AmmoQuantity = 4)).Items) is var shot ? (shot.ItemId, shot.Values.Contains(4)) : default);
        // A tag, whose writer marks the battle; the battle's own.
        SetTag(arena, values => alien.ScriptValues = values, "BattleUnit", "UNIT_A", 0);
        Assert.Contains(8, Assert.Single(Assert.Single(Told(battle =>
        {
            alien.ScriptValues!.Set("Tag.UNIT_A", 8);
            battle.MarkChanged();
        })).Units).Values);
        SetTag(arena, values => arena.Battle.ScriptValues = values, "BattleGame", "GAME_TAG", 0);
        var game = Assert.Single(Told(battle =>
        {
            battle.ScriptValues!.Set("Tag.GAME_TAG", 6);
            battle.MarkChanged();
        }));
        Assert.Equal((6, 0, 0), (Assert.Single(game.Battle!), game.Units.Count, game.Items.Count));
        Assert.Empty(Told(static battle => battle.MarkChanged()));

        // One that goes out of sight is taken away with what it holds, and is whole when it comes back.
        var hidden = Assert.Single(Told(battle =>
        {
            soldier.ClearVisibleUnits();
            battle.SetSpotted(alien, BattleFaction.Player, false);
        }));
        Assert.Equal([alien.Id], hidden.HiddenUnitIds);
        Assert.Equal([gun.Id, clip.Id], hidden.HiddenItemIds);
        Assert.Empty(Told(_ => alien.Morale = 35));
        Assert.Contains(35, Assert.Single(Assert.Single(Told(battle => battle.SetSpotted(alien, BattleFaction.Player, true))).Units).Values);

        // A body leads to its unit, though its side does not see that one.
        Assert.NotEmpty(Told(battle =>
        {
            alien.Health = 0;
            battle.CheckForCasualties(null, default);
        }));
        var (scripts, model, _, _) = Over(arena);
        var body = arena.Battle.Items.First(item => item.CorpseUnitId == alien.Id);
        Told(battle => battle.SetSpotted(alien, BattleFaction.Player, false));
        Assert.Equal(alien.Id, arena.Battle.ScriptValuesView(BattleViewer.LocalPlayer)!.Units.Single(static unit => unit.Body is not null).UnitId);
        Assert.NotNull(scripts.ItemColors("I", body.Id, body.ItemType, 0, 0, 0));

        // The same after a reload.
        var restored = CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new SplitMix64RandomSource(3), TerrainFiles(Terrain), scriptTags: arena.Campaign.ScriptTags);
        var (was, now) = (arena.Battle.ScriptValuesView(BattleViewer.LocalPlayer)!, Battle(restored).ScriptValuesView(BattleViewer.LocalPlayer)!);
        Assert.Equal(was.Battle, now.Battle);
        Assert.Equal(was.Units.Select(static unit => (unit.UnitId, string.Join(' ', unit.Values))), now.Units.Select(static unit => (unit.UnitId, string.Join(' ', unit.Values))));
        Assert.Equal(was.Items.Select(static item => (item.ItemId, item.ItemType, string.Join(' ', item.Values))), now.Items.Select(static item => (item.ItemId, item.ItemType, string.Join(' ', item.Values))));

        // Another side's viewer is told nothing of it, and a content without such scripts tells nobody.
        var host = ((ICampaignQueryProvider)arena.Campaign).GetQuery<IBattleHostQueries>()!;
        var events = Follow(arena, _ => soldier.Morale = 71);
        Assert.All(host.FilterEvents(events, static () => new BattleViewer(BattleFaction.Hostile)).OfType<BattleScriptValuesChanged>(), static values => Assert.Equal(BattleFaction.Hostile, values.Side));
        Assert.NotNull(host.QueryScriptValues(BattleViewer.LocalPlayer));
        var plain = Shared(Flat());
        Assert.DoesNotContain(Follow(plain, _ => plain.Soldier.Morale = 71), static raised => raised is BattleScriptValuesChanged);
        Assert.Null(plain.Battle.ScriptValuesView(BattleViewer.LocalPlayer));
    }

    [Fact]
    public void AMoveSoundStartsFromTheDefaultAndVapourRunsBothPrograms()
    {
        const string Sound = "    scripts:\n      selectMoveSoundUnit: |\n        if eq walking_phase 3; return 5; end; if eq walking_phase 4; return move; end; if eq walking_phase 5; return base_tile_sound_index; end; if eq walking_phase 6; return base_tile_sound_offset; end; " +
            "if eq walking_phase 2; return base_fly_sound_index; end; if eq walking_phase 1; return unit_sound_index; end; if eq walking_phase 7; add sound_index tile_sound_index; return sound_index; end; return sound_index;\n";
        var arena = Scripted(
        [
            ("AMMO", "vaporParticleAmmo", "var int r; random.randomRange r 1 6; add vapor_color r; subvoxel_offset.setX particle_number; subvoxel_velocity.setY particle_number_max; set subvoxel_acceleration subvoxel_trajectory_up; add subvoxel_drift subvoxel_trajectory_distance; return;"),
            ("WEAPON", "vaporParticleWeapon", "mul particle_density 2; add subvoxel_drift subvoxel_trajectory_distance_max; add subvoxel_offset subvoxel_trajectory_forward; add subvoxel_velocity subvoxel_trajectory_right; set particle_lifetime 3; return;"),
        ], suit: Sound);
        var state = ((IStatefulRandomSource)arena.Battle.Random).State;
        var (scripts, _, warnings, _) = Over(arena);
        Assert.Empty(warnings);
        var sounds = new BattleStepSounds(-1, 2, 4, WalksFrom: true, WalksTo: true, Flies: false, BattleMoveKind.Strafe, WalkOffset: 20, FlyingSound: 15);
        int At(int phase, bool arrived = false) => scripts.MoveSound(arena.Soldier.Id, phase, sounds, arrived);
        Assert.Equal((-1, -1, 15, 5, 2), (At(0), At(1), At(2), At(3), At(4)));
        Assert.Equal((20, 2, 4, 2 * 29), (At(5), At(6), At(6, arrived: true), At(7, arrived: true)));
        // The alien's armor has no script.
        Assert.Equal((24, -1), (scripts.MoveSound(arena.Alien.Id, 3, sounds, false), scripts.MoveSound(arena.Alien.Id, 4, sounds, false)));

        var start = new BattleVaporParticle(10, default, default, default, 7, 100, 40);
        var cloud = new BattleVaporCloud(1, "WEAPON", 2, "AMMO", 9, 50, 80, new(1, 2, 3), new(4, 5, 6), new(7, 8, -9));
        var random = new SplitMix64RandomSource(4);
        var drawn = new SplitMix64RandomSource(4).NextInclusive(1, 6);
        Assert.Equal(new BattleVaporParticle(10 + drawn, new(1 + 5, 2, 3), new(4, 9 + 5, 6), new(7, 8, -9), 7 + 50 + 80, 200, 3), scripts.Vapor(cloud, 5, start, random));
        // Without programs the ammunition's default runs alone: an offset of up to one and a half voxels each way and a rise by the density.
        var usual = scripts.Vapor(cloud with { WeaponType = "GUN", AmmoType = "CLIP" }, 0, start, random);
        Assert.Equal((10, 7, 100, 40, new BattlePosition(0, 0, 220)), (usual.Color, usual.Drift, usual.Density, usual.Lifetime, usual.Velocity));
        Assert.NotEqual(default, usual.Offset);
        Assert.Equal(state, ((IStatefulRandomSource)arena.Battle.Random).State);
    }
}

/// <summary>A scene that cannot say which turn it is.</summary>
public class SceneWithoutTurn : System.Reflection.DispatchProxy
{
    public IBattleScriptScene? Scene { get; set; }

    protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args) =>
        targetMethod!.Name == "get_Turn" ? throw new InvalidOperationException("No turn.") : targetMethod.Invoke(Scene, args);
}

/// <summary>A scene that counts how often it is asked which turn it is.</summary>
public class SceneThatCounts : System.Reflection.DispatchProxy
{
    public IBattleScriptScene? Scene { get; set; }
    public int Turns { get; set; }

    protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod!.Name == "get_Turn") Turns++;
        return targetMethod.Invoke(Scene, args);
    }
}

/// <summary>A frame's scripts, alone in their collection (they assert exactly zero bytes on their thread).</summary>
[Collection(AllocationMeasurement.Name)]
public sealed class BattlePresentationScriptAllocationTests
{
    [Fact]
    public void AFrameOfScriptsAllocatesNothing()
    {
        var arena = BattlePresentationScriptTests.Scripted(
        [
            ("PICKS", "selectUnitSprite", "var int r; var ptr BattleItem i; unit.getRightHandWeapon i; i.getAmmoQuantity r; unit.getMorale r; battle_game.getTag r Tag.GAME_TAG; add sprite_index r; return sprite_index;"),
            ("PAINTS", "recolorUnitSprite", "unit.getRecolor new_pixel; var int r; unit.getTag r Tag.UNIT_A; add new_pixel r; add new_pixel anim_frame; add_burn_shade new_pixel burn shade; return new_pixel;"),
        ]);
        var (scripts, model, _, _) = BattlePresentationScriptTests.Over(arena);
        int Frame(int frame)
        {
            model.Screen = new BattleScreenState(frame);
            var total = scripts.UnitSprite("PICKS", arena.Soldier.Id, 5, 1, 2, frame, 1);
            var colors = scripts.UnitColors("PAINTS", arena.Soldier.Id, 2, frame, 1, 0);
            for (var pixel = 1; pixel < 256; pixel++) total += colors[(byte)pixel, 3];
            return total + scripts.ItemColors(77, "CLIP", 9, frame, 1)[40, 3];
        }
        for (var warm = 0; warm < 40; warm++) Frame(warm);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var sum = 0;
        for (var frame = 0; frame < 100; frame++) sum += Frame(frame);
        Assert.Equal((0L, true), (GC.GetAllocatedBytesForCurrentThread() - before, sum > 0));
    }
}
