using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Api;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Runtime;
using Oxce.Scripting.Types;
using Xunit;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleStartTests;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S2: the editable bindings of <c>BattleUnit</c>, <c>BattleItem</c> and <c>Tile</c> (<c>BattleUnit::ScriptRegister</c> with the stat templates of
/// <c>Unit.h</c>, <c>BattleItem::ScriptRegister</c>, <c>Tile::ScriptRegister</c>), each against the reference's clamp at, under and over its limits, and the battle
/// tags of the <c>RuleList</c> type.
/// </summary>
public sealed class BattleScriptWriteBindingTests
{
    private const string Medikit = "- type: AMP\n    battleType: 9\n  - type: MEDI\n    battleType: 6\n    heal: 4\n    painKiller: 3\n    stimulant: 2";

    private const string Tags = "\nextended:\n  tags:\n    BattleUnit: {UNIT_TAG: int, UNIT_LIST: RuleList}\n    BattleItem: {ITEM_TAG: int}\n    GeoscapeGame: {GEO_LIST: RuleList}\n";

    private static Arena Make() => Flat(distance: 5, edit: static rules => Replaced(rules, "- type: AMP\n    battleType: 9", Medikit) + Tags);

    private static readonly ScriptApiCatalog Catalog = ReferenceScriptApiCatalog.Instance;

    /// <summary>Calls an editable binding the way the script VM does: the receiver, then the arguments (a getter's result slot is the first of them).</summary>
    internal static ScriptRuntimeValue[] Call(Arena arena, string name, object? receiver, params object?[] arguments)
    {
        var declaration = Catalog.Bindings.First(binding => binding.Name == name);
        Assert.True(BattleScriptBindings.IsBound(declaration), name);
        Assert.True(BattleScriptBindings.TryGet(name, out var handler), name);
        var values = new ScriptRuntimeValue[declaration.Parameters.Count(static parameter => parameter.Type.Id != ScriptPrimitiveTypes.Separator)];
        values[0] = ScriptRuntimeValue.FromReference(receiver);
        for (var index = 0; index < Math.Min(arguments.Length, values.Length - 1); index++)
            values[1 + index] = arguments[index] is int scalar ? ScriptRuntimeValue.FromScalar(scalar) : ScriptRuntimeValue.FromReference(arguments[index]);
        handler(arena.Battle.ScriptHost ??= new BattleScriptHost(arena.Battle, ScriptTagTable.For(arena.Campaign.Content)), declaration, values);
        return values;
    }

    internal static int Read(Arena arena, string getter, object? receiver, params int[] arguments)
    {
        var declaration = Catalog.Bindings.First(binding => binding.Name == getter);
        var values = new ScriptRuntimeValue[declaration.Parameters.Count(static parameter => parameter.Type.Id != ScriptPrimitiveTypes.Separator)];
        values[0] = ScriptRuntimeValue.FromReference(receiver);
        for (var index = 0; index < arguments.Length; index++) values[2 + index] = ScriptRuntimeValue.FromScalar(arguments[index]);
        Assert.True(BattleScriptBindings.TryGet(getter, out var handler), getter);
        handler(arena.Battle.ScriptHost ??= new BattleScriptHost(arena.Battle, ScriptTagTable.For(arena.Campaign.Content)), declaration, values);
        return values[1].Scalar;
    }

    private static void AssertWrites(Arena arena, BattleUnit unit, string setter, Func<int> read, (int Written, int Expected)[] cases)
    {
        foreach (var (written, expected) in cases)
        {
            Call(arena, setter, unit, written);
            Assert.True(expected == read(), $"{setter} {written}: expected {expected}, got {read()}");
        }
    }

    [Fact]
    public void TheCurrentValuesKeepTheReferencesClampsAtUnderAndOverTheirLimits()
    {
        var arena = Make();
        var unit = arena.Soldier;
        int Max(int stat) => stat;
        var (tu, health, mana, stamina) = (Max(unit.Stats.TimeUnits), Max(unit.Stats.Health), Max(unit.Stats.Mana), Max(unit.Stats.Stamina));
        Assert.True(tu > 2 && health > 2 && mana > 2 && stamina > 2);
        // setBaseStatScript: 0 to the maximum; the overkill form allows four times the maximum below zero.
        AssertWrites(arena, unit, "BattleUnit.setTimeUnits", () => unit.TimeUnits, [(5, 5), (tu, tu), (tu + 1, tu), (-1, 0), (int.MinValue, 0), (int.MaxValue, tu)]);
        AssertWrites(arena, unit, "BattleUnit.setHealth", () => unit.Health, [(5, 5), (health + 1, health), (-1, 0)]);
        AssertWrites(arena, unit, "BattleUnit.setHealthWithOverkill", () => unit.Health, [(-3, -3), (-4 * health, -4 * health), (-4 * health - 1, -4 * health), (health + 9, health)]);
        AssertWrites(arena, unit, "BattleUnit.setMana", () => unit.Mana, [(4, 4), (mana + 1, mana), (-9, 0)]);
        AssertWrites(arena, unit, "BattleUnit.setEnergy", () => unit.Energy, [(6, 6), (stamina + 1, stamina), (-9, 0)]);
        // addBaseStatScript: the addend is limited to 8000 first, then the sum is clamped.
        unit.TimeUnits = 10;
        Call(arena, "BattleUnit.addTimeUnits", unit, 3);
        Assert.Equal(13, unit.TimeUnits);
        Call(arena, "BattleUnit.addTimeUnits", unit, -100000);
        Assert.Equal(0, unit.TimeUnits);
        Call(arena, "BattleUnit.addTimeUnits", unit, int.MaxValue);
        Assert.Equal(tu, unit.TimeUnits);
        unit.Health = 7;
        Call(arena, "BattleUnit.addHealthWithOverkill", unit, -20);
        Assert.Equal(-13, unit.Health);
        Call(arena, "BattleUnit.addHealthWithOverkill", unit, int.MinValue);
        Assert.Equal(-4 * health, unit.Health);
        unit.Health = 7;
        Call(arena, "BattleUnit.addHealth", unit, -20);
        Assert.Equal(0, unit.Health);
        unit.Mana = 1;
        Call(arena, "BattleUnit.addMana", unit, 2);
        Assert.Equal(3, unit.Mana);
        unit.Energy = 1;
        Call(arena, "BattleUnit.addEnergy", unit, 2);
        Assert.Equal(3, unit.Energy);
        // setStunScript: 0 to four times the health maximum; addStun limits the addend to four times 8000.
        AssertWrites(arena, unit, "BattleUnit.setStun", () => unit.StunLevel, [(5, 5), (health * 4, health * 4), (health * 4 + 1, health * 4), (-1, 0)]);
        unit.StunLevel = 1;
        Call(arena, "BattleUnit.addStun", unit, 4);
        Assert.Equal(5, unit.StunLevel);
        Call(arena, "BattleUnit.addStun", unit, int.MaxValue);
        Assert.Equal(health * 4, unit.StunLevel);
        // The morale is 0 to 100.
        AssertWrites(arena, unit, "BattleUnit.setMorale", () => unit.Morale, [(50, 50), (101, 100), (-1, 0)]);
        Call(arena, "BattleUnit.addMorale", unit, 60);
        Assert.Equal(60, unit.Morale);
        Call(arena, "BattleUnit.addMorale", unit, 60);
        Assert.Equal(100, unit.Morale);
        Call(arena, "BattleUnit.addMorale", unit, int.MinValue);
        Assert.Equal(0, unit.Morale);
        Assert.Equal(100, Read(arena, "BattleUnit.getMoraleMax", unit));
        // A null unit answers 0, as BindConst's default does.
        Assert.Equal(0, Read(arena, "BattleUnit.getMoraleMax", null));
    }

    [Fact]
    public void TheFireTheArmorAndTheWoundsKeepTheirLimitsAndAnOutOfRangeSideDoesNothing()
    {
        var arena = Make();
        var unit = arena.Soldier;
        AssertWrites(arena, unit, "BattleUnit.setFire", () => unit.Fire, [(3, 3), (8001, 8000), (-5, 0)]);
        // A unit that burns floors cannot be set on fire.
        unit.Fire = 2;
        foreach (var ability in new[] { 2, 3 })
        {
            unit.SpecialAbilityAfterArmorChange = ability;
            Call(arena, "BattleUnit.setFire", unit, 9);
            Assert.Equal(2, unit.Fire);
        }
        // A unit that burns no floors, or explodes on death, can be set on fire.
        unit.SpecialAbilityAfterArmorChange = 1;
        Call(arena, "BattleUnit.setFire", unit, 4);
        Assert.Equal(4, unit.Fire);
        unit.SpecialAbilityAfterArmorChange = 0;
        Call(arena, "BattleUnit.setFire", unit, 9);
        Assert.Equal(9, unit.Fire);

        // The armor of a side: 0 to the side's maximum; the maximum is 0 to 8000 and pulls the current value down.
        unit.MaxArmor[1] = 50;
        unit.CurrentArmor[1] = 40;
        Call(arena, "BattleUnit.setArmor", unit, 1, 60);
        Assert.Equal(50, unit.CurrentArmor[1]);
        Call(arena, "BattleUnit.setArmor", unit, 1, -7);
        Assert.Equal(0, unit.CurrentArmor[1]);
        Call(arena, "BattleUnit.addArmor", unit, 1, 12);
        Assert.Equal(12, unit.CurrentArmor[1]);
        Call(arena, "BattleUnit.addArmor", unit, 1, int.MaxValue);
        Assert.Equal(50, unit.CurrentArmor[1]);
        Call(arena, "BattleUnit.setArmorMax", unit, 1, 20);
        Assert.Equal((20, 20), (unit.MaxArmor[1], unit.CurrentArmor[1]));
        Call(arena, "BattleUnit.setArmorMax", unit, 1, 9000);
        Assert.Equal(8000, unit.MaxArmor[1]);
        Call(arena, "BattleUnit.setArmorMax", unit, 1, -4);
        Assert.Equal((0, 0), (unit.MaxArmor[1], unit.CurrentArmor[1]));
        // The reference's SIDE_MAX is 9: the diagonal sides 5 to 8 are written and read like the first five.
        foreach (var side in new[] { 5, 8 })
        {
            Call(arena, "BattleUnit.setArmorMax", unit, side, 30);
            Call(arena, "BattleUnit.setArmor", unit, side, 25);
            Call(arena, "BattleUnit.addArmor", unit, side, 10);
            Assert.Equal((30, 30), (unit.MaxArmor[side], unit.CurrentArmor[side]));
            Assert.Equal(30, Read(arena, "BattleUnit.getArmor", unit, side));
            Assert.Equal(30, Read(arena, "BattleUnit.getArmorMax", unit, side));
        }
        // A side out of range is left alone, for the three writers.
        var (currentBefore, maxBefore) = (unit.CurrentArmor.ToArray(), unit.MaxArmor.ToArray());
        foreach (var side in new[] { -1, 9, 12 })
        {
            Call(arena, "BattleUnit.setArmor", unit, side, 9);
            Call(arena, "BattleUnit.addArmor", unit, side, 9);
            Call(arena, "BattleUnit.setArmorMax", unit, side, 9);
        }
        Assert.Equal(currentBefore, unit.CurrentArmor);
        Assert.Equal(maxBefore, unit.MaxArmor);

        // The wounds of a body part: 0 to 8000, six parts.
        Call(arena, "BattleUnit.setFatalwounds", unit, 2, 9);
        Assert.Equal(9, unit.FatalWounds[2]);
        Call(arena, "BattleUnit.setFatalwounds", unit, 2, 9000);
        Assert.Equal(8000, unit.FatalWounds[2]);
        Call(arena, "BattleUnit.setFatalwounds", unit, 2, -1);
        Assert.Equal(0, unit.FatalWounds[2]);
        Call(arena, "BattleUnit.addFatalwounds", unit, 2, 3);
        Call(arena, "BattleUnit.addFatalwounds", unit, 2, 4);
        Assert.Equal(7, unit.FatalWounds[2]);
        Call(arena, "BattleUnit.addFatalwounds", unit, 2, int.MinValue);
        Assert.Equal(0, unit.FatalWounds[2]);
        var wounds = unit.FatalWounds.ToArray();
        foreach (var part in new[] { -1, 6 })
        {
            Call(arena, "BattleUnit.setFatalwounds", unit, part, 5);
            Call(arena, "BattleUnit.addFatalwounds", unit, part, 5);
        }
        Assert.Equal(wounds, unit.FatalWounds);
    }

    [Fact]
    public void TheMaximumStatisticsAreOneToEightThousandAndTheCurrentValuesFollowThemDown()
    {
        var arena = Make();
        var unit = arena.Soldier;
        unit.Stats = unit.Stats with { TimeUnits = 60, Stamina = 70, Health = 40, Mana = 30, Firing = 55, Bravery = 44 };
        (unit.TimeUnits, unit.Energy, unit.Health, unit.Mana) = (60, 70, 40, 30);
        // setMaxAndCurrStatScript: the current value is lowered to the new maximum, never raised.
        Call(arena, "BattleUnit.Stats.setTimeUnits", unit, 50);
        Assert.Equal((50, 50), (unit.Stats.TimeUnits, unit.TimeUnits));
        Call(arena, "BattleUnit.Stats.setTimeUnits", unit, 90);
        Assert.Equal((90, 50), (unit.Stats.TimeUnits, unit.TimeUnits));
        Call(arena, "BattleUnit.Stats.setStamina", unit, 20);
        Assert.Equal((20, 20), (unit.Stats.Stamina, unit.Energy));
        Call(arena, "BattleUnit.Stats.setHealth", unit, 10);
        Assert.Equal((10, 10), (unit.Stats.Health, unit.Health));
        Call(arena, "BattleUnit.Stats.setManaPool", unit, 5);
        Assert.Equal((5, 5), (unit.Stats.Mana, unit.Mana));
        // The limits: 1 to 8000, and the addend limited to 8000 first.
        Call(arena, "BattleUnit.Stats.setHealth", unit, 0);
        Assert.Equal((1, 1), (unit.Stats.Health, unit.Health));
        Call(arena, "BattleUnit.Stats.setHealth", unit, 100000);
        Assert.Equal(8000, unit.Stats.Health);
        Call(arena, "BattleUnit.Stats.addHealth", unit, int.MinValue);
        Assert.Equal((1, 1), (unit.Stats.Health, unit.Health));
        Call(arena, "BattleUnit.Stats.addHealth", unit, 39);
        Assert.Equal(40, unit.Stats.Health);
        Call(arena, "BattleUnit.Stats.addTimeUnits", unit, -30);
        Assert.Equal((60, 50), (unit.Stats.TimeUnits, unit.TimeUnits));
        Call(arena, "BattleUnit.Stats.addStamina", unit, 5);
        Assert.Equal((25, 20), (unit.Stats.Stamina, unit.Energy));
        Call(arena, "BattleUnit.Stats.addManaPool", unit, 5);
        Assert.Equal(10, unit.Stats.Mana);
        // The statistics with no current value.
        foreach (var (name, read) in new (string, Func<BattleUnitStats, int>)[]
                 {
                     ("Firing", static s => s.Firing), ("Bravery", static s => s.Bravery), ("Melee", static s => s.Melee), ("PsiSkill", static s => s.PsiSkill),
                     ("PsiStrength", static s => s.PsiStrength), ("Reactions", static s => s.Reactions), ("Strength", static s => s.Strength), ("Throwing", static s => s.Throwing),
                 })
        {
            Call(arena, "BattleUnit.Stats.set" + name, unit, 33);
            Assert.Equal(33, read(unit.Stats));
            Call(arena, "BattleUnit.Stats.add" + name, unit, 7);
            Assert.Equal(40, read(unit.Stats));
            Call(arena, "BattleUnit.Stats.set" + name, unit, -5);
            Assert.Equal(1, read(unit.Stats));
            Call(arena, "BattleUnit.Stats.set" + name, unit, 8001);
            Assert.Equal(8000, read(unit.Stats));
            Call(arena, "BattleUnit.Stats.add" + name, unit, int.MaxValue);
            Assert.Equal(8000, read(unit.Stats));
        }
    }

    [Fact]
    public void TheMoveCostsTheMovementTypeTheSpottingCountersAndTheFlagsAreWritten()
    {
        var arena = Make();
        var unit = arena.Soldier;
        unit.MoveCosts = new RuntimeArmorMoveCosts((11, 12), (21, 22), (31, 32), (41, 42));
        Call(arena, "BattleUnit.MoveCost.setBaseTimePercent", unit, 111);
        Call(arena, "BattleUnit.MoveCost.setBaseFlyEnergyPercent", unit, 222);
        Call(arena, "BattleUnit.MoveCost.setBaseClimbTimePercent", unit, 333);
        Call(arena, "BattleUnit.MoveCost.setBaseNormalEnergyPercent", unit, -4);
        Assert.Equal(new RuntimeArmorMoveCosts((111, 12), (21, 222), (333, 32), (41, -4)), unit.MoveCosts);
        Call(arena, "BattleUnit.MoveCost.setBaseEnergyPercent", unit, 5);
        Call(arena, "BattleUnit.MoveCost.setBaseFlyTimePercent", unit, 6);
        Call(arena, "BattleUnit.MoveCost.setBaseClimbEnergyPercent", unit, 7);
        Call(arena, "BattleUnit.MoveCost.setBaseNormalTimePercent", unit, 8);
        Assert.Equal(new RuntimeArmorMoveCosts((111, 5), (6, 222), (333, 7), (8, -4)), unit.MoveCosts);

        // setMovmentTypeScript: walk, fly or slide only.
        unit.MovementType = 0;
        Call(arena, "BattleUnit.setMovementType", unit, 2);
        Assert.Equal(2, unit.MovementType);
        Call(arena, "BattleUnit.setMovementType", unit, 3);
        Call(arena, "BattleUnit.setMovementType", unit, -1);
        Assert.Equal(2, unit.MovementType);
        Call(arena, "BattleUnit.setMovementType", unit, 1);
        Assert.Equal(1, unit.MovementType);

        // The hostile faction's counters, 0 to 255 (the ByFaction forms are refused by the compiler, as in the reference).
        var hostile = (int)BattleFaction.Hostile;
        AssertWrites(arena, unit, "BattleUnit.setTurnsSinceSpotted", () => unit.TurnsSinceSpotted[hostile], [(4, 4), (300, 255), (-1, 0)]);
        AssertWrites(arena, unit, "BattleUnit.setTurnsLeftSpottedForSnipers", () => unit.TurnsLeftSpottedForSnipers[hostile], [(4, 4), (300, 255), (-1, 0)]);
        AssertWrites(arena, unit, "BattleUnit.setTurnsSinceStunned", () => unit.TurnsSinceStunned, [(4, 4), (300, 255), (-1, 0)]);

        // makeVisible: the player has spotted the unit (the alien is not yet); disableIndicators is a flag.
        arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, false);
        Call(arena, "BattleUnit.makeVisible", arena.Alien);
        Assert.True(arena.Alien.IsSpottedBy(BattleFaction.Player));
        Assert.False(arena.Alien.DisableIndicators);
        Call(arena, "BattleUnit.disableIndicators", arena.Alien);
        Assert.True(arena.Alien.DisableIndicators);
    }

    [Fact]
    public void TheSpawnUnitIsSetOnlyForAUnitNoBiggerThanTheOneItReplacesAndTheOtherSettersNeedOne()
    {
        var arena = Make();
        var unit = arena.Soldier;
        var civilian = arena.Rules.Units.GetRequiredValue("CIVILIAN");
        var size = arena.Rules.Armors[civilian.Armor!.Value].Value.Size;
        // Without a spawn unit the instant respawn and the faction setters do nothing.
        Call(arena, "BattleUnit.setSpawnUnitInstantRespawn", unit, 1);
        Call(arena, "BattleUnit.setSpawnUnitFaction", unit, (int)BattleFaction.Neutral);
        Assert.Equal((false, (int)BattleFaction.Hostile), (unit.Respawn, unit.SpawnUnitFaction));
        unit.ArmorSize = size;
        Call(arena, "BattleUnit.setSpawnUnit", unit, civilian);
        Assert.Equal(("CIVILIAN", true, (int)BattleFaction.Hostile), (unit.SpawnUnit, unit.Respawn, unit.SpawnUnitFaction));
        Assert.Equal(1, Read(arena, "BattleUnit.getSpawnUnitInstantRespawn", unit));
        Assert.Equal((int)BattleFaction.Hostile, Read(arena, "BattleUnit.getSpawnUnitFaction", unit));
        Assert.Same(civilian, Call(arena, "BattleUnit.getSpawnUnit", unit, 0)[1].Reference);
        Call(arena, "BattleUnit.setSpawnUnitInstantRespawn", unit, 0);
        Call(arena, "BattleUnit.setSpawnUnitFaction", unit, (int)BattleFaction.Neutral);
        Assert.Equal((false, (int)BattleFaction.Neutral), (unit.Respawn, unit.SpawnUnitFaction));
        // A faction outside the three keeps the old one.
        Call(arena, "BattleUnit.setSpawnUnitFaction", unit, 3);
        Call(arena, "BattleUnit.setSpawnUnitFaction", unit, -1);
        Assert.Equal((int)BattleFaction.Neutral, unit.SpawnUnitFaction);
        // Setting the spawn unit again resets the respawn and the faction.
        Call(arena, "BattleUnit.setSpawnUnit", unit, civilian);
        Assert.Equal((true, (int)BattleFaction.Hostile), (unit.Respawn, unit.SpawnUnitFaction));
        // A unit smaller than the one it would replace, a null rule: the spawn unit is cleared.
        unit.ArmorSize = size - 1;
        Call(arena, "BattleUnit.setSpawnUnit", unit, civilian);
        Assert.Equal(("", false, (int)BattleFaction.Hostile), (unit.SpawnUnit, unit.Respawn, unit.SpawnUnitFaction));
        unit.ArmorSize = size;
        Call(arena, "BattleUnit.setSpawnUnit", unit, civilian);
        Call(arena, "BattleUnit.setSpawnUnit", unit, (object?)null);
        Assert.Equal(("", false), (unit.SpawnUnit, unit.Respawn));
        Assert.Null(Call(arena, "BattleUnit.getSpawnUnit", unit, 0)[1].Reference);
        // The visible units' count is the unit's list; a null unit leaves the result as it stands.
        var count = Read(arena, "BattleUnit.getVisibleUnitsCount", arena.Soldier);
        Assert.Equal(arena.Soldier.VisibleUnits.Count, count);
        Assert.True(count > 0);
        var untouched = Call(arena, "BattleUnit.getVisibleUnitsCount", null);
        untouched[1] = ScriptRuntimeValue.FromScalar(77);
        BattleScriptBindings.TryGet("BattleUnit.getVisibleUnitsCount", out var handler);
        handler(arena.Battle.ScriptHost!, Catalog.Bindings.First(static binding => binding.Name == "BattleUnit.getVisibleUnitsCount"), untouched);
        Assert.Equal(77, untouched[1].Scalar);
    }

    [Fact]
    public void AWriteToANullReceiverDoesNothingAndAWriteToAnObjectMarksTheBattleChanged()
    {
        var arena = Make();
        var revision = arena.Battle.Revision;
        foreach (var name in new[] { "BattleUnit.setHealth", "BattleUnit.addStun", "BattleUnit.setMorale", "BattleUnit.Stats.setHealth", "BattleUnit.makeVisible", "BattleUnit.setSpawnUnitFaction" })
            Call(arena, name, null, 5);
        Call(arena, "BattleItem.setFuseTimer", null, 3);
        Call(arena, "Tile.makeDiscovered", null, 7);
        Call(arena, "BattleUnit.setTag", null, 1, 1);
        Assert.Equal(revision, arena.Battle.Revision);
        Call(arena, "BattleUnit.setHealth", arena.Soldier, 3);
        Assert.True(arena.Battle.Revision > revision);
        revision = arena.Battle.Revision;
        Call(arena, "BattleItem.InventoryMoveCost.setBaseTimePercent", arena.Battle.OrderedInventoryOf(arena.Soldier).First(), 40);
        Assert.True(arena.Battle.Revision > revision);
        revision = arena.Battle.Revision;
        Call(arena, "Tile.makeDiscovered", new BattleScriptHost(arena.Battle).Tile(arena.Tile(1, 1)), 1);
        Assert.True(arena.Battle.Revision > revision);
    }

    private static BattleItem Hold(Arena arena, string type)
    {
        var held = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), type);
        held.OwnerUnitId = arena.Soldier.Id;
        held.Slot = "STR_BACKPACK";
        arena.Battle.AddItem(held);
        return held;
    }

    [Fact]
    public void TheItemSettersKeepTheRulesLimits()
    {
        var arena = Make();
        var medikit = Hold(arena, "MEDI");
        // Medikit quantities: 0 to the rule's.
        foreach (var (name, read, limit) in new (string, Func<BattleItem, int>, int)[]
                 {
                     ("Heal", static i => i.HealQuantity, 4), ("PainKiller", static i => i.PainKillerQuantity, 3), ("Stimulant", static i => i.StimulantQuantity, 2),
                 })
        {
            Call(arena, $"BattleItem.set{name}Quantity", medikit, 1);
            Assert.Equal(1, read(medikit));
            Call(arena, $"BattleItem.set{name}Quantity", medikit, limit + 1);
            Assert.Equal(limit, read(medikit));
            Call(arena, $"BattleItem.set{name}Quantity", medikit, -2);
            Assert.Equal(0, read(medikit));
        }
        // The ammunition: one round to the clip size.
        var gun = arena.Battle.OrderedInventoryOf(arena.Soldier).First(static item => item.ItemType == "GUN");
        var clip = arena.Battle.ItemById(gun.AmmoSlots[0]!.Value)!;
        Assert.True(clip.Rule.ClipSize > 1);
        var size = clip.Rule.ClipSize;
        Call(arena, "BattleItem.setAmmoQuantity", clip, 2);
        Assert.Equal(2, clip.AmmoQuantity);
        Call(arena, "BattleItem.setAmmoQuantity", clip, size + 5);
        Assert.Equal(size, clip.AmmoQuantity);
        Call(arena, "BattleItem.setAmmoQuantity", clip, 0);
        Assert.Equal(1, clip.AmmoQuantity);
        Call(arena, "BattleItem.setAmmoQuantity", clip, -4);
        Assert.Equal(1, clip.AmmoQuantity);
        // The fuse: -1 to 100; a primed timer enables the fuse when the rule's trigger is the default.
        var grenade = arena.Battle.OrderedInventoryOf(arena.Soldier).First(static item => item.ItemType == "GRENADE");
        Call(arena, "BattleItem.setFuseTimer", grenade, 3);
        Assert.Equal(3, grenade.FuseTimer);
        var enabled = grenade.FuseEnabled;
        Assert.Equal(enabled, grenade.BattleRule.FuseTrigger.DefaultBehavior && !grenade.BattleRule.FuseTrigger.ThrowTrigger && !grenade.BattleRule.FuseTrigger.ProximityTrigger);
        Call(arena, "BattleItem.setFuseTimer", grenade, 101);
        Assert.Equal(100, grenade.FuseTimer);
        Call(arena, "BattleItem.setFuseTimer", grenade, -9);
        Assert.Equal((-1, false), (grenade.FuseTimer, grenade.FuseEnabled));
        // setFuseEnabled forces the flag only while the timer is set.
        Call(arena, "BattleItem.setFuseEnabled", grenade, 1);
        Assert.False(grenade.FuseEnabled);
        grenade.FuseTimer = 2;
        Call(arena, "BattleItem.setFuseEnabled", grenade, 1);
        Assert.True(grenade.FuseEnabled);
        Call(arena, "BattleItem.setFuseEnabled", grenade, 0);
        Assert.False(grenade.FuseEnabled);
        // The inventory move cost is a plain field.
        Call(arena, "BattleItem.InventoryMoveCost.setBaseTimePercent", grenade, 250);
        Assert.Equal(250, grenade.InventoryMoveCostPercent);
        Call(arena, "BattleItem.InventoryMoveCost.setBaseTimePercent", grenade, -5);
        Assert.Equal(-5, grenade.InventoryMoveCostPercent);
    }

    [Fact]
    public void MakeDiscoveredDiscoversThePartsOfTheTileForThePlayerAndAFloorBringsBothWalls()
    {
        var arena = Make();
        var host = new BattleScriptHost(arena.Battle);
        var tile = arena.Tile(2, 2);
        arena.Map.SetDiscovered(tile, BattleTilePart.Floor, false);
        arena.Map.SetDiscovered(tile, BattleTilePart.WestWall, false);
        arena.Map.SetDiscovered(tile, BattleTilePart.NorthWall, false);
        Call(arena, "Tile.makeDiscovered", host.Tile(tile), 2);
        Assert.Equal((false, true, false), (arena.Map.IsDiscovered(tile, BattleTilePart.Floor), arena.Map.IsDiscovered(tile, BattleTilePart.WestWall), arena.Map.IsDiscovered(tile, BattleTilePart.NorthWall)));
        Call(arena, "Tile.makeDiscovered", host.Tile(tile), 4);
        Assert.True(arena.Map.IsDiscovered(tile, BattleTilePart.NorthWall));
        Assert.False(arena.Map.IsDiscovered(tile, BattleTilePart.Floor));
        Assert.Equal(6, Read(arena, "Tile.isDiscovered", host.Tile(tile)));
        // Zero and the unused bits discover nothing; a floor brings both walls.
        var other = arena.Tile(3, 2);
        var hostileFlags = arena.Map.DiscoveredFlags(other, BattleFaction.Hostile);
        arena.Map.SetDiscovered(other, BattleTilePart.Floor, false);
        arena.Map.SetDiscovered(other, BattleTilePart.WestWall, false);
        arena.Map.SetDiscovered(other, BattleTilePart.NorthWall, false);
        Call(arena, "Tile.makeDiscovered", host.Tile(other), 0xF8);
        Assert.Equal(0, Read(arena, "Tile.isDiscovered", host.Tile(other)));
        Call(arena, "Tile.makeDiscovered", host.Tile(other), 1);
        Assert.Equal(7, Read(arena, "Tile.isDiscovered", host.Tile(other)));
        // Only the player's discovery: the hostile faction's own flags are not touched.
        Assert.Equal(hostileFlags, arena.Map.DiscoveredFlags(other, BattleFaction.Hostile));
    }

    [Fact]
    public void TheBattleTagsOfAUnitAndAnItemAreWrittenAndSurviveASaveWithTheirRuleListValues()
    {
        var arena = Make();
        var unit = arena.Soldier;
        var item = arena.Battle.OrderedInventoryOf(unit).First();
        var tags = arena.Campaign.Content.Tags;
        var unitType = tags.Types.Single(static type => type.Name == "BattleUnit").Id;
        var itemType = tags.Types.Single(static type => type.Name == "BattleItem").Id;
        int Index(Oxce.Scripting.Globals.ScriptTagTypeId type, string name) => tags.Tags.Single(tag => tag.OwnerType == type && tag.Name == "Tag." + name).Index;
        // The unit had no values until the first write creates them.
        Assert.Null(unit.ScriptValues);
        Call(arena, "BattleUnit.setTag", unit, Index(unitType, "UNIT_TAG"), 7);
        Call(arena, "BattleItem.setTag", item, Index(itemType, "ITEM_TAG"), -3);
        // A RuleList value is a mod's index, -1 for a name no mod has (the test content has one mod, so index 0, which is never saved, and -1 are the values here).
        Call(arena, "BattleUnit.setTag", unit, Index(unitType, "UNIT_LIST"), -1);
        Assert.Equal(7, unit.ScriptValues!.Get("Tag.UNIT_TAG"));
        Assert.Equal(-3, item.ScriptValues!.Get("Tag.ITEM_TAG"));
        Assert.Equal(-1, unit.ScriptValues.Get("Tag.UNIT_LIST"));
        Assert.Equal(7, Read(arena, "BattleUnit.getTag", unit, Index(unitType, "UNIT_TAG")));
        // A tag index no tag has writes nothing.
        Call(arena, "BattleUnit.setTag", unit, 9999, 5);
        Assert.Equal(2, unit.ScriptValues.Capture().Count);
        // Saved and loaded: the values and the RuleList's mod name come back.
        var captured = unit.ScriptValues.Capture();
        Assert.Contains(captured, entry => entry is { TagName: "UNIT_LIST", ValueType: "RuleList", Value: -1, Text: null });
        var restored = Battle(CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new SplitMix64RandomSource(3), TerrainFiles(Terrain)));
        var loaded = restored.Units.Single(candidate => candidate.Id == unit.Id);
        Assert.Equal(7, loaded.ScriptValues!.Get("Tag.UNIT_TAG"));
        Assert.Equal(-1, loaded.ScriptValues.Get("Tag.UNIT_LIST"));
        Assert.Equal(-3, restored.Items.Single(candidate => candidate.Id == item.Id).ScriptValues!.Get("Tag.ITEM_TAG"));
    }

    [Fact]
    public void AStrategicRuleListTagIsSavedAsAModNameAndLoadedBackAsItsIndex()
    {
        var arena = Make();
        var campaign = arena.Campaign;
        var snapshot = campaign.Capture() with { ScriptValues = [new Oxce.Scripting.Globals.ScriptValueEntry("GEO_LIST", "RuleList", -1)] };
        var text = Oxce.Savegames.Oxce.OxceSaveAdapter.EmitNewCampaign(snapshot);
        Assert.Contains("GEO_LIST: \"\"", text);
        var options = new Oxce.Savegames.Oxce.OxceSaveLoadOptions(campaign.Identity.MasterId, campaign.Identity.ActiveMods.ToHashSet(StringComparer.Ordinal))
        {
            BattleTerrainFiles = TerrainFiles(Terrain),
        };
        Oxce.Savegames.Oxce.LoadedOxceCampaign Load(string yaml) =>
            Oxce.Savegames.Oxce.OxceSaveAdapter.Load(yaml, "strategic.sav", campaign.Content, new SplitMix64RandomSource(5), options);
        // The saved name of no mod loads as -1 (as an integer it would not even parse).
        var entry = Assert.Single(Load(text).Campaign.Capture().ScriptValues);
        Assert.Equal(("GEO_LIST", "RuleList", -1), (entry.TagName, entry.ValueType, entry.Value));
        // A mod's name loads as the mod's index, which for the first mod is 0 and so keeps no value.
        Assert.Empty(Load(text.Replace("GEO_LIST: \"\"", "GEO_LIST: master")).Campaign.Capture().ScriptValues);
    }

    [Fact]
    public void AScriptsWritesRunThroughTheRunnerAndSurviveASaveAndALoad()
    {
        var arena = Make();
        var unit = arena.Soldier;
        unit.Health = unit.Stats.Health;
        var source = "var ptre BattleItem i; var ptre BattleItem w; unit.setHealth 5; unit.Stats.addFiring 3; unit.setStun 2; " +
            "unit.getRightHandWeapon i; if neq i null; i.setAmmoQuantity 1; end; unit.getInventoryItem w 0; w.InventoryMoveCost.setBaseTimePercent 33; return;";
        var compiled = ScriptCompiler.Compile(source, ScriptParserDefinition.FromCatalog("createUnit"));
        Assert.True(compiled.Succeeded, "compile: " + string.Join("; ", compiled.Diagnostics.Select(static diagnostic => diagnostic.Message)));
        var runner = new BattleScriptRunner(arena.Campaign.Content);
        var script = new BattleScript(runner, "createUnit", null, compiled.Program!);
        var firing = unit.Stats.Firing;
        var first = arena.Battle.OrderedInventoryOf(unit).First();
        // The script's own index of an input (A-L2) is the catalog's, for every input of its parser.
        Assert.All(BattleScriptRunner.InputNames("createUnit"), name => Assert.Equal(BattleScriptRunner.InputIndex("createUnit", name), script.InputIndex(name)));
        Assert.Throws<ArgumentException>(() => script.InputIndex("no_such_input"));
        script.Inputs[script.InputIndex("unit")] = ScriptRuntimeValue.FromReference(unit);
        var revision = arena.Battle.Revision;
        script.Run(arena.Battle);
        Assert.Equal((5, firing + 3, 2, 33), (unit.Health, unit.Stats.Firing, unit.StunLevel, first.InventoryMoveCostPercent));
        Assert.True(arena.Battle.Revision > revision);
        var restored = Battle(CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new SplitMix64RandomSource(3), TerrainFiles(Terrain)));
        var loaded = restored.Units.Single(candidate => candidate.Id == unit.Id);
        Assert.Equal((5, (int)(short)(firing + 3), 2), (loaded.Health, (int)loaded.Stats.Firing, loaded.StunLevel));
        Assert.Equal(33, restored.Items.Single(candidate => candidate.Id == first.Id).InventoryMoveCostPercent);
    }

    [Fact]
    public void EveryEditableBindingOfTheThreeReceiversIsBoundExceptWhatTheCompilerRefuses()
    {
        var owners = new[] { "BattleUnit", "BattleItem", "Tile" };
        var editable = Catalog.Bindings.Where(binding => binding.Parameters.Count > 0 && binding.Parameters[0].Type.IsEditableReference &&
            Catalog.TryGetType(binding.Parameters[0].Type.Id, out var owner) && owners.Contains(owner!.Name)).ToArray();
        Assert.Equal(95, editable.Length);
        var unbound = editable.Where(static binding => !BattleScriptBindings.IsBound(binding) && !ScriptCompiler.ReferenceUncallableBindings.Contains(binding.Name))
            .Select(static binding => binding.Name).ToArray();
        Assert.Empty(unbound);
        // The two setters the compiler refuses are the ByFaction forms.
        Assert.Equal(2, editable.Count(static binding => ScriptCompiler.ReferenceUncallableBindings.Contains(binding.Name)));
    }
}
