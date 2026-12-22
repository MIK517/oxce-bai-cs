using System.Diagnostics;
using Oxce.Core.Diagnostics;
using Oxce.Core.Random;
using Oxce.Engine.Battlescape;
using Oxce.Formats.Yaml;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Bootstrap;
using Oxce.Mods.Rulesets.Content;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 2 acceptance on the private active-battle saves (vanilla UFO, TFTD and Rosigma <c>battlescape/</c>):
/// each <c>battleGame</c> loads into <see cref="BattleState"/> and rewrites over its source with semantic equality, a
/// second rewrite is byte-stable, and every written battle passes the conformance reader. S1 covers the battle root, S2
/// the map (its data sets loaded with the installation's terrain files), S3 the units and S4 the items; S5 loads and
/// rewrites each save through the campaign; S6 checks the written save with its header
/// (<see cref="BattleSaveConformance.CheckSave"/>) and replays the SDL host's save and load.
/// </summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleSaveTests
{
    private static readonly (string Master, string AddOn, string Family, int Saves)[] Families =
    [
        ("xcom1", "-", "vanilla-ufo", 3), ("xcom2", "-", "vanilla-tftd", 2), ("40k", "40k_ROSIGMA_edits", "modded/rosigma", 3),
    ];

    private static readonly YamlReadOptions ReadOptions = new() { MaxBytes = 32 * 1024 * 1024, MaxNodes = 2_000_000 };

    /// <summary>
    /// The active-battle saves of each family. Each save is verified (<see cref="Verify"/>) in a class of its own (<see cref="PrivateBattleSavePlayTests"/>), so that the
    /// saves play in parallel; this checks that the corpus holds exactly these saves and that each has its class.
    /// </summary>
    [Fact]
    public void EachActiveBattleSaveHasAClassThatLoadsRewritesAndPlaysIt()
    {
        TestFixtures.RequirePrivateInstallation();
        var saves = TestFixtures.RepositoryPath("fixtures", "private", "saves");
        Assert.SkipUnless(Directory.Exists(saves), "The private save corpus is not available in this checkout.");
        var corpus = new List<(string Family, string Save)>();
        foreach (var (_, _, family, count) in Families)
        {
            var paths = Directory.EnumerateFiles(Path.Combine(saves, family.Replace('/', Path.DirectorySeparatorChar), "battlescape"))
                .Where(static path => path.EndsWith(".sav", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".asav", StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.Ordinal).ToArray();
            Assert.Equal(count, paths.Length);
            corpus.AddRange(paths.Select(path => (family, Path.GetFileName(path))));
        }
        var played = typeof(PrivateBattleSavePlayTests).Assembly.GetTypes()
            .Where(static type => type.IsSubclassOf(typeof(PrivateBattleSavePlayTests)) && !type.IsAbstract)
            .Select(static type => (PrivateBattleSavePlayTests)Activator.CreateInstance(type)!)
            .Select(static test => (test.Family, test.Save));
        Assert.Equal(corpus.Order(), played.Order());
    }

    /// <summary>Loads the family's content and verifies one of its active-battle saves (<see cref="PrivateBattleSavePlayTests"/>).</summary>
    internal static void VerifySave(string family, string save)
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        var saves = TestFixtures.RepositoryPath("fixtures", "private", "saves");
        Assert.SkipUnless(Directory.Exists(saves), "The private save corpus is not available in this checkout.");
        var path = Path.Combine(saves, family.Replace('/', Path.DirectorySeparatorChar), "battlescape", save);
        Assert.True(File.Exists(path), path);
        var (master, addOn, _, _) = Families.Single(candidate => candidate.Family == family);
        var (content, files, options) = Load(installation, master, addOn);
        Verify(path, content, new BattleTerrainLoader(content.RuntimeRules.Battle, files), options, family == "modded/rosigma");
    }

    /// <summary>
    /// Phase 7 branch 8 S11: the cost of each script family on the largest map (Rosigma, 60x60x8) the baselines record: the median of several rounds over every unit or item of the first
    /// loaded battle, per call, with the field of view of the load (the visibility script's cost) beside them. The figures go to <c>artifacts/private-battle-script-family-timings.json</c>.
    /// </summary>
    [Fact]
    public void EachRosigmaScriptFamilyRunsOnTheLargestMapAndItsCostIsRecorded()
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        var saves = TestFixtures.RepositoryPath("fixtures", "private", "saves", "modded", "rosigma", "battlescape");
        Assert.SkipUnless(Directory.Exists(saves), "The private save corpus is not available in this checkout.");
        var (content, _, options) = Load(installation, "40k", "40k_ROSIGMA_edits");
        var path = Directory.EnumerateFiles(saves).Where(static file => file.EndsWith(".sav", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).First();
        var battle = BattleScenario.Battle(OxceSaveAdapter.LoadFile(path, content, new SplitMix64RandomSource(1), options).Campaign);
        var hooks = Assert.IsType<BattleScriptHooks>(battle.Hooks);
        var units = battle.Units.Where(static unit => !unit.IsOut && unit.Position is not null).ToArray();
        var soldiers = units.Where(static unit => unit.Faction == BattleFaction.Player && unit.SoldierId is not null).ToArray();
        var items = battle.Items.ToArray();
        var actor = units.First(static unit => unit.Faction == BattleFaction.Player);
        var skills = content.RuntimeRules.Skills.Rules.Select(static rule => rule.Value).ToArray();
        var turn = battle.Turn;
        var results = new Dictionary<string, double>();
        void Measure(string family, int calls, Action round)
        {
            Assert.True(calls > 0, family);
            round();
            var samples = new List<double>();
            for (var repeat = 0; repeat < 7; repeat++)
            {
                var start = Stopwatch.GetTimestamp();
                round();
                samples.Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds / calls);
            }
            samples.Sort();
            results[family] = Math.Round(samples[samples.Count / 2], 2);
        }
        Measure("newTurnUnit", units.Length, () => { foreach (var unit in units) hooks.NewTurnUnit(battle, unit, turn, 0); });
        Measure("newTurnItem", items.Length, () => { foreach (var item in items) hooks.NewTurnItem(battle, item, turn, 0); });
        Measure("createUnit", units.Length, () => { foreach (var unit in units) hooks.CreateUnit(battle, unit); });
        Measure("createItem", items.Length, () => { foreach (var item in items) hooks.CreateItem(battle, item, null); });
        Measure("applySoldierBonuses", soldiers.Length, () => { foreach (var unit in soldiers) hooks.ApplySoldierBonuses(battle, unit); });
        Measure("healUnit", units.Length, () =>
        {
            foreach (var unit in units) hooks.HealUnit(battle, new BattleAttack(BattleActionType.Use, actor), unit, new BattleHealing(0, 0, 1, 1, 1, 1, 1, 1, 0));
        });
        Measure("skillUseUnit", skills.Length, () =>
        {
            foreach (var rule in skills) hooks.SkillUseUnit(battle, actor, null, rule, (BattleActionType)rule.TargetMode, haveTimeUnits: true, new BattleSkillUseValues(true, false));
        });
        // The visibility script runs in every unit's field of view: the whole map's, which the load itself makes.
        var fov = new List<double>();
        for (var repeat = 0; repeat < 3; repeat++)
        {
            var start = Stopwatch.GetTimestamp();
            battle.Sight().RecalculateFov();
            fov.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        fov.Sort();
        results["recalculateFov (ms, whole map, visibility script on)"] = Math.Round(fov[1], 1);
        Directory.CreateDirectory(TestFixtures.RepositoryPath("artifacts"));
        BattleAcceptanceTurns.RecordOutcome(TestFixtures.RepositoryPath("artifacts", "private-battle-script-family-timings.json"),
            $"{Path.GetFileName(path)} ({battle.Width}x{battle.Length}x{battle.Height}, {units.Length} units, {items.Length} items, {BattleAcceptanceTurns.Build}; microseconds per call)", results);
    }

    [Fact]
    public void EveryRosigmaSkillScriptRunsOnTheHooksOfALoadedBattle()
    {
        // Phase 7 branch 8 S7: the skills' skillUseUnit scripts and the armors' healUnit scripts of Rosigma are bound; each skill's runs for a unit of a loaded battle (a script's own errors end that program only).
        var installation = TestFixtures.RequirePrivateInstallation();
        var saves = TestFixtures.RepositoryPath("fixtures", "private", "saves", "modded", "rosigma", "battlescape");
        Assert.SkipUnless(Directory.Exists(saves), "The private save corpus is not available in this checkout.");
        var (content, _, options) = Load(installation, "40k", "40k_ROSIGMA_edits");
        // Rosigma binds skillUseUnit as global events (no skill owns a script), so every skill's use runs them.
        Assert.True(BattleState.HasEventPlan(content, "skillUseUnit"));
        var skills = content.RuntimeRules.Skills.Rules.Select(static rule => rule.Value).ToArray();
        Assert.NotEmpty(skills);
        var path = Directory.EnumerateFiles(saves).Where(static file => file.EndsWith(".sav", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).First();
        var loaded = OxceSaveAdapter.LoadFile(path, content, new SplitMix64RandomSource(1), options);
        var battle = BattleScenario.Battle(loaded.Campaign);
        var hooks = Assert.IsType<BattleScriptHooks>(battle.Hooks);
        var actor = battle.Units.First(static unit => unit.Faction == BattleFaction.Player && unit.Status == BattleUnitStatus.Standing);
        foreach (var rule in skills)
            hooks.SkillUseUnit(battle, actor, null, rule, (BattleActionType)rule.TargetMode, haveTimeUnits: true, new BattleSkillUseValues(true, false));
    }

    private static void Verify(string path, RuntimeContent content, BattleTerrainLoader terrain, OxceSaveLoadOptions options, bool rosigma)
    {
        // The campaign's soldiers, which the soldier units are made from (SavedGame::getSoldier).
        var loaded = OxceSaveAdapter.LoadFile(path, content, new SplitMix64RandomSource(1), options);
        var campaign = BattleRestoreCampaign.From(loaded.Campaign);
        var name = Path.GetFileName(path);
        var documents = YamlCompatibilityReader.Parse(File.ReadAllText(path), name, ReadOptions);
        var body = (YamlMappingNode)documents.Documents[1].Root;
        Assert.True(body.TryGet("battleGame", out var node) && node is YamlMappingNode, name);
        var source = (YamlMappingNode)node!;
        // The UFO the battle is at (Ufo inBattlescape), from which the readers derive a UFO mission's deployment.
        var ufo = body.TryGet("ufos", out var ufos) && ufos is YamlSequenceNode list
            ? list.Items.OfType<YamlMappingNode>().FirstOrDefault(static map => map.ReadBoolean("inBattlescape", false))?.ReadString("type", "") ?? ""
            : "";
        var diagnostics = new DiagnosticCollector(100);
        var snapshot = OxceBattleSave.Read(source, content, diagnostics);
        // Nothing is skipped; a unit caught mid-panic (status 8) is what the reference's sanity check logs.
        Assert.All(diagnostics.Snapshot(), static item => Assert.Equal(OxceBattleSave.UnitStatusCode, item.Code));
        var battle = BattleState.Restore(snapshot, content, terrain, ufo, campaign);
        // Every corpus battle is past its first turn and has a deployment the readers find.
        Assert.True(battle.Turn >= 1, name);
        Assert.NotEqual("", battle.DeploymentId);
        // S5: the campaign's load restores the same battle (its deployment from the UFO in the battlescape), which the
        // campaign may save (past its first turn), and its rewrite holds the battle as the module writes it.
        var held = BattleScenario.Battle(loaded.Campaign);
        // Phase 7 branch 6 S8: the content's visibility scripts run in the load's sight.
        var runsScripts = BattleScriptHooks.For(new ScriptTagTable(content)) is not null;
        Assert.Equal(runsScripts, held.Hooks is BattleScriptHooks);
        // Rosigma binds visibilityUnit scripts and events, so its battles run them on the load.
        if (rosigma) Assert.True(runsScripts, name);
        AssertFreeUnitWalks(path, content, options);
        // Phase 7 branch 3 S7: the loaded battle opens directly in the battlescape, which draws and ticks for the local player,
        // and no viewer of another side sees a unit its side did not spot.
        var context = PrivateBattleGenerationTests.Context(loaded.Campaign);
        Assert.True(context.Open());
        Assert.Equal(1, context.Screens.Count);
        var screen = Assert.IsType<BattlescapeClient>(context.Screens.Top);
        context.Screens.Tick(TimeSpan.FromMilliseconds(16));
        Assert.True(screen.Frame.Width > 0 && screen.Frame.Height > 0);
        Assert.Contains(screen.Frame.Pixels.ToArray(), static pixel => pixel is >= BattleUiContext.Color.FloorShade and < BattleUiContext.Color.FloorShade + 16);
        PrivateBattleGenerationTests.AssertOtherSidesSeeOnlyTheirOwn(loaded.Campaign, held);
        Assert.Equal(battle.DeploymentId, held.DeploymentId);
        Assert.Null(loaded.Campaign.QuerySaveRefusal());
        var captured = loaded.Campaign.Capture();
        // Phase 7 branch 6 S11: a save that holds an X-COM unit mid-panic (status 8) at a turn past the first is handled by the campaign's load (BattlescapeGame::init,
        // handlePanickingPlayer: the flight or the berserk's shots, and the selection), so its battle differs from the plain restore's by what the panic did.
        var midPanic = battle.Side == BattleFaction.Player && battle.Turn > 1
            && battle.Units.Any(static unit => unit.Faction == BattleFaction.Player && unit.OriginalFaction == BattleFaction.Player
                && unit.Status is BattleUnitStatus.Panicking or BattleUnitStatus.Berserk);
        if (midPanic)
            Assert.DoesNotContain(held.Units, static unit => unit.Faction == BattleFaction.Player && unit.Status is BattleUnitStatus.Panicking or BattleUnitStatus.Berserk);
        else
            Assert.Equal(Emit(OxceBattleSave.Write(battle.Capture(), source)), Emit(OxceBattleSave.Write(captured.Battle!, source)));
        var rewritten = OxceSaveAdapter.EmitLoadedCampaign(captured, loaded.Source);
        Assert.Equal(battle.Turn, BattleSaveConformance.CheckSave(rewritten, name).ReadInt32("turn", 0));
        // The SDL host's save and load (GameSession.Save and LoadNow in Oxce.App): CaptureForSave,
        // the atomic rewrite over the loaded source with the globe view, and LoadFile with the terrain files; the battle
        // comes back as saved.
        var hostFile = Path.Combine(Directory.CreateTempSubdirectory("oxce-private-battle-host-").FullName, name);
        try
        {
            var forSave = loaded.Campaign.CaptureForSave(out var refusal);
            Assert.True(forSave is not null, refusal);
            OxceSaveAdapter.RewriteLoadedCampaignAtomic(hostFile, forSave!, loaded.Source,
                new OxceSaveWriteOptions { GlobeView = new(0.5, -0.25, 2) });
            BattleSaveConformance.CheckSave(File.ReadAllText(hostFile), name);
            // The host's load options: the default YAML limits and a diagnostics sink.
            var hostDiagnostics = new DiagnosticCollector();
            var hosted = OxceSaveAdapter.LoadFile(hostFile, content, new SplitMix64RandomSource(0),
                new OxceSaveLoadOptions(options.MasterId, options.ActiveMods, Diagnostics: hostDiagnostics) { BattleTerrainFiles = options.BattleTerrainFiles });
            Assert.All(hostDiagnostics.Snapshot(), static item => Assert.Equal(OxceBattleSave.UnitStatusCode, item.Code));
            var hostedBattle = hosted.Campaign.Capture().Battle!;
            Assert.Equivalent(captured.Battle, hostedBattle, strict: true);
            // Equivalence ignores collection order; the module's writes compare it.
            Assert.Equal(Emit(OxceBattleSave.Write(captured.Battle!)), Emit(OxceBattleSave.Write(hostedBattle)));
        }
        finally { Directory.Delete(Path.GetDirectoryName(hostFile)!, recursive: true); }
        var written = OxceBattleSave.Write(battle.Capture(), source);
        BattleSaveConformance.Check(written);
        // The restore changes nothing but what the load's field of view recomputes (recalculateFOV: the discovered tiles, the spotting, the
        // port's discovery node), so the battle as read and as restored write alike once those are left out.
        Assert.Equal(Normalized(WithoutSight(WithoutUnitQuirks(source))), Normalized(WithoutSight(written)));
        Assert.Equivalent(BattleSaveUnitTests.SightFree(snapshot).Tiles, BattleSaveUnitTests.SightFree(battle.Capture()).Tiles, strict: true);
        var text = Emit(written);
        var reread = (YamlMappingNode)YamlCompatibilityReader.Parse(text, name, ReadOptions).Documents[0].Root;
        var again = OxceBattleSave.Write(BattleState.Restore(OxceBattleSave.Read(reread, content), content, terrain, ufo, campaign).Capture(), reread);
        Assert.Equal(text, Emit(again));
    }

    /// <summary>
    /// Phase 7 branch 4 S11: the loaded battle has its lighting and field of view computed (the player sees discovered, shaded tiles and
    /// its own units' sight) and, when it is the player's turn, a free player unit walks along a computed path (or the walk is refused
    /// by a named reason of a later branch). Runs on its own load, so the comparisons of <see cref="Verify"/> see the battle as saved.
    /// </summary>
    private static void AssertFreeUnitWalks(string path, RuntimeContent content, OxceSaveLoadOptions options)
    {
        var name = Path.GetFileName(path);
        var loadedFile = OxceSaveAdapter.LoadFile(path, content, new SplitMix64RandomSource(1), options);
        var campaign = loadedFile.Campaign;
        var battle = BattleScenario.Battle(campaign);
        var context = PrivateBattleGenerationTests.Context(campaign);
        Assert.True(context.Open());
        var screen = Assert.IsType<BattlescapeClient>(context.Screens.Top);
        var view = campaign.GetQuery<IBattleViewQuery>()!;
        var discovered = Enumerable.Range(0, battle.Height).Sum(level => view.QueryLevel(BattleViewer.LocalPlayer, level)!.Tiles.Count);
        Assert.True(discovered > 0, $"{name}: no tile is discovered after the load.");
        Assert.Contains(battle.Units, static unit => unit.Faction == BattleFaction.Player && unit.Position is not null);
        var label = $"{Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(path)))}/{name}";
        BattleAcceptanceDriver.Measure(label, campaign, battle);
        if (battle.Side != BattleFaction.Player || battle.Phase != BattlePhase.InProgress) return;
        var outcome = BattleAcceptanceDriver.Walk(screen, battle);
        // A battle whose armors bind a visibility script refuses even the selection (branch 8): the refusal is named, not silent.
        Assert.NotNull(outcome);
        Assert.True(outcome!.Refusal is not null || outcome.Steps > 0, name);
        BattleAcceptanceDriver.Record(label, outcome, BattleAcceptanceDriver.OpenDoor(screen, battle));
        // Phase 7 branch 5 S11: a player unit with a weapon attacks, or the attack is refused for a named reason (a later branch's, for a battle whose armors
        // bind a visibility script); a grenade is thrown where a soldier carries one.
        var fight = BattleAcceptanceCombat.Fight(label, context, screen, campaign, battle);
        Assert.True(fight.Shot is not null || fight.ShotRefusal is not null, $"{name}: no soldier attacked and no refusal was named.");
        if (fight.Shot is null) BattleAcceptanceDriver.RequireLaterBranch(fight.ShotRefusal!);
        // Placement is the generator's rule; a saved battle keeps its units where they were.
        battle.Validate(placement: false);
        // Phase 7 branch 6 S28: the loaded battle ends turns (the AI plays the hostile side), or the command is refused for a named reason of a later branch; it saves and reloads at
        // the player's turn and goes on.
        var played = BattleAcceptanceTurns.Play(label, screen, campaign, battle, turns: 4, reload: live =>
            OxceSaveAdapter.Load(OxceSaveAdapter.EmitLoadedCampaign(live.Capture(), loadedFile.Source), name, content, new SplitMix64RandomSource(1), options).Campaign, secondSlot: false);
        Assert.True(played.Turns > 0 || played.Stopped is not null, $"{name}: no turn was played and none was refused.");
        // Phase 7 branch 7 S11: the battle is aborted when it has no outcome and finished; the debriefing's state is checked and its save reads back.
        BattleAcceptanceFinish.Finish(label, campaign, battle, live => OxceSaveAdapter.EmitLoadedCampaign(live.Capture(), loadedFile.Source),
            text => OxceSaveAdapter.Load(text, name, content, new SplitMix64RandomSource(1), options).Campaign);
    }

    // BattleUnit::save writes turnsSinceSpotted, turnsLeftSpottedForSnipers and turnsSinceStunned twice, the first two
    // first as the arrays' pointers; the load reads the first of each (useIndex), cut to its low byte. The port writes each
    // once with that value (ADR 0039), so the source is compared in that form.
    private static readonly string[] DuplicatedUnitKeys = ["turnsSinceSpotted", "turnsLeftSpottedForSnipers", "turnsSinceStunned"];

    private static YamlMappingNode WithoutUnitQuirks(YamlMappingNode battle) => new(battle.Span, battle.Entries.Select(entry =>
        entry.ScalarKey == "units" && entry.Value is YamlSequenceNode units
            ? entry with { Value = new YamlSequenceNode(units.Span, units.Items.Select(static unit => unit is YamlMappingNode map ? Once(map) : unit)) }
            : entry), battle.Tag, battle.Anchor);

    // What the load's field of view recomputes (recalculateFOV) and a rewrite of the restored battle therefore changes: the tiles' discovered
    // flags (inside binTiles, compared as snapshots), the port's discovery node and each unit's spotting.
    private static readonly string[] SightUnitKeys =
    [
        "visible", "turnsSinceSpotted", "turnsSinceSpottedByXcom", "turnsSinceSpottedByCivilian", "turnsLeftSpottedForSnipers",
        "turnsLeftSpottedForSnipersByXcom", "turnsLeftSpottedForSnipersByCivilian", "turnsSinceSeenByHostile", "turnsSinceSeenByNeutral",
        "turnsSinceSeenByPlayer", "tileLastSpottedByHostile", "tileLastSpottedByNeutral", "tileLastSpottedByPlayer",
        "tileLastSpottedForBlindShotByHostile", "tileLastSpottedForBlindShotByNeutral", "tileLastSpottedForBlindShotByPlayer",
    ];

    private static YamlMappingNode WithoutSight(YamlMappingNode battle) => new(battle.Span, battle.Entries
        .Where(static entry => entry.ScalarKey is not ("binTiles" or "oxcePortBattle"))
        .Select(static entry => entry.ScalarKey == "units" && entry.Value is YamlSequenceNode units
            ? entry with
            {
                Value = new YamlSequenceNode(units.Span, units.Items.Select(static unit => unit is YamlMappingNode map
                    ? new YamlMappingNode(map.Span, map.Entries.Where(static field => !SightUnitKeys.Contains(field.ScalarKey)), map.Tag, map.Anchor)
                    : unit)),
            }
            : entry), battle.Tag, battle.Anchor);

    // The load also drops the AI module of a player's unit and of a dead or ignored one (SavedBattleGame::load, the units'
    // first pass), so the reference's own rewrite has no AI for them.
    private static YamlMappingNode Once(YamlMappingNode unit)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var entries = new List<YamlMappingEntry>();
        var dropAi = unit.ReadInt32("faction", -1) == 0 || unit.ReadInt32("status", 0) is 6 or 10;
        foreach (var entry in unit.Entries)
        {
            if (entry.ScalarKey == "AI" && dropAi) continue;
            if (entry.ScalarKey is not { } key || !DuplicatedUnitKeys.Contains(key)) entries.Add(entry);
            else if (seen.Add(key))
                entries.Add(entry with
                {
                    Value = new YamlScalarNode(entry.Value.Span,
                    (YamlValueReader.ReadInt32(entry.Value) & 0xFF).ToString(System.Globalization.CultureInfo.InvariantCulture), YamlScalarStyle.Plain)
                });
        }
        return new YamlMappingNode(unit.Span, entries, unit.Tag, unit.Anchor);
    }

    private static string Emit(YamlMappingNode node) =>
        YamlCompatibilityWriter.Emit(new YamlDocumentSet("battle.yaml", [new YamlDocument(node, node.Span)]));

    private static string Normalized(YamlMappingNode node) =>
        YamlSemanticNormalizer.NormalizeToJson(new YamlDocumentSet("battle.yaml", [new YamlDocument(node, node.Span)]));

    internal static (RuntimeContent Content, IBattleTerrainFiles Files, OxceSaveLoadOptions Options) Load(string installation, string master, string addOn)
    {
        var cacheDirectory = Directory.CreateTempSubdirectory("oxce-private-battle-save-cache-");
        try
        {
            var request = InstallationLoadRequest.ForMasterAndAddOn(installation, master, addOn, new("Extended", "8.6.1.0"));
            var loaded = InstallationContentLoader.Load(request, new() { Cache = new() { DirectoryPath = cacheDirectory.FullName } },
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
            var files = new VirtualBattleTerrainFiles(loaded.VirtualFiles!);
            // The campaign's load restores its battle too (S5), which needs the terrain files.
            var options = new OxceSaveLoadOptions(request.MasterId, request.ActiveMods.ToHashSet(StringComparer.Ordinal), ReadOptions)
            {
                BattleTerrainFiles = files,
            };
            return (loaded.Content!, files, options);
        }
        finally { cacheDirectory.Delete(recursive: true); }
    }
}
