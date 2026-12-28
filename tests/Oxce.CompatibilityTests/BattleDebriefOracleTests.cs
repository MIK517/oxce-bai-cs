using System.Text.Json;
using Oxce.Core.Random;
using Oxce.FixtureSupport;
using Oxce.Savegames.Oxce;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S19d: the reference battle oracle's outcomes. The harness (<c>fixtures/reference-probes/battle/battle_oracle_probe.cpp</c>, <c>outcomeRecord</c>) plays, from each active-battle save of the private corpus as loaded
/// (the first think's panics handled), either the abort (the battle aborted, <c>finishBattle(true, the units in the exit)</c>) or the forced win (every hostile unit in play killed by the player, then the player's end of the turn),
/// through <c>DebriefingState::init</c> and, after the OK button, the campaign. <see cref="Build"/> is the port's side: the same abort or <see cref="BattleAcceptanceFinish.ForceWin"/>, then <c>FinishBattle</c>, written as the harness's record
/// (<c>debriefing</c>: the rows, the mission statistics entry, the names of the soldiers whose statistics grew, the recovered and missing items, the containment states and the commended soldiers; <c>campaign</c>: the funds, the states the OK
/// button pushes (the port's report names them), the stores and the soldiers' missions and kills of each base, the memorial, the statistics count and the activity score of each region and country). The oracles and manifests are under
/// <c>fixtures/private/</c>; every test skips without them.
/// </summary>
public sealed class BattleDebriefOracleTests
{
    /// <summary>The outcomes of <see cref="AllOutcomes"/> whose save's name the pattern selects, as the capture script takes a save with its outcomes (S19k: <see cref="BattleOracleRun.Selects"/>, every one without a pattern).</summary>
    internal static (string Family, string Save, string Kind)[] OutcomesSelectedBy(string? pattern) => [.. AllOutcomes().Where(entry => BattleOracleRun.Selects(BattleOracleRun.NameOf(entry.Family, entry.Save), pattern))];

    /// <summary>The outcomes the run selects (<c>OXCE_ORACLE</c>).</summary>
    public static TheoryData<string, string, string> Outcomes()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var (family, save, kind) in OutcomesSelectedBy(BattleOracleRun.Pattern)) data.Add(family, save, kind);
        return data;
    }

    internal static List<(string Family, string Save, string Kind)> AllOutcomes()
    {
        var data = new List<(string Family, string Save, string Kind)>();
        foreach (var kind in new[] { "abort", "win", "autowin", "autoloss" })
            foreach (var (family, save) in new[]
            {
                ("vanilla-ufo", "_autobattle_.asav"), ("vanilla-ufo", "battlescape 2.sav"), ("vanilla-ufo", "battlescape.sav"), ("vanilla-tftd", "battlescape 1.sav"), ("vanilla-tftd", "battlescape 2.sav"),
                ("modded/rosigma", "_autobattle_.asav"), ("modded/rosigma", "battlescape 1.sav"), ("modded/rosigma", "battlescape 2.sav"),
            })
                data.Add((family, save, kind));
        // S19e: the deployments' saves the port generated have the abort and the forced win (the capture plays no auto-end outcome on them).
        foreach (var kind in new[] { "abort", "win" })
            foreach (var deployment in PrivateBattleDeploymentSaveTests.Deployments) data.Add((deployment.Family, deployment.Save, kind));
        return data;
    }

    /// <summary>The oracle's name: the save's, with the outcome.</summary>
    internal static string OracleOf(string family, string save, string kind) => "battle-debrief-" + BattleOracleTests.OracleOf(family, save)["battle-oracle-".Length..] + "-" + kind;

    /// <summary>
    /// The port's side of the harness's <c>outcomeRecord</c> on a loaded campaign: <c>{kind, inExit (abort), ended, state, debriefing, campaign, save}</c>; <c>ended</c> is false when the battle goes on after the win's end of the turn.
    /// <c>state</c> is what the battle ended on: <c>DebriefingState</c>, <c>BriefingState</c> (a next stage) or <c>CutsceneState</c> (the campaign's ending).
    /// </summary>
    internal static byte[] Build(CampaignState campaign, string kind, OxceSaveDocument? source = null)
    {
        var battle = BattleScenario.Battle(campaign);
        var record = new Dictionary<string, object> { ["kind"] = kind };
        if (kind == "abort")
        {
            var soldier = battle.Units.Where(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut && unit.Position is not null).OrderBy(static unit => unit.Id).First();
            var pending = Assert.Single(campaign.Execute(new AbortMission(soldier.Id)).Events.OfType<BattleOutcomePending>());
            record["inExit"] = pending.Count;
        }
        else if (kind == "win") BattleAcceptanceFinish.ForceWin(campaign, battle);
        else if (kind is "autowin" or "autoloss") record["confirmations"] = AutoEnd(campaign, battle, kind == "autowin");
        else throw new InvalidOperationException($"Unknown outcome '{kind}'.");
        var ended = battle.PendingOutcome is not null;
        record["ended"] = ended;
        if (ended)
        {
            var result = campaign.Execute(new FinishBattle());
            if (result.Events.OfType<CampaignActionBlocked>().FirstOrDefault() is { } blocked) throw new InvalidOperationException($"{kind} was refused: {blocked.Code}.");
            if (result.Events.OfType<BattleStarted>().Any())
            {
                record["state"] = "BriefingState";
                if (kind == "win") PlayTheNextStage(campaign, record, source);
            }
            else if (result.Events.OfType<MissionDebriefed>().SingleOrDefault() is not { } debriefed) record["state"] = "CutsceneState";
            else
            {
                record["state"] = "DebriefingState";
                record["debriefing"] = DebriefingOf(debriefed.Report);
                record["campaign"] = CampaignOf(campaign.Capture(), debriefed.Report);
                if (source is not null) record["save"] = OxceSaveAdapter.EmitLoadedCampaign(campaign.Capture(), source);
            }
        }
        return JsonSerializer.SerializeToUtf8Bytes(record);
    }

    /// <summary>
    /// S19f2b, the port's side of the harness's next stages after a forced win that went on to one (a final mission's first stage): the next stage's save at its briefing (the battle <c>BattlescapeState::finishBattle</c>
    /// generated, <c>next.save</c>), then each stage's briefing and inventory passed (the screens' two OK buttons) and the same forced win, with the stage's objectives destroyed when it is a destroy mission (a destroy mission
    /// ends only so, <c>NextTurnState.cpp:549</c>, <c>BattlescapeGame.cpp:709</c>), finished, until a stage does not go on to another (T'leth has three): the later stages' saves at their briefings are <c>later</c>, and
    /// <c>final</c> is whether the last ended, what it ended on (<c>CutsceneState</c> for the campaign's ending, <c>DebriefingState</c>) and the campaign's ending (0 none, 1 won, 2 lost).
    /// The reference pushes <c>CutsceneState</c> over the debriefing for any win cutscene (<c>BattlescapeState.cpp:3651-3667</c>) and the harness's <c>drive</c> stops there; the port records it only for the campaign's
    /// ending (<see cref="CampaignEnded"/>), so a stage whose win cutscene does not end the game would be named as <c>outcome.final.state</c> (no corpus final has one: both end on the ending's cutscene). <c>Build</c>'s first stage is the same.
    /// </summary>
    private static void PlayTheNextStage(CampaignState campaign, Dictionary<string, object> record, OxceSaveDocument? source)
    {
        if (source is not null) record["next"] = new Dictionary<string, object> { ["save"] = OxceSaveAdapter.EmitLoadedCampaign(campaign.Capture(), source) };
        List<object> later = [];
        record["later"] = later;
        var (ended, state, ending) = (false, "BriefingState", 0);
        for (var stages = 0; stages < 6 && state == "BriefingState"; ++stages)
        {
            var context = PrivateBattleGenerationTests.Context(campaign);
            Assert.True(context.Open("Target", "Craft"));
            PrivateBattleGenerationTests.Press(context.Screens, 13);
            PrivateBattleGenerationTests.Press(context.Screens, 27);
            var stage = BattleScenario.Battle(campaign);
            Assert.Equal((BattlePhase.InProgress, 1), (stage.Phase, stage.Turn));
            if (stage.ObjectiveType == BattleState.MustDestroyObjective)
                for (var count = 0; !stage.AllObjectivesDestroyed; ++count)
                {
                    Assert.True(count <= 1000, "The next stage has no objectives to destroy.");
                    stage.AddDestroyedObjective();
                }
            BattleAcceptanceFinish.ForceWin(campaign, stage);
            (ended, state, ending) = (stage.PendingOutcome is not null, "", 0);
            if (!ended) break;
            var result = campaign.Execute(new FinishBattle());
            Assert.DoesNotContain(result.Events, static raised => raised is CampaignActionBlocked);
            if (result.Events.OfType<CampaignEnded>().FirstOrDefault() is { } campaignEnded) (state, ending) = ("CutsceneState", campaignEnded.Ending);
            else if (result.Events.OfType<BattleStarted>().Any())
            {
                state = "BriefingState";
                if (source is not null) later.Add(new Dictionary<string, object> { ["save"] = OxceSaveAdapter.EmitLoadedCampaign(campaign.Capture(), source) });
            }
            else state = "DebriefingState";
        }
        record["final"] = new Dictionary<string, object> { ["ended"] = ended, ["state"] = state, ["ending"] = ending };
    }

    /// <summary>
    /// The port's side of the harness's <c>autowin</c> and <c>autoloss</c> (<c>battleAutoEnd</c> on): the units of one side in play lose all their health on X-COM's turn (<c>BattleUnit::kill</c>: the dead status <c>instaKill</c> sets is skipped by <c>checkForCasualties</c>) (the win: every hostile unit; the loss: every unit of the
    /// player's faction, killed by the hostile faction) and the casualties checked, so each death's last frame calls <see cref="BattleState.AutoEndBattle"/>, which asks for the end of the turn; the primed items are defused
    /// first, as the forced win does. The turn ends as the runtime ends it after a command that asked (<see cref="BattleRuntime"/>), by <see cref="BattleState.RunEndTurn"/>, or, when a fatal wounds window was asked (<see cref="EndMissionConfirmationAsked"/>), by the
    /// <see cref="EndTurn"/> command, its OK button. Returns the windows' count.
    /// </summary>
    internal static int AutoEnd(CampaignState campaign, BattleState battle, bool win)
    {
        Assert.True(battle.Options.AutoEnd, "The scenario's override battleAutoEnd: true is not in the port's options.");
        foreach (var item in battle.Items.Where(static item => item.FuseTimer >= 0)) item.SetFuseTimer(-1, item.BattleRule);
        var soldier = battle.Units.Where(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut && unit.Position is not null).OrderBy(static unit => unit.Id).First();
        foreach (var unit in battle.Units.Where(unit => unit.Faction == (win ? BattleFaction.Hostile : BattleFaction.Player) && !unit.IsOut && unit.Position is not null).ToArray())
        {
            unit.Health = 0;
            unit.KilledBy = (int)(win ? BattleFaction.Player : BattleFaction.Hostile);
        }
        battle.SelectedUnitId = win ? soldier.Id : null;
        battle.Events.Clear();
        battle.CheckForCasualties(null, default);
        var confirmations = battle.Events.All.OfType<EndMissionConfirmationAsked>().Count();
        Assert.True(battle.EndTurnRequested || confirmations != 0 || battle.PendingOutcome is not null, "The casualties did not ask for the end of the turn.");
        // The runtime ends the turn after the command that asked (no unit sends it: the loss has none alive), then the window's OK button is the end turn command of a live unit.
        if (battle.EndTurnRequested) battle.RunEndTurn(BattleRestoreCampaign.From(campaign));
        else if (confirmations != 0) Assert.DoesNotContain(campaign.Execute(new EndTurn(soldier.Id)).Events, static raised => raised is CampaignActionBlocked);
        return confirmations;
    }

    private static object DebriefingOf(MissionDebriefReport report)
    {
        var mission = report.Mission;
        return new
        {
            rows = report.Rows.Where(static row => row.Quantity != 0).Select(static row => new object[] { row.Item, row.Quantity, row.Score, row.Recovery ? 1 : 0 }),
            mission = new
            {
                markerName = mission.MarkerName,
                region = mission.Region,
                country = mission.Country,
                type = mission.Type,
                ufo = mission.Ufo,
                success = mission.Success,
                score = mission.Score,
                rating = mission.Rating,
                alienRace = mission.AlienRace,
                daylight = mission.Daylight,
                valiantCrux = mission.ValiantCrux,
                lootValue = mission.LootValue,
            },
            growth = report.SoldierStats.Select(static growth => growth.Name),
            recovered = report.RecoveredItems.Where(static item => item.Quantity != 0).OrderBy(static item => item.Item, StringComparer.Ordinal).Select(static item => new object[] { item.Item, item.Quantity }),
            missing = report.MissingItems.Select(static item => new object[] { item.Item, item.Quantity, item.CraftType + "-" + item.CraftId }),
            containment = report.ContainmentStates.OrderBy(static pair => pair.Key).Select(static pair => new[] { pair.Key, pair.Value }),
            commended = report.SoldiersCommended.Select(static soldier => soldier.SoldierId),
            deadCommended = report.DeadSoldiersCommended.Select(static soldier => soldier.SoldierId),
            destroyBase = report.DestroyBase,
            promotions = report.Promotions,
        };
    }

    /// <summary>The states <c>btnOkClick</c> pushes over the geoscape, in the order it pushes them (<c>DebriefingState.cpp:877-981</c>), from the report that fixed what it pushes.</summary>
    internal static IEnumerable<string> PushedStates(MissionDebriefReport report)
    {
        yield return "GeoscapeState";
        if (report.Save is not null) yield return "SaveGameState";
        if (report.EventOpened) yield return "GeoscapeEventState";
        if (report.DeadSoldiersCommended.Count != 0) yield return "CommendationLateState";
        if (report.SoldiersCommended.Count != 0) yield return "CommendationState";
        if (report.DestroyBase) yield break;
        if (report.Promotions) yield return "PromotionsState";
        if (report.MissingItems.Count != 0) yield return "CannotReequipState";
        foreach (var pair in report.ContainmentStates.OrderBy(static pair => pair.Key))
        {
            if (pair.Value == 2) { yield return "ManageAlienContainmentState"; yield return "ErrorMessageState"; }
            else if (pair.Value == 1) yield return "ErrorMessageState";
        }
        if (report.StoresOverfull) { yield return "SellState"; yield return "ErrorMessageState"; }
    }

    private static object CampaignOf(CampaignSnapshot snapshot, MissionDebriefReport report) => new
    {
        funds = snapshot.Funds[^1],
        states = PushedStates(report),
        bases = snapshot.Bases.Select(static owner => new
        {
            items = owner.Items.Where(static pair => pair.Value != 0).OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => new object[] { pair.Key, pair.Value }),
            soldiers = owner.Soldiers.Select(static soldier => new[] { soldier.Id, soldier.Personal?.Missions ?? 0, soldier.Personal?.Kills ?? 0 }),
        }),
        dead = snapshot.DeadSoldiers.Select(static dead => dead.Soldier.Id),
        statistics = snapshot.MissionStatistics.Count,
        regions = snapshot.Regions.Select(static region => new object[] { region.RuleId, region.ActivityXcom.Count == 0 ? 0 : region.ActivityXcom[^1] }),
        countries = snapshot.Countries.Select(static country => new object[] { country.RuleId, country.ActivityXcom.Count == 0 ? 0 : country.ActivityXcom[^1] }),
    };

    /// <summary>
    /// The fields of the outcome that differ, named <c>outcome.&lt;field&gt;</c>, <c>outcome.debriefing.&lt;field&gt;</c>, <c>outcome.campaign.&lt;field&gt;</c> or <c>outcome.final.&lt;field&gt;</c> (a base's or a region's list is one field; <c>outcome.final</c> when one side only has the last stage's record), after the masks:
    /// <c>inExit</c> (the reference's tally of the units in the exit, the port's count of the pending outcome) is compared as it is; the missing items are compared in any order (the reference lists them by the
    /// address of the item's rule) with the craft by its number (the reference's name is the translated type and the number); and a clip's count in the stores may differ by one, since the clips that come
    /// from the rounds of the recovered ones are rolled (<c>DebriefingState.cpp:2097</c>: <c>(rounds + rand(0, size - 1)) / size</c>), which <paramref name="isClip"/> tells (a recovered clip or one the craft takes back).
    /// </summary>
    internal static string[] Differing(JsonElement reference, JsonElement port, Func<string, bool> isClip)
    {
        var names = new List<string>();
        foreach (var field in new[] { "kind", "inExit", "ended", "state", "confirmations" })
            if (Canon(Raw(reference, field)) != Canon(Raw(port, field))) names.Add("outcome." + field);
        foreach (var section in new[] { "debriefing", "campaign", "final" })
        {
            var (inReference, inPort) = (reference.TryGetProperty(section, out var left), port.TryGetProperty(section, out var right));
            // Both sides record the last stage only when a win went on to a next stage, so a final in one side only is a difference; the other sections are left out by the cases that have none.
            if (section == "final" && inReference != inPort) names.Add("outcome.final");
            if (!inReference || !inPort) continue;
            foreach (var property in left.EnumerateObject())
            {
                var same = right.TryGetProperty(property.Name, out var other) && (section, property.Name) switch
                {
                    ("debriefing", "missing") => Missing(property.Value).SequenceEqual(Missing(other)),
                    ("debriefing", "recovered") => SameItems(property.Value, other, isClip),
                    ("campaign", "bases") => SameBases(property.Value, other, isClip),
                    _ => Canon(property.Value.GetRawText()) == Canon(other.GetRawText()),
                };
                if (!same) names.Add("outcome." + section + "." + property.Name);
            }
        }
        return [.. names];
    }

    private static string[] Missing(JsonElement list) =>
        [.. list.EnumerateArray().Select(static entry => entry[0].GetString() + "|" + entry[1].GetInt32() + "|" + entry[2].GetString()![(entry[2].GetString()!.LastIndexOf('-') + 1)..]).Order(StringComparer.Ordinal)];

    private static bool SameItems(JsonElement reference, JsonElement port, Func<string, bool> isClip)
    {
        var left = reference.EnumerateArray().ToDictionary(static entry => entry[0].GetString()!, static entry => entry[1].GetInt32());
        var right = port.EnumerateArray().ToDictionary(static entry => entry[0].GetString()!, static entry => entry[1].GetInt32());
        return left.Keys.Union(right.Keys).All(item => Math.Abs(left.GetValueOrDefault(item) - right.GetValueOrDefault(item)) <= (isClip(item) ? 1 : 0));
    }

    private static bool SameBases(JsonElement reference, JsonElement port, Func<string, bool> isClip) =>
        reference.GetArrayLength() == port.GetArrayLength() && reference.EnumerateArray().Zip(port.EnumerateArray())
            .All(pair => Canon(pair.First.GetProperty("soldiers").GetRawText()) == Canon(pair.Second.GetProperty("soldiers").GetRawText()) && SameItems(pair.First.GetProperty("items"), pair.Second.GetProperty("items"), isClip));

    /// <summary>The text of a value as canonical JSON: the port writes with the default encoder, which escapes characters the harness writes as they are.</summary>
    private static string Canon(string json) => json.Length == 0 ? "" : CanonicalJson.Normalize(System.Text.Encoding.UTF8.GetBytes(json));

    /// <summary>The clip predicate of the comparison: a count may differ by one only where the reference rolls it (<c>DebriefingState.cpp:2094-2103</c>, under the mod's <c>statisticalBulletConservation</c>).</summary>
    internal static Func<string, bool> RolledClips(bool conservation, Func<string, bool> isClip) => item => conservation && isClip(item);

    private static string Raw(JsonElement element, string name) => element.TryGetProperty(name, out var value) ? value.GetRawText() : "";

    /// <summary>
    /// S19d: the abort and the forced win of each corpus save equal the reference's debriefing and its campaign after the OK button, field by field (<see cref="Differing"/>). The oracles the port disagrees on are listed in
    /// <see cref="BattleOracleTests.KnownDisagreements"/> (<c>outcome.debriefing.rows</c> and the like, with the oracle's name).
    /// </summary>
    [Theory(SkipTestWithoutData = true)]
    [Trait(BattleOracleRun.Trait, BattleOracleRun.Category)]
    [MemberData(nameof(Outcomes))]
    public void TheOutcomeEqualsTheOracleExceptWhereAKnownDisagreementNamesIt(string family, string save, string kind)
    {
        var oracle = OracleOf(family, save, kind);
        using var expected = TestFixtures.ReadVerifiedExpected(oracle, privateOracle: true);
        var scenario = BattleOracleTests.ScenarioOf(oracle);
        Assert.Equal("outcome " + kind, "outcome " + (scenario.Outcome ?? ""));
        var (content, loadOptions) = BattleOracleTests.PrivateContent(family);
        var userOptions = BattleOracleRecord.UserOptionsOf(scenario, content);
        var loaded = OxceSaveAdapter.LoadFile(BattleOracleTests.SavePath(family, save), content, new SplitMix64RandomSource(1), loadOptions with { UserOptions = userOptions });
        var built = Build(loaded.Campaign, kind);
        using var actual = JsonDocument.Parse(built);
        var rules = content.RuntimeRules;
        var differing = Differing(expected.RootElement.GetProperty("outcome"), actual.RootElement, RolledClips(rules.Campaign.Combat.StatisticalBulletConservation,
            item => rules.Items.TryGet(item, out var handle) && rules.Items[handle].Value is { } rule && rule.BattleType == RuntimeBattleItem.AmmoBattleType && rule.ClipSize > 0));
        BattleOracleTests.AssertOnlyKnownDifferences(oracle, differing, BattleOracleTests.KnownDisagreements, "outcome");
    }

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private static string[] DifferingOf(string reference, string port, Func<string, bool>? isClip = null)
    {
        using var left = JsonDocument.Parse(reference);
        using var right = JsonDocument.Parse(port);
        return Differing(left.RootElement, right.RootElement, isClip ?? (static item => item == "CLIP"));
    }

    [Fact]
    public void TheOutcomeMasksNameWhatDiffersAndLetOnlyTheClipsCountAndTheMissingOrderPass()
    {
        const string Base = """{"kind":"win","ended":true,"state":"DebriefingState","debriefing":{"rows":[["A",1,2,0]],"missing":[["X",2,"STR_SHIP-3"],["Y",1,"STR_SHIP-4"]],"recovered":[["CLIP",3],["GUN",1]]},"campaign":{"funds":5,"bases":[{"items":[["CLIP",4],["GUN",2]],"soldiers":[[1,2,3]]}]}}""";
        Assert.Empty(DifferingOf(Base, Base));
        // The missing items in another order, and the craft by its number whatever the translated name.
        Assert.Empty(DifferingOf(Base, Base.Replace("""[["X",2,"STR_SHIP-3"],["Y",1,"STR_SHIP-4"]]""", """[["Y",1,"Ship-4"],["X",2,"Ship-3"]]""")));
        // A clip differs by one in the recovery and the stores; a clip two apart, another item one apart, a different craft number or quantity are named.
        Assert.Empty(DifferingOf(Base, Base.Replace("""["CLIP",3]""", """["CLIP",2]""").Replace("""["CLIP",4]""", """["CLIP",5]""")));
        Assert.Equal(["outcome.debriefing.recovered"], DifferingOf(Base, Base.Replace("""["CLIP",3]""", """["CLIP",1]""")));
        Assert.Equal(["outcome.debriefing.recovered"], DifferingOf(Base, Base.Replace("""["GUN",1]""", """["GUN",2]""")));
        Assert.Equal(["outcome.campaign.bases"], DifferingOf(Base, Base.Replace("""["GUN",2]""", """["GUN",3]""")));
        Assert.Equal(["outcome.campaign.bases"], DifferingOf(Base, Base.Replace("[[1,2,3]]", "[[1,2,4]]")));
        Assert.Equal(["outcome.debriefing.missing"], DifferingOf(Base, Base.Replace("STR_SHIP-3", "STR_SHIP-5")));
        Assert.Equal(["outcome.debriefing.missing"], DifferingOf(Base, Base.Replace("""["X",2,""", """["X",1,""")));
        // The other fields are exact.
        Assert.Equal(["outcome.debriefing.rows"], DifferingOf(Base, Base.Replace("[[\"A\",1,2,0]]", "[[\"A\",1,3,0]]")));
        Assert.Equal(["outcome.campaign.funds"], DifferingOf(Base, Base.Replace("\"funds\":5", "\"funds\":6")));
        Assert.Equal(["outcome.state"], DifferingOf(Base, Base.Replace("DebriefingState", "BriefingState")));
        Assert.Equal(["outcome.ended"], DifferingOf(Base, Base.Replace("\"ended\":true", "\"ended\":false")));
        // The tolerance is the clips' roll under the option only: with it off, a clip one apart is named.
        var oneApart = Base.Replace("""["CLIP",3]""", """["CLIP",2]""");
        Assert.Empty(Differing(Parse(Base), Parse(oneApart), RolledClips(true, static item => item == "CLIP")));
        Assert.Equal(["outcome.debriefing.recovered"], Differing(Parse(Base), Parse(oneApart), RolledClips(false, static item => item == "CLIP")));
        // The last stage of a final: each field is compared, and a record in one side only is named.
        const string Final = """{"kind":"win","ended":true,"state":"BriefingState","final":{"ended":true,"state":"CutsceneState","ending":1}}""";
        Assert.Empty(DifferingOf(Final, Final));
        Assert.Equal(["outcome.final.ending"], DifferingOf(Final, Final.Replace("\"ending\":1", "\"ending\":2")));
        Assert.Equal(["outcome.final.state"], DifferingOf(Final, Final.Replace("CutsceneState", "DebriefingState")));
        Assert.Equal(["outcome.final.ended"], DifferingOf(Final, Final.Replace("\"ended\":true,\"state\":\"Cutscene", "\"ended\":false,\"state\":\"Cutscene")));
        Assert.Equal(["outcome.final"], DifferingOf(Final, """{"kind":"win","ended":true,"state":"BriefingState"}"""));
        Assert.Equal(["outcome.final"], DifferingOf("""{"kind":"win","ended":true,"state":"BriefingState"}""", Final));
        // A debriefing or campaign section one side lacks is not compared; a clip tolerance does not reach a name the predicate rejects.
        Assert.Empty(DifferingOf(Base, """{"kind":"win","ended":true,"state":"DebriefingState"}"""));
        Assert.Equal(["outcome.debriefing.recovered", "outcome.campaign.bases"], DifferingOf(Base, Base.Replace("""["CLIP",3]""", """["CLIP",2]""").Replace("""["CLIP",4]""", """["CLIP",5]"""), static _ => false));
    }

    private static MissionDebriefReport Report(Func<MissionDebriefReport, MissionDebriefReport> edit) => edit(new MissionDebriefReport(
        "t", true, false, "r", 0, true, [], "h", new ReportMission("m", "r", "c", "t", "u", true, 0, "r", "a", 0, false, 0, new Dictionary<int, int>()), false, false, false, 1, [], [], false, [], [],
        new Dictionary<int, int>(), [], "", "", false, null, [], false));

    [Fact]
    public void TheOkButtonPushesTheStatesInTheOrderOfBtnOkClickAndAbandonsThemAfterADestroyedBase()
    {
        Assert.Equal(["GeoscapeState"], BattleDebriefOracleTests.PushedStates(Report(static report => report)));
        var everything = Report(static report => report with
        {
            Save = CampaignSaveKind.Autosave,
            EventOpened = true,
            DeadSoldiersCommended = [new CommendedSoldier(2, "n", "r", 0, [])],
            SoldiersCommended = [new CommendedSoldier(1, "n", "r", 0, [new CommendationAward("c", "n", 1, "STR_AWARD_1")])],
            Promotions = true,
            MissingItems = [new ReportMissingItem("X", 1, "SHIP", 1)],
            ContainmentStates = new Dictionary<int, int> { [2] = 1, [1] = 2, [3] = 0 },
            StoresOverfull = true,
        });
        Assert.Equal(["GeoscapeState", "SaveGameState", "GeoscapeEventState", "CommendationLateState", "CommendationState", "PromotionsState", "CannotReequipState",
            "ManageAlienContainmentState", "ErrorMessageState", "ErrorMessageState", "SellState", "ErrorMessageState"], BattleDebriefOracleTests.PushedStates(everything));
        Assert.Equal(["GeoscapeState", "SaveGameState", "GeoscapeEventState", "CommendationLateState", "CommendationState"], BattleDebriefOracleTests.PushedStates(everything with { DestroyBase = true }));
    }
}
