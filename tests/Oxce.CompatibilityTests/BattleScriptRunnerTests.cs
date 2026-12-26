using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Scripting.Globals;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Api;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Runtime;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleVisibilityScriptTests;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S1: the battle script runner (<c>ScriptWorker::execute</c> with global events) on the visibility family, which it generalizes: the inputs of every
/// parser mapped by the catalog's names, the events in offset order, the reference's error mode (a zero divisor keeps what ran and the chain goes on) and the step
/// bound, which still faults the battle (ADR 0045).
/// </summary>
public sealed class BattleScriptRunnerTests
{
    private static int Quality(Arena arena, int quality = 77)
    {
        var inputs = new BattleVisibilityInputs(arena.Battle, arena.Soldier, arena.Alien, arena.Tile(15, 10), 0, 0, 0, 0, 0, 0, 0);
        return arena.Battle.Hooks.VisibilityUnit(inputs, quality);
    }

    [Fact]
    public void EveryParserOfTheCatalogMapsItsInputsToItsProgramsRegistersByName()
    {
        var parsers = ReferenceScriptApiCatalog.Instance.Parsers;
        Assert.NotEmpty(parsers);
        foreach (var parser in parsers)
        {
            var names = BattleScriptRunner.InputNames(parser.Name);
            Assert.Equal(parser.Inputs.Select(static input => input.Name), names);
            var identity = ScriptCompiler.Compile("return " + string.Join(" ", parser.Outputs.Select(static output => output.Name)) + ";", ScriptParserDefinition.FromCatalog(parser.Name));
            Assert.True(identity.Succeeded, parser.Name + ": " + string.Join("; ", identity.Diagnostics.Select(static diagnostic => diagnostic.Message)));
            var registers = identity.Program!.Registers.Where(static register => register.IsInput).Select(static register => register.Name).ToArray();
            Assert.Equal(names.Count, identity.Program.InputCount);
            Assert.All(registers, register => Assert.Contains(register, names));
            foreach (var name in names) Assert.Equal(names.ToList().IndexOf(name), BattleScriptRunner.InputIndex(parser.Name, name));
        }
        Assert.Throws<ArgumentException>(() => BattleScriptRunner.InputIndex("visibilityUnit", "no_such_input"));
        Assert.Throws<ArgumentException>(() => BattleScriptRunner.InputNames("noSuchParser"));
    }

    [Fact]
    public void TheEventsRunBeforeAndAfterTheArmorsScriptInTheOrderOfTheirOffsets()
    {
        // (A load rebuilds the plan from the content cache, which numbers events declared out of offset order differently; the composer's ordering is tested with it.)
        var events = Events(("-2", "set current_visibility 3; " + Done), ("-1", "add current_visibility 10; " + Done), ("1", "add current_visibility 1; " + Done),
            ("2", "mul current_visibility 2; " + Done));
        var arena = Scripted("add current_visibility 100; " + Done, edit: rules => rules + events);
        // -2 sets 3, -1 adds 10, the armor's script adds 100, 1 adds 1 and 2 doubles: (3 + 10 + 100 + 1) * 2.
        Assert.Equal(228, Quality(arena));
    }

    [Fact]
    public void AZeroDivisorKeepsTheEarlierWriteAndTheChainGoesOnWithTheRegistersAsTheyStand()
    {
        const string Divide = "var int zero; observer_unit.getId current_visibility; div current_visibility zero; add current_visibility 1000; ";
        var events = Events(("1", "add current_visibility 1; " + Done));
        var arena = Scripted(Divide + Done, edit: rules => rules + events);
        // The binding's write stands, nothing after the divisor in that program ran, and the event after it saw the register as it stood.
        Assert.Equal(arena.Soldier.Id + 1, Quality(arena));
        // An error in an event before the script ends that event only: the armor's script still runs on what the event left.
        var before = Scripted("add current_visibility 100; " + Done, edit: rules => rules + Events(("-1", "var int zero; set current_visibility 5; mod current_visibility zero; " + Done)));
        Assert.Equal(105, Quality(before));
        // Run again: the script's registers start afresh (a failed run leaves nothing behind).
        Assert.Equal(arena.Soldier.Id + 1, Quality(arena));
    }

    [Fact]
    public void AVisibilityScriptThatDividesByZeroNoLongerFaultsTheBattleAndTheSightKeepsItsQuality()
    {
        var arena = Scripted("var int zero; div current_visibility zero; set current_visibility 0; " + Done, distance: 5);
        Assert.True(Arena.Sees(arena.Soldier, arena.Alien));
        Assert.Equal(77, Quality(arena));
    }

    [Fact]
    public void AScriptThatPassesTheStepBoundIsADefectThatThrows()
    {
        // (The arena's first field of view already runs the script.)
        var failure = Assert.Throws<InvalidOperationException>(() => Scripted("loop var i 1000000; add current_visibility 1; end; " + Done));
        Assert.StartsWith("The visibilityUnit script failed:", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AScriptThatPassesTheStepBoundInACommandFaultsTheBattleAndEveryLaterCommandIsRefused()
    {
        // The script loops past the bound only for a unit that carries the tag, which the arena's own field of view (run before the tag is set) does not.
        var arena = Scripted("var int on; observer_unit.getTag on Tag.UNIT_TAG; if gt on 0; loop var i 1000000; add current_visibility 1; end; end; " + Done,
            edit: static rules => rules + "\nextended:\n  tags:\n    BattleUnit: {UNIT_TAG: int}\n");
        var tags = arena.Campaign.Content.Tags;
        arena.Soldier.ScriptValues = new ScriptValueState(tags, tags.Types.Single(static type => type.Name == "BattleUnit").Id);
        arena.Soldier.ScriptValues.Set("Tag.UNIT_TAG", 1);
        var faulted = Assert.Single(arena.Campaign.Execute(new KneelUnit(arena.Soldier.Id)).Events.OfType<CampaignActionBlocked>());
        Assert.Equal(BattleHostReasons.Faulted.Code, faulted.Code);
        Assert.Contains("The visibilityUnit script failed:", BattleRuntimeOf(arena.Campaign).Fault, StringComparison.Ordinal);
        // The next command, one the battle knows well, is refused without running, and the battle is not saved.
        Assert.Equal(BattleHostReasons.Faulted.Code, Assert.Single(arena.Campaign.Execute(new SelectUnit(arena.Soldier.Id)).Events.OfType<CampaignActionBlocked>()).Code);
        Assert.Equal(BattleHostReasons.Faulted.Text, arena.Campaign.QuerySaveRefusal());
    }

    [Fact]
    public void AScriptThatPassesTheStepBoundInTheAimQueryFaultsTheBattleInsteadOfReachingTheClient()
    {
        // Audit BA10: the aim's accuracy asks the sight whether the target is seen (a no-line-of-sight penalty), which runs the
        // observer's visibility script. Its failure is a defect like one in a command: the query answers null and the battle faults.
        const string Loop = "var int on; observer_unit.getTag on Tag.UNIT_TAG; if gt on 0; loop var i 1000000; add current_visibility 1; end; end; " + Done;
        var (arena, gun, _) = BattleLineOfFireTests.Armed(gun: "noLOSAccuracyPenalty: 50",
            soldierExtra: "    scripts:\n      visibilityUnit: |\n        " + Loop + "\n",
            more: static rules => rules + "\nextended:\n  tags:\n    BattleUnit: {UNIT_TAG: int}\n");
        var tags = arena.Campaign.Content.Tags;
        arena.Soldier.ScriptValues = new ScriptValueState(tags, tags.Types.Single(static type => type.Name == "BattleUnit").Id);
        arena.Soldier.ScriptValues.Set("Tag.UNIT_TAG", 1);
        var target = arena.Alien.Position!.Value;
        arena.Map.SetDiscovered(arena.Map.TileIndex(target), BattleTilePart.Floor, true, BattleFaction.Player);
        var queries = arena.Campaign.GetQuery<IBattleViewQuery>()!;

        Assert.Null(queries.QueryAim(BattleViewer.LocalPlayer, arena.Soldier.Id, gun.Id, BattleAimKind.AimedShot, target));
        Assert.Contains("The visibilityUnit script failed:", BattleRuntimeOf(arena.Campaign).Fault, StringComparison.Ordinal);
        Assert.Equal(BattleHostReasons.Faulted.Code, Assert.Single(arena.Campaign.Execute(new SelectUnit(arena.Soldier.Id)).Events.OfType<CampaignActionBlocked>()).Code);
        Assert.Equal(BattleHostReasons.Faulted.Text, arena.Campaign.QuerySaveRefusal());
    }

    private static BattleRuntime BattleRuntimeOf(CampaignState campaign) =>
        campaign.GetQuery<IBattleQuery>() is CampaignBattles { Runtime: { } runtime } ? runtime : throw new InvalidOperationException();

    [Fact]
    public void ARunnerBuildsNothingForAParserTheContentDoesNotBind()
    {
        var arena = Scripted(Done);
        var runner = new BattleScriptRunner(arena.Campaign.ScriptTags);
        Assert.Null(runner.Find("hitUnit", "armors", arena.Soldier.ArmorId));
        Assert.Null(runner.Plan("hitUnit"));
        Assert.NotNull(runner.Find("visibilityUnit", "armors", arena.Soldier.Armor!.Type));
        Assert.Null(runner.Find("visibilityUnit", "armors", "NO_SUCH_ARMOR"));
        // The same inputs and outputs every time: a script built once serves every run.
        Assert.Same(runner.Tags, runner.Tags);
    }
}
