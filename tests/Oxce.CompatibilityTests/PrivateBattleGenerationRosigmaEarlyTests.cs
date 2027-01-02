using Oxce.Gameplay.Campaigns;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The Rosigma <c>Early.sav</c> terror landing of <see cref="PrivateBattleGenerationTests"/>, the first acceptance scenario's battle, in a class of its own
/// so that xUnit plays it beside the other battles (a class is a collection; the tests of one run one after another).
/// </summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleGenerationRosigmaEarlyTests
{
    // A day of a real mod costs too much with every five-second tick on a shadow (ADR 0058).
    public PrivateBattleGenerationRosigmaEarlyTests() => CampaignState.FiveSecondShare = CampaignState.RealModFiveSecondShare;

    [Fact]
    public void RosigmaEarlyTerrorLandingGeneratesTheFirstAcceptanceBattle() =>
        PrivateBattleGenerationTests.AssertRosigmaEarlyTerrorLandingGeneratesTheFirstAcceptanceBattle();
}
