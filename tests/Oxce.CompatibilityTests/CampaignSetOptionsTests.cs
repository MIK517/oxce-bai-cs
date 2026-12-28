using Oxce.Core.Options;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// ADR 0054, "One options factory and the set-options action": the one <see cref="BattleOptions"/> factory, and the host's action that gives the
/// campaign and its running battle new options between commands.
/// </summary>
public sealed class CampaignSetOptionsTests
{
    [Fact]
    public void TheFactoryTakesTheUserOptionsElseTheFixedOnesWithTheCampaignsPsiStrengthOption()
    {
        var (campaign, _) = BattleScenario.Requested(BattleScenario.Rules + "\nfixedUserOptions:\n  strafe: true\n", "UFO_SUITED");
        var rules = campaign.Content.RuntimeRules;
        // No user options: the mods' fixed options over the defaults.
        Assert.True(BattleOptions.For(rules, null, null).Strafe);
        var user = UserOptions.Defaults.With("allowPsiStrengthImprovement", "true");
        Assert.False(BattleOptions.For(rules, user, null).Strafe);
        // The campaign's own psi strength option wins over the user's; without a campaign the user's is read.
        Assert.True(BattleOptions.For(rules, user, null).AllowPsiStrengthImprovement);
        Assert.False(BattleOptions.For(rules, user, new CampaignOptions()).AllowPsiStrengthImprovement);
        Assert.True(BattleOptions.For(rules, null, new CampaignOptions(AllowPsiStrengthImprovement: true)).AllowPsiStrengthImprovement);
        // The runtime of a started battle plays with the factory's set.
        BattleScenario.Started(campaign);
        Assert.Equal(BattleOptions.For(rules, campaign.UserOptions, campaign.Options), BattleScenario.Battle(campaign).Options);
    }

    [Fact]
    public void TheActionGivesTheCampaignAndItsBattleTheNewOptionsAndMovesTheBattlesRevisionOnce()
    {
        var (campaign, _) = BattleScenario.Requested(BattleScenario.Rules, "UFO_SUITED");
        BattleScenario.Started(campaign);
        var battle = BattleScenario.Battle(campaign);
        var revision = battle.Revision;
        var options = UserOptions.Defaults.With("strafe", "true").With("canSellLiveAliens", "true").With("allowPsiStrengthImprovement", "true");
        campaign.SetOptions(options);
        Assert.Same(options, campaign.UserOptions);
        Assert.True(campaign.Options.CanSellLiveAliens);
        // The port's own settings keep their values.
        Assert.Equal(new CampaignOptions().MaximumBases, campaign.Options.MaximumBases);
        Assert.True(battle.Options.Strafe);
        Assert.True(battle.Options.AllowPsiStrengthImprovement);
        Assert.All(battle.Units, unit => Assert.Same(battle.Options, unit.Options));
        Assert.Equal(revision + 1, battle.Revision);
    }

    [Fact]
    public void TheActionTakesTheOptionsOfAutoCombatButSetsNoPlayersSwitch()
    {
        var (campaign, _) = BattleScenario.Requested(BattleScenario.Rules, "UFO_SUITED");
        BattleScenario.Started(campaign);
        campaign.SetOptions(UserOptions.Defaults.With("autoCombat", "true").With("autoCombatEachTurn", "false").With("autoCombatControlPerUnit", "false"));
        var options = BattleScenario.Battle(campaign).Options;
        Assert.Equal((false, false, false), (options.Pathing.AutoCombat, options.AutoCombatEachTurn, options.Pathing.AutoCombatControlPerUnit));
        // The next battle starts with it.
        Assert.True(BattleOptions.For(campaign.Content.RuntimeRules, campaign.UserOptions, campaign.Options).Pathing.AutoCombat);
    }
}
