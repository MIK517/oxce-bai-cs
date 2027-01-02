using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S16 (ADR 0058): the rule that a manufacture shortcut makes is played as any other. The content is loaded as the game loads
/// it, fresh and from the compiled cache, which must agree (<see cref="StrategicReadinessTestContent"/>).
/// </summary>
public sealed class StrategicManufactureShortcutTests
{
    private const string Rules = """
        items: [{type: GUN, size: 0, transferTime: 1}, {type: FRAME, size: 0, transferTime: 1}]
        manufacture:
          - {name: GUN, time: 2, cost: 10, space: 1, refund: true, listOrder: 900, requiredItems: {FRAME: 2, SUPPLY: 1}}
          - {name: FRAME, time: 1, cost: 5, space: 3, requiredItems: {SUPPLY: 2}}
        manufactureShortcut:
          - {name: GUN_FROM_SUPPLY, startFrom: GUN, breakDownItems: [FRAME]}
          - {name: A_GUN, startFrom: GUN}
        facilities: [{type: SHOP, mapName: LOGISTICS, size: 1, workshops: 20}]

        """;

    private static CampaignState Campaign(Oxce.Mods.Rulesets.Content.RuntimeContent content, int supply)
    {
        var snapshot = CreateSnapshot(content, "Shortcut") with { Time = new(1, 1, 1, 1999, 1, 59, 55) };
        var owner = snapshot.Bases[0];
        return CampaignState.Restore(snapshot with
        {
            Funds = [1000],
            Bases = [owner with
            {
                Engineers = 4,
                Crafts = [],
                Soldiers = [],
                Transfers = [],
                Productions = [],
                Items = new Dictionary<string, int> { ["SUPPLY"] = supply, ["FRAME"] = 1 },
                Facilities = [.. owner.Facilities, new("SHOP", 5, 5, 0, 0, false, false, false)],
            }],
        }, content, new SplitMix64RandomSource(17));
    }

    [Fact]
    public void AProjectOfAShortcutIsStartedSavedAndFinished()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], Rules, extraRulesAfterOverlays: true);
        var campaign = Campaign(content, supply: 12);
        var baseId = campaign.Capture().Bases[0].Id;
        // The copy has the list order of its rule, and equal ones go by the name.
        var choices = campaign.QueryResearchProduction(baseId).ProductionChoices.ToList();
        var first = choices.FindIndex(static choice => choice.RuleId == "A_GUN");
        Assert.Equal(["A_GUN", "GUN", "GUN_FROM_SUPPLY"], choices.Skip(first).Take(3).Select(static choice => choice.RuleId));
        Assert.Equal(new CampaignProductionChoice("GUN_FROM_SUPPLY", 2 + 2 * 1, 10 + 2 * 5, 3, null), choices[first + 2]);

        Assert.IsType<CampaignProductionChanged>(Assert.Single(campaign.Execute(new ConfigureProductionProject(baseId, "GUN_FROM_SUPPLY", 4, 2, Start: true)).Events));
        // The frame in the stores is not used, as the new rule needs none.
        var state = campaign.Capture();
        Assert.Equal((7, 1, 980), (state.Bases[0].Items["SUPPLY"], state.Bases[0].Items["FRAME"], state.Funds[^1]));
        campaign = Reload(content, campaign, 17, "shortcut-project.sav");
        AdvanceUnblocked(campaign, 1);
        state = campaign.Capture();
        // The first unit is done, and the second has begun.
        Assert.Equal((1, 2, 960), (state.Bases[0].Items["GUN"], state.Bases[0].Items["SUPPLY"], state.Funds[^1]));
        campaign = Reload(content, campaign, 17, "shortcut-first-unit.sav");
        AdvanceUnblocked(campaign, 720);
        state = campaign.Capture();
        Assert.Empty(state.Bases[0].Productions);
        Assert.Equal((2, 2, 1, 4), (state.Bases[0].Items["GUN"], state.Bases[0].Items["SUPPLY"], state.Bases[0].Items["FRAME"], state.Bases[0].Engineers));
    }

    [Fact]
    public void AProjectOfAShortcutIsBlockedAndRefundedByItsOwnMaterials()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], Rules, extraRulesAfterOverlays: true);
        var campaign = Campaign(content, supply: 4);
        var baseId = campaign.Capture().Bases[0].Id;
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new ConfigureProductionProject(baseId, "GUN_FROM_SUPPLY", 1, 1, Start: true)).Events));
        campaign = Campaign(content, supply: 5);
        Assert.IsType<CampaignProductionChanged>(Assert.Single(campaign.Execute(new ConfigureProductionProject(baseId, "GUN_FROM_SUPPLY", 1, 1, Start: true)).Events));
        Assert.Equal(0, campaign.Capture().Bases[0].Items.GetValueOrDefault("SUPPLY"));
        campaign.Execute(new ConfigureProductionProject(baseId, "GUN_FROM_SUPPLY", 0, 0, Cancel: true));
        Assert.Equal((5, 1000), (campaign.Capture().Bases[0].Items["SUPPLY"], campaign.Capture().Funds[^1]));
    }
}
