using Oxce.Gameplay.Campaigns;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed class StrategicWorldDailyResearchCounterCapacityTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExactOrderedBranchesFitWhereAUnionOfPossibleIncreasesDoesNot(bool withSite) =>
        StrategicWorldDailyResearchCounterAlternativeTests.AssertNativeCounterAlternatives(1, withSite);

    [Fact]
    public void AnUnsafeIntermediateRefusesOnlyTheTickThatDrawsItsReward()
    {
        TestFixtures.LoadVerifiedManifest("strategic-hunting");
        var content = StrategicWorldDailyResearchQuantityTests.Content(false, extraResearch:
            "  - {name: EQUIV_A, increaseCounter: [TRACE_COUNTER]}\n  - {name: EQUIV_B, increaseCounter: [TRACE_COUNTER, TRACE_COUNTER], decreaseCounter: [TRACE_COUNTER]}");
        var initial = StrategicWorldDailyResearchCounterAlternativeTests.Snapshot(content, 17, int.MaxValue - 1);
        // The reward with two increases and a decrease passes the range on its way; the other ends at the last number.
        AssertTimeRefusedByItsDraws(content, initial, OutOfRange("the day's tick"),
            static after => after.CompletedResearch.Contains("EQUIV_A") && after.NextIds["TRACE_COUNTER"] == int.MaxValue);
    }
}
