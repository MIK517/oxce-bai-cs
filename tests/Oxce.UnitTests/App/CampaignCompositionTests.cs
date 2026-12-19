using System.Text;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Input;
using Oxce.FixtureSupport;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Oxce.TestSupport;
using Oxce.UnitTests.Gameplay;
using Oxce.UnitTests.Mods;
using Xunit;

namespace Oxce.UnitTests.App;

/// <summary>
/// The app's composition of the campaign client (Phase 8 branch 1 S17): one language for the 640x400 screens and the layer's, the
/// port for every query, and the setup the game and its smoke run share.
/// </summary>
public sealed class CampaignCompositionTests
{
    private static (CampaignUiAssets Assets, RuntimeContent Content, UserOptions Options) Load(string option, string systemLocale = "en-US", LanguageWarnings? warnings = null)
    {
        using var fixture = new TemporaryModFixture("""
            constants:
              extendedCurrencySymbol: "€"
            extraStrings:
              - type: en-US
                strings: {STR_EXTRA: "extra{NEWLINE}line"}
            """);
        void Write(string path, string text) => RuntimePresentationResourcesTests.Write(fixture, path, Encoding.UTF8.GetBytes(text));
        Write("Language/en-US.yml", "en-US:\n  STR_HAS_PANICKED_MALE: \"{0}{NEWLINE}has {ALT}Panicked\"\n  STR_BASES: Bases\n  STR_CRAFT_LIST:\n    one: \"{N} craft\"\n    other: \"{N} crafts\"\n");
        Write("Language/de.yml", "de:\n  STR_HAS_PANICKED_MALE: \"{0}{NEWLINE}in Panik\"\n  STR_BASES: Basen\n");
        Write("Language/OXCE/en-US.yml", "en-US:\n  STR_SHIELD: \"SHIELD>{0}\"\n");
        var plan = TestFixtures.CreatePlan(fixture.Root);
        var content = ContentSnapshotBuilder.Build(plan).Content;
        var (assets, options) = CampaignComposition.LoadAssets(plan.VirtualFiles, content.Presentation, UserOptions.Defaults.With("language", option), systemLocale, warnings: warnings);
        return (assets, content, options);
    }

    [Fact]
    public void TheLegacyScreensAndTheLayerReadOneLanguageAndOnlyTheLayerKeepsItsLineBreaks()
    {
        var (assets, _, _) = Load("en-US");
        Assert.Equal("{0}\nhas \u0001Panicked", assets.Language.GetString("STR_HAS_PANICKED_MALE").Text);
        Assert.Equal("{0} has Panicked", assets.Localize("STR_HAS_PANICKED_MALE"));
        Assert.Equal("extra line", assets.Localize("STR_EXTRA"));
        // The OXCE folder's strings (Game::loadLanguages), whose key without them loses the value.
        Assert.Equal("SHIELD>{0}", assets.Localize("STR_SHIELD"));
        // A string with plural forms only, and an unknown key.
        Assert.Equal("{N} crafts", assets.Localize("STR_CRAFT_LIST"));
        Assert.Equal("STR_NONE", assets.Localize("STR_NONE"));
    }

    [Theory]
    [InlineData("de", "en-US")]
    [InlineData("", "de-AT")]
    public void TheLanguageOfTheOptionsOrTheSystemReachesBothKindsOfScreen(string option, string systemLocale)
    {
        var (assets, content, options) = Load(option, systemLocale);
        // Game::loadLanguages writes the language it loaded back to the option, also the one it took from the system.
        Assert.Equal("de", options.GetString("language"));
        Assert.Equal(("de", "Basen"), (assets.Language.Id, assets.Localize("STR_BASES")));
        Assert.Equal("{0}\nin Panik", assets.Language.GetString("STR_HAS_PANICKED_MALE").Text);

        var setup = Setup(assets, content, out var local);
        using var _ = local;
        Assert.Same(assets.Language, setup.Layer!.Language);
        Assert.Equal("Basen", setup.Localize("STR_BASES"));
        Assert.Equal("€", setup.CurrencySymbol);

        // The geoscape's Funding window: the rules' currency in Unicode::formatFunding's form.
        var client = new GeoscapeClient(setup);
        client.Tick(TimeSpan.Zero);
        client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, 'f', InputKeyModifiers.None));
        Assert.Contains(Assert.Single(client.Popups).Lines, static line => line.EndsWith('€'));
    }

    [Fact]
    public void TheInfoboxOfTheComposedClientHasTheLanguagesTwoLines()
    {
        var (assets, content, _) = Load("en-US");
        var setup = Setup(assets, content, out var local);
        using var _ = local;
        var context = new BattleUiContext(setup.Session.Commands, setup.Session.Battle!, new ScreenNavigator(), setup.Font, setup.Localize) { Layer = setup.Layer };
        var frame = Assert.Single(BattleReplay.From([new UnitPanicked(7, false, false) { Name = "Bob" }], context.Localize, infobox: context.LayerText));
        Assert.Equal(("Bob\nhas \u0001Panicked", "Bob has Panicked"), (frame.InfoboxText, frame.Text));
    }

    [Fact]
    public void EveryQueryOfTheComposedClientsGoesThroughThePort()
    {
        var campaign = TestFixtures.CreateLogisticsCampaign(CampaignLogisticsTests.LoadFixture(), "Composition");
        var local = CampaignComposition.AttachLocal(new CampaignSession(campaign, campaign, static () => TimeSpan.Zero), campaign);
        using var handle = local.Handle;
        var ui = local.Ui;

        Assert.Same(handle, ui.Port);
        Assert.Same(handle, ui.Commands);
        Assert.Same(handle, ui.Queries);
        Assert.NotNull(ui.BattleFeed);
        object?[] queries = [ui.Readiness, ui.ResearchProduction, ui.World, ui.Landings, ui.BaseDefense, ui.Interceptions, ui.Funding, ui.Containment, ui.EventWindows];
        // The port hands out its own busy-refusing view of each allowed query, never the campaign (ADR 0053).
        Assert.All(queries, query => { Assert.NotNull(query); Assert.NotSame(campaign, query); });
    }

    [Fact]
    public void AMissingStringOfTheLegacyScreensReachesTheLogAndThePortsOwnDoesNot()
    {
        var log = new DiagnosticCollector();
        var (assets, _, _) = Load("de", warnings: CampaignComposition.CreateLanguageWarnings(log));
        Assert.Equal("No battle", PortStrings.Get(assets.Localize, "PORT_NO_BATTLE"));
        Assert.Equal("STR_NONE", assets.Localize("STR_NONE"));
        Assert.Equal("STR_NONE not found in de", Assert.Single(log.Snapshot()).Message);
    }

    [Fact]
    public void AKeyOptionThisPortCannotBindIsToldOnce()
    {
        var (assets, content, _) = Load("en-US");
        List<string> warnings = [];
        Setup(assets, content, out var plain, warn: warnings.Add);
        plain.Dispose();
        Assert.Empty(warnings);
        // ADR 0051: 160 is SDL 1.2's SDLK_WORLD_0, which SDL3 has no key for.
        var setup = Setup(assets, content, out var local, UserOptions.Defaults.With("keyCancel", "160"), warnings.Add);
        using var _ = local;
        Assert.Equal(["Key option keyCancel: SDL 1.2 key code 160 has no SDL3 key; the key is unbound."], warnings);
        Assert.Equal([("keyCancel", 160)], setup.Layer!.Keys.Untranslated);
    }

    private static GeoscapeClientSetup Setup(CampaignUiAssets assets, RuntimeContent content, out SessionHandle handle,
        UserOptions? options = null, Action<string>? warn = null)
    {
        var campaign = TestFixtures.CreateLogisticsCampaign(CampaignLogisticsTests.LoadFixture(), "Composition");
        var site = campaign.QueryBaseSites(true).First(static site => site.Longitude != 0 || site.Latitude != 0);
        campaign.Execute(new PlaceStartingBase(0, "Alpha", site.Longitude, site.Latitude));
        var local = CampaignComposition.AttachLocal(new CampaignSession(campaign, campaign, static () => TimeSpan.Zero), campaign);
        handle = local.Handle;
        var geoscape = new GeoscapeAssets(IndexedPalette.CreateGrayscale(), new Dictionary<int, IndexedSurface>(), new Dictionary<int, IndexedSurface>(), RuntimeGlobeColors.Default);
        return CampaignComposition.CreateSetup(local.Ui, content, geoscape, assets, options ?? UserOptions.Defaults, "1.0",
            warn ?? (static message => Assert.Fail(message)));
    }
}
