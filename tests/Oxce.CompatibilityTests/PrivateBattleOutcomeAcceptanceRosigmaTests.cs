using Oxce.Gameplay.Campaigns;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Rosigma's chain of <see cref="PrivateBattleOutcomeAcceptanceTests"/>, in a class of its own so that xUnit runs it beside the other chains (a class is
/// a collection; the tests of one run one after another): its AI turns on a 60x60x8 map are the longest of them.
/// </summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleOutcomeAcceptanceRosigmaTests
{
    public PrivateBattleOutcomeAcceptanceRosigmaTests() => CampaignState.FiveSecondShare = CampaignState.RealModFiveSecondShare;

    /// <summary>
    /// Phase 7 branch 8 S11, the first acceptance scenario: Rosigma's <c>early/Early.sav</c> runs to its terror landing, the battle is played (the armors' scripts run in it), aborted and finished with the
    /// craft equipment management on, and the campaign runs on to the monthly report, saved and reloaded before the battle, in it and after the debriefing.
    /// </summary>
    [Fact]
    public void RosigmasEarlyTerrorLandingIsPlayedAndFinishedAndTheCampaignRunsOnToTheMonthlyReportSavedAtEachStep() =>
        PrivateBattleOutcomeAcceptanceTests.AssertLandingChain("modded/rosigma", "Early.sav", dispatch: false, turns: 3);
}
