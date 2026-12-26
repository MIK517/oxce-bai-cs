using System.Diagnostics;
using Oxce.Core.Compatibility;
using Oxce.Core.Random;
using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Bootstrap;
using Oxce.Mods.Discovery;
using Oxce.Mods.Loading;
using Oxce.Mods.Rulesets.Content;
using Oxce.Scripting.Globals;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>The presentation scripts of the private mods (ADR 0055, Phase 8 branch 3 S12): all of them can be run over the views, and answer what they do over the live battle.</summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivatePresentationScriptTests(ITestOutputHelper output)
{
    [Fact]
    public void EveryProgramOfTheCorpusIsBound()
    {
        var (rosigma, _) = BattleOracleTests.PrivateContent("modded/rosigma");
        var warnings = new List<string>();
        var watch = Stopwatch.StartNew();
        var fields = new BattlePresentationScripts(new ScriptTagTable(rosigma), warnings.Add).Fields;
        // The owners' programs and the events of each kind.
        var counts = string.Join(' ', BattleScriptFields.Parsers.Select(parser =>
            $"{rosigma.Scripts.Count(script => script.Scope == ContentScriptScope.Rule && script.ParserName == parser)}+{rosigma.EventPlans.FirstOrDefault(plan => plan.ParserName == parser)?.Plan.Count ?? 0}"));
        Assert.Equal("113+6 19+12 28+5 18+6 0+1 91+0 0+0", counts);
        output.WriteLine($"Rosigma linked in {watch.ElapsedMilliseconds} ms: {fields.Battle.Count} battle, {fields.Units.Count} unit and {fields.Items.Count} item fields, topics {string.Join(' ', fields.Topics)}");
        Assert.True(fields.Units.Count > 5 && fields.Items.Count > 5 && fields.Battle.Count > 0 && fields.Topics.Count > 0);

        // The add-ons of UFO, all at once.
        var root = Oxce.FixtureSupport.FixturePaths.FindRepositoryRoot();
        var installation = TestFixtures.RequirePrivateInstallation();
        var discovery = new ModDiscoveryOptions { ExternalResourceRoots = [installation, Path.Combine(root, "fixtures", "private")] };
        var standard = ModDiscovery.ScanDirectory(Path.Combine(installation, "standard"), options: discovery);
        var catalog = ModCatalog.Create(standard.Mods.Where(static mod => mod.Metadata.Id == "xcom1").Concat(ModDiscovery.ScanDirectory(TestFixtures.RequirePrivateMods(), options: discovery).Mods), standard.CommonLayers);
        var addOns = catalog.Mods.Values.Where(static mod => mod.Metadata.Id == "xcom1" || !mod.Metadata.IsMaster && mod.Metadata.CanActivate("xcom1")).OrderBy(static mod => mod.Metadata.Id, StringComparer.Ordinal)
            .Select(static mod => new ModActivation(mod.Metadata.Id, true));
        var snapshot = ContentSnapshotBuilder.Build(ModLoadPlanner.Create(catalog, addOns, "xcom1", new("Extended", "8.6.1.0")));
        // The Final Mod Pack Extended has an event for the units' colours.
        Assert.Contains(snapshot.Content.EventPlans, static plan => plan.ParserName == "recolorUnitSprite" && plan.Plan.Count != 0);
        _ = new BattlePresentationScripts(new ScriptTagTable(snapshot.Content), warnings.Add);
        Assert.Empty(warnings);
    }

    /// <summary>Every program of Rosigma, of all kinds, with the mod's events, over what each side of a saved battle is shown.</summary>
    [Theory]
    [InlineData("_autobattle_.asav")]
    [InlineData("battlescape 1.sav")]
    [InlineData("battlescape 2.sav")]
    public void TheViewsAnswerWhatTheBattleDoes(string save)
    {
        var (_, _, _, battle) = PrivateBattleMapTests.Load("modded/rosigma", save, null);
        var tags = battle.CampaignLink!.Campaign!.ScriptTags;
        // The event of the steps' sounds asks for this tag alone, which no unit of the saves has.
        foreach (var teleporting in battle.Units.Where(static unit => !unit.IsOut).DistinctBy(static unit => unit.Faction))
            (teleporting.ScriptValues ??= new ScriptValueState(tags.Catalog, tags.Catalog.Types.Single(static type => type.Name == "BattleUnit").Id)).Set("Tag.UNIT_IS_TELEPORTING", 1);
        var warnings = new List<string>();
        var content = new BattlePresentationScripts(tags, warnings.Add);
        var live = new BattleLiveScripts(battle, content);
        var (runs, answers) = (0, new HashSet<(string, int)>());
        var clouds = new HashSet<BattleVaporParticle>();
        var different = new List<string>();
        string[] Owners(string parser) => ["", .. tags.Content.Scripts.Where(script => script.Scope == ContentScriptScope.Rule && script.ParserName == parser).Select(static script => script.OwnerId)];
        foreach (var side in new[] { BattleFaction.Player, BattleFaction.Hostile })
        {
            var viewer = new BattleViewer(side);
            var values = battle.ScriptValuesView(viewer)!;
            var model = new BattlePresentationModel(viewer, battle.Overview(viewer), Enumerable.Range(0, battle.Height).Select(level => battle.LevelView(viewer, level)!), battle.ItemViews(viewer), battle.DarkTerrain(viewer), values);
            var scripts = (BattleSceneScripts)content.Over(model);
            var units = battle.Units.Where(unit => model.Units.ContainsKey(unit.Id) && !unit.IsOut).ToArray();
            Assert.NotEmpty(units);
            const int frame = 13;
            model.Screen = new BattleScreenState(frame);
            foreach (var owner in Owners("selectUnitSprite"))
                foreach (var unit in units)
                    for (var part = 0; part < 12; part++)
                        Compare("selectUnitSprite", owner, unit.Id, live.Run("selectUnitSprite", owner, unit, 100, 3, part, frame, 2), scripts.UnitSprite(owner, unit.Id, 100, 3, part, frame, 2));
            foreach (var owner in Owners("recolorUnitSprite"))
                foreach (var unit in units)
                    foreach (var burn in new[] { 0, 9 })
                    {
                        var colors = scripts.UnitColors(owner, unit.Id, 3, frame, 2, burn);
                        for (var pixel = 1; pixel < 256; pixel += 7) ComparePixel("recolorUnitSprite", owner, unit.Id, live.Run("recolorUnitSprite", owner, unit, pixel, 77, 3, frame, 2, burn), colors[(byte)pixel, 77]);
                    }
            foreach (var shown in values.Items)
            {
                var item = battle.ItemById(shown.ItemId)!;
                foreach (var owner in Owners("selectItemSprite"))
                    for (var part = 8; part < 12; part++)
                        Compare("selectItemSprite", owner, item.Id, live.Run("selectItemSprite", owner, item, 100, 3, part, frame, 2), scripts.ItemSprite(owner, item.Id, item.ItemType, 100, 3, part, frame, 2));
                foreach (var owner in Owners("recolorItemSprite"))
                {
                    var colors = scripts.ItemColors(owner, item.Id, item.ItemType, 8, frame, 2);
                    for (var pixel = 1; pixel < 256; pixel += 37) ComparePixel("recolorItemSprite", owner, item.Id, live.Run("recolorItemSprite", owner, item, pixel, 77, 8, frame, 2), colors[(byte)pixel, 77]);
                }
            }
            var sounds = new BattleStepSounds(-1, 2, 4, WalksFrom: true, WalksTo: true, Flies: true, BattleMoveKind.Normal, WalkOffset: 20, FlyingSound: 15);
            foreach (var owner in Owners("selectMoveSoundUnit"))
                foreach (var unit in units)
                    for (var phase = 0; phase < 8; phase++)
                        foreach (var step in new[] { sounds, sounds with { UnitSound = 42 }, sounds with { WalksFrom = false, Move = BattleMoveKind.Run } })
                            Compare("selectMoveSoundUnit", owner, unit.Id, live.MoveSound(owner, unit, phase, step, phase > 3), scripts.MoveSound(owner, unit.Id, phase, step, phase > 3, standing: false));
            // A shot's vapour: each program for the ammunition of every weapon shown, or for the weapon where it is its own.
            var cloud = new BattleVaporCloud(0, "", 0, "", 9, 1700, 5200, new(200, -150, 30), new(150, 200, 0), new(-20, 15, 254));
            foreach (var shown in values.Items)
            {
                var weapon = battle.ItemById(shown.ItemId)!;
                var ammo = weapon.AmmoSlots.FirstOrDefault(static slot => slot is not null) is { } loaded ? battle.ItemById(loaded)! : weapon;
                var shot = cloud with { WeaponId = weapon.Id, WeaponType = weapon.ItemType, AmmoId = ammo.Id, AmmoType = ammo.ItemType };
                foreach (var owner in Owners("vaporParticleAmmo"))
                    foreach (var number in new[] { 0, 5 })
                    {
                        var start = new BattleVaporParticle(7, default, default, default, 128, 60 + 20 * number, 33);
                        var (one, other) = (new SplitMix64RandomSource((ulong)(weapon.Id + number)), new SplitMix64RandomSource((ulong)(weapon.Id + number)));
                        var expected = live.Vapor(owner, "", weapon, ammo, shot, number, start, one);
                        var actual = scripts.Vapor(owner, "", shot, number, start, other);
                        runs++;
                        clouds.Add(expected with { Offset = default });
                        if (expected != actual || one.State != other.State) different.Add($"vaporParticleAmmo of {owner} for {ammo.Id}: the battle {expected}, the views {actual}");
                    }
            }
        }
        // The programs do what they are there for: many colours, speeds and lives.
        Assert.True(clouds.Count > 100, $"Only {clouds.Count} kinds of particle.");
        output.WriteLine($"{runs} runs, {clouds.Count} kinds of particle, {answers.Count} different answers, {different.Count} differences");
        Assert.Empty(warnings);
        Assert.True(different.Count == 0, $"{different.Count} of {runs} differ: {string.Join("; ", different.Take(12))}");
        Assert.True(answers.Count > 100);
        Assert.Contains(("selectMoveSoundUnit", 40), answers);

        void ComparePixel(string parser, string owner, int id, int expected, byte actual) => Compare(parser, owner, id, expected == 0 ? 77 : (byte)expected, actual);

        void Compare(string parser, string owner, int id, int expected, int actual)
        {
            runs++;
            answers.Add((parser, expected));
            if (expected != actual) different.Add($"{parser} of {owner} for {id}: the battle {expected}, the views {actual}");
        }
    }
}
