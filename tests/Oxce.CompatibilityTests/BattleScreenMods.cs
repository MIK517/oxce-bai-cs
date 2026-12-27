using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.FixtureSupport;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

[assembly: AssemblyFixture(typeof(Oxce.CompatibilityTests.BattleScreenMods.Lifetime))]

namespace Oxce.CompatibilityTests;

/// <summary>The panel's mod with the items, the soldiers and the terrain of a battle's rules; its files stay until the class is done, as the screens read more of them.</summary>
public sealed class BattleScreenMods : IDisposable
{
    private readonly Dictionary<string, (RuntimePresentationContent Presentation, RuntimeBattleLook Look)> _loaded = [];
    private readonly List<TemporaryModFixture> _files = [];
    /// <summary>The armor that has no paperdoll here.</summary>
    internal const string Unpictured = "UNPICTURED";
    private static readonly string[] ScenarioSets = ["BLANKS", "TESTSET"];

    /// <summary>What the tests share that open a campaign's battle through the host; <see cref="Lifetime"/> deletes its files after the run.</summary>
    internal static BattleScreenMods Shared { get; } = new();

    internal (RuntimePresentationContent Presentation, BattleScreenContent Screen) Of(Arena arena) => Of(arena.Campaign);

    /// <summary>The content of the campaign's battle, or of one that <see cref="BattleScenario.Requested"/> asks for; <paramref name="others"/> are the terrains of a later stage.</summary>
    internal (RuntimePresentationContent Presentation, BattleScreenContent Screen) Of(CampaignState campaign, params IEnumerable<string> others) => With(campaign, "", others);

    private (RuntimePresentationContent Presentation, BattleScreenContent Screen) With(CampaignState campaign, string changes, IEnumerable<string> others)
    {
        var battle = (campaign.GetQuery<IBattleQuery>() as CampaignBattles)?.Battle;
        var sets = (battle?.Map.DataSets.Select(static set => set.Name) ?? ScenarioSets.Where(set => Terrain(campaign, set) is not null)).Concat(others).Distinct().ToArray();
        (RuntimePresentationContent Presentation, RuntimeBattleLook Look) loaded;
        lock (_loaded) loaded = Load(campaign, sets, changes);
        // The sprites are of one application's thread, and the tests run side by side.
        return (loaded.Presentation, new BattleScreenContent(new BattleSprites(loaded.Presentation, loaded.Look, hairBleach: true), new PlainBattleScripts(), loaded.Look, Tftd: false));
    }

    private static ReadOnlyMemory<byte>? Terrain(CampaignState campaign, string set) => (campaign.BattleTerrainFiles ?? TerrainFiles()).Read($"TERRAIN/{set}.MCD");

    /// <summary>
    /// The screens' context over a session of the campaign with its battle's pictures: its commands go through <paramref name="wrap"/>, its strings are the keys, and it hears the
    /// session's events through its feed. <paramref name="changes"/> are rules over those of the pictures. The session lives as long as the campaign.
    /// </summary>
    internal static BattleUiContext Context(CampaignState campaign, Func<ICampaignCommandTarget, ICampaignCommandTarget>? wrap = null, IReadOnlyDictionary<string, string>? strings = null,
        Func<long>? clock = null, UserOptions? options = null, string changes = "", ISessionCommandScheduler? scheduler = null, params IEnumerable<string> others)
    {
        var session = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        if (scheduler is not null) session.Scheduler = scheduler;
        session.UseCampaign(campaign);
        var handle = session.Attach(PlayerId.Local);
        var ui = CampaignUiSession.ForCampaign(handle, handle, handle);
        var content = Shared.With(campaign, changes, others);
        return new(wrap?.Invoke(ui.Commands) ?? ui.Commands, ui.Battle!, ScreenHarness.BattleLayer(strings, clock, content.Presentation, options: options))
        {
            Feed = new BattleSessionFeed(handle),
            Content = content.Screen,
        };
    }

    private (RuntimePresentationContent Presentation, RuntimeBattleLook Look) Load(CampaignState campaign, string[] sets, string changes)
    {
        var mod = campaign.Content.RuntimeRules;
        var rules = "items:\n" + string.Join('\n', mod.Items.Rules.Select(static item => $"  - {{type: {item.Id}, battleType: {(int)item.Value.BattleType}, bigSprite: 1, handSprite: 0, floorSprite: 0, specialIconSprite: 5, invWidth: 1, invHeight: 1}}"));
        rules += "\narmors:\n" + string.Join('\n', mod.Armors.Rules.Select(static armor => $"  - {{type: {armor.Id}, spriteSheet: XCOM_0.PCK, spriteInv: {(armor.Id == Unpictured ? "NO_PICTURE" : "MAN_")}, size: {armor.Value.Size}}}"));
        rules += "\nsoldiers:\n" + string.Join('\n', mod.Soldiers.Rules.Where(static soldier => soldier.Id != "STR_SOLDIER")
            .Select(static soldier => $"  - {{type: {soldier.Id}, armor: STR_PLAIN, minStats: {{tu: 50}}, maxStats: {{tu: 60}}, statCaps: {{tu: 80}}}}"));
        var key = rules + changes + string.Join('|', sets.Select(set => set + Terrain(campaign, set)!.Value.Length));
        if (_loaded.TryGetValue(key, out var loaded)) return loaded;
        var files = BattlePanelFixture.Write([]);
        files.WriteResource("Ruleset/more.rul", rules + "\n");
        // The files are read from the last to the first.
        if (changes.Length != 0) files.WriteResource("Ruleset/achanges.rul", changes);
        _files.Add(files);
        var units = Directory.CreateDirectory(Path.Combine(files.ModRoot, "UNITS")).FullName;
        foreach (var sheet in new[] { "XCOM_0", "HANDOB", "FLOOROB" })
        {
            // Frames of one pixel, as many as a drawing routine asks for.
            File.WriteAllBytes(Path.Combine(units, sheet + ".PCK"), [.. Enumerable.Range(0, 300).SelectMany(static _ => new byte[] { 0, 1, 255 })]);
            File.WriteAllBytes(Path.Combine(units, sheet + ".TAB"), [.. Enumerable.Repeat((byte)1, 600)]);
        }
        // The arrow of the facing, which Alt shows.
        File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(files.ModRoot, "UFOGRAPH")).FullName, "DETBLOB.DAT"), new byte[4096]);
        var terrain = Directory.CreateDirectory(Path.Combine(files.ModRoot, "TERRAIN")).FullName;
        foreach (var set in sets.Where(static set => set != "BLANKS"))
        {
            File.WriteAllBytes(Path.Combine(terrain, set + ".MCD"), Terrain(campaign, set)!.Value.ToArray());
            // One frame of one pixel, which is all that these objects show.
            File.WriteAllBytes(Path.Combine(terrain, set + ".PCK"), [0, 1, 255]);
            File.WriteAllBytes(Path.Combine(terrain, set + ".TAB"), [0, 0]);
        }
        File.WriteAllBytes(Path.Combine(terrain, "BLANKS.MCD"), Terrain(campaign, "BLANKS")!.Value.ToArray());
        var content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(files.Root)).Content;
        return _loaded[key] = (content.Presentation, content.BattleLook);
    }

    public void Dispose() => _files.ForEach(static files => files.Dispose());

    /// <summary>The run's end.</summary>
    public sealed class Lifetime : IDisposable
    {
        public void Dispose() => Shared.Dispose();
    }
}
