using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>Phase 8 branch 4 S15: what the host tells for <c>BriefingLightState</c> (its constructor and <c>checkStartingCondition</c>, with <c>Ufopaedia::isArticleAvailable</c>).</summary>
public sealed class StrategicMissionInfoTests
{
    private const string Rules = """
        research:
          - {name: RES_LATE, cost: 1}
          - {name: RES_CLOSE, cost: 1}
        armors:
          - {type: ARMOR_OPEN, ufopediaType: PEDIA_OPEN, corpseBattle: [CORPSE], corpseGeo: CORPSE, loftempsSet: [0]}
          - {type: ARMOR_LATE, corpseBattle: [CORPSE], corpseGeo: CORPSE, loftempsSet: [0]}
          - {type: ARMOR_CLOSED, corpseBattle: [CORPSE], corpseGeo: CORPSE, loftempsSet: [0]}
          - {type: ARMOR_NO_ARTICLE, corpseBattle: [CORPSE], corpseGeo: CORPSE, loftempsSet: [0]}
        ufopaedia:
          - {id: PEDIA_OPEN, type_id: 1}
          - {id: ARMOR_LATE, type_id: 1, requires: [RES_LATE]}
          - {id: ARMOR_CLOSED, type_id: 1, disabledBy: [RES_CLOSE]}
          - {id: NO_ARMOR, type_id: 1, requires: [RES_LATE]}
        startingConditions:
          - {type: COND_FORBIDS, forbiddenArmors: [ARMOR_LATE, ARMOR_OPEN, ARMOR_NO_ARTICLE], allowedArmors: [ARMOR_CLOSED]}
          - {type: COND_ALLOWS, allowedArmors: [ARMOR_CLOSED]}
          - {type: COND_OTHER, requireCommanderOnboard: true}
          - {type: COND_NO_ARMOR, forbiddenArmors: [NO_ARMOR, NOWHERE]}
        alienDeployments:
          - {type: SITE_FORBIDS, startingCondition: COND_FORBIDS, alertDescription: STR_ALERT_TEXT, briefing: {palette: 2, background: BACK07.SCR}}
          - {type: SITE_ALLOWS, startingCondition: COND_ALLOWS}
          - {type: SITE_OTHER, startingCondition: COND_OTHER}
          - {type: SITE_NO_ARMOR, startingCondition: COND_NO_ARMOR}
          - {type: SITE_PLAIN}
        """;

    private static CampaignState Campaign(bool debug = false, params string[] researched)
    {
        var (content, campaign) = StrategicLandingTests.Create(rules: Rules);
        var snapshot = campaign.Capture();
        return CampaignState.Restore(snapshot with { DebugMode = debug, CompletedResearch = [.. snapshot.CompletedResearch, .. researched] }, content, new SplitMix64RandomSource(17));
    }

    private static MissionInfoView? Info(CampaignState campaign, string deployment) => campaign.GetQuery<ICampaignMissionInfoQuery>()!.QueryMissionInfo(deployment);

    [Fact]
    public void AMissionIsToldWithItsTextAndTheLookOfItsBriefing()
    {
        var campaign = Campaign();
        var info = Info(campaign, "SITE_FORBIDS")!;
        Assert.Equal(("SITE_FORBIDS", "STR_ALERT_TEXT", 2, "BACK07.SCR", true), (info.Title, info.Description, info.Palette, info.Background, info.ArmorsForbidden));
        Assert.Equal(new MissionInfoView("SITE_PLAIN", "", 0, "BACK16.SCR", false, null), Info(campaign, "SITE_PLAIN"));
        // A condition that names no armor has no list.
        Assert.Null(Info(campaign, "SITE_OTHER")!.Armors);
        Assert.Null(Info(campaign, "NOWHERE"));
        Assert.True(SessionClientQueries.Allows(typeof(ICampaignMissionInfoQuery)));
    }

    [Fact]
    public void OnlyTheArmorsWhoseArticleIsOpenAreNamed()
    {
        // The forbidden ones win over the allowed ones; an armor's article is its own unless it names another.
        Assert.Equal([new("ARMOR_OPEN", "PEDIA_OPEN")], Info(Campaign(), "SITE_FORBIDS")!.Armors!);
        Assert.Equal([new("ARMOR_LATE", "ARMOR_LATE"), new("ARMOR_OPEN", "PEDIA_OPEN")], Info(Campaign(false, "RES_LATE"), "SITE_FORBIDS")!.Armors!);
        var allowed = Info(Campaign(), "SITE_ALLOWS")!;
        Assert.False(allowed.ArmorsForbidden);
        Assert.Equal([new("ARMOR_CLOSED", "ARMOR_CLOSED")], allowed.Armors!);
        // Known to exist, but none by name.
        Assert.Empty(Info(Campaign(false, "RES_CLOSE"), "SITE_ALLOWS")!.Armors!);
        // The debug mode has all research, but not what closes an article.
        Assert.Equal(2, Info(Campaign(debug: true), "SITE_FORBIDS")!.Armors!.Count);
        Assert.Single(Info(Campaign(debug: true), "SITE_ALLOWS")!.Armors!);
    }

    /// <summary><c>armor ? armor->getUfopediaType() : armorType</c>: such a name is an article's own, and a click on it opens nothing (<c>lstArmorsClick</c> asks for the armor).</summary>
    [Fact]
    public void ANameThatIsNoArmorsIsNamedByAnArticleOfThatName()
    {
        Assert.Empty(Info(Campaign(), "SITE_NO_ARMOR")!.Armors!);
        Assert.Equal([new("NO_ARMOR", "")], Info(Campaign(false, "RES_LATE"), "SITE_NO_ARMOR")!.Armors!);
    }
}
