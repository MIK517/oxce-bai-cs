using Oxce.Core.Random;
using Oxce.Engine;
using Oxce.Engine.Audio;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>The sounds that the geoscape's windows open with, and those of a take-off and of a hunt that begins (Phase 8 branch 5 S14).</summary>
public sealed class GeoscapeWindowSoundTests
{
    private const string Sounds = "selectBaseSound: [1, 2]\ncrafts: [{type: SHIP, selectSound: [3, 4], takeoffSound: [5, 6]}]\n";

    [Fact]
    public void ABaseIsHeardOnlyWhenItIsClickedOnTheGlobe()
    {
        using var play = new Geoscape(Load(Sounds));
        var client = play.Client;
        play.Key('i');
        play.Tick();
        Assert.Equal("STR_LAUNCH_INTERCEPTION", Assert.Single(client.Popups).Title);
        Assert.Empty(play.Heard);
        play.Key(27);

        var home = client.World.Bases[0];
        play.Click(home.Longitude, home.Latitude);
        Assert.Single(client.Popups);
        play.Tick();
        // Of the two one is chosen.
        Assert.Equal([2], play.Heard);
        // The window is drawn anew with the wing's mark, and nothing is heard again.
        client.Choose(client.Popups[0].Actions.ToList().FindIndex(static action => action.Intent is InterceptRowIntent { Craft.CraftTypeId: "SHIP" }), shift: true);
        play.Tick();
        Assert.StartsWith("* ", client.Popups[0].Actions.First(static action => action.Intent is InterceptRowIntent { Craft.CraftTypeId: "SHIP" }).Label, StringComparison.Ordinal);
        Assert.Equal([2], play.Heard);
        play.Key(27);
        play.Click(home.Longitude, home.Latitude);
        play.Tick();
        Assert.Equal([2, 2], play.Heard);
    }

    [Fact]
    public void ACraftIsHeardWhenItTakesOffAndWhenItIsClicked()
    {
        using var play = new Geoscape(Load(Sounds));
        var client = play.Client;
        play.Key('i');
        client.Choose(client.Popups[0].Actions.ToList().FindIndex(static action => action.Intent is InterceptRowIntent { Craft.CraftTypeId: "SHIP" }));
        play.Click(0.5, 0.1);
        play.Key(13);
        Assert.Empty(client.Popups);
        Assert.Equal([6], play.Heard);

        play.Campaign.Execute(new AdvanceCampaignTime(72));
        play.Tick(6);
        var ship = client.World.Crafts.Single(static craft => craft.TypeId == "SHIP");
        play.Click(ship.Longitude, ship.Latitude);
        // Still near its base: the list of both is silent, what is chosen of it is not.
        play.Tick();
        Assert.Equal([6], play.Heard);
        client.Choose(client.Popups[0].Actions.ToList().FindIndex(static action => action.Label == "SHIP-1"));
        Assert.Contains("STR_SELECT_NEW_TARGET", Assert.Single(client.Popups).Actions.Select(static action => action.Label));
        play.Tick();
        Assert.Equal([6, 4], play.Heard);
    }

    /// <summary>State::init: a window that waits below another one is heard when it is on top for the first time.</summary>
    [Fact]
    public void EachUfoIsHeardWithItsOwnWindowAndOnlyBeforeItHasANumber()
    {
        var content = Load("ufos: [{type: UFO_SCOUT, alertSound: 7}]\n");
        var initial = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 29, 55), ufoRuleId: "UFO_SCOUT", speed: 2200).Capture().WithFacility("RADAR_HYPER_TEST");
        var ufo = initial.World.Ufos[0];
        initial = initial with
        {
            World = initial.World with
            {
                Missions = [initial.World.Missions[0] with { LiveUfos = 3 }],
                Ufos = [ufo with { Id = 0 }, ufo with { UniqueId = 10, Id = 3 }, ufo with { UniqueId = 11, Id = 0 }],
            },
        };
        using var play = new Geoscape(content, initial);
        play.Tick(5);
        Assert.Equal(3, play.Client.Popups.Count);
        var heard = new List<int> { play.Heard.Length };
        while (play.Client.Popups.Count != 0)
        {
            play.Key(27);
            play.Tick();
            heard.Add(play.Heard.Length);
        }
        Assert.Equal([1, 1, 2, 2], heard);
        Assert.Equal([7, 7], play.Heard);
    }

    /// <summary>The hunt's sound comes at once, also where the option leaves the window out, and then the clock runs on.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHuntThatBeginsIsHeardWithAndWithoutItsWindow(bool suppress)
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-hunting.rul"], extraRules: "ufos: [{type: HUNTER, huntAlertSound: 8}]\n");
        var initial = CreateUfoTransitCampaign(content, new(1, 1, 1, 1999, 1, 0, 0), ufoRuleId: "HUNTER", speed: 2200).Capture();
        initial = (initial with
        {
            Options = initial.Options with { SuppressRedundantHunterAlert = suppress },
            World = initial.World with { Ufos = [initial.World.Ufos[0] with { HunterKiller = true }] },
        }).WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with
            {
                Status = "STR_OUT",
                Fuel = 100,
                Longitude = 0.45,
                Latitude = 0.21,
                Speed = 2000,
                Weapons = [],
                Items = new Dictionary<string, int>(),
                Destination = new(WorldTargetKind.Ufo, WorldTargetReference.UfoType, 3, 0.4, 0.2) { UniqueId = 9 },
            },
        });
        using var play = new Geoscape(content, initial);
        play.Tick(5);
        Assert.Equal([8], play.Heard);
        Assert.Equal(suppress ? 0 : 1, play.Client.Popups.Count);
        Assert.Equal(suppress, play.Client.TimeCanRun);
    }

    [Fact]
    public void TheKeyOfTheMusicOpensItsWindowOverTheGlobe()
    {
        using var play = new Geoscape(Load(""));
        var key = unchecked((uint)play.Layer.Keys["keySelectMusicTrack"]);
        play.Key(key, InputKeyModifiers.Control);
        play.Key('i');
        play.Key(key);
        Assert.Empty(play.Layer.Screens!.States);
        play.Key(27);
        play.Key(key);
        Assert.IsType<SelectMusicTrackState>(Assert.Single(play.Layer.Screens.States));
    }

    private static RuntimeContent Load(string rules) => StrategicReadinessTestContent.Load(["strategic-world.rul"], rules, extraRulesAfterOverlays: true);

    private sealed class Geoscape : IDisposable
    {
        private readonly AudioService _audio = new(static () => null, random: static count => count - 1);

        public Geoscape(RuntimeContent content, CampaignSnapshot? initial = null)
        {
            initial ??= CreateSnapshot(content, "Sounds").WithCraft("SHIP", craft => craft with
            {
                Logistics = craft.Logistics! with { Status = "STR_READY", Fuel = 100, Weapons = [], Items = new Dictionary<string, int>() },
            });
            Campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(41));
            _audio.SetContent(null, content.Presentation.InterfaceSounds);
            Client = StrategicWorldGeoscapeScenarioTests.Client(content, CampaignUiSession.ForCampaign(Campaign, Campaign, Campaign),
                save: static () => { }, load: static () => throw new InvalidOperationException("No save to load."));
            Layer = ScreenHarness.BattleLayer();
            Layer.Audio = _audio;
            Client.ShowOn(Layer);
        }

        public CampaignState Campaign { get; }

        public GeoscapeClient Client { get; }

        public ScreenContext Layer { get; }

        public int[] Heard => [.. _audio.Cues.Where(static cue => cue is { Kind: AudioCueKind.Sound, Set: AudioService.GeoscapeSet, Bus: AudioBus.Effects }).Select(static cue => cue.Index)];

        public void Tick(int count = 1)
        {
            for (; count > 0; count--) Client.Tick(TimeSpan.FromMilliseconds(16));
        }

        public void Key(uint key, InputKeyModifiers modifiers = InputKeyModifiers.None) => Client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, key, modifiers));

        /// <summary>A click on a place of the globe, which is moved into the middle.</summary>
        public void Click(double longitude, double latitude)
        {
            Client.View.Center(longitude, latitude);
            Client.HandleInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, 256, 200, 1, 1));
        }

        public void Dispose() => _audio.Dispose();
    }
}
