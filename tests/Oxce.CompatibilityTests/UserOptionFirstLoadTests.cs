using System.Text.Json;
using Oxce.Core.Options;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The first load of the mods' user options (ADR 0046): <c>Mod::loadAll</c>'s recommended pass (once, under the flag), fixed pass and options validation against the
/// <c>user-options-first-load</c> oracle, and the readers of the applied options (a new campaign's, a battle's, the refusal of a battle option the rules do not model).
/// </summary>
public sealed class UserOptionFirstLoadTests
{
    private static Dictionary<string, string> Map(params (string Key, string Value)[] entries) => entries.ToDictionary(static e => e.Key, static e => e.Value, StringComparer.Ordinal);

    /// <summary>The oracle's scenarios, as the probe builds them (<c>user_options_first_load_probe.cpp</c>, <c>main</c>).</summary>
    private static readonly (string Name, bool WereSet, Dictionary<string, string> Recommended, Dictionary<string, string> Fixed)[] Scenarios =
    [
        ("recommended-first-load", false, Map(("allowPsionicCapture", "true"), ("strafe", " true yes"), ("battleAutoEnd", "True"), ("autosaveFrequency", "3x"), ("oxceModValidationLevel", "7"),
            ("maximizeInfoScreens", "true"), ("oxceRecommendedOptionsWereSet", "true"), ("displayWidth", "800"), ("keyBattleLeft", "5"), ("notAnOption", "1"),
            ("oxceMaxEquipmentLayoutTemplates", "25")), []),
        ("recommended-flag-set", true, Map(("allowPsionicCapture", "true"), ("autosaveFrequency", "3")), []),
        ("recommended-sets-the-four", false, Map(("oxceLinks", "true"), ("oxceUpdateCheck", "true"), ("oxceAutoNightVisionThreshold", "9"),
            ("oxceAlternateCraftEquipmentManagement", "true")), []),
        ("fixed-drops-the-six", true, [], Map(("oxceLinks", "true"), ("oxceUpdateCheck", "true"), ("maximizeInfoScreens", "true"), ("oxceModValidationLevel", "7"),
            ("oxceAutoNightVisionThreshold", "9"), ("oxceAlternateCraftEquipmentManagement", "true"), ("strafe", "true"), ("autosaveFrequency", "-4"))),
        ("fixed-over-recommended", false, Map(("strafe", "true"), ("autosaveFrequency", "3")), Map(("strafe", "false"), ("battleAutoEnd", "true"))),
        ("fixed-with-the-flag-set", true, Map(("autosaveFrequency", "3")), Map(("autosaveFrequency", "8"))),
        ("layout-templates-validated", true, [], Map(("oxceMaxEquipmentLayoutTemplates", "35"))),
        ("layout-templates-kept", true, [], Map(("oxceMaxEquipmentLayoutTemplates", "30"))),
    ];

    private static Dictionary<string, string> Changed(UserOptions options) =>
        UserOptionCatalog.All.Where(info => options.Get(info.Id) != info.Default).ToDictionary(static info => info.Id, info => options.Get(info.Id), StringComparer.Ordinal);

    [Fact]
    public void EveryScenarioOfTheOracleEndsAsTheReferenceDoes()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("user-options-first-load");
        var rows = oracle.RootElement.EnumerateArray().ToList();
        Assert.Equal(Scenarios.Select(static s => s.Name), rows.Select(static row => row.GetProperty("scenario").GetString()));
        for (var index = 0; index < rows.Count; index++)
        {
            var scenario = Scenarios[index];
            var store = new InMemoryUserOptionsStore(UserOptions.Defaults.WithRecommendedOptionsWereSet(scenario.WereSet));
            var applied = ModUserOptions.Apply(store, scenario.Recommended, scenario.Fixed);
            var expected = rows[index].GetProperty("changed").EnumerateObject().ToDictionary(static p => p.Name, static p => p.Value.GetString()!, StringComparer.Ordinal);
            Assert.Equal(expected.OrderBy(static p => p.Key), Changed(applied).OrderBy(static p => p.Key));
            Assert.Equal(rows[index].GetProperty("saves").GetInt32(), store.SaveCount);
        }
    }

    [Fact]
    public void TheValidationOfTheLayoutTemplatesIsInTheReturnedValueOnly()
    {
        // The reference validates after its saves: the store keeps what was loaded, the options in use are corrected.
        var store = new InMemoryUserOptionsStore(UserOptions.Defaults.WithRecommendedOptionsWereSet(true));
        var applied = ModUserOptions.Apply(store, Map(), Map(("oxceMaxEquipmentLayoutTemplates", "35")));
        Assert.Equal(20, applied.GetInt("oxceMaxEquipmentLayoutTemplates"));
        Assert.Equal(35, store.Load().GetInt("oxceMaxEquipmentLayoutTemplates"));
    }

    [Fact]
    public void AFixedValueStaysInTheStoreAfterItsModIsRemoved()
    {
        var store = new InMemoryUserOptionsStore();
        ModUserOptions.Apply(store, Map(), Map(("strafe", "true")));
        Assert.True(store.Load().GetBool("strafe"));
        var without = ModUserOptions.Apply(store, Map(), Map());
        Assert.True(without.GetBool("strafe"));
        Assert.Equal(1, store.SaveCount);
    }

    [Fact]
    public void TheRecommendedOptionsAreAppliedOnceAndTheFlagIsKeptAcrossLoads()
    {
        var store = new InMemoryUserOptionsStore();
        var recommended = Map(("strafe", "true"));
        Assert.True(ModUserOptions.Apply(store, recommended, Map()).RecommendedOptionsWereSet);
        // the player turns it off: the next load leaves it
        store.Save(store.Load().With("strafe", "false"));
        Assert.False(ModUserOptions.Apply(store, recommended, Map()).GetBool("strafe"));
        // no recommended options: nothing is set, nothing saved
        var untouched = new InMemoryUserOptionsStore();
        Assert.False(ModUserOptions.Apply(untouched, Map(), Map()).RecommendedOptionsWereSet);
        Assert.Equal(0, untouched.SaveCount);
    }

    /// <summary>Every key the port reads from the options: the campaign's fields and the battle's keys (<see cref="BattleOptions.WithFixedUserOptions"/>).</summary>
    private static readonly string[] BattleKeys =
    [
        "allowPsionicCapture", "allowPsiStrengthImprovement", "strafe", "forcedAbsoluteCosts", "oxceReactionFireThreshold", "aiCheatMode", "avoidMines", "ignoreDelay", "allowPreprime",
        "battleUFOExtenderAccuracy", "battleExplosionHeight", "alienBleeding", "diagTerrainMelee", "shootingSpreadMode", "useChanceToHit", "battleAltGrenades", "battleTerrainSquishyness",
        "updateTurnsSinceSeenByClue", "autosaveFrequency", "forceFire", "oxceTogglePersonalLightType", "strictBlockedChecking", "sneakyAI", "brutalAI", "brutalCivilians", "aiPeformance",
        "autoCombat", "battleRealisticAccuracy", "oxceEnableOffCentreShooting", "battleAutoEnd", "battleInstantGrenade", "weaponSelfDestruction", "instantPrime",
    ];

    [Fact]
    public void EveryOptionThePortReadsIsCatalogedWithACategoryAndNoKeyBindingSoTheFixedPassAppliesIt()
    {
        var keys = BattleKeys.Concat(CampaignOptions.Fields.Where(static f => f.IsUserOption).Select(static f => f.Key)).Distinct().ToList();
        // (the six removed from the fixed pass are the only ones the port reads that it does not apply; no battle key is among them)
        var missing = new List<string>();
        foreach (var key in keys)
        {
            if (!UserOptionCatalog.TryGet(key, out var info) || info.Category.Length == 0 || info.Type == UserOptionType.KeyBinding) missing.Add(key);
        }
        Assert.Empty(missing);
        Assert.All(BattleKeys, key => Assert.DoesNotContain(key, ModUserOptions.RemovedFixed));
    }

    [Fact]
    public void TheDefaultsTheRulesReadAreTheCatalogsDefaults()
    {
        Assert.Equal(BattleOptions.Default, BattleOptions.FromUserOptions(UserOptions.Defaults));
        // (Options.cpp:604 defaults preprimeGrenades to 1; every campaign the record's default starts, and a save without the key, plays with it)
        Assert.Equal(1, new CampaignOptions().PreprimeGrenades);
        Assert.Equal(new CampaignOptions(), CampaignOptions.FromUserOptions(UserOptions.Defaults));
        foreach (var field in CampaignOptions.Fields.Where(static f => f.IsUserOption))
        {
            var info = UserOptionCatalog.All.Single(i => i.Id == field.Key);
            Assert.Equal(field.IsInteger ? UserOptionType.Number : UserOptionType.Boolean, info.Type);
        }
    }

    [Fact]
    public void ANewCampaignAndEveryBattleReadTheAppliedOptionsWithTheFixedOnesOverTheRecommendedOnes()
    {
        var store = new InMemoryUserOptionsStore();
        var applied = ModUserOptions.Apply(store,
            Map(("oxceAutomaticPromotions", "false"), ("strafe", "true"), ("oxceReactionFireThreshold", "40")), Map(("strafe", "false"), ("fieldPromotions", "true")));
        var campaign = CampaignOptions.FromUserOptions(applied);
        Assert.False(campaign.AutomaticPromotions);
        Assert.True(campaign.FieldPromotions);
        Assert.False(new CampaignOptions().FieldPromotions);
        var battle = BattleOptions.FromUserOptions(applied);
        Assert.False(battle.Strafe);
        Assert.Equal(40, battle.ReactionFireThreshold);
        // with no user options (a host that gave none) a battle reads the defaults with the mods' fixed options over them; the user options, when given, are what it reads
        Assert.Equal(BattleOptions.Default.Strafe, BattleOptions.For(new Dictionary<string, string>(), null).Strafe);
        Assert.True(BattleOptions.For(Map(("strafe", "true")), null).Strafe);
        Assert.False(BattleOptions.For(Map(("strafe", "true")), UserOptions.Defaults).Strafe);
    }

    [Fact]
    public void ABattleOptionTheRulesModelOnlyOffIsFoundOnTheAppliedOptions()
    {
        var applied = ModUserOptions.Apply(new InMemoryUserOptionsStore(), Map(("instantPrime", "true"), ("oxceEnableOffCentreShooting", "true"), ("autoCombat", "true"), ("battleAutoEnd", "true")), Map());
        var options = BattleOptions.FromUserOptions(applied);
        Assert.Equal("instantPrime", options.UnportedOption);
        Assert.True(options.AutoEnd); // (ported, S19j)
        Assert.True(options.AutoCombat);
        Assert.True(options.OffCentreShooting); // (ported, S19b5: it is read and no longer refused)
        Assert.Null(BattleOptions.FromUserOptions(UserOptions.Defaults).UnportedOption);
        Assert.False(BattleOptions.FromUserOptions(UserOptions.Defaults).AutoCombat);
    }

    [Fact]
    public void ACampaignThatPlaysUnderTheAppliedOptionsOfAModPackRefusesItsBattleAsAFixedOptionWould()
    {
        // A mod pack that recommends oxceEnableOffCentreShooting and instantPrime: its first load turns them on, and the battle that does not model instantPrime is refused.
        var (campaign, _) = BattleStartTests.Requested(BattleStartTests.Rules, "UFO_SUITED");
        campaign.UserOptions = ModUserOptions.Apply(new InMemoryUserOptionsStore(), Map(("oxceEnableOffCentreShooting", "true"), ("instantPrime", "true")), Map());
        BattleStartTests.Started(campaign);
        Assert.IsType<BriefingOpened>(Assert.Single(campaign.Execute(new BeginBriefing("T", "C")).Events));
        var blocked = Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new ConfirmBriefing()).Events));
        Assert.Equal(BattleFlowReasons.FixedOptionUnsupported.Text, blocked.Reason);
        // the same battle under the defaults plays
        var (plain, _) = BattleStartTests.Requested(BattleStartTests.Rules, "UFO_SUITED");
        plain.UserOptions = UserOptions.Defaults;
        BattleStartTests.Started(plain);
        Assert.IsType<BriefingOpened>(Assert.Single(plain.Execute(new BeginBriefing("T", "C")).Events));
        Assert.IsNotType<CampaignActionBlocked>(Assert.Single(plain.Execute(new ConfirmBriefing()).Events));
    }

    [Fact]
    public void AnIntegerSkipsOnlyTheSixWhitespaceCharactersOfTheClassicLocale()
    {
        Assert.Equal(5, ModUserOptions.ReadInteger(" \t\n\r\f\v5"));
        // U+001C to U+001F are not isspace in the classic locale: the read fails and stores 0
        Assert.Equal(0, ModUserOptions.ReadInteger("\u001c5"));
        Assert.Equal(0, ModUserOptions.ReadInteger("\u001f5"));
    }

    [Fact]
    public void ARecommendedAirborneTransferOptionReachesANewCampaign()
    {
        Assert.False(CampaignOptions.FromUserOptions(UserOptions.Defaults).CanTransferCraftsWhileAirborne);
        Assert.True(CampaignOptions.FromUserOptions(Applied(("canTransferCraftsWhileAirborne", "true"))).CanTransferCraftsWhileAirborne);
    }

    private static UserOptions Applied(params (string Key, string Value)[] recommended) => ModUserOptions.Apply(new InMemoryUserOptionsStore(), Map(recommended), Map());

    private static CampaignActionBlocked Blocked(CampaignState campaign, ICampaignCommand command) =>
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(command).Events));

    private static (BattleState Battle, BattleUnit Soldier) InPlay(CampaignState campaign)
    {
        BattleStartTests.Started(campaign);
        var battle = BattleStartTests.Battle(campaign);
        battle.Phase = BattlePhase.InProgress;
        battle.Turn = 1;
        return (battle, battle.Units.First(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut));
    }

    [Fact]
    public void AnAppliedAutoCombatRefusesTheBriefingTheCommandGateAndTheTurnEnd()
    {
        var (campaign, _) = BattleStartTests.Requested(BattleStartTests.Rules, "UFO_SUITED");
        campaign.UserOptions = Applied(("autoCombat", "true"));
        BattleStartTests.Started(campaign);
        Assert.IsType<BriefingOpened>(Assert.Single(campaign.Execute(new BeginBriefing("T", "C")).Events));
        Assert.Equal(BattleFlowReasons.AutoCombatUnsupported.Text, Blocked(campaign, new ConfirmBriefing()).Reason);
        // the battle in play (as a save the options changed under): the gate refuses a command other than the turn end, and the turn end's own check refuses too
        var battle = BattleStartTests.Battle(campaign);
        battle.Phase = BattlePhase.InProgress;
        battle.Turn = 1;
        var soldier = battle.Units.First(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut);
        Assert.Equal(BattleFlowReasons.AutoCombatUnsupported.Text, Blocked(campaign, new UnprimeItem(soldier.Id, 1)).Reason);
        Assert.Equal(BattleFlowReasons.AutoCombatUnsupported, battle.EndTurnRefusal(soldier.Id, campaign.Content, BattleRestoreCampaign.From(campaign)));
        // under the defaults the same command is refused for what it is, and the turn end is not refused
        var (plain, _) = BattleStartTests.Requested(BattleStartTests.Rules, "UFO_SUITED");
        plain.UserOptions = UserOptions.Defaults;
        var (open, other) = InPlay(plain);
        Assert.NotEqual(BattleFlowReasons.AutoCombatUnsupported.Text, Blocked(plain, new UnprimeItem(other.Id, 1)).Reason);
        Assert.Null(open.EndTurnRefusal(other.Id, plain.Content, BattleRestoreCampaign.From(plain)));
    }

    [Fact]
    public void AnAppliedFixedOptionRefusesTheTurnEnd()
    {
        var (campaign, _) = BattleStartTests.Requested(BattleStartTests.Rules, "UFO_SUITED");
        campaign.UserOptions = Applied(("instantPrime", "true"));
        var (battle, soldier) = InPlay(campaign);
        Assert.Equal(BattleFlowReasons.FixedOptionUnsupported, battle.EndTurnRefusal(soldier.Id, campaign.Content, BattleRestoreCampaign.From(campaign)));
        Assert.Equal(BattleFlowReasons.FixedOptionUnsupported.Text, Blocked(campaign, new EndTurn(soldier.Id)).Reason);
    }

    [Fact]
    public void ALoadedBattleHoldsItsPanicsAndTakesNoCommandWhileTheAppliedOptionsRefuseIt()
    {
        var (campaign, _) = BattleStartTests.Requested(BattleStartTests.Rules, "UFO_SUITED");
        var (held, _) = InPlay(campaign);
        held.Turn = 2;
        var panicking = held.Units.First(static unit => unit.Faction == BattleFaction.Player);
        panicking.Status = BattleUnitStatus.Panicking;
        panicking.TimeUnits = 40;
        var snapshot = campaign.Capture();
        var restored = CampaignState.Restore(snapshot, campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), campaign.BattleTerrainFiles, Applied(("autoCombat", "true")));
        var battle = BattleStartTests.Battle(restored);
        var soldier = battle.Units.Single(unit => unit.Id == panicking.Id);
        Assert.True(battle.Options.AutoCombat);
        Assert.True(battle.PanicsPending);
        Assert.Equal((BattleUnitStatus.Panicking, 40), (soldier.Status, soldier.TimeUnits));
        Assert.Equal(BattleFlowReasons.AutoCombatUnsupported.Text, Blocked(restored, new UnprimeItem(soldier.Id, 1)).Reason);
        // the same save loaded under the defaults plays its panics out
        var plain = CampaignState.Restore(snapshot, campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), campaign.BattleTerrainFiles, UserOptions.Defaults);
        Assert.False(BattleStartTests.Battle(plain).Options.AutoCombat);
        Assert.NotEqual(BattleFlowReasons.AutoCombatUnsupported.Text, Blocked(plain, new UnprimeItem(soldier.Id, 1)).Reason);
        Assert.False(BattleStartTests.Battle(plain).PanicsPending);
    }

    [Fact]
    public void ABattleRestoredFromASavePlaysWithTheOptionsTheHostGaveTheLoad()
    {
        var (campaign, _) = BattleStartTests.Requested(BattleStartTests.Rules, "UFO_SUITED");
        var (battle, _) = InPlay(campaign);
        battle.Turn = 2;
        var snapshot = campaign.Capture();
        var applied = Applied(("strafe", "true"), ("battleExplosionHeight", "2"));
        var restored = CampaignState.Restore(snapshot, campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), campaign.BattleTerrainFiles, applied);
        Assert.Same(applied, restored.UserOptions);
        var options = BattleStartTests.Battle(restored).Options;
        Assert.True(options.Strafe);
        Assert.Equal(2, options.ExplosionHeight);
        // with none given the restored battle reads the defaults
        Assert.False(BattleStartTests.Battle(CampaignState.Restore(snapshot, campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), campaign.BattleTerrainFiles)).Options.Strafe);
    }

    [Fact]
    public void ARestoredBattleTakesItsPersonalLightFromTheAppliedToggleType()
    {
        // TileEngine::TileEngine: under oxceTogglePersonalLightType 2 the campaign's saved toggle (off here) decides, under any other value above 1 the light is on.
        var (campaign, _) = BattleStartTests.Requested(BattleStartTests.Rules, "UFO_SUITED");
        campaign.TogglePersonalLight = false;
        var (battle, _) = InPlay(campaign);
        battle.Turn = 2;
        var snapshot = campaign.Capture();
        bool LightUnder(string type) => BattleStartTests.Battle(CampaignState.Restore(snapshot, campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3),
            campaign.BattleTerrainFiles, Applied(("oxceTogglePersonalLightType", type)))).PersonalLighting;
        Assert.False(LightUnder("2"));
        Assert.True(LightUnder("3"));
    }

    [Fact]
    public void ABattleGeneratedForACampaignPlaysWithTheOptionsTheHostGaveIt()
    {
        var (campaign, _) = BattleStartTests.Requested(BattleStartTests.Rules, "UFO_SUITED");
        campaign.UserOptions = ModUserOptions.Apply(new InMemoryUserOptionsStore(), Map(("strafe", "true"), ("battleExplosionHeight", "2")), Map());
        BattleStartTests.Started(campaign);
        var options = BattleStartTests.Battle(campaign).Options;
        Assert.True(options.Strafe);
        Assert.Equal(2, options.ExplosionHeight);
        // with no options given the battle reads the defaults
        var (plain, _) = BattleStartTests.Requested(BattleStartTests.Rules, "UFO_SUITED");
        BattleStartTests.Started(plain);
        Assert.False(BattleStartTests.Battle(plain).Options.Strafe);
    }
}
