using Oxce.Core.Diagnostics;
using Oxce.Core.Random;
using Oxce.Engine;
using Oxce.Engine.Input;
using Oxce.Extensions;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Oxce.UnitTests.Gameplay;
using Xunit;

namespace Oxce.UnitTests.Engine;

public sealed class CampaignLogisticsClientTests
{
    [Fact]
    public void ReadinessScreenShowsServiceStateWithoutCapturingOrMutatingCampaign()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = CampaignLogisticsTests.Create(content);
        var initial = campaign.Capture();
        var rules = content.RuntimeRules;
        var ship = CraftLogistics.Purchase(rules.Crafts[rules.Crafts.GetRequired("SHIP")].Value, rules, 0, 0)
            with
        { Damage = 2, Status = "STR_REPAIRS", Shield = 7 };
        campaign = CampaignState.Restore(initial with { Bases = [initial.Bases[0] with { Crafts = [new("SHIP", 1) { Logistics = ship }] }] },
            content, new SplitMix64RandomSource(0));
        var before = campaign.Capture();
        var labels = new List<string>();
        var client = new CampaignLogisticsClient(new(campaign, campaign), localize: text => { labels.Add(text); return text; });
        Key('r');
        Assert.Contains(labels, text => text.Contains("STR_REPAIRS", StringComparison.Ordinal));
        Assert.Contains(labels, text => text.Contains("Shield 7", StringComparison.Ordinal));
        Assert.Contains(labels, text => text.Contains("Slot 1: FIXED", StringComparison.Ordinal));
        Key(0x40000051);
        Key(0x40000052);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Key(27);
        Assert.False(client.ExitRequested);
        Key(27);
        Assert.True(client.ExitRequested);

        void Key(uint code) => client.HandleInput(GameInputEvent.Key(
            GameInputEventKind.KeyPressed, 0, 0, 0, code, InputKeyModifiers.None));
    }

    [Fact]
    public void KeyboardPurchaseConfirmsOnceAndCanSaveLoadDuringTransit()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "UI");
        string? saved = null;
        var client = new CampaignLogisticsClient(new(campaign, campaign), save: () => saved = OxceSaveAdapter.EmitNewCampaign(campaign.Capture()),
            load: () =>
            {
                campaign = TestFixtures.LoadLogisticsSave(saved!, content, seed: 0, name: "ui.sav").Campaign;
                return new(campaign, campaign);
            });
        Key('p');
        Key('b');
        var quote = client.Screen!.Quote!;
        var supply = quote.Rows.Single(r => r.RuleId == "SUPPLY");
        for (var i = 0; i < supply.Id; i++) Key(0x40000051);
        Key('+');
        Key('+');
        Assert.Equal(2, client.Screen.Quantity(supply.Id));
        Assert.Equal(quote.Id, client.Screen.Quote!.Id);
        Assert.Empty(campaign.Capture().Bases[0].Transfers);
        Key(13);
        Assert.True(client.Screen.ConfirmationPending);
        Key(27);
        Assert.False(client.Screen.ConfirmationPending);
        Assert.Empty(campaign.Capture().Bases[0].Transfers);
        Key(13);
        Key('y');
        Assert.Single(campaign.Capture().Bases[0].Transfers);
        Key('y');
        Assert.Single(campaign.Capture().Bases[0].Transfers);
        Key(0x4000003e);
        Assert.NotNull(saved);
        Key(' ');
        Assert.Empty(campaign.Capture().Bases[0].Transfers);
        Key(0x40000042);
        Assert.Empty(campaign.Capture().Bases[0].Transfers);
        Key('y');
        Assert.Single(campaign.Capture().Bases[0].Transfers);
        Key('i');
        Assert.Equal(2, client.Screen!.Stores.Items.Single(i => i.RuleId == "SUPPLY").Incoming);
        Key(' ');
        Assert.Equal(4, campaign.Capture().Bases[0].Items["SUPPLY"]);
        Assert.Contains(client.Frame.Pixels.ToArray(), color => color >= 16);

        void Key(uint code) => client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, code, InputKeyModifiers.None));
    }

    [Fact]
    public void ASaveOrLoadThatFailsIsToldAndTheScreensGoOn()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "UI");
        Exception failure = new IOException("Disk full.");
        var client = new CampaignLogisticsClient(new(campaign, campaign), save: () => throw failure, load: () => throw failure);
        Exception[] failures = [failure, new UnauthorizedAccessException("Denied."), new FormatException("Too large."), new InvalidDataException("No save.")];
        foreach (var next in failures)
        {
            failure = next;
            Key(0x4000003e);
            Assert.Equal(failure.Message, client.Message);
            Key(0x40000042);
            Key('y');
            Assert.Equal(failure.Message, client.Message);
            Key(27);
        }

        void Key(uint code) => client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, code, InputKeyModifiers.None));
    }

    [Fact]
    public void AHostedLogisticsClientAdvancesTimeThroughTheHostClockPolicy()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "Hosted");
        var site = campaign.QueryBaseSites(true).First(site => site.Longitude != 0 || site.Latitude != 0);
        campaign.Execute(new PlaceStartingBase(0, "Alpha", site.Longitude, site.Latitude));
        var host = new Oxce.Gameplay.Sessions.CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        using var local = host.Attach(Oxce.Gameplay.Contracts.PlayerId.Local);
        var client = new CampaignLogisticsClient(CampaignUiSession.ForCampaign(campaign, local, local));
        var start = campaign.QueryOverview().Time;

        host.Clock.SetCovered(new Oxce.Gameplay.Contracts.PlayerId(2), true);
        Key(' ');
        Assert.Equal(start, campaign.QueryOverview().Time);
        host.Clock.SetCovered(new Oxce.Gameplay.Contracts.PlayerId(2), false);
        Key(' ');
        Assert.NotEqual(start, campaign.QueryOverview().Time);
        var advanced = campaign.QueryOverview().Time;
        host.Clock.Halt("halted");
        Key(' ');
        Assert.Equal(advanced, campaign.QueryOverview().Time);

        void Key(uint code) => client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, code, InputKeyModifiers.None));
    }

    [Fact]
    public void StoresQueriesAndRedrawsDoNotConsumeRandomOrMutateOrders()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "UI");
        var before = campaign.Capture();
        var screen = new CampaignLogisticsScreen(campaign, campaign, 0);
        Assert.Equal(2, screen.Stores.Items.Single(i => i.RuleId == "SUPPLY").Stored);
        for (var i = 0; i < 10; i++) screen.Cancel();
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.False(screen.Confirm());
        Assert.False(screen.RequestConfirmation());
    }

    [Fact]
    public void ChangingBaseWhileChoosingTransferDestinationCancelsTheTransferScreen()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "UI");
        var client = new CampaignLogisticsClient(new(campaign, campaign));

        Key('t');
        Key(9);
        Key(13);

        Assert.Null(client.Screen);

        void Key(uint code) => client.HandleInput(GameInputEvent.Key(
            GameInputEventKind.KeyPressed, 0, 0, 0, code, InputKeyModifiers.None));
    }

    [Fact]
    public void ExtensionWrappedSessionStillReachesTypedCampaignViews()
    {
        var empty = Directory.CreateTempSubdirectory("oxce-no-extensions-");
        try
        {
            RunWithEmptyExtensionDirectory(empty.FullName);
        }
        finally { empty.Delete(recursive: true); }
    }

    private static void RunWithEmptyExtensionDirectory(string extensionRoot)
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "UI");
        using var host = ManagedExtensionHost.LoadFromDirectory(
            extensionRoot, new DiagnosticCollector(), cancellationToken: TestContext.Current.CancellationToken);
        using var session = host.AttachCampaign(campaign, campaign, TestContext.Current.CancellationToken);

        var wrapped = new CampaignUiSession(session, session);
        Assert.Null(wrapped.Readiness);
        Assert.Null(wrapped.ResearchProduction);
        Assert.Null(wrapped.World);

        var typed = CampaignUiSession.ForCampaign(campaign, session, session);
        // The provider publishes adapters, never the campaign itself, and they answer as the campaign does.
        Assert.NotNull(typed.Readiness);
        Assert.IsNotType<CampaignState>(typed.Readiness);
        Assert.IsNotType<CampaignState>(typed.ResearchProduction);
        Assert.Equal(campaign.QueryNewBaseRestriction(), typed.Readiness.QueryNewBaseRestriction());
        Assert.Equal(campaign.QueryBaseSites(true).Count, typed.Readiness.QueryBaseSites(true).Count);
        Assert.NotNull(typed.ResearchProduction);
        Assert.NotNull(typed.World);
        Assert.Same(session, typed.Commands);

        var direct = new CampaignUiSession(campaign, campaign);
        Assert.Same(campaign, direct.Readiness);
        Assert.Same(campaign, direct.ResearchProduction);
        Assert.Null(direct.World);

        var labels = new List<string>();
        var client = new CampaignLogisticsClient(typed, localize: text => { labels.Add(text); return text; });
        Key('p');
        Key('u');
        Assert.Contains(labels, text => text.Contains("Soldier", StringComparison.Ordinal));

        void Key(uint code) => client.HandleInput(GameInputEvent.Key(
            GameInputEventKind.KeyPressed, 0, 0, 0, code, InputKeyModifiers.None));
    }

    [Fact]
    public void TheClientsMessagesAndBaseNameAreLookedUpInItsLanguage()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        // The screen's messages are keys: a language without them draws the port's English, as one that spells the English out does.
        Dictionary<string, string> english = new(StringComparer.Ordinal)
        {
            ["PORT_SELECT_QUANTITY"] = "Select a quantity first.",
            ["PORT_ORDER_COMPLETED"] = "Order completed.",
        };
        Dictionary<string, string> french = new(StringComparer.Ordinal) { ["PORT_FIRST_BASE_NAME"] = "Premiere base" };
        var (none, noneCampaign) = Client(static key => key);
        var (spelled, _) = Client(key => english.GetValueOrDefault(key, key));
        var (translated, translatedCampaign) = Client(key => french.GetValueOrDefault(key, key));
        Assert.Equal("First Base", noneCampaign.QueryOverview().Bases[0].Name);
        Assert.Equal("Premiere base", translatedCampaign.QueryOverview().Bases[0].Name);
        foreach (var client in new[] { none, spelled }) Press(client, 13);
        Assert.Equal("PORT_SELECT_QUANTITY", none.Screen!.Message);
        Assert.Equal(spelled.Frame.Pixels.ToArray(), none.Frame.Pixels.ToArray());
        foreach (var client in new[] { none, spelled })
        {
            Press(client, '+');
            Press(client, 13);
            Press(client, 'y');
        }
        Assert.Equal("PORT_ORDER_COMPLETED", none.Screen.Message);
        Assert.Equal(spelled.Frame.Pixels.ToArray(), none.Frame.Pixels.ToArray());

        (CampaignLogisticsClient, CampaignState) Client(Func<string, string> localize)
        {
            var campaign = TestFixtures.CreateLogisticsCampaign(content, "UI");
            var client = new CampaignLogisticsClient(new(campaign, campaign), localize: localize);
            Press(client, 'p');
            Press(client, 'b');
            return (client, campaign);
        }

        static void Press(CampaignLogisticsClient client, uint code) =>
            client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, code, InputKeyModifiers.None));
    }

    [Fact]
    public void StartingBasePlacementAndLoadEnterTheCampaignWorldOnce()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "UI");
        Assert.Equal(-1, campaign.MonthsPassed);
        var client = new CampaignLogisticsClient(new(campaign, campaign));
        Assert.Equal(-1, campaign.MonthsPassed);
        Key('p');
        Assert.True(campaign.QueryOverview().Bases[0].IsPlaced);
        Assert.Equal(0, campaign.MonthsPassed);
        var entered = campaign.Capture();
        Assert.Empty(campaign.Execute(new EnterCampaignWorld()).Events);
        Assert.Equivalent(entered, campaign.Capture(), strict: true);

        // A save taken after placement but before world entry enters it when loaded.
        var pending = TestFixtures.CreateLogisticsCampaign(content, "UI");
        var site = pending.QueryBaseSites(true)[0];
        pending.Execute(new PlaceStartingBase(0, "First Base", site.Longitude, site.Latitude));
        Assert.Equal(-1, pending.MonthsPassed);
        var saved = OxceSaveAdapter.EmitNewCampaign(pending.Capture());
        CampaignState? loaded = null;
        client = new CampaignLogisticsClient(new(campaign, campaign), load: () =>
        {
            loaded = TestFixtures.LoadLogisticsSave(saved, content, seed: 0, name: "pending.sav").Campaign;
            return new(loaded, loaded);
        });
        Key(0x40000042);
        Key('y');
        Assert.NotNull(loaded);
        Assert.Equal(0, loaded!.MonthsPassed);

        void Key(uint code) => client.HandleInput(GameInputEvent.Key(
            GameInputEventKind.KeyPressed, 0, 0, 0, code, InputKeyModifiers.None));
    }
}
