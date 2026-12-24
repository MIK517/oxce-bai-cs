using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.CampaignStart;
using Xunit;

namespace Oxce.UnitTests.Gameplay;

/// <summary>Soldier::getName and StatString::calcStatString (Phase 8 branch 3 S16).</summary>
public sealed class SoldierNamesTests
{
    private static readonly Dictionary<string, short> Stats = new() { ["tu"] = 60, ["mana"] = 7, ["psiStrength"] = 80 };

    private static CampaignStatString When(string text, params (string Stat, int Minimum, int Maximum)[] conditions) =>
        new(text, [.. conditions.Select(static condition => new CampaignStatStringCondition(condition.Stat, condition.Minimum, condition.Maximum))]);

    [Fact]
    public void TheLettersOfWhatHoldsAreJoinedUpToTheFirstWord()
    {
        CampaignStatString[] entries = [When("a", ("tu", 60, 60)), When("b", ("tu", 61, 255)), When("c", ("tu", 0, 59)), When("d", ("tu", 0, 255), ("manaPool", 7, 7)), When("e", ("tu", 0, 255), ("tu", 90, 255)), When("Ж"), When("xy"), When("z")];
        Assert.Equal("adЖxy", SoldierNames.StatString(Stats, entries, psiStrengthEval: false, inTraining: false));
    }

    [Fact]
    public void PsiIsToldOnlyWithTheSkillOrTheOption()
    {
        CampaignStatString[] entries = [When("p", ("psiStrength", 70, 255)), When("s", ("psiSkill", 0, 255)), When("t", ("psiTraining", 0, 255))];
        Assert.Equal("", SoldierNames.StatString(Stats, entries, psiStrengthEval: false, inTraining: false));
        Assert.Equal("ps", SoldierNames.StatString(Stats, entries, psiStrengthEval: true, inTraining: false));
        Assert.Equal("pst", SoldierNames.StatString(new Dictionary<string, short>(Stats) { ["psiSkill"] = 1 }, entries, psiStrengthEval: false, inTraining: true));
    }

    [Theory]
    [InlineData("ANNA", 4, "ANNA")]
    [InlineData("ANNA", 3, "ANN")]
    [InlineData("Ж🚀Б", 2, "Ж🚀")]
    [InlineData("ANNA", 0, "")]
    public void ANameIsCutByItsCharacters(string name, int length, string shown) => Assert.Equal(shown, SoldierNames.Cut(name, length));
}
