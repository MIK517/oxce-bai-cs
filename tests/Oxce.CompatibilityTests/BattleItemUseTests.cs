using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S14: the use line of a medikit, a scanner and a mind probe (<c>ActionMenuState::handleAction</c>, <c>MedikitState</c>, <c>TileEngine::medikitUse</c>,
/// <c>BattleUnit::heal</c>, <c>painKillers</c>, <c>stimulant</c>, <c>ScannerView::draw</c> and <c>primaryAction</c>'s mind probe branch) on the flat arena of the damage tests. The soldier holds the
/// item at (10, 10) facing east and a second X-COM soldier lies unconscious on its tile; the alien stands five tiles east.
/// </summary>
public sealed class BattleItemUseTests
{
    internal const string Kit = "- type: GUN\n    battleType: 6\n    weight: 1\n    heal: 3\n    stimulant: 2\n    painKiller: 2\n    costUse: {time: 10}\n    woundRecovery: 1\n" +
        "    healthRecovery: 5\n    stunRecovery: 10\n    energyRecovery: 20\n    moraleRecovery: 7\n    painKillerRecovery: 0.5";

    private const string GunText = "- type: GUN\n    battleType: 1\n    compatibleAmmo: [CLIP]\n    weight: 1";
    internal const string Scanner = "- type: GUN\n    battleType: 7\n    weight: 1\n    costUse: {time: 8}";
    internal const string Probe = "- type: GUN\n    battleType: 8\n    weight: 1\n    costUse: {time: 12}";
    private static readonly BattleViewer Player = BattleViewer.LocalPlayer;

    internal static (Arena Arena, BattleItem Item, BattleUnit Buddy) Use(string item = Kit, string unitExtra = "", bool big = false, bool lying = true, string soldierExtra = "", string global = "", bool buddyIsSoldier = true)
    {
        var arena = Duel(unitExtra: unitExtra, soldierExtra: soldierExtra, global: global, more: rules =>
        {
            rules = Replaced(rules, GunText, item);
            return big ? Replaced(rules, "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n", "  - type: ALIEN\n    armor: VEHICLE_ARMOR\n") : rules;
        });
        arena.Stand(arena.Alien, 15, 10, 6);
        arena.See();
        arena.Soldier.Stats = arena.Soldier.Stats with { TimeUnits = 100 };
        arena.Soldier.TimeUnits = 100;
        foreach (var held in arena.Battle.InventoryOf(arena.Soldier).ToList()) arena.Battle.RemoveItem(held);
        var kit = new BattleItem(arena.Battle.TakeItemId(), "GUN") { OwnerUnitId = arena.Soldier.Id, Slot = "STR_RIGHT_HAND", HealQuantity = 3, StimulantQuantity = 2, PainKillerQuantity = 2 };
        arena.Battle.AddItem(kit);
        var buddy = Extra(arena, buddyIsSoldier ? BattleFaction.Player : BattleFaction.Neutral, 29, 20, buddyIsSoldier);
        buddy.Stats = buddy.Stats with { Health = 100 };
        buddy.Health = 30;
        buddy.StunLevel = 36;
        buddy.Morale = 50;
        if (lying)
        {
            // An unconscious unit lies on the user's tile without being the tile's unit (as a knocked out unit does).
            buddy.Status = BattleUnitStatus.Unconscious;
            arena.Battle.SetTile(buddy, new BattlePosition(20, 20, 0));
            arena.Map.SetUnitAt(arena.Tile(20, 20), null);
            buddy.Position = null;
            buddy.SavedPosition = arena.Soldier.Position!.Value;
        }
        arena.Battle.Events.Drain();
        return (arena, kit, buddy);
    }

    private static int _nextExtra = 900;

    /// <summary>A soldier-armored unit (it can bleed) of the faction, standing at the tile.</summary>
    internal static BattleUnit Extra(Arena arena, BattleFaction faction, int x, int y, bool soldier = true)
    {
        var unit = new BattleUnit((soldier ? 0 : BattleState.MaximumSoldierId) + _nextExtra++, faction, faction == BattleFaction.Player ? BattleController.Human(0) : BattleController.Ai)
        {
            Stats = arena.Soldier.Stats,
            ArmorId = arena.Soldier.ArmorId,
            UnitType = soldier ? arena.Soldier.UnitType : arena.Alien.UnitType,
            SoldierId = soldier ? 5000 + _nextExtra : null,
            Health = 100,
            MovementType = 0,
        };
        arena.Battle.AddUnit(unit);
        arena.Battle.SetTile(unit, new BattlePosition(x, y, 0));
        unit.SetDirection(6);
        return unit;
    }

    /// <summary>Puts the soldier in armor of size 2; it takes its tiles when it is put on the map again.</summary>
    internal static void MakeBig(Arena arena)
    {
        (arena.Soldier.ArmorId, arena.Soldier.ArmorSize) = ("VEHICLE_ARMOR", 2);
        arena.Soldier.BindRules(arena.Rules);
    }

    private static CampaignReason? Run(Arena arena, BattleItem item, BattlePosition target = default) =>
        arena.Battle.UseItemAction(BattleResearchGate.Everything, arena.Soldier.Id, item.Id, target);

    private static CampaignReason? Press(Arena arena, BattleItem item, BattleMedikitAction action, int part = 1) =>
        arena.Battle.MedikitAction(BattleResearchGate.Everything, arena.Soldier.Id, item.Id, action, part);

    private static void AssertRefusedAndUnchanged(Arena arena, Func<CampaignReason?> run, string code, string text = "")
    {
        var (revision, time, heals) = (arena.Battle.Revision, arena.Soldier.TimeUnits, arena.Battle.Items.Sum(static item => item.HealQuantity + item.StimulantQuantity + item.PainKillerQuantity));
        var refusal = run();
        Assert.True(refusal is not null, code);
        Assert.Equal((code, text), (refusal.Code, refusal.TextKey ?? ""));
        Assert.Equal((revision, time, heals), (arena.Battle.Revision, arena.Soldier.TimeUnits, arena.Battle.Items.Sum(static item => item.HealQuantity + item.StimulantQuantity + item.PainKillerQuantity)));
        Assert.Empty(arena.Battle.Events.Drain());
    }

    // ---- the normal medikit ----

    [Fact]
    public void TheUseLineOpensTheScreenOnTheUnconsciousUnitOnTheUsersTileAndCostsNothingYet()
    {
        var (arena, kit, buddy) = Use();
        Assert.Null(Run(arena, kit));
        Assert.Equal(100, arena.Soldier.TimeUnits);
        var opened = Assert.IsType<MedikitOpened>(Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal((arena.Soldier.Id, kit.Id, buddy.Id), (opened.UnitId, opened.ItemId, opened.TargetUnitId));
        // What the screen shows: the wounds of each body part and the uses the medikit has left.
        var screen = opened.Screen!;
        Assert.Equal((buddy.Id, "GUN", 3, 2, 2), (screen.TargetUnitId, screen.ItemType, screen.HealUses, screen.StimulantUses, screen.PainKillerUses));
        Assert.Equal(buddy.FatalWounds, screen.Wounds);
        Assert.Equal((kit.Id, buddy.Id), arena.Soldier.MedikitScreen);
    }

    [Fact]
    public void AWoundIsHealedOnTheChosenBodyPartForTheTimeUnitsAndAChargeAndTheUserIsTrainedAndCounted()
    {
        // A medikit trains nothing by default (awardExperience); one with an experience mode trains the user for a wound it heals (mode 28: psi strength and skill).
        var (plain, plainKit, plainBuddy) = Use();
        plainBuddy.FatalWounds[BattleUnit.BodyPartRightArm] = 3;
        Run(plain, plainKit);
        var untrained = plain.Soldier.Experience;
        Press(plain, plainKit, BattleMedikitAction.Heal, BattleUnit.BodyPartRightArm);
        Assert.Equal(untrained, plain.Soldier.Experience);

        var (arena, kit, buddy) = Use(item: Kit + "\n    experienceTrainingMode: 28");
        arena.Soldier.SoldierPsiSkill = 50;
        buddy.FatalWounds[BattleUnit.BodyPartRightArm] = 3;
        Run(arena, kit);
        arena.Battle.Events.Drain();
        Assert.Null(Press(arena, kit, BattleMedikitAction.Heal, BattleUnit.BodyPartRightArm));
        Assert.Equal(90, arena.Soldier.TimeUnits);
        Assert.Equal(2, kit.HealQuantity);
        Assert.Equal((2, 35), (buddy.FatalWounds[BattleUnit.BodyPartRightArm], buddy.Health));
        Assert.Equal((1, 1), (arena.Soldier.Experience.PsiStrength, arena.Soldier.Experience.PsiSkill));
        Assert.Equal(1, arena.Soldier.Statistics.WoundsHealed);
        // Still out (35 health against 36 stun): the screen goes on.
        var used = Assert.IsType<MedikitUsed>(Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal(new MedikitUsed(arena.Soldier.Id, kit.Id, buddy.Id, BattleMedikitAction.Heal, BattleUnit.BodyPartRightArm, false, true), used with { Screen = null });
        // The screen's view is the target after the use: one heal less, the wound gone.
        Assert.Equal(2, used.Screen!.HealUses);
        Assert.Equal(buddy.FatalWounds, used.Screen.Wounds);
        Assert.Equal((kit.Id, buddy.Id), arena.Soldier.MedikitScreen);
    }

    // SavedBattleGame::placeUnitNearPosition puts who wakes on a big unit's tile two tiles to the east or south of its position.
    [Fact]
    public void AUnitThatWakesOnABigUsersTileKeepsTheScreen()
    {
        var (arena, kit, buddy) = Use();
        MakeBig(arena);
        arena.Stand(arena.Soldier, 10, 10, 2);
        // The first place, to the north, is taken.
        arena.Stand(arena.Alien, 10, 9, 2);
        buddy.StunLevel = 31;
        buddy.FatalWounds[BattleUnit.BodyPartRightArm] = 3;
        Assert.Null(Run(arena, kit));
        Assert.Null(Press(arena, kit, BattleMedikitAction.Stimulant, 0));
        Assert.Equal((BattleUnitStatus.Standing, new BattlePosition(12, 9, 0)), (buddy.Status, buddy.Position));
        Assert.Null(Press(arena, kit, BattleMedikitAction.Heal, BattleUnit.BodyPartRightArm));
        Assert.Equal((2, 80), (buddy.FatalWounds[BattleUnit.BodyPartRightArm], arena.Soldier.TimeUnits));
    }

    [Fact]
    public void AHealOfABodyPartWithNoWoundChangesNothingAndTrainsNothing()
    {
        var (arena, kit, buddy) = Use(item: Kit + "\n    experienceTrainingMode: 28");
        arena.Soldier.SoldierPsiSkill = 50;
        Run(arena, kit);
        Assert.Null(Press(arena, kit, BattleMedikitAction.Heal, BattleUnit.BodyPartHead));
        Assert.Equal((30, 2, 90), (buddy.Health, kit.HealQuantity, arena.Soldier.TimeUnits));
        Assert.Equal((0, 0), (arena.Soldier.Experience.PsiStrength, arena.Soldier.Experience.PsiSkill));
    }

    [Fact]
    public void AStimulantLowersTheStunRestoresEnergyAndManaAndWakesTheUnitBesideTheUserWithARevivalCountedAndTheScreenKeptForIt()
    {
        var (arena, kit, buddy) = Use();
        buddy.Energy = 10;
        buddy.FatalWounds[BattleUnit.BodyPartTorso] = 1;
        Run(arena, kit);
        arena.Battle.Events.Drain();
        Assert.Null(Press(arena, kit, BattleMedikitAction.Stimulant));
        Assert.Equal((26, 1, 90), (buddy.StunLevel, kit.StimulantQuantity, arena.Soldier.TimeUnits));
        Assert.True(buddy.Energy > 10);
        Assert.Equal(BattleUnitStatus.Standing, buddy.Status);
        Assert.NotEqual(arena.Soldier.Position, buddy.Position);
        Assert.InRange(Math.Abs(buddy.Position!.Value.X - 10) + Math.Abs(buddy.Position.Value.Y - 10), 1, 2);
        Assert.Equal(1, arena.Soldier.Statistics.AppliedStimulant);
        Assert.Equal(1, arena.Soldier.Statistics.RevivedSoldier);
        // A wound is left, so the screen can go on, on the unit beside the user.
        var raised = arena.Battle.Events.Drain();
        Assert.Equal(2, raised.Count);
        var used = Assert.IsType<MedikitUsed>(raised[0]);
        Assert.Equal(new UnitRevived(buddy.Id, buddy.Position.Value, buddy.Direction), raised[1]);
        Assert.True(used.Revived);
        Assert.True(used.CanContinue);
        Assert.Equal((kit.Id, buddy.Id), arena.Soldier.MedikitScreen);
        Assert.Null(Press(arena, kit, BattleMedikitAction.Heal, BattleUnit.BodyPartTorso));
        Assert.Equal(0, buddy.FatalWounds[BattleUnit.BodyPartTorso]);
        Assert.Single(arena.Battle.Events.Drain().OfType<MedikitUsed>());
    }

    [Fact]
    public void AReviveWithNoWoundsLeftEndsTheScreenAndTheCountIsByTheTargetsFaction()
    {
        var (arena, kit, buddy) = Use();
        Run(arena, kit);
        arena.Battle.Events.Drain();
        Assert.Null(Press(arena, kit, BattleMedikitAction.Stimulant));
        var raised = arena.Battle.Events.Drain();
        Assert.Equal([typeof(MedikitUsed), typeof(UnitRevived)], raised.Select(static one => one.GetType()));
        var used = (MedikitUsed)raised[0];
        Assert.Equal((true, false), (used.Revived, used.CanContinue));
        Assert.Null(arena.Soldier.MedikitScreen);
        Assert.Equal((BattleUnitStatus.Standing, 0), (buddy.Status, buddy.TimeUnits));

        // A neutral or hostile unit counts as such.
        foreach (var (faction, read) in new (BattleFaction, Func<BattleUnitStatisticsSnapshot, int>)[]
        {
            (BattleFaction.Neutral, static s => s.RevivedNeutral),
            (BattleFaction.Hostile, static s => s.RevivedHostile),
        })
        {
            var (other, otherKit, lying) = Use(item: Kit + "\n    medikitTargetMatrix: 63\n    medikitTargetImmune: true");
            lying.OriginalFaction = faction;
            Run(other, otherKit);
            Assert.Null(Press(other, otherKit, BattleMedikitAction.Stimulant));
            Assert.Equal(1, read(other.Soldier.Statistics));
        }
    }

    [Fact]
    public void PainkillersRestoreMoraleFromTheLostHealthOnceAndTheMedikitsMoraleThenCountTheUse()
    {
        var (arena, kit, buddy) = Use(lying: false);
        // Not unconscious and on the user's tile: the unit in front, then the user. Put the buddy in front, hurt.
        arena.Stand(buddy, 11, 10, 6);
        arena.See();
        arena.Battle.Events.Drain();
        buddy.Health = 40;
        buddy.StunLevel = 0;
        Assert.Null(Run(arena, kit));
        arena.Battle.Events.Drain();
        // Lost 60 of 100, half of it (the strength 0.5) is 30 morale (50 to 80); the medikit's own 7 follows (moraleChange: no bravery cut) for 87.
        Assert.Null(Press(arena, kit, BattleMedikitAction.PainKiller));
        Assert.Equal((30, 1, 90, 87), (buddy.MoraleRestored, kit.PainKillerQuantity, arena.Soldier.TimeUnits, buddy.Morale));
        Assert.Equal(1, arena.Soldier.Statistics.AppliedPainKill);
        // A second dose restores no more of the lost health's share: only the medikit's own morale.
        Assert.Null(Press(arena, kit, BattleMedikitAction.PainKiller));
        Assert.Equal((30, 94), (buddy.MoraleRestored, buddy.Morale));
        Assert.Equal(2, arena.Soldier.Statistics.AppliedPainKill);
    }

    [Fact]
    public void AStimulantsEnergyIsCappedAtTheStaminaAndItsManaStaysBetweenNoneAndTheMaximum()
    {
        var (arena, kit, buddy) = Use(item: Kit + "\n    manaRecovery: 15");
        buddy.Stats = buddy.Stats with { Stamina = 25, Mana = 40 };
        buddy.Energy = 10;
        buddy.Mana = 30;
        // A wound keeps the screen open once the unit has woken.
        buddy.FatalWounds[BattleUnit.BodyPartTorso] = 1;
        Run(arena, kit);
        Assert.Null(Press(arena, kit, BattleMedikitAction.Stimulant));
        // Energy 10 + 20 is cut to the stamina 25; mana 30 + 15 is cut to the maximum 40.
        Assert.Equal((25, 40), (buddy.Energy, buddy.Mana));
        buddy.Energy = 3;
        buddy.Mana = 0;
        Assert.Null(Press(arena, kit, BattleMedikitAction.Stimulant));
        Assert.Equal((23, 15), (buddy.Energy, buddy.Mana));
    }

    [Fact]
    public void AMedikitScreenClosesWhenTheUserWalksTurnsOrTheTurnChangesSoALaterPressNeedsTheTargetToBeReachableAgain()
    {
        // The unit woke beside the user and (a wound being left) the screen stayed open on it. Each change after that closes the real modal screen: the remembered unit, lying south of
        // the user's tile, is out of reach of the use line's rules and must not be healed.
        foreach (var change in new Action<Arena>[]
        {
            static arena => arena.Battle.SetTile(arena.Soldier, new BattlePosition(11, 10, 0)),
            static arena => arena.Soldier.SetDirection(0),
            static arena => arena.Battle.Turn += 1,
        })
        {
            var (arena, kit, buddy) = Use();
            buddy.FatalWounds[BattleUnit.BodyPartTorso] = 1;
            Run(arena, kit);
            Assert.Null(Press(arena, kit, BattleMedikitAction.Stimulant));
            Assert.Equal(BattleUnitStatus.Standing, buddy.Status);
            Assert.NotNull(arena.Soldier.MedikitScreen);
            arena.Battle.SetTile(buddy, new BattlePosition(10, 11, 0));
            change(arena);
            var refusal = Press(arena, kit, BattleMedikitAction.Heal, BattleUnit.BodyPartTorso);
            Assert.Equal("STR_THERE_IS_NO_ONE_THERE", refusal?.TextKey);
            Assert.Equal((1, 3), (buddy.FatalWounds[BattleUnit.BodyPartTorso], kit.HealQuantity));
        }
        // Left alone, the same screen heals the same unit.
        var (same, sameKit, woken) = Use();
        woken.FatalWounds[BattleUnit.BodyPartTorso] = 1;
        Run(same, sameKit);
        Press(same, sameKit, BattleMedikitAction.Stimulant);
        same.Battle.SetTile(woken, new BattlePosition(10, 11, 0));
        Assert.Null(Press(same, sameKit, BattleMedikitAction.Heal, BattleUnit.BodyPartTorso));
        Assert.Equal(0, woken.FatalWounds[BattleUnit.BodyPartTorso]);
    }

    [Fact]
    public void ASpentConsumableMedikitLeavesTheGameAndAnotherStaysEmpty()
    {
        var (arena, kit, _) = Use(item: Kit + "\n    isConsumable: true");
        kit.HealQuantity = 1;
        kit.StimulantQuantity = 0;
        kit.PainKillerQuantity = 0;
        Run(arena, kit);
        Assert.Contains(kit, arena.Battle.Items);
        Assert.Null(Press(arena, kit, BattleMedikitAction.Heal, BattleUnit.BodyPartTorso));
        Assert.DoesNotContain(kit, arena.Battle.Items);
        var (stays, stayKit, _) = Use();
        stayKit.HealQuantity = 1;
        stayKit.StimulantQuantity = 0;
        stayKit.PainKillerQuantity = 0;
        Run(stays, stayKit);
        Press(stays, stayKit, BattleMedikitAction.Heal, BattleUnit.BodyPartTorso);
        Assert.Contains(stayKit, stays.Battle.Items);
        Assert.Equal(0, stayKit.HealQuantity);
        // And it opens an empty consumable medikit once (it is removed as it opens).
        var (empty, emptyKit, _) = Use(item: Kit + "\n    isConsumable: true");
        emptyKit.HealQuantity = 0;
        emptyKit.StimulantQuantity = 0;
        emptyKit.PainKillerQuantity = 0;
        Assert.Null(Run(empty, emptyKit));
        Assert.DoesNotContain(emptyKit, empty.Battle.Items);
    }

    // ---- the target ----

    [Fact]
    public void ABigUnitOnTheGroundIsNeverATargetAndNeitherIsAUnitThatCannotBleedUnlessTheMedikitAllowsIt()
    {
        // A big alien lying on the user's tile, even where the medikit allows the immune and the hostile.
        var (arena, kit, _) = Use(item: Kit + "\n    medikitTargetImmune: true", big: true, lying: false);
        arena.Alien.Status = BattleUnitStatus.Unconscious;
        arena.Battle.SetTile(arena.Alien, arena.Soldier.Position!.Value);
        Assert.Equal(2, arena.Alien.ArmorSize);
        Assert.Equal("STR_THERE_IS_NO_ONE_THERE", Run(arena, kit)!.TextKey);
        Assert.Equal(100, arena.Soldier.TimeUnits);

        // An alien (no soldier ID) cannot bleed: refused until the medikit allows the immune.
        var (immune, immuneKit, _) = Use(lying: false);
        immune.Alien.Status = BattleUnitStatus.Unconscious;
        immune.Battle.SetTile(immune.Alien, immune.Soldier.Position!.Value);
        Assert.Equal("STR_THERE_IS_NO_ONE_THERE", Run(immune, immuneKit)!.TextKey);
        var (allowed, allowedKit, _) = Use(item: Kit + "\n    medikitTargetImmune: true", lying: false);
        allowed.Alien.Status = BattleUnitStatus.Unconscious;
        allowed.Battle.SetTile(allowed.Alien, allowed.Soldier.Position!.Value);
        Assert.Null(Run(allowed, allowedKit));
        Assert.Equal((allowedKit.Id, allowed.Alien.Id), allowed.Soldier.MedikitScreen);
    }

    [Fact]
    public void EachBitOfTheTargetMatrixAllowsItsFactionAndItsPlaceAndNothingElse()
    {
        // Bit 1/2 an X-COM unit on the ground/standing, 4/8 a neutral, 16/32 a hostile one.
        foreach (var (faction, ground, standing) in new[] { (BattleFaction.Player, 1, 2), (BattleFaction.Neutral, 4, 8), (BattleFaction.Hostile, 16, 32) })
        {
            for (var matrix = 0; matrix < 64; matrix++)
            {
                if (matrix != 0 && matrix != ground && matrix != standing && matrix != (63 & ~ground) && matrix != (63 & ~standing) && matrix != 63) continue;
                var text = $"{Kit}\n    medikitTargetImmune: true\n    medikitTargetMatrix: {matrix}";
                // On the ground.
                var (onGround, groundKit, lying) = Use(item: text);
                lying.OriginalFaction = faction;
                var found = Run(onGround, groundKit) is null;
                Assert.Equal((matrix & ground) != 0, found);
                // Standing in front (the user is not a target here: medikitTargetSelf is off).
                var (inFront, frontKit, stander) = Use(item: text, lying: false);
                stander.OriginalFaction = faction;
                stander.Faction = faction;
                inFront.Stand(stander, 11, 10, 6);
                inFront.See();
                Assert.Equal((matrix & standing) != 0, Run(inFront, frontKit) is null);
            }
        }
    }

    [Fact]
    public void AStandingUnitThatCannotBleedIsNoTargetUnlessTheMedikitAllowsTheImmune()
    {
        // The alien (no soldier ID) stands in front of the user; the matrix allows a hostile unit standing.
        var (arena, kit, _) = Use(item: Kit + "\n    medikitTargetMatrix: 63", lying: false);
        arena.Stand(arena.Alien, 11, 10, 6);
        arena.See();
        AssertRefusedAndUnchanged(arena, () => Run(arena, kit), "battle.attack-refused", "STR_THERE_IS_NO_ONE_THERE");
        var (allowed, allowedKit, _) = Use(item: Kit + "\n    medikitTargetMatrix: 63\n    medikitTargetImmune: true", lying: false);
        allowed.Stand(allowed.Alien, 11, 10, 6);
        allowed.See();
        Assert.Null(Run(allowed, allowedKit));
        Assert.Equal((allowedKit.Id, allowed.Alien.Id), allowed.Soldier.MedikitScreen);
    }

    [Fact]
    public void TheUserIsTheLastTargetOnlyWhenTheMedikitAllowsIt()
    {
        var (arena, kit, buddy) = Use(item: Kit + "\n    medikitTargetSelf: true", lying: false);
        arena.Stand(buddy, 20, 20, 0);
        Assert.Null(Run(arena, kit));
        Assert.Equal((kit.Id, arena.Soldier.Id), arena.Soldier.MedikitScreen);
        var (nobody, noKit, other) = Use(lying: false);
        nobody.Stand(other, 20, 20, 0);
        Assert.Equal("STR_THERE_IS_NO_ONE_THERE", Run(nobody, noKit)!.TextKey);
    }

    [Fact]
    public void AnUnconsciousUnitOnTheTileComesBeforeOneInFrontAndTheUnitInFrontBeforeTheUser()
    {
        var (arena, kit, lying) = Use(item: Kit + "\n    medikitTargetSelf: true");
        var stander = Extra(arena, BattleFaction.Player, 29, 21);
        arena.Stand(stander, 11, 10, 6);
        arena.See();
        Run(arena, kit);
        Assert.Equal((kit.Id, lying.Id), arena.Soldier.MedikitScreen);
        arena.Soldier.MedikitScreen = null;
        arena.Stand(lying, 20, 20, 0);
        lying.Status = BattleUnitStatus.Standing;
        arena.Battle.Events.Drain();
        Run(arena, kit);
        Assert.Equal((kit.Id, stander.Id), arena.Soldier.MedikitScreen);
    }

    // ---- the auto types ----

    [Theory]
    [InlineData(1, BattleMedikitAction.Heal, BattleUnit.BodyPartLeftLeg)]
    [InlineData(2, BattleMedikitAction.Stimulant, BattleUnit.BodyPartTorso)]
    [InlineData(3, BattleMedikitAction.PainKiller, BattleUnit.BodyPartTorso)]
    public void AMedikitOfAHealStimulantOrPainkillerTypeIsUsedAtOnceOnTheFirstWoundedPartOrTheTorso(int type, BattleMedikitAction action, int part)
    {
        var (arena, kit, buddy) = Use(item: Kit + "\n    medikitType: " + type);
        buddy.FatalWounds[BattleUnit.BodyPartLeftLeg] = 2;
        Assert.Null(Run(arena, kit));
        Assert.Equal(90, arena.Soldier.TimeUnits);
        var raised = arena.Battle.Events.Drain();
        var used = Assert.IsType<MedikitUsed>(raised[0]);
        // (The stimulant wakes the unit.)
        Assert.Equal(action == BattleMedikitAction.Stimulant ? [typeof(UnitRevived)] : [], raised.Skip(1).Select(static one => one.GetType()));
        Assert.Equal((action, part), (used.Action, used.BodyPart));
        Assert.Equal((2, 3, 2, 2), action switch
        {
            BattleMedikitAction.Heal => (kit.HealQuantity + 0, 3, 2, 2),
            BattleMedikitAction.Stimulant => (2, 3, kit.StimulantQuantity + 1, 2),
            _ => (2, 3, 2, kit.PainKillerQuantity + 1),
        });
        // No medikit screen for them, and no statistics (only the normal type counts).
        Assert.Null(arena.Soldier.MedikitScreen);
        Assert.Equal((0, 0, 0), (arena.Soldier.Statistics.WoundsHealed, arena.Soldier.Statistics.AppliedStimulant, arena.Soldier.Statistics.AppliedPainKill));
    }

    [Fact]
    public void AnAutoMedikitWithNoChargesLeftIsRefusedBeforeAnyChange()
    {
        var (arena, kit, buddy) = Use(item: Kit + "\n    medikitType: 2");
        kit.StimulantQuantity = 0;
        var revision = arena.Battle.Revision;
        AssertRefusedAndUnchanged(arena, () => Run(arena, kit), "battle.attack-refused", "STR_NO_USES_LEFT");
        Assert.Equal((revision, 100, BattleUnitStatus.Unconscious), (arena.Battle.Revision, arena.Soldier.TimeUnits, buddy.Status));
    }

    [Fact]
    public void AMedikitOfATypeThatIsNoneOfTheFourSaysNoUsesLeftAndSpendsNothing()
    {
        var (arena, kit, _) = Use(item: Kit + "\n    medikitType: 7");
        AssertRefusedAndUnchanged(arena, () => Run(arena, kit), "battle.attack-refused", "STR_NO_USES_LEFT");
    }

    // ---- refusals that change nothing ----

    [Fact]
    public void ARefusalChangesNothingAndIsNamed()
    {
        // Each case: the rules, a change, the press (a medikit button with its body part), the refusal code and its text, and the time units left.
        (string Rules, Action<Arena, BattleUnit> Change, BattleMedikitAction Action, int Part, string Code, string Text, int Time)[] cases =
        [
            (Kit, static (arena, _) => arena.Soldier.TimeUnits = 5, BattleMedikitAction.Heal, 1, "battle.attack-refused", "STR_NOT_ENOUGH_TIME_UNITS", 5),
            (Kit.Replace("costUse: {time: 10}", "costUse: {time: 0}", StringComparison.Ordinal), static (_, _) => { }, BattleMedikitAction.Heal, 1, "battle.attack-action-not-offered", "", 100),
            (Kit, static (_, _) => { }, (BattleMedikitAction)9, 1, "battle.medikit-action-unknown", "", 100),
            (Kit + "\n    medikitType: 1", static (_, _) => { }, BattleMedikitAction.Heal, 1, "battle.medikit-not-open", "", 100),
            (Kit, static (_, _) => { }, BattleMedikitAction.Heal, -1, "battle.medikit-body-part-unknown", "", 100),
            (Kit, static (_, _) => { }, BattleMedikitAction.Heal, 6, "battle.medikit-body-part-unknown", "", 100),
            (Kit, static (arena, buddy) => arena.Battle.SetTile(buddy, new BattlePosition(20, 20, 0)), BattleMedikitAction.Heal, 1, "battle.attack-refused", "STR_THERE_IS_NO_ONE_THERE", 100),
            (Kit + "\n    psiRequired: true", static (arena, _) => arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = 0 }, BattleMedikitAction.Heal, 1, "battle.attack-action-not-offered", "", 100),
        ];
        foreach (var (rules, change, action, part, code, text, time) in cases)
        {
            var (arena, kit, buddy) = Use(item: rules);
            change(arena, buddy);
            var revision = arena.Battle.Revision;
            var refusal = Press(arena, kit, action, part);
            Assert.True(refusal is not null, $"{code} {text}");
            Assert.Equal((code, text), (refusal.Code, refusal.TextKey ?? ""));
            Assert.Equal((revision, time, 3), (arena.Battle.Revision, arena.Soldier.TimeUnits, kit.HealQuantity));
            Assert.Empty(arena.Battle.Events.Drain());
        }
    }

    [Fact]
    public void ANoChargesRefusalNamesTheUsesAndAnItemThatIsNoMedikitIsNoMedikitScreen()
    {
        var (arena, kit, _) = Use();
        kit.HealQuantity = 0;
        var revision = arena.Battle.Revision;
        AssertRefusedAndUnchanged(arena, () => Press(arena, kit, BattleMedikitAction.Heal), "battle.attack-refused", "STR_NO_USES_LEFT");
        Assert.Equal(revision, arena.Battle.Revision);
        var (scanner, scannerItem, _) = Use(item: Scanner);
        AssertRefusedAndUnchanged(scanner, () => Press(scanner, scannerItem, BattleMedikitAction.Heal), "battle.medikit-not-open");
        AssertRefusedAndUnchanged(arena, () => arena.Battle.MedikitAction(BattleResearchGate.Everything, arena.Soldier.Id, 9999, BattleMedikitAction.Heal, 1), "battle.attack-weapon-unavailable");
    }

    [Fact]
    public void AMedikitScreenOfAnotherItemOrAUnitFarAwayNoLongerApplies()
    {
        var (arena, kit, buddy) = Use();
        Run(arena, kit);
        arena.Battle.SetTile(buddy, new BattlePosition(20, 20, 0));
        // The screen's unit is out of reach: the use line's rules choose again, and nobody is there.
        Assert.Equal("STR_THERE_IS_NO_ONE_THERE", Press(arena, kit, BattleMedikitAction.Heal)!.TextKey);
    }

    // ---- the healUnit hook ----

    private sealed class HealRecorder : IBattleHooks
    {
        public List<BattleHealing> Seen { get; } = [];

        public Func<BattleHealing, BattleHealing> Change { get; set; } = static healing => healing;

        public BattleHealing HealUnit(BattleState battle, in BattleAttack attack, BattleUnit target, BattleHealing healing)
        {
            Seen.Add(healing);
            return Change(healing);
        }
    }

    [Fact]
    public void TheHealUnitHookGetsTheMedikitsValuesAndItsChangedValuesAreWhatTheUseAppliesAndReports()
    {
        var (arena, kit, buddy) = Use();
        buddy.FatalWounds[BattleUnit.BodyPartHead] = 4;
        buddy.Energy = 0;
        var hook = new HealRecorder();
        arena.Battle.Hooks = hook;
        Run(arena, kit);
        Press(arena, kit, BattleMedikitAction.Heal, BattleUnit.BodyPartHead);
        Assert.Equal(new BattleHealing(1, BattleUnit.BodyPartHead, 1, 5, 20, 10, 0, 7, 50), Assert.Single(hook.Seen));
        Assert.Equal((3, 35), (buddy.FatalWounds[BattleUnit.BodyPartHead], buddy.Health));

        // The script turns a heal into a stimulant of other values on another part: only what it left is applied, and the charge of the medikit's own action was still spent.
        arena.Battle.Events.Drain();
        hook.Change = static healing => healing with { Action = 2, BodyPart = 3, EnergyRecovery = 33, StunRecovery = 1 };
        Press(arena, kit, BattleMedikitAction.Heal, BattleUnit.BodyPartHead);
        Assert.Equal((1, 35, 3), (kit.HealQuantity, buddy.Health, buddy.FatalWounds[BattleUnit.BodyPartHead]));
        Assert.Equal((33, 35), (buddy.Energy, buddy.StunLevel));
        var used = Assert.IsType<MedikitUsed>(Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal((BattleMedikitAction.Stimulant, 3), (used.Action, used.BodyPart));
        Assert.Equal(1, arena.Soldier.Statistics.AppliedStimulant);
        Assert.Equal(1, arena.Soldier.Statistics.WoundsHealed);
    }

    // ---- the healUnit script (Phase 7 branch 8 S7) ----

    private static string HealScript(string body) => "    scripts:\n      healUnit: |\n        " + body + "\n";

    private static string HealEvent(string body, int offset = 1) =>
        "extended:\n  scripts:\n    healUnit:\n      - new: global-healUnit\n        offset: " + offset + "\n        code: |\n          " + body + "\n";

    private const string HealReturn = " return medikit_action_type body_part wound_recovery health_recovery energy_recovery stun_recovery mana_recovery morale_recovery painkiller_recovery;";

    /// <summary>The kit's heal on the head of a buddy with four wounds and thirty health, stun 36 and no energy, run with the armor's script (and a global event).</summary>
    private static (Arena Arena, BattleUnit Buddy, BattleItem Kit) Healed(string script = "", string global = "", BattleMedikitAction action = BattleMedikitAction.Heal, string item = Kit)
    {
        var (arena, kit, buddy) = Use(item, soldierExtra: script.Length == 0 ? "" : HealScript(script), global: global);
        buddy.FatalWounds[BattleUnit.BodyPartHead] = 4;
        buddy.Energy = 0;
        buddy.Stats = buddy.Stats with { Mana = 50 };
        buddy.Mana = 10;
        arena.Battle.Turn = 9;
        arena.Battle.Random = new ScriptedDraws(0);
        Run(arena, kit);
        Press(arena, kit, action, BattleUnit.BodyPartHead);
        return (arena, buddy, kit);
    }

    [Fact]
    public void ABattleWithAHealScriptRunsItAndAScriptThatChangesNothingHealsAsTheKitDoes()
    {
        Assert.IsType<DefaultBattleHooks>(Use().Arena.Battle.Hooks);
        var plain = Healed();
        var echoed = Healed(HealReturn.Trim());
        Assert.IsType<BattleScriptHooks>(echoed.Arena.Battle.Hooks);
        Assert.Equal((3, 35, 0, 36), (plain.Buddy.FatalWounds[BattleUnit.BodyPartHead], plain.Buddy.Health, plain.Buddy.Energy, plain.Buddy.StunLevel));
        Assert.Equal((plain.Buddy.FatalWounds[BattleUnit.BodyPartHead], plain.Buddy.Health, plain.Buddy.Energy, plain.Buddy.StunLevel, plain.Buddy.Morale, plain.Kit.HealQuantity),
            (echoed.Buddy.FatalWounds[BattleUnit.BodyPartHead], echoed.Buddy.Health, echoed.Buddy.Energy, echoed.Buddy.StunLevel, echoed.Buddy.Morale, echoed.Kit.HealQuantity));
    }

    [Fact]
    public void TheHealScriptReadsEveryInputOfItsParserAndTheKitsOwnValues()
    {
        // health_recovery is set from each input, so the buddy's health (30) shows what the script read.
        foreach (var (statement, expected) in new (string, int)[]
        {
            ("set health_recovery medikit_action_type;", (int)BattleMedikitAction.Heal),
            ("set health_recovery body_part;", BattleUnit.BodyPartHead),
            ("set health_recovery wound_recovery;", 1),
            ("set health_recovery energy_recovery;", 20),
            ("set health_recovery stun_recovery;", 10),
            ("set health_recovery mana_recovery;", 6),
            ("set health_recovery morale_recovery;", 7),
            ("set health_recovery painkiller_recovery;", 50),
            ("set health_recovery battle_action;", (int)BattleActionType.Use),
            ("battle_game.getTurn health_recovery;", 9),
            ("var ptr RuleItem r; rules.getRuleItem r \"GUN\"; if neq r null; set health_recovery 62; end;", 62),
        })
        {
            var healed = Healed(statement + HealReturn, item: Kit + "\n    manaRecovery: 6");
            Assert.Equal(30 + expected, healed.Buddy.Health);
        }
        foreach (var (statement, id) in new (string, Func<Arena, BattleUnit, BattleItem, int>)[]
        {
            ("actor.getId health_recovery; mod health_recovery 50;", (a, _, _) => a.Soldier.Id % 50),
            ("target.getId health_recovery; mod health_recovery 50;", (_, b, _) => b.Id % 50),
            ("item.getId health_recovery; mod health_recovery 50;", (_, _, k) => k.Id % 50),
        })
        {
            var healed = Healed(statement + HealReturn);
            Assert.Equal(30 + id(healed.Arena, healed.Buddy, healed.Kit), healed.Buddy.Health);
        }
    }

    [Fact]
    public void TheHealScriptsOutputsChangeTheActionThePartAndWhatTheUseGives()
    {
        // A heal turned into a stimulant of other values on another part: only what the script left is applied, and the heal's charge was still spent.
        var stimulant = Healed("set medikit_action_type 2; set body_part 3; set energy_recovery 33; set stun_recovery 1;" + HealReturn);
        Assert.Equal((4, 30, 33, 35, 2), (stimulant.Buddy.FatalWounds[BattleUnit.BodyPartHead], stimulant.Buddy.Health, stimulant.Buddy.Energy, stimulant.Buddy.StunLevel, stimulant.Kit.HealQuantity));
        var used = stimulant.Arena.Battle.Events.Drain().OfType<MedikitUsed>().Single();
        Assert.Equal((BattleMedikitAction.Stimulant, BattleUnit.BodyPartLeftArm), (used.Action, used.BodyPart));
        // The wounds, the health and the morale (a painkiller's) each by the script's value.
        var wounds = Healed("set wound_recovery 3; set health_recovery 20;" + HealReturn);
        Assert.Equal((1, 50), (wounds.Buddy.FatalWounds[BattleUnit.BodyPartHead], wounds.Buddy.Health));
        var painkiller = Healed("set medikit_action_type 4; set morale_recovery 20;" + HealReturn);
        var kept = Healed("set medikit_action_type 4; set morale_recovery 0;" + HealReturn);
        Assert.Equal((30, 30), (painkiller.Buddy.Health, kept.Buddy.Health));
        Assert.True(painkiller.Buddy.Morale > kept.Buddy.Morale);
        // A stimulant's mana by the script's value (the kit's own is 6 of the unit's 10 to 50), and a painkiller's share of the lost health by the script's strength.
        const string Mana = "\n    manaRecovery: 6";
        Assert.Equal(16, Healed("set medikit_action_type 2;" + HealReturn, item: Kit + Mana).Buddy.Mana);
        Assert.Equal(19, Healed("set medikit_action_type 2; set mana_recovery 9;" + HealReturn, item: Kit + Mana).Buddy.Mana);
        Assert.Equal(10, Healed("set medikit_action_type 2; set mana_recovery 0;" + HealReturn, item: Kit + Mana).Buddy.Mana);
        var weak = Healed("set medikit_action_type 4; set morale_recovery 0; set painkiller_recovery 0;" + HealReturn);
        var strong = Healed("set medikit_action_type 4; set morale_recovery 0; set painkiller_recovery 100;" + HealReturn);
        Assert.True(strong.Buddy.Morale > weak.Buddy.Morale);
    }

    [Fact]
    public void AGlobalHealEventRunsAroundTheArmorsScriptOrAloneWhenTheArmorHasNone()
    {
        // An event of a positive offset runs after the armor's script, one of a negative offset before it; with no script of the armor's the identity runs between them.
        Assert.Equal(30 + (5 + 10) * 2, Healed("add health_recovery 10;" + HealReturn, HealEvent("mul health_recovery 2;" + HealReturn)).Buddy.Health);
        Assert.Equal(30 + 5 * 2 + 10, Healed("add health_recovery 10;" + HealReturn, HealEvent("mul health_recovery 2;" + HealReturn, offset: -1)).Buddy.Health);
        var alone = Healed(global: HealEvent("add health_recovery 10;" + HealReturn));
        Assert.IsType<BattleScriptHooks>(alone.Arena.Battle.Hooks);
        Assert.Equal(30 + 5 + 10, alone.Buddy.Health);
    }

    [Fact]
    public void TheHealOfAUnitOnItselfThatTheAisHealCallsRunsTheHealScriptToo()
    {
        var (arena, kit, _) = Use(soldierExtra: HealScript("add health_recovery 10;" + HealReturn));
        Assert.IsType<BattleScriptHooks>(arena.Battle.Hooks);
        arena.Soldier.FatalWounds[BattleUnit.BodyPartHead] = 2;
        arena.Soldier.Health = 50;
        var medikit = arena.Battle.MedikitUse(arena.Soldier, kit, arena.Soldier, BattleMedikitAction.Heal, BattleUnit.BodyPartHead, out var healing);
        Assert.Equal((15, 1, true), (healing.HealthRecovery, healing.WoundRecovery, medikit));
        Assert.Equal(65, arena.Soldier.Health);
    }

    [Fact]
    public void AScriptedBattleSavedAndLoadedHealsLikeTheNeverSavedBattle()
    {
        var (control, kit, _) = Use(soldierExtra: HealScript("add health_recovery 10; add wound_recovery 1;" + HealReturn), buddyIsSoldier: false);
        control.Soldier.FatalWounds[BattleUnit.BodyPartHead] = 3;
        control.Soldier.Health = 50;
        var restored = CampaignState.Restore(control.Campaign.Capture(), control.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), BattleScenario.TerrainFiles(BattleScenario.Terrain));
        var loaded = BattleScenario.Battle(restored);
        Assert.IsType<BattleScriptHooks>(loaded.Hooks);
        var reloaded = control with { Campaign = restored, Battle = loaded, Soldier = loaded.Units.Single(unit => unit.Id == control.Soldier.Id) };
        static (int Health, int Wounds, int Uses) Heal(Arena arena, int kitId)
        {
            var item = arena.Battle.Items.Single(held => held.Id == kitId);
            arena.Battle.MedikitUse(arena.Soldier, item, arena.Soldier, BattleMedikitAction.Heal, BattleUnit.BodyPartHead, out _);
            return (arena.Soldier.Health, arena.Soldier.FatalWounds[BattleUnit.BodyPartHead], item.HealQuantity);
        }

        var expected = Heal(control, kit.Id);
        Assert.Equal((65, 1, 2), expected);
        Assert.Equal(expected, Heal(reloaded, kit.Id));
    }

    // ---- the scanner ----

    [Fact]
    public void TheScannerPaysThenListsTheBlipsOfUnitsThatMovedWithAFrameOfAFifthOfTheirMotionAndTheUserFacing()
    {
        var (arena, scanner, buddy) = Use(item: Scanner, lying: false);
        arena.Stand(buddy, 5, 10, 0);
        buddy.MotionPoints = 12;
        arena.Alien.MotionPoints = 40;
        var far = Extra(arena, BattleFaction.Neutral, 29, 22);
        far.MotionPoints = 10;
        arena.Stand(far, 25, 10, 0);
        arena.Soldier.MotionPoints = 0;
        Assert.Null(Run(arena, scanner));
        Assert.Equal(92, arena.Soldier.TimeUnits);
        // (The pass after the screen knocks out a unit this arena set up with more stun than health, as any use of an item does; the scan is the one ItemScanned.)
        var scanned = Assert.Single(arena.Battle.Events.Drain().OfType<ItemScanned>());
        Assert.Equal((arena.Soldier.Id, scanner.Id, 2), (scanned.UnitId, scanned.ItemId, scanned.Direction));
        // Within nine tiles of (10, 10): the buddy west (12 / 5 = 2) and the alien east (40 / 5 capped at 5); the unit at 25 is beyond the reach and the user has not moved.
        Assert.Equal([new BattleScanBlip(new BattlePosition(5, 10, 0), 2), new BattleScanBlip(new BattlePosition(15, 10, 0), 5)], scanned.Blips.OrderBy(static blip => blip.Position.X));
        // Whom the scanner showed has a mark for this turn (setScannedTurn), and no one else.
        Assert.Equal((arena.Battle.Turn, arena.Battle.Turn, -1, -1), (buddy.ScannedTurn, arena.Alien.ScannedTurn, far.ScannedTurn, arena.Soldier.ScannedTurn));
    }

    [Fact]
    public void AScannerUseAndAMedikitScreenWithNoUseRunTheGameStateUpdateOfAScriptSoAPendingRevivalComes()
    {
        // BattlescapeGame::handleNonTargetAction's BA_USE branch: updateGameStateAfterScript once the screen closes (revive, casualties, infection).
        foreach (var (item, lying) in new[] { (Scanner, false), (Kit, true) })
        {
            var (arena, use, _) = Use(item: item, lying: lying);
            var sleeper = Extra(arena, BattleFaction.Neutral, 29, 22);
            arena.Stand(sleeper, 20, 14, 0);
            sleeper.Status = BattleUnitStatus.Unconscious;
            sleeper.StunLevel = 0;
            Assert.Null(Run(arena, use));
            Assert.NotEqual(BattleUnitStatus.Unconscious, sleeper.Status);
        }
        // Nothing pending, nothing changes: the scanner raises its one event.
        var (quiet, scanner, calm) = Use(item: Scanner, lying: false);
        calm.StunLevel = 0;
        Assert.Null(Run(quiet, scanner));
        Assert.IsType<ItemScanned>(Assert.Single(quiet.Battle.Events.Drain()));
    }

    [Fact]
    public void TheScannerSweepsEveryLevelOfTheMapAndNotOnlyTheUsersAndAUnitWithoutMotionIsNoBlip()
    {
        var (arena, scanner, _) = Use(item: Scanner, lying: false);
        var upstairs = Extra(arena, BattleFaction.Neutral, 29, 22);
        arena.Battle.SetTile(upstairs, new BattlePosition(12, 8, 1));
        upstairs.MotionPoints = 20;
        arena.Alien.MotionPoints = 0;
        arena.Soldier.MotionPoints = 0;
        // A crafted negative motion has a negative frame, which the reference skips.
        var negative = Extra(arena, BattleFaction.Neutral, 29, 23);
        arena.Stand(negative, 9, 9, 0);
        negative.MotionPoints = -10;
        Assert.Null(Run(arena, scanner));
        // (The pass after the screen knocks out a unit this arena set up with more stun than health, as any use of an item does; the scan is the one ItemScanned.)
        var scanned = Assert.Single(arena.Battle.Events.Drain().OfType<ItemScanned>());
        Assert.Equal([new BattleScanBlip(new BattlePosition(12, 8, 1), 4)], scanned.Blips);
        Assert.Equal((arena.Battle.Turn, -1), (upstairs.ScannedTurn, negative.ScannedTurn));
    }

    [Fact]
    public void ABigUnitShowsOnEachTileItCovers()
    {
        var (arena, scanner, _) = Use(item: Scanner, big: true);
        arena.Alien.MotionPoints = 10;
        Assert.Equal(2, arena.Alien.ArmorSize);
        Assert.Null(Run(arena, scanner));
        // (The pass after the screen knocks out a unit this arena set up with more stun than health, as any use of an item does; the scan is the one ItemScanned.)
        var scanned = Assert.Single(arena.Battle.Events.Drain().OfType<ItemScanned>());
        var blips = scanned.Blips.Where(static blip => blip.Frame == 2).Select(static blip => (blip.Position.X, blip.Position.Y)).OrderBy(static tile => tile).ToArray();
        Assert.Equal([(15, 10), (15, 11), (16, 10), (16, 11)], blips);
    }

    [Fact]
    public void AScannerWithTooFewTimeUnitsOrNoCostIsRefusedBeforeAnyChange()
    {
        var (arena, scanner, _) = Use(item: Scanner);
        arena.Soldier.TimeUnits = 7;
        var revision = arena.Battle.Revision;
        AssertRefusedAndUnchanged(arena, () => Run(arena, scanner), "battle.attack-refused", "STR_NOT_ENOUGH_TIME_UNITS");
        Assert.Equal((revision, 7), (arena.Battle.Revision, arena.Soldier.TimeUnits));
        var (free, freeScanner, _) = Use(item: Scanner.Replace("costUse: {time: 8}", "costUse: {time: 0}", StringComparison.Ordinal));
        AssertRefusedAndUnchanged(free, () => Run(free, freeScanner), "battle.attack-action-not-offered");
    }

    // ---- the mind probe ----

    [Fact]
    public void TheMindProbePaysAndTellsThePageOfTheSpottedUnitOfAnotherFaction()
    {
        var (arena, probe, _) = Use(item: Probe, unitExtra: "    race: RACE_TEST\n");
        arena.Alien.Morale = 61;
        arena.Alien.Stats = arena.Alien.Stats with { Firing = 33, Reactions = 44, PsiSkill = 5 };
        arena.Alien.FatalWounds[BattleUnit.BodyPartHead] = 2;
        Assert.Null(Run(arena, probe, arena.Alien.Position!.Value));
        Assert.Equal(88, arena.Soldier.TimeUnits);
        var probed = Assert.IsType<MindProbed>(Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal((arena.Soldier.Id, probe.Id, arena.Alien.Id), (probed.UnitId, probed.ItemId, probed.TargetUnitId));
        var page = probed.Probe;
        Assert.Equal((arena.Alien.Id, 61, 33, 44, 5, 2), (page.UnitId, page.Morale, page.Firing, page.Reactions, page.PsiSkill, page.FatalWounds));
        Assert.Equal((arena.Alien.Health, arena.Alien.Stats.Health, arena.Alien.Energy, arena.Alien.TimeUnits), (page.Health, page.MaxHealth, page.Energy, page.TimeUnits));
        Assert.Equal(arena.Alien.CurrentArmor.Take(BattleUnit.SideUnder + 1), page.Armor);
        Assert.Equal(arena.Alien.MaxArmor.Take(BattleUnit.SideUnder + 1), page.MaxArmor);
        // Its name is a string of the mod, with its rank in it.
        Assert.Equal((new("", "RACE_TEST"), ""), (page.Name, page.Rank));
    }

    [Fact]
    public void TheMindProbeNeedsAnotherFactionsSpottedUnitInSightOnTheTileAndTheTimeUnits()
    {
        var target = new BattlePosition(15, 10, 0);
        (string Rules, Action<Arena> Change, BattlePosition At, string Code, string Text)[] cases =
        [
            (Probe, static _ => { }, new BattlePosition(20, 20, 0), "battle.mind-probe-target-not-allowed", ""),
            (Probe, static _ => { }, new BattlePosition(10, 10, 0), "battle.mind-probe-target-not-allowed", ""),
            (Probe, static arena => arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, false), target, "battle.mind-probe-target-not-allowed", ""),
            (Probe, static arena => arena.Alien.Status = BattleUnitStatus.Dead, target, "battle.mind-probe-target-not-allowed", ""),
            (Probe, static _ => { }, new BattlePosition(-1, 10, 0), "battle.attack-target-outside", ""),
            (Probe + "\n    LOSRequired: true", static arena => arena.Soldier.RemoveFromVisibleUnits(arena.Alien.Id), target, "battle.attack-refused", "STR_LINE_OF_SIGHT_REQUIRED"),
            (Probe, static arena => arena.Soldier.TimeUnits = 11, target, "battle.attack-refused", "STR_NOT_ENOUGH_TIME_UNITS"),
        ];
        foreach (var (rules, change, at, code, text) in cases)
        {
            var (arena, probe, _) = Use(item: rules);
            change(arena);
            var time = arena.Soldier.TimeUnits;
            var revision = arena.Battle.Revision;
            var refusal = Run(arena, probe, at);
            Assert.True(refusal is not null, $"{code} {text}");
            Assert.Equal(code, refusal.Code);
            Assert.Equal(text, refusal.TextKey ?? "");
            Assert.Equal((revision, time), (arena.Battle.Revision, arena.Soldier.TimeUnits));
            Assert.Empty(arena.Battle.Events.Drain());
        }
        // A probe that needs no line of sight works from out of sight.
        var (open, openProbe, _) = Use(item: Probe);
        open.Soldier.RemoveFromVisibleUnits(open.Alien.Id);
        Assert.Null(Run(open, openProbe, target));
    }

    [Fact]
    public void TheLineOfSightIsNotAskedOfAPlayersUnitProbingAUnitThatIsNoHostileOneButIsOfAHostileOne()
    {
        var (arena, probe, _) = Use(item: Probe + "\n    LOSRequired: true");
        var neutral = Extra(arena, BattleFaction.Neutral, 29, 22);
        arena.Stand(neutral, 12, 10, 6);
        arena.Battle.SetSpotted(neutral, BattleFaction.Player, true);
        arena.Soldier.RemoveFromVisibleUnits(neutral.Id);
        arena.Soldier.RemoveFromVisibleUnits(arena.Alien.Id);
        arena.Battle.Events.Drain();
        // The neutral unit out of sight is probed; the hostile one out of sight is refused.
        AssertRefusedAndUnchanged(arena, () => Run(arena, probe, arena.Alien.Position!.Value), "battle.attack-refused", "STR_LINE_OF_SIGHT_REQUIRED");
        Assert.Null(Run(arena, probe, neutral.Position!.Value));
        Assert.Equal(neutral.Id, Assert.IsType<MindProbed>(Assert.Single(arena.Battle.Events.Drain())).TargetUnitId);
    }

    // ---- the menu, the command, the events and the rules ----

    [Fact]
    public void TheMenuListsTheUseLineOfEachItemWithItsNameAndTimeUnitsAndAPsiRequiredItemNeedsTheSkill()
    {
        foreach (var (item, name) in new[]
        {
            (Kit + "\n    medikitActionName: STR_HEAL_THEM", "STR_HEAL_THEM"), (Kit, "STR_USE_MEDI_KIT"), (Scanner, "STR_USE_SCANNER"), (Probe, "STR_USE_MIND_PROBE"),
            (Probe + "\n    psiAttackName: STR_PROBE_NAME", "STR_PROBE_NAME"),
        })
        {
            var (arena, held, _) = Use(item: item);
            var menu = arena.Battle.AimMenu(BattleResearchGate.Everything, Player, arena.Soldier.Id, held.Id)!;
            var line = Assert.Single(menu.Items, static entry => entry.Kind == BattleAimKind.Use);
            Assert.Equal((name, 0), (line.Name, line.Accuracy));
            Assert.Equal(item.Contains("battleType: 7", StringComparison.Ordinal) ? 8 : item.Contains("battleType: 8", StringComparison.Ordinal) ? 12 : 10, line.TimeUnits);
        }
        var (gated, gatedKit, _) = Use(item: Probe + "\n    psiRequired: true");
        gated.Soldier.Stats = gated.Soldier.Stats with { PsiSkill = 0 };
        var none = gated.Battle.AimMenu(BattleResearchGate.Everything, Player, gated.Soldier.Id, gatedKit.Id)!;
        Assert.DoesNotContain(none.Items, static entry => entry.Kind == BattleAimKind.Use);
        gated.Soldier.Stats = gated.Soldier.Stats with { PsiSkill = 30 };
        Assert.Contains(gated.Battle.AimMenu(BattleResearchGate.Everything, Player, gated.Soldier.Id, gatedKit.Id)!.Items, static entry => entry.Kind == BattleAimKind.Use);
    }

    [Fact]
    public void TheCommandsRunThroughTheCampaignAndAnItemThatIsNoUseItemIsNotOffered()
    {
        var (arena, kit, buddy) = Use();
        var opened = arena.Campaign.Execute(new Attack(arena.Soldier.Id, kit.Id, BattleAimKind.Use));
        Assert.IsType<MedikitOpened>(Assert.Single(opened.Events));
        var healed = arena.Campaign.Execute(new UseMedikit(arena.Soldier.Id, kit.Id, BattleMedikitAction.Stimulant));
        Assert.Contains(healed.Events, static e => e is MedikitUsed { Revived: true });
        Assert.Equal(BattleUnitStatus.Standing, buddy.Status);
        // A gun's use line is no use line (a psi amp's own goes to the psi attack).
        var (gun, plain, _) = Use(item: GunText + "\n    maxRange: 20");
        AssertRefusedAndUnchanged(gun, () => Run(gun, plain), "battle.attack-action-not-offered");
    }

    [Fact]
    public void TheEventsOfTheUsesAreForTheUsersSideAndAMedikitUseShowsToWhoSeesTheHealer()
    {
        var healer = 4;
        var target = 7;
        foreach (ICampaignEvent own in new ICampaignEvent[] { new MedikitOpened(healer, 1, target), new ItemScanned(healer, 1, 2, []), new MindProbed(healer, 1, target, null!) })
        {
            var (ids, isOwn) = BattleEventAudience.Named(own)!.Value;
            Assert.Equal([healer], ids);
            Assert.True(isOwn, own.GetType().Name);
        }
        var (usedIds, usedOwn) = BattleEventAudience.Named(new MedikitUsed(healer, 1, target, BattleMedikitAction.Heal, 1, false, true))!.Value;
        Assert.Equal([healer, target], usedIds);
        Assert.False(usedOwn);
    }

    [Fact]
    public void TheMedikitFieldsAreReadFromTheRulesAndTheDefaultsAreTheReferences()
    {
        var (arena, _, _) = Use(item: Kit + "\n    medikitType: 3\n    medikitTargetSelf: true\n    medikitTargetImmune: true\n    medikitTargetMatrix: 10\n    isConsumable: true\n    medikitActionName: STR_X");
        var rule = arena.Rules.BattleItem("GUN");
        Assert.Equal(new RuntimeMedikit(3, true, true, 10, 1, 5, 10, 20, 0, 7, 0.5f), rule.Medikit);
        Assert.Equal(("STR_X", true), (rule.MedikitActionName, rule.Consumable));
        Assert.False(rule.Medikit.AllowGround);
        Assert.True(rule.Medikit.AllowStanding);
        var defaults = RuntimeMedikit.Default;
        Assert.Equal((RuntimeMedikit.Normal, false, false, 63, 1f), (defaults.Type, defaults.TargetSelf, defaults.TargetImmune, defaults.TargetMatrix, defaults.PainKillerRecovery));
        Assert.True(defaults.AllowGround && defaults.AllowStanding);
        var plain = arena.Rules.BattleItem("CLIP");
        Assert.Equal(("STR_USE_MEDI_KIT", false), (plain.MedikitActionName, plain.Consumable));
        Assert.Equal(RuntimeMedikit.Default, plain.Medikit);
    }
}
