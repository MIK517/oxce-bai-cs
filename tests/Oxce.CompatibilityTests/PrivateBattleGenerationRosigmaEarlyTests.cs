using Oxce.Gameplay.Campaigns.World;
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
    // Real mods run with the production forecast work bounds (branch 6 S3).
    public PrivateBattleGenerationRosigmaEarlyTests() => CampaignWorld.ProductionWorkBounds = true;

    [Fact]
    public void RosigmaEarlyTerrorLandingGeneratesTheFirstAcceptanceBattle() =>
        PrivateBattleGenerationTests.AssertRosigmaEarlyTerrorLandingGeneratesTheFirstAcceptanceBattle();
}
