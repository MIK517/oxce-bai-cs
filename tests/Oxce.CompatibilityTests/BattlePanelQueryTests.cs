using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleItemUseTests;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>What the host answers the battle screen's panel (Phase 8 branch 3 S16): the unit's name and look, whom its medikit would treat, and whether the mana has a bar. Asking changes nothing.</summary>
public sealed class BattlePanelQueryTests
{
    private static readonly BattleViewer Player = BattleViewer.LocalPlayer;

    private static IBattleViewQuery Asked(Arena arena) => arena.Campaign.GetQuery<IBattleViewQuery>()!;

    private static void Change(Arena arena, Func<SoldierPersonalState, SoldierPersonalState> change) => Assert.True(arena.Campaign.ChangeSoldier(arena.Soldier.SoldierId!.Value, change));

    [Fact]
    public void ASoldiersNameHasItsStatStringOrIsItsCallsign()
    {
        var arena = Duel(global: "statStrings:\n  - {string: k, throwing: [0, ~]}\n  - {string: \"-\", psiTraining: [~, ~]}\n");
        Change(arena, static soldier => soldier with { Name = "Anna Bohr", Callsign = "", Rank = 3, Look = 2, LookVariant = 5, Gender = 1 });
        var info = Asked(arena).QueryUnitInfo(Player, arena.Soldier.Id)!;
        Assert.Equal(("Anna Bohr/k", ""), (info.Name, info.NameId));
        Assert.Equal((3, true, 2, 5, arena.Campaign.BattleSoldier(arena.Soldier.SoldierId!.Value)!.SoldierType),
            (info.Soldier!.Rank, info.Soldier.Female, info.Soldier.Look, info.Soldier.LookVariant, info.Soldier.SoldierType));
        Assert.Equal(arena.Campaign.BattleSoldier(arena.Soldier.SoldierId!.Value)!.Personal.Armor, info.Soldier.Armor);
        // Of 20 characters the stat string keeps its own.
        Change(arena, static soldier => soldier with { Name = "Anna Bohr of Copenhagen" });
        Assert.Equal("Anna Bohr of Copenh/k", Asked(arena).QueryUnitInfo(Player, arena.Soldier.Id)!.Name);
        // One longer than that leaves the name whole.
        var wordy = Duel(global: "statStrings:\n  - {string: abcdefghijklmnopqrstu, throwing: [0, ~]}\n");
        Change(wordy, static soldier => soldier with { Name = "Anna Bohr of Copenhagen", Callsign = "" });
        Assert.Equal("Anna Bohr of Copenhagen/abcdefghijklmnopqrstu", Asked(wordy).QueryUnitInfo(Player, wordy.Soldier.Id)!.Name);
        Change(arena, static soldier => soldier with { Name = "Anna Bohr" });

        // The battle shows callsigns until the player turns the names on.
        Change(arena, static soldier => soldier with { Callsign = "Comet of the northern sky" });
        Assert.Equal("\"Comet of the norther\"", Asked(arena).QueryUnitInfo(Player, arena.Soldier.Id)!.Name);
        arena.Battle.NameDisplay = true;
        Assert.Equal("Anna Bohr/k", Asked(arena).QueryUnitInfo(Player, arena.Soldier.Id)!.Name);
    }

    [Theory]
    [InlineData(true, false, false, "Anna Bohr/p")]
    [InlineData(false, false, false, "Anna Bohr")]
    [InlineData(true, true, false, "Anna Bohr")]
    [InlineData(true, true, true, "Anna Bohr/p")]
    public void ThePsiStrengthIsNamedByTheOptionOnceTheLaboratoryIsKnown(bool option, bool needsResearch, bool debug, string name)
    {
        var laboratory = needsResearch ? "facilities:\n  - {type: STR_PSI, psiLabs: 1, mapName: XBASE_01, spriteShape: 0, spriteFacility: 0, requires: [STR_PSI_LAB]}\nresearch:\n  - {name: STR_PSI_LAB, cost: 1, points: 1}\n" : "";
        var arena = Duel(global: "statStrings:\n  - {string: p, psiStrength: [0, ~]}\n" + laboratory, adjust: snapshot => snapshot with { DebugMode = debug, Options = snapshot.Options with { PsiStrengthEval = option } });
        Change(arena, static soldier => soldier with
        {
            Name = "Anna Bohr",
            Callsign = "",
            CurrentStats = new Dictionary<string, short>(soldier.CurrentStats) { ["psiSkill"] = 0 },
        });
        Assert.Equal(name, Asked(arena).QueryUnitInfo(Player, arena.Soldier.Id)!.Name);
    }

    [Fact]
    public void ASoldierTypesOwnStatStringsTakeThePlaceOfTheMods()
    {
        var arena = Duel(global: "statStrings:\n  - {string: k, throwing: [0, ~]}\nsoldiers:\n  - type: RECRUIT\n    statStrings:\n      - {string: own}\n");
        Change(arena, static soldier => soldier with { Name = "Anna Bohr", Callsign = "" });
        Assert.Equal("Anna Bohr/own", Asked(arena).QueryUnitInfo(Player, arena.Soldier.Id)!.Name);
    }

    [Fact]
    public void AUnitThatIsNoSoldierIsNamedByItsTypeOrRace()
    {
        var (arena, _, _) = Use();
        var other = Extra(arena, BattleFaction.Player, 25, 25, soldier: false);
        Assert.DoesNotContain("STR_", other.UnitType, StringComparison.Ordinal);
        var info = Asked(arena).QueryUnitInfo(Player, other.Id)!;
        Assert.Equal(("", other.UnitRule?.Race ?? ""), (info.Name, info.NameId));
        Assert.Null(info.Soldier);
        var tank = new BattleUnit(BattleState.MaximumSoldierId + 800, BattleFaction.Player, BattleController.Human(0)) { Stats = other.Stats, ArmorId = other.ArmorId, UnitType = "STR_TANK_CANNON", Health = 10 };
        arena.Battle.AddUnit(tank);
        arena.Battle.SetTile(tank, new BattlePosition(26, 25, 0));
        Assert.Equal("STR_TANK_CANNON", Asked(arena).QueryUnitInfo(Player, tank.Id)!.NameId);
    }

    [Fact]
    public void AMedikitIsAimedAtWhomItWouldTreat()
    {
        var (arena, kit, buddy) = Use();
        var before = (arena.Campaign.Random.State, arena.Battle.Changes);
        Assert.Equal(new BattleMedikitAimView(BattleFaction.Player, true, false), Aim(arena, kit));
        Assert.Equal(before, (arena.Campaign.Random.State, arena.Battle.Changes));
        // Nobody lies there: the user has nobody in front either.
        buddy.SavedPosition = new(20, 20, 0);
        Assert.Null(Aim(arena, kit));
        var facing = arena.Soldier.Position!.Value;
        var standing = Extra(arena, BattleFaction.Neutral, facing.X + 1, facing.Y);
        Assert.Equal(new BattleMedikitAimView(BattleFaction.Neutral, false, false), Aim(arena, kit));
        // The side it was made for counts, not the one that controls it.
        standing.Faction = BattleFaction.Hostile;
        Assert.Equal(BattleFaction.Neutral, Aim(arena, kit)!.Side);

        var (own, ownKit, _) = Use(Kit + "\n    medikitTargetSelf: true", lying: false);
        Assert.Equal(new BattleMedikitAimView(BattleFaction.Player, false, true), Aim(own, ownKit));
    }

    [Fact]
    public void OnlyTheViewersOwnUnitIsAskedForAndOnlyItsMedikit()
    {
        var (arena, kit, buddy) = Use();
        var asked = Asked(arena);
        Assert.Null(asked.QueryMedikitAim(Player, 999_999, kit.Id));
        Assert.Null(asked.QueryMedikitAim(Player, arena.Soldier.Id, 999_999));
        Assert.Null(asked.QueryMedikitAim(Player, arena.Alien.Id, kit.Id));
        Assert.Null(asked.QueryMedikitAim(Player, buddy.Id, kit.Id));
        Assert.Null(asked.QueryMedikitAim(new BattleViewer(BattleFaction.Hostile), arena.Soldier.Id, kit.Id));
        Assert.Throws<ArgumentOutOfRangeException>(() => asked.QueryMedikitAim(new BattleViewer((BattleFaction)7), arena.Soldier.Id, kit.Id));
        // In the backpack it is in no hand.
        kit.Slot = "STR_BACK_PACK";
        Assert.Null(Aim(arena, kit));
        kit.Slot = "STR_LEFT_HAND";
        Assert.NotNull(Aim(arena, kit));
        arena.Soldier.Status = BattleUnitStatus.Unconscious;
        Assert.Null(Aim(arena, kit));

        var (other, scanner, _) = Use(Scanner);
        Assert.Null(Aim(other, scanner));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheMedikitOfTheSpecialButtonIsAimedToo(bool hasIcon)
    {
        var (arena, kit, _) = Use(hasIcon ? Kit + "\n    specialIconSprite: 7" : Kit);
        (kit.Slot, kit.IsSpecialWeapon) = ("", true);
        Assert.Null(Aim(arena, kit));
        arena.Soldier.SpecialWeaponIds.Add(kit.Id);
        Assert.Equal(hasIcon ? new BattleMedikitAimView(BattleFaction.Player, true, false) : null, Aim(arena, kit));
    }

    [Theory]
    [InlineData("mana: {enabled: true, battleUI: true}\n", true)]
    [InlineData("mana: {enabled: true}\n", false)]
    [InlineData("mana: {battleUI: true}\n", false)]
    [InlineData("mana: {enabled: true, battleUI: true, unlockResearch: STR_NOT_DONE}\nresearch:\n  - {name: STR_NOT_DONE, cost: 1, points: 1}\n", false)]
    [InlineData("mana: {enabled: true, battleUI: true, unlockResearch: STR_NOT_DONE}\nresearch:\n  - {name: STR_NOT_DONE, cost: 1, points: 1}\n", true, true)]
    public void TheManaHasABarWhenTheModHasItAndItIsKnown(string rules, bool shown, bool debug = false) =>
        Assert.Equal(shown, Duel(global: rules, adjust: snapshot => snapshot with { DebugMode = debug }).Campaign.GetQuery<IBattleQuery>()!.QueryBattle(Player)!.ManaBar);

    private static BattleMedikitAimView? Aim(Arena arena, BattleItem kit) => Asked(arena).QueryMedikitAim(Player, arena.Soldier.Id, kit.Id);
}
