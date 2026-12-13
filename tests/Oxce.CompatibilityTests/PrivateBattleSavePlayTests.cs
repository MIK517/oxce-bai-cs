using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// One active-battle save of the private corpus (<c>battlescape/</c> of vanilla UFO, TFTD and Rosigma), verified as
/// <see cref="PrivateBattleSaveTests"/> describes: loaded, rewritten over its source, saved and loaded by the host, and played (a walk, an attack, its
/// turns with a reload at each, the abort and the debriefing). Each save is a class of its own, so that xUnit plays the saves in parallel (a class is a
/// collection; the tests of one run one after another), and each loads its family's content afresh.
/// <see cref="PrivateBattleSaveTests.EachActiveBattleSaveHasAClassThatLoadsRewritesAndPlaysIt"/> checks that the classes cover the corpus.
/// </summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public abstract class PrivateBattleSavePlayTests(string family, string save)
{
    internal string Family { get; } = family;

    internal string Save { get; } = save;

    [Fact]
    public void LoadsAndRewritesToItsSourceAndPlays() => PrivateBattleSaveTests.VerifySave(Family, Save);
}

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleSaveUfoAutobattleTests() : PrivateBattleSavePlayTests("vanilla-ufo", "_autobattle_.asav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleSaveUfoBattlescape2Tests() : PrivateBattleSavePlayTests("vanilla-ufo", "battlescape 2.sav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleSaveUfoBattlescapeTests() : PrivateBattleSavePlayTests("vanilla-ufo", "battlescape.sav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleSaveTftdBattlescape1Tests() : PrivateBattleSavePlayTests("vanilla-tftd", "battlescape 1.sav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleSaveTftdBattlescape2Tests() : PrivateBattleSavePlayTests("vanilla-tftd", "battlescape 2.sav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleSaveRosigmaAutobattleTests() : PrivateBattleSavePlayTests("modded/rosigma", "_autobattle_.asav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleSaveRosigmaBattlescape1Tests() : PrivateBattleSavePlayTests("modded/rosigma", "battlescape 1.sav");

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleSaveRosigmaBattlescape2Tests() : PrivateBattleSavePlayTests("modded/rosigma", "battlescape 2.sav");
