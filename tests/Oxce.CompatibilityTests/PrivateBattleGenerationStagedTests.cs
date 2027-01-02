using Oxce.Gameplay.Campaigns;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// One staged landing or base defense of <see cref="PrivateBattleGenerationTests"/> (<see cref="PrivateBattleGenerationTests.StagedLandings"/>,
/// <see cref="PrivateBattleGenerationTests.StagedBaseDefenses"/>): generated with its pinned structure, reloaded and played through its turns, the abort
/// and the debriefing. Each battle is a class of its own, so that xUnit plays the battles in parallel (a class is a collection; the tests of one run one
/// after another), and each loads its family's content afresh. <see cref="PrivateBattleGenerationTests.EveryStagedBattleHasAClassThatPlaysIt"/> checks
/// that the classes cover every staged battle.
/// </summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public abstract class PrivateBattleGenerationStagedTests(bool baseDefense, string family, string save)
{
    internal bool BaseDefense { get; } = baseDefense;

    internal string Family { get; } = family;

    internal string Save { get; } = save;

    [Fact]
    public void GeneratesAValidatedBattleWithItsPinnedStructureThatReloadsAndPlays()
    {
        // A day of a real mod costs too much with every five-second tick on a shadow (ADR 0058).
        CampaignState.FiveSecondShare = CampaignState.RealModFiveSecondShare;
        if (BaseDefense) PrivateBattleGenerationTests.AssertStagedBaseDefense(Family, Save);
        else PrivateBattleGenerationTests.AssertStagedLanding(Family, Save);
    }
}

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleGenerationStagedUfoBeginingLandingTests() : PrivateBattleGenerationStagedTests(false, "vanilla-ufo", "Begining.sav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleGenerationStagedTftdBeginingLandingTests() : PrivateBattleGenerationStagedTests(false, "vanilla-tftd", "Begining.sav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleGenerationStagedTftdIronModeLandingTests() : PrivateBattleGenerationStagedTests(false, "vanilla-tftd", "IronMode.sav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleGenerationStagedTftdMiddleLandingTests() : PrivateBattleGenerationStagedTests(false, "vanilla-tftd", "Middle.sav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleGenerationStagedRosigmaMiddleLandingTests() : PrivateBattleGenerationStagedTests(false, "modded/rosigma", "Middle.sav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleGenerationStagedUfoMiddleBaseDefenseTests() : PrivateBattleGenerationStagedTests(true, "vanilla-ufo", "Middle.sav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleGenerationStagedTftdIronModeBaseDefenseTests() : PrivateBattleGenerationStagedTests(true, "vanilla-tftd", "IronMode.sav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleGenerationStagedRosigmaEarlyBaseDefenseTests() : PrivateBattleGenerationStagedTests(true, "modded/rosigma", "Early.sav");
