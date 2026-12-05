using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Api;
using Oxce.Scripting.Globals;
using Oxce.Scripting.Runtime;
using Oxce.Scripting.Types;
using Xunit;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleStartTests;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S1: the const getters of <c>BattleGame</c>, <c>GeoscapeGame</c>, <c>Time</c>, <c>Country</c> and <c>RuleCountry</c> answer from the battle and its
/// campaign link (they answered for a null receiver only), each against the value it reads, as the reference's <c>ScriptRegister</c> of each type does.
/// </summary>
public sealed class BattleScriptGameBindingTests
{
    private const string Countries = "\nextended:\n  tags:\n    BattleGame: {GAME_TAG: int}\n    GeoscapeGame: {GEO_TAG: int}\n    Country: {COUNTRY_TAG: int}\n    RuleCountry: {RCOUNTRY_TAG: int}\n" +
        "research:\n  - name: RES_DONE\n    cost: 1\n  - name: RES_OPEN\n    cost: 1\ncountries:\n  - type: COUNTRY_A\n    tags: {RCOUNTRY_TAG: 4}\n    fundingBase: 100\n    fundingCap: 500\n    areas: [[35, 60, -20, 20]]\n" +
        "  - type: COUNTRY_B\n    fundingBase: 200\n    fundingCap: 700\n    areas: [[0, 20, -20, 20]]\n";

    private static Arena Make() => Flat(distance: 5, edit: static rules => rules + Countries);

    /// <summary>Calls a const binding of the catalog the way the script VM does: the receiver, the result and the arguments after it.</summary>
    private static ScriptRuntimeValue[] Call(Arena arena, string name, object? receiver, params int[] arguments)
    {
        // (A list loop's start is hidden: the compiler declares it with the list, whose parameters it shares.)
        var declaration = BattleScriptBindings.Reachable(ReferenceScriptApiCatalog.Instance, "visibilityUnit").First(binding => binding.Name == name.Replace(".init", ".list", StringComparison.Ordinal));
        Assert.True(BattleScriptBindings.TryGet(name, out var handler), name);
        var values = new ScriptRuntimeValue[declaration.Parameters.Count(static parameter => parameter.Type.Id != ScriptPrimitiveTypes.Separator)];
        values[0] = ScriptRuntimeValue.FromReference(receiver);
        for (var index = 0; index < arguments.Length; index++) values[2 + index] = ScriptRuntimeValue.FromScalar(arguments[index]);
        handler(arena.Battle.ScriptHost ??= new BattleScriptHost(arena.Battle, new ScriptTagTable(arena.Campaign.Content)), declaration, values);
        return values;
    }

    /// <summary>One step of a list loop of the game's countries (the loop's index is the first result).</summary>
    private static ScriptRuntimeValue[] Step(Arena arena, object? game, int index)
    {
        var declaration = BattleScriptBindings.Reachable(ReferenceScriptApiCatalog.Instance, "visibilityUnit").First(binding => binding.Name == "GeoscapeGame.getCountries.list");
        Assert.True(BattleScriptBindings.TryGet(declaration.Name, out var handler));
        var values = new[] { ScriptRuntimeValue.FromReference(game), ScriptRuntimeValue.FromScalar(index), ScriptRuntimeValue.FromScalar(0), ScriptRuntimeValue.FromReference(null) };
        handler(arena.Battle.ScriptHost!, declaration, values);
        return values;
    }

    /// <summary><c>GeoscapeGame.isResearched</c> with the research rule as its reference argument.</summary>
    private static int IsResearched(Arena arena, CampaignState game, string research)
    {
        var declaration = BattleScriptBindings.Reachable(ReferenceScriptApiCatalog.Instance, "visibilityUnit").First(binding => binding.Name == "GeoscapeGame.isResearched");
        Assert.True(BattleScriptBindings.TryGet(declaration.Name, out var handler));
        var values = new ScriptRuntimeValue[declaration.Parameters.Count(static parameter => parameter.Type.Id != ScriptPrimitiveTypes.Separator)];
        values[0] = ScriptRuntimeValue.FromReference(game);
        values[2] = ScriptRuntimeValue.FromReference(research);
        handler(arena.Battle.ScriptHost ??= new BattleScriptHost(arena.Battle, new ScriptTagTable(arena.Campaign.Content)), declaration, values);
        return values[1].Scalar;
    }

    private static int Scalar(Arena arena, string name, object? receiver, params int[] arguments) => Call(arena, name, receiver, arguments)[1].Scalar;

    [Fact]
    public void TheBattleGameGettersReadTheBattle()
    {
        var arena = Make();
        var battle = arena.Battle;
        (battle.Turn, battle.Side, battle.AlienItemLevel, battle.ReinforcementsItemLevel, battle.Depth, battle.GlobalShade, battle.AnimFrame) = (7, BattleFaction.Hostile, 2, 1, 3, 9, 5);
        Assert.Equal(7, Scalar(arena, "BattleGame.getTurn", battle));
        Assert.Equal((int)BattleFaction.Hostile, Scalar(arena, "BattleGame.getTurnSide", battle));
        Assert.Equal(2, Scalar(arena, "BattleGame.getAlienItemLevel", battle));
        Assert.Equal(1, Scalar(arena, "BattleGame.getReinforcementsItemLevel", battle));
        Assert.Equal(3, Scalar(arena, "BattleGame.getDepth", battle));
        Assert.Equal(9, Scalar(arena, "BattleGame.getGlobalShade", battle));
        Assert.Equal(5, Scalar(arena, "BattleGame.getAnimFrame", battle));
        Assert.Equal((battle.Map.Width, battle.Map.Length, battle.Map.Height),
            (Scalar(arena, "BattleGame.getSize.getX", battle), Scalar(arena, "BattleGame.getSize.getY", battle), Scalar(arena, "BattleGame.getSize.getZ", battle)));
        Assert.Equal((int)arena.Campaign.Difficulty, Scalar(arena, "BattleGame.difficultyLevel", battle));
        // A null receiver answers 0 for each.
        Assert.Equal(0, Scalar(arena, "BattleGame.getTurn", null));
        Assert.Equal(0, Scalar(arena, "BattleGame.getSize.getZ", null));
    }

    [Fact]
    public void ATileOfTheBattleIsFoundByPositionAndNullOffTheMap()
    {
        var arena = Make();
        var map = arena.Battle.Map;
        var tile = Assert.IsType<BattleScriptTile>(Call(arena, "BattleGame.getTile", arena.Battle, 4, 5, 1)[1].Reference);
        Assert.Equal(map.TileIndex(new BattlePosition(4, 5, 1)), tile.Index);
        Assert.Same(tile, Call(arena, "BattleGame.getTile", arena.Battle, 4, 5, 1)[1].Reference);
        foreach (var (x, y, z) in new[] { (-1, 0, 0), (0, -1, 0), (0, 0, -1), (map.Width, 0, 0), (0, map.Length, 0), (0, 0, map.Height) })
            Assert.Null(Call(arena, "BattleGame.getTile", arena.Battle, x, y, z)[1].Reference);
        Assert.Null(Call(arena, "BattleGame.getTile", null, 0, 0, 0)[1].Reference);
    }

    [Fact]
    public void TheGeoscapeGameIsTheCampaignTheBattleIsLinkedToAndAnUnlinkedBattleHasNone()
    {
        var arena = Make();
        var campaign = arena.Campaign;
        Assert.Same(campaign, Call(arena, "BattleGame.getGeoscapeGame", arena.Battle)[1].Reference);
        Assert.Equal((int)campaign.Difficulty, Scalar(arena, "GeoscapeGame.difficultyLevel", campaign));
        Assert.Equal(campaign.DaysPassed, Scalar(arena, "GeoscapeGame.getDaysPassed", campaign));
        Assert.Equal(campaign.MonthsPassed, Scalar(arena, "GeoscapeGame.getMonthsPassed", campaign));
        Assert.Equal(0, Scalar(arena, "GeoscapeGame.getDaysPassed", null));
        // A campaign some months in, with a finished topic and a tag value of its own (the arena's is at month 0 and has none).
        var later = CampaignState.Restore(campaign.Capture() with
        {
            MonthsPassed = 3,
            CompletedResearch = ["RES_DONE"],
            ScriptValues = [new ScriptValueEntry("Tag.GEO_TAG", "int", 6)],
        }, campaign.Content, new SplitMix64RandomSource(3), TerrainFiles(Terrain));
        Assert.Equal(3, Scalar(arena, "GeoscapeGame.getMonthsPassed", later));
        Assert.Equal(6, Scalar(arena, "GeoscapeGame.getTag", later, campaign.Content.Tags.Tags.Single(static tag => tag.Name == "Tag.GEO_TAG").Index));
        // Research: a finished topic is one, whatever the debug mode, and an open or missing topic is not.
        Assert.Equal(1, IsResearched(arena, later, "RES_DONE"));
        Assert.Equal(0, IsResearched(arena, later, "RES_OPEN"));
        Assert.Equal(0, IsResearched(arena, campaign, "RES_DONE"));
        Assert.Equal(0, Scalar(arena, "GeoscapeGame.isResearched", campaign, 0));
        Assert.Equal(0, Call(arena, "GeoscapeGame.isResearched", null)[1].Scalar);
        arena.Battle.CampaignLink = null;
        Assert.Null(Call(arena, "BattleGame.getGeoscapeGame", arena.Battle)[1].Reference);
        Assert.Equal(0, Scalar(arena, "BattleGame.difficultyLevel", arena.Battle));
    }

    [Fact]
    public void TheTimeIsOneObjectAndEachTimeGetterReadsTheGameClock()
    {
        var arena = Make();
        var campaign = arena.Campaign;
        var time = Call(arena, "GeoscapeGame.getTime", campaign)[1].Reference;
        Assert.IsType<CampaignTime>(time);
        Assert.Same(time, Call(arena, "GeoscapeGame.getTime", campaign)[1].Reference);
        var clock = campaign.Time;
        Assert.Equal(
            (clock.Second, clock.Minute, clock.Hour, clock.Day, clock.Month, clock.Year),
            (Scalar(arena, "Time.getSecond", time), Scalar(arena, "Time.getMinute", time), Scalar(arena, "Time.getHour", time), Scalar(arena, "Time.getDay", time),
                Scalar(arena, "Time.getMonth", time), Scalar(arena, "Time.getYear", time)));
        Assert.Equal(clock.Hour * 3600 + clock.Minute * 60 + clock.Second, Scalar(arena, "Time.getSecondsPastMidnight", time));
        Assert.Equal(CampaignTimeScriptValues.DaysPastEpoch(clock), Scalar(arena, "Time.getDaysPastEpoch", time));
        Assert.Equal(0, Scalar(arena, "Time.getYear", null));
        Assert.Null(Call(arena, "GeoscapeGame.getTime", null)[1].Reference);
    }

    [Fact]
    public void TheCountriesAreListedByTheGameAndEachGetterReadsItsCurrentMonth()
    {
        var arena = Make();
        var campaign = arena.Campaign;
        var states = campaign.CountryStates;
        var init = Call(arena, "GeoscapeGame.getCountries.init", campaign);
        Assert.Equal((0, states.Count), (init[1].Scalar, init[2].Scalar));
        Assert.Same(states[0], Step(arena, campaign, 0)[3].Reference);
        var second = Step(arena, campaign, 1);
        Assert.Same(states[1], second[3].Reference);
        Assert.Equal(2, second[1].Scalar);
        Assert.Null(Step(arena, campaign, states.Count)[3].Reference);
        var country = states.Single(candidate => arena.Rules.Countries.GetExternalId(candidate.Rule) == "COUNTRY_A");
        var other = states.Single(candidate => arena.Rules.Countries.GetExternalId(candidate.Rule) == "COUNTRY_B");
        country.Funding[^1] = 321;
        country.ActivityAlien[^1] = 11;
        country.ActivityXcom[^1] = 22;
        country.Pact = true;
        Assert.Equal((321, 11, 22, 1), (Scalar(arena, "Country.getCurrentFunding", country), Scalar(arena, "Country.getCurrentActivityAlien", country),
            Scalar(arena, "Country.getCurrentActivityXcom", country), Scalar(arena, "Country.getPact", country)));
        var rule = Assert.IsType<RuntimeCountryRule>(Call(arena, "Country.getRuleCountry", country)[1].Reference);
        Assert.Equal(500, Scalar(arena, "RuleCountry.getFundingCap", rule));
        Assert.Equal(700, Scalar(arena, "RuleCountry.getFundingCap", Call(arena, "Country.getRuleCountry", other)[1].Reference));
        Assert.Equal(0, Scalar(arena, "Country.getCurrentFunding", null));
        Assert.Null(Call(arena, "Country.getRuleCountry", null)[1].Reference);
        Assert.Equal(0, Scalar(arena, "RuleCountry.getFundingCap", null));
        // A null game lists nothing.
        Assert.Equal((0, 0), (Call(arena, "GeoscapeGame.getCountries.init", null)[2].Scalar, Step(arena, null, 3)[2].Scalar));
    }

    [Fact]
    public void TheTagGettersOfTheFiveTypesReadTheirOwnersValues()
    {
        var arena = Make();
        var campaign = arena.Campaign;
        var tags = arena.Campaign.Content.Tags;
        int Index(string owner, string name) => tags.Tags.Single(tag => tag.Name == name && tags.Types.Single(type => type.Id == tag.OwnerType).Name == owner).Index;
        arena.Battle.ScriptValues = BattleState.EmptyScriptValues(campaign.Content);
        Assert.Equal(0, Scalar(arena, "BattleGame.getTag", arena.Battle, Index("BattleGame", "Tag.GAME_TAG")));
        arena.Battle.ScriptValues.Set("Tag.GAME_TAG", 5);
        Assert.Equal(5, Scalar(arena, "BattleGame.getTag", arena.Battle, Index("BattleGame", "Tag.GAME_TAG")));
        var country = campaign.CountryStates[0];
        country.ScriptValues!.Set("Tag.COUNTRY_TAG", 8);
        Assert.Equal(8, Scalar(arena, "Country.getTag", country, Index("Country", "Tag.COUNTRY_TAG")));
        Assert.Equal(0, Scalar(arena, "Country.getTag", campaign.CountryStates[1], Index("Country", "Tag.COUNTRY_TAG")));
        // The rule's own tags are its rule's values (COUNTRY_A's 4), not the country's: the instance starts with none, as the reference's new Country does.
        Assert.Equal(4, Scalar(arena, "RuleCountry.getTag", Call(arena, "Country.getRuleCountry", country)[1].Reference, Index("RuleCountry", "Tag.RCOUNTRY_TAG")));
        Assert.Equal(0, Scalar(arena, "GeoscapeGame.getTag", campaign, Index("GeoscapeGame", "Tag.GEO_TAG")));
        Assert.Equal(0, Scalar(arena, "GeoscapeGame.getTag", null, Index("GeoscapeGame", "Tag.GEO_TAG")));
    }

    [Fact]
    public void ATrialCopyOfTheBattleAnswersTheSameGeoscapeGameAsTheLiveOne()
    {
        var live = Make();
        var copy = Make();
        new BattleRuntime(live.Battle, live.Rules, live.Campaign.Random, live.Battle.CampaignLink, live.Battle.Hooks).Adopt(copy.Battle);
        Assert.Same(live.Campaign, Call(live, "BattleGame.getGeoscapeGame", live.Battle)[1].Reference);
        Assert.Same(live.Campaign, Call(copy, "BattleGame.getGeoscapeGame", copy.Battle)[1].Reference);
    }

    [Fact]
    public void EveryConstGetterOfTheFiveTypesIsBoundAndAScriptThatNamesOneStillRuns()
    {
        var catalog = ReferenceScriptApiCatalog.Instance;
        var owners = new[] { "BattleGame", "GeoscapeGame", "Time", "Country", "RuleCountry" };
        var declarations = BattleScriptBindings.Reachable(catalog, "visibilityUnit")
            .Where(binding => catalog.TryGetType(binding.Parameters[0].Type.Id, out var owner) && owners.Contains(owner!.Name)).ToArray();
        Assert.Equal(37, declarations.Length);
        Assert.All(declarations, binding => Assert.True(BattleScriptBindings.IsBound(binding), binding.Name));
        // A local of these types is null until a binding fills it, and then answers the default of each result.
        var arena = Make();
        Assert.Equal(0, BattleScriptBindingTests.Answer(arena, "var ptr BattleGame g; set current_visibility 9; g.getTurn current_visibility;"));
    }
}
