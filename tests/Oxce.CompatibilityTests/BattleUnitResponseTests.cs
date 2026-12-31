using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>What the host tells a client of a unit's answers (Phase 8 branch 5 S12): <c>BattleUnit::prepareUnitResponseSounds</c>.</summary>
public sealed class BattleUnitResponseTests
{
    private const string On = "enableUnitResponseSounds: true\n";
    private const string Recruits = "soldiers:\n  - type: RECRUIT\n    selectUnitMale: [11, 12]\n    selectUnitFemale: 13\n    startMovingMale: 14\n    selectWeaponMale: 15\n    annoyedMale: 16\n";

    private static IReadOnlyList<int>? Asked(Arena arena, BattleUnit unit, BattleUnitResponse response = BattleUnitResponse.SelectUnit, BattleFaction side = BattleFaction.Player) =>
        arena.Campaign.GetQuery<IBattleViewQuery>()!.QueryUnitResponses(BattleViewer.LocalPlayer with { Faction = side }, unit.Id, response);

    private static Arena Speaking(string global, string unitExtra = "", int gender = 0, string worn = "")
    {
        var arena = Duel(global: global, unitExtra: unitExtra, soldierExtra: worn);
        arena.Soldier.Gender = gender;
        Assert.Equal("RECRUIT", arena.Soldier.UnitType);
        return arena;
    }

    [Fact]
    public void ASoldierHasItsTypesSoundsByItsGender()
    {
        var male = Speaking(On + Recruits);
        Assert.Equal([11, 12], Asked(male, male.Soldier));
        Assert.Equal([14, 15, 16], new[] { BattleUnitResponse.StartMoving, BattleUnitResponse.SelectWeapon, BattleUnitResponse.Annoyed }.SelectMany(response => Asked(male, male.Soldier, response)!));
        var female = Speaking(On + Recruits, gender: 1);
        Assert.Equal([13], Asked(female, female.Soldier));
        Assert.Empty(Asked(female, female.Soldier, BattleUnitResponse.StartMoving)!);
    }

    [Fact]
    public void AnArmorsSoundsTakeThePlaceOfTheSoldiersWhereItHasAny()
    {
        var arena = Speaking(On + Recruits, worn: "    selectUnitMale: 21\n    startMovingFemale: 22\n");
        Assert.Equal([21], Asked(arena, arena.Soldier));
        Assert.Equal([14], Asked(arena, arena.Soldier, BattleUnitResponse.StartMoving));
    }

    /// <summary>The name is the one with the stat string, and a hit in one of the four leaves the others empty.</summary>
    [Fact]
    public void ASoldiersNameTakesThePlaceOfAllOthers()
    {
        const string Named = "unitResponseSounds:\n  - name: {0}\n    selectUnitSound: [31, 32]\n    annoyedSound: []\n";
        var arena = Speaking(On + Recruits + Named.Replace("{0}", "Alex Example", StringComparison.Ordinal));
        Assert.Equal([31, 32], Asked(arena, arena.Soldier));
        Assert.Empty(Asked(arena, arena.Soldier, BattleUnitResponse.StartMoving)!);
        Assert.Empty(Asked(arena, arena.Soldier, BattleUnitResponse.Annoyed)!);

        const string Stats = "statStrings:\n  - {string: k, throwing: [0, ~]}\n";
        var bare = Speaking(On + Recruits + Stats + Named.Replace("{0}", "Alex Example", StringComparison.Ordinal));
        Assert.Equal([11, 12], Asked(bare, bare.Soldier));
        var full = Speaking(On + Recruits + Stats + Named.Replace("{0}", "Alex Example/k", StringComparison.Ordinal));
        Assert.Equal([31, 32], Asked(full, full.Soldier));
    }

    /// <summary>A difference that ADR 0057 names: the reference keeps the lists of the unit's making until a load, here the name and the stat string are those of the question.</summary>
    [Fact]
    public void ANewNameAndNewStatsAreAnsweredWithAtOnce()
    {
        var arena = Speaking(On + Recruits + "statStrings:\n  - {string: k, throwing: [99, ~]}\nunitResponseSounds:\n  - name: Bob\n    selectUnitSound: 31\n  - name: Bob/k\n    selectUnitSound: 32\n");
        Assert.Equal([11, 12], Asked(arena, arena.Soldier));
        var id = arena.Soldier.SoldierId!.Value;
        Assert.True(arena.Campaign.ChangeSoldier(id, static soldier => soldier with { Name = "Bob", Callsign = "" }));
        Assert.Equal([31], Asked(arena, arena.Soldier));
        Assert.True(arena.Campaign.ChangeSoldier(id, static soldier => soldier with { CurrentStats = new Dictionary<string, short>(soldier.CurrentStats) { ["throwing"] = 99 } }));
        Assert.Equal([32], Asked(arena, arena.Soldier));
    }

    [Fact]
    public void AUnitThatIsNoSoldierHasItsRulesSoundsAndTheNameOfNobody()
    {
        const string Unit = "    selectUnitSound: 41\n    annoyedSound: [42, 43]\n";
        var arena = Speaking(On, Unit);
        Assert.Equal([41], Asked(arena, arena.Alien, side: BattleFaction.Hostile));
        Assert.Equal([42, 43], Asked(arena, arena.Alien, BattleUnitResponse.Annoyed, BattleFaction.Hostile));
        arena = Speaking(On + "unitResponseSounds:\n  - name: \"\"\n    selectUnitSound: 44\n", Unit);
        Assert.Equal([44], Asked(arena, arena.Alien, side: BattleFaction.Hostile));
        Assert.Empty(Asked(arena, arena.Alien, BattleUnitResponse.Annoyed, BattleFaction.Hostile)!);
    }

    [Fact]
    public void WithoutTheRulesSwitchNobodyAnswersAndOthersUnitsAreNotTold()
    {
        var silent = Speaking(Recruits);
        Assert.Empty(Asked(silent, silent.Soldier)!);
        var arena = Speaking(On + Recruits, "    selectUnitSound: 41\n");
        Assert.Null(Asked(arena, arena.Alien));
        var query = arena.Campaign.GetQuery<IBattleViewQuery>()!;
        Assert.Null(query.QueryUnitResponses(BattleViewer.LocalPlayer, 9999, BattleUnitResponse.SelectUnit));
        Assert.Throws<ArgumentOutOfRangeException>(() => Asked(arena, arena.Soldier, side: (BattleFaction)9));
        Assert.Throws<ArgumentOutOfRangeException>(() => Asked(arena, arena.Soldier, (BattleUnitResponse)4));
    }
}
