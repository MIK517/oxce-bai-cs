using Oxce.Core.Options;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// ADR 0054, "One options factory and the set-options action": the one <see cref="BattleOptions"/> factory, and the host's action that gives the
/// campaign and its running battle new options between commands, refused before any change when the battle cannot be played with them.
/// </summary>
public sealed class CampaignSetOptionsTests
{
    [Fact]
    public void TheFactoryTakesTheUserOptionsElseTheFixedOnesWithTheCampaignsPsiStrengthOption()
    {
        var (campaign, _) = BattleStartTests.Requested(BattleStartTests.Rules + "\nfixedUserOptions:\n  strafe: true\n", "UFO_SUITED");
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
        BattleStartTests.Started(campaign);
        Assert.Equal(BattleOptions.For(rules, campaign.UserOptions, campaign.Options), BattleStartTests.Battle(campaign).Options);
    }

    [Fact]
    public void TheActionGivesTheCampaignAndItsBattleTheNewOptionsAndMovesTheBattlesRevisionOnce()
    {
        var (campaign, _) = BattleStartTests.Requested(BattleStartTests.Rules, "UFO_SUITED");
        BattleStartTests.Started(campaign);
        var battle = BattleStartTests.Battle(campaign);
        var revision = battle.Revision;
        var options = UserOptions.Defaults.With("strafe", "true").With("canSellLiveAliens", "true").With("allowPsiStrengthImprovement", "true");
        Assert.Null(campaign.SetOptions(options));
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
    public void OptionsTheBattleCannotPlayAreRefusedBeforeAnyChangeWithTheReasonOfItsStart()
    {
        foreach (var (key, reason) in new[] { ("autoCombat", BattleFlowReasons.AutoCombatUnsupported), ("battleInstantGrenade", BattleFlowReasons.FixedOptionUnsupported) })
        {
            var (campaign, _) = BattleStartTests.Requested(BattleStartTests.Rules, "UFO_SUITED");
            BattleStartTests.Started(campaign);
            var battle = BattleStartTests.Battle(campaign);
            var (revision, before, campaignOptions) = (battle.Revision, battle.Options, campaign.Options);
            Assert.Equal(reason, campaign.SetOptions(UserOptions.Defaults.With(key, "true").With("canSellLiveAliens", "true")));
            Assert.Null(campaign.UserOptions);
            Assert.Same(campaignOptions, campaign.Options);
            Assert.Same(before, battle.Options);
            Assert.Equal(revision, battle.Revision);
        }
        // Under a mod that fixes an option the battle cannot play, its battle takes no options at all, as it takes no command.
        var (fixedOn, _) = BattleStartTests.Requested(BattleStartTests.Rules + "\nfixedUserOptions:\n  autoCombat: true\n", "UFO_SUITED");
        BattleStartTests.Started(fixedOn);
        Assert.Equal(BattleFlowReasons.AutoCombatUnsupported, fixedOn.SetOptions(UserOptions.Defaults.With("canSellLiveAliens", "true")));
        Assert.Null(fixedOn.UserOptions);
        // Without a battle there is nothing to refuse: the next battle's start refuses them.
        var (geoscape, _) = BattleStartTests.Requested(BattleStartTests.Rules, "UFO_SUITED");
        Assert.Null(geoscape.SetOptions(UserOptions.Defaults.With("autoCombat", "true")));
        Assert.True(geoscape.UserOptions!.GetBool("autoCombat"));
    }
}
