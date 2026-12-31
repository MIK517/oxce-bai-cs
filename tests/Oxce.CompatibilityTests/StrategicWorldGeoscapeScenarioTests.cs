using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Core.Random;
using Oxce.Engine;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Input;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Scripted geoscape sessions: the player's inputs drive the client from interception to recall,
/// time runs between them, and quick save and load continue the campaign.
/// </summary>
public sealed class StrategicWorldGeoscapeScenarioTests
{
    [Fact]
    public void ACrewlessCraftWaitsOverALandingUntilTakeoffStopsTimeThenIsRecalledAndTheGameReloads()
    {
        // The fixture ship burns its 100 fuel in minutes; a long-range tank keeps low fuel out of this run.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], "crafts: [{type: SHIP, fuelMax: 100000}]\n",
            extraRulesAfterOverlays: true);
        var source = CreateLifecycleSnapshot(content);
        var fuel = content.RuntimeRules.Crafts[content.RuntimeRules.Crafts.GetRequired("SHIP")].Value.FuelMaximum;
        var snapshot = source.WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with { Status = "STR_READY", Fuel = fuel, Weapons = [], Items = new Dictionary<string, int>() },
        }) with
        {
            // A detected landing that lifts off in two hours.
            World = source.World with
            {
                Ufos = [source.World.Ufos[0] with { Detected = true, LandId = 1, SecondsRemaining = 2 * 3600 }],
            },
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(23));
        string? saved = null;
        GeoscapeClient? client = null;
        client = Client(content, CampaignUiSession.ForCampaign(campaign, campaign, campaign), save: () =>
        {
            var view = client!.CurrentView;
            saved = OxceSaveAdapter.EmitNewCampaign(campaign.Capture(),
                new OxceSaveWriteOptions { GlobeView = new(view.Longitude, view.Latitude, view.Zoom) });
        }, load: () =>
        {
            var loaded = TestFixtures.LoadLogisticsSave(saved!, content, seed: 23, name: "scenario.sav");
            campaign = loaded.Campaign;
            var view = loaded.Source.GlobeView;
            return CampaignUiSession.ForCampaign(campaign, campaign, campaign) with
            {
                GlobeView = new GlobeViewState(view.Longitude, view.Latitude, view.Zoom),
            };
        });

        // Click the UFO, Intercept, pick the ship and confirm.
        var ufo = Assert.Single(client.World.Targets, target => target.Kind == WorldTargetKind.Ufo);
        client.View.Center(ufo.Longitude, ufo.Latitude);
        Click(client, 256, 200);
        Assert.Equal(ufo.Label, Assert.Single(client.Popups).Title);
        client.Choose(0);
        client.Choose(Row(client, "SHIP"));
        Key(client, 13);
        Assert.Empty(client.Popups);
        Assert.Equal(WorldTargetKind.Ufo, Ship(client).Destination!.Kind);

        // The ship carries no crew, so it waits over the landing (no ConfirmLandingState). When the UFO
        // lifts off the ship meets a flying UFO and an interception window opens; it holds the clock while
        // the dogfight timer steps it (D3).
        Key(client, '2');
        var seen = Drive(client, () => campaign, 4 * 60, () => client.Interceptions.Count != 0);
        Assert.DoesNotContain(seen, static text => text.StartsWith("Time cannot advance", StringComparison.Ordinal));
        Assert.False(Assert.Single(client.Interceptions).Minimized);
        Assert.False(client.TimeCanRun);
        var stopped = campaign.QueryOverview().Time;
        client.Tick(SessionClock.GeoClock);
        Assert.Equal(stopped, campaign.QueryOverview().Time);

        // Recall from the craft screen; the clock restarts on a speed choice.
        var ship = Ship(client);
        Assert.Equal(("STR_OUT", WorldTargetKind.Ufo), (ship.Status, ship.Destination!.Kind));
        OpenCraft(client, ship);
        client.Choose(0);
        Assert.Equal(WorldTargetKind.Base, Ship(client).Destination!.Kind);
        // The client's next dogfight step ends the window of a craft that no longer targets its UFO.
        client.Tick(CampaignSession.DogfightClock);
        Assert.Empty(client.Interceptions);
        Key(client, '2');
        Assert.True(client.TimeCanRun);
        Drive(client, () => campaign, 3 * 24 * 60, () => Ship(client).Status != "STR_OUT");
        Assert.NotEqual("STR_OUT", Ship(client).Status);

        // Quick save, change the view, quick load: the campaign and view come back.
        client.View.Center(1.1, -0.2);
        Key(client, 0x4000003E);
        Assert.Equal("Campaign saved.", client.Status);
        var before = campaign.Capture();
        var view = client.CurrentView;
        client.View.Center(3.0, 0.5);
        Key(client, 0x40000042);
        Assert.Equal("Campaign loaded.", client.Status);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Equal(view, client.CurrentView);
        Assert.True(client.TimeCanRun);
        Drive(client, () => campaign, 60, () => false);
    }

    /// <summary>
    /// Runs the clock through the client for a number of game minutes, answering every popup with a
    /// button that only closes it, and checks that time never runs under a popup or a choice.
    /// </summary>
    internal static List<string> Drive(GeoscapeClient client, Func<CampaignState> campaign, int minutes, Func<bool> stop)
    {
        var seen = new List<string>();
        var start = Minutes(campaign().QueryOverview().Time);
        for (var frame = 0; frame < 200_000 && Minutes(campaign().QueryOverview().Time) - start < minutes; frame++)
        {
            var choosing = client.SelectingWing is not null || client.PlacingBase is not null || client.BaseName is not null ||
                client.BasesOpen;
            if (client.Popups.Count != 0 || choosing)
            {
                // Time waits under a popup, a destination or base-site choice, a name and the base screens.
                Assert.False(client.TimeCanRun);
                var before = campaign().QueryOverview().Time;
                client.Tick(SessionClock.GeoClock);
                Assert.Equal(before, campaign().QueryOverview().Time);
            }
            Assert.False(choosing, "The drive does not answer choices other than popups.");
            if (client.Popups.Count != 0)
            {
                var popup = client.Popups[0];
                seen.Add(popup.Lines.Count == 0 ? popup.Title : popup.Title + ": " + popup.Lines[0]);
                var choice = Closing(popup);
                Assert.True(choice >= 0, $"No button closes \"{popup.Title}\".");
                var count = client.Popups.Count;
                client.Choose(choice);
                Assert.True(client.Popups.Count < count || !ReferenceEquals(client.Popups[0], popup),
                    $"\"{popup.Title}\" did not close.");
                continue;
            }
            if (stop() || !client.Time.Running) break;
            client.Tick(SessionClock.GeoClock);
        }
        return seen;
    }

    private static long Minutes(CampaignTime time) =>
        ((((long)time.Year * 12 + time.Month) * 31 + time.Day) * 24 + time.Hour) * 60 + time.Minute;

    /// <summary>A button that only closes the popup, never one that runs a command or opens a screen; -1 for none.</summary>
    internal static int Closing(GeoscapePopup popup)
    {
        var choice = IndexOf(popup, static action => action.CancelKey && action.Intent is null && action.Command is null && action.Disabled is null);
        if (choice < 0) choice = IndexOf(popup, static action => action.Intent is null && action.Command is null && action.Disabled is null);
        // The lost-UFO craft screen's Cancel is "Go to last known UFO position".
        return choice >= 0 ? choice : IndexOf(popup, static action => action.CancelKey && action.Intent is null && action.Disabled is null);
    }

    internal static int IndexOf(GeoscapePopup popup, Func<GeoscapePopupAction, bool> predicate)
    {
        for (var index = 0; index < popup.Actions.Count; index++)
            if (predicate(popup.Actions[index])) return index;
        return -1;
    }

    private static CampaignWorldCraft Ship(GeoscapeClient client) => client.World.Crafts.Single(craft => craft.TypeId == "SHIP");

    private static int Row(GeoscapeClient client, string type)
    {
        var actions = client.Popups[0].Actions;
        for (var index = 0; index < actions.Count; index++)
            if (actions[index].Intent is InterceptRowIntent row && row.Craft.CraftTypeId == type) return index;
        throw new InvalidOperationException($"No intercept row for {type}.");
    }

    private static void OpenCraft(GeoscapeClient client, CampaignWorldCraft craft)
    {
        client.View.Center(craft.Longitude, craft.Latitude);
        Click(client, 256, 200);
        if (client.Popups is [{ Title: "STR_TARGETS" } targets])
            client.Choose(targets.Actions.ToList().FindIndex(action => action.Label == GeoscapeScreens.CraftName(craft, static text => text)));
    }

    internal static GeoscapeClient Client(RuntimeContent content, CampaignUiSession session, Action save, Func<CampaignUiSession> load,
        Action<CampaignSaveRequested>? saveRequested = null)
    {
        var texture = new IndexedSurface(32, 32);
        texture.Clear(0x41);
        var assets = new GeoscapeAssets(IndexedPalette.CreateGrayscale(),
            new Dictionary<int, IndexedSurface> { [0] = texture, [1] = texture, [2] = texture },
            new Dictionary<int, IndexedSurface>(), RuntimeGlobeColors.Default);
        return new GeoscapeClient(new GeoscapeClientSetup(GeoscapeTestSessions.Hosted(session), content.RuntimeRules, assets,
            IndexedInterfaceFont.Create(), static text => text)
        {
            Save = save,
            Load = () => GeoscapeTestSessions.Hosted(load()),
            SaveRequested = saveRequested is null ? null : (request, _) => saveRequested(request),
        });
    }

    [Fact]
    public void TheMonthlyReportWindowAcknowledgesAndTheAutosaveWaitsForEveryWindow()
    {
        // Branch 6 S7: the month's report opens as a window; its OK applies the report's effects, and the autosave it
        // requests is made once no window is open.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], "defeatScore: -100000\n");
        var campaign = CampaignState.Restore(CreateSnapshot(content, "Report window") with { Time = new(1, 31, 1, 1999, 23, 59, 55) },
            content, new SplitMix64RandomSource(5));
        List<CampaignSaveKind> saves = [];
        var client = Client(content, CampaignUiSession.ForCampaign(campaign, campaign, campaign), save: static () => { },
            load: static () => throw new InvalidOperationException("No load in this test."), saveRequested: request => saves.Add(request.Kind));

        for (var frame = 0; frame < 20 && client.Popups.Count == 0; frame++) client.Tick(SessionClock.GeoClock);
        Assert.Equal("STR_XCOM_PROJECT_MONTHLY_REPORT", client.Popups[0].Title);
        Assert.NotNull(campaign.GetQuery<ICampaignMonthlyReportQuery>()!.QueryMonthlyReport());
        client.Choose(0);
        Assert.Null(campaign.GetQuery<ICampaignMonthlyReportQuery>()!.QueryMonthlyReport());
        Assert.Empty(saves);
        while (client.Popups.Count != 0)
        {
            Assert.Empty(saves);
            client.Choose(0);
        }
        client.Tick(SessionClock.GeoClock);
        Assert.Equal([CampaignSaveKind.Autosave], saves);
    }

    [Fact]
    public void TheMonthlyReportsSaveIsMadeBeforeTheDailyOneOfTheSameTick()
    {
        // The daily save is a popup queued behind the report, whose OK pushes its own save.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], "defeatScore: -100000\n");
        var campaign = CampaignState.Restore(CreateSnapshot(content, "Two saves") with { Time = new(1, 31, 1, 1999, 23, 59, 55), DaysPassed = 30 },
            content, new SplitMix64RandomSource(5), userOptions: Core.Options.UserOptions.Defaults.With("oxceGeoAutosaveFrequency", "1"));
        List<CampaignSaveRequested> saves = [];
        var client = Client(content, CampaignUiSession.ForCampaign(campaign, campaign, campaign), save: static () => { },
            load: static () => throw new InvalidOperationException("No load in this test."), saveRequested: saves.Add);
        for (var frame = 0; frame < 20 && client.Popups.Count == 0; frame++) client.Tick(SessionClock.GeoClock);
        while (client.Popups.Count != 0) client.Choose(0);
        Assert.Empty(saves);
        client.Tick(TimeSpan.Zero);
        Assert.Equal([new CampaignSaveRequested(CampaignSaveKind.Autosave)], saves);
        client.Tick(TimeSpan.Zero);
        Assert.Equal([new CampaignSaveRequested(CampaignSaveKind.Autosave), new CampaignSaveRequested(CampaignSaveKind.Autosave, Day: 31)], saves);
        client.Tick(TimeSpan.Zero);
        Assert.Equal(2, saves.Count);
    }

    private static void Key(GeoscapeClient client, uint key) =>
        client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, key, InputKeyModifiers.None));

    private static void Click(GeoscapeClient client, int x, int y) =>
        client.HandleInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, x, y, 1, 1));
}
