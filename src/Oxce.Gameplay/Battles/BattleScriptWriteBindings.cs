using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The write side of the battle's script object model for units, items and tiles (Phase 7 branch 8 S2): the editable bindings of
/// <c>BattleUnit::ScriptRegister</c> (<c>BattleUnit.cpp:6405-7050</c>, <c>UnitStats::addSetStatsWithCurrScript</c>), <c>BattleItem::ScriptRegister</c> and
/// <c>Tile::ScriptRegister</c>, each with the reference's clamp and side effect. A write to a null receiver does nothing, as the reference's wrappers do; a write
/// to an object marks the battle changed.
/// </summary>
internal static partial class BattleScriptBindings
{
    /// <summary><c>UnitStats::BaseStatLimit</c>, <c>StunMultipler</c>, <c>OverkillMultipler</c> and <c>StunStatLimit</c>.</summary>
    private const int BaseStatLimit = 8000, StunMultiplier = 4, OverkillMultiplier = 4, StunStatLimit = BaseStatLimit * StunMultiplier;

    private delegate void UnitWrite(BattleScriptHost host, BattleUnit unit, Span<ScriptRuntimeValue> args);

    private delegate void ItemWrite(BattleScriptHost host, BattleItem item, Span<ScriptRuntimeValue> args);

    /// <summary><c>Clamp</c> (<c>fmath.h</c>) is <c>min(max(x, min), max)</c>, so a maximum under the minimum wins.</summary>
    private static int Clamp(int value, int min, int max) => Math.Min(Math.Max(value, min), max);

    private static void WriteUnit(string name, UnitWrite write) =>
        Raw(name, (host, _, args) =>
        {
            if (args[0].Reference is not BattleUnit unit) return;
            write(host, unit, args);
            host.Battle.MarkChanged();
        });

    private static void WriteItem(string name, ItemWrite write) =>
        Raw(name, (host, _, args) =>
        {
            if (args[0].Reference is not BattleItem item) return;
            write(host, item, args);
            host.Battle.MarkChanged();
        });

    private static BattleUnitStats WithStat(BattleUnitStats stats, string name, int value)
    {
        var stat = unchecked((short)value);
        return name switch
        {
            "Bravery" => stats with { Bravery = stat },
            "Firing" => stats with { Firing = stat },
            "Health" => stats with { Health = stat },
            "ManaPool" => stats with { Mana = stat },
            "Melee" => stats with { Melee = stat },
            "PsiSkill" => stats with { PsiSkill = stat },
            "PsiStrength" => stats with { PsiStrength = stat },
            "Reactions" => stats with { Reactions = stat },
            "Stamina" => stats with { Stamina = stat },
            "Strength" => stats with { Strength = stat },
            "Throwing" => stats with { Throwing = stat },
            _ => stats with { TimeUnits = stat },
        };
    }

    private static RuntimeArmorMoveCosts WithMoveCost(RuntimeArmorMoveCosts costs, string kind, bool time, int value)
    {
        (int Time, int Energy) Set((int Time, int Energy) cost) => time ? (value, cost.Energy) : (cost.Time, value);
        return kind switch
        {
            "Fly" => costs with { Fly = Set(costs.Fly) },
            "Climb" => costs with { Climb = Set(costs.Climb) },
            "Normal" => costs with { Normal = Set(costs.Normal) },
            _ => costs with { Base = Set(costs.Base) },
        };
    }

    /// <summary><c>setBaseStatScript</c> and <c>addBaseStatScript</c>: a current value kept within the maximum (and a negative multiple of it for overkill).</summary>
    private static void CurrentStat(string setName, string addName, Func<BattleUnit, int> get, Action<BattleUnit, int> put, Func<BattleUnit, int> maximum, int negativeMultiplier = 0)
    {
        void Put(BattleUnit unit, int value) => put(unit, Clamp(value, -negativeMultiplier * maximum(unit), maximum(unit)));
        WriteUnit("BattleUnit." + setName, (_, unit, args) => Put(unit, args[1].Scalar));
        WriteUnit("BattleUnit." + addName, (_, unit, args) => Put(unit, Clamp(args[1].Scalar, -BaseStatLimit, BaseStatLimit) + get(unit)));
    }

    private static void RegisterUnitWrites()
    {
        CurrentStat("setTimeUnits", "addTimeUnits", u => u.TimeUnits, (u, v) => u.TimeUnits = v, u => u.Stats.TimeUnits);
        CurrentStat("setHealth", "addHealth", u => u.Health, (u, v) => u.Health = v, u => u.Stats.Health);
        CurrentStat("setHealthWithOverkill", "addHealthWithOverkill", u => u.Health, (u, v) => u.Health = v, u => u.Stats.Health, OverkillMultiplier);
        CurrentStat("setMana", "addMana", u => u.Mana, (u, v) => u.Mana = v, u => u.Stats.Mana);
        CurrentStat("setEnergy", "addEnergy", u => u.Energy, (u, v) => u.Energy = v, u => u.Stats.Stamina);

        // setStunScript: 0 to four times the maximum health; the add form limits the addend to four times the usual limit.
        void SetStun(BattleUnit unit, int value) => unit.StunLevel = Clamp(value, 0, unit.Stats.Health * StunMultiplier);
        WriteUnit("BattleUnit.setStun", (_, unit, args) => SetStun(unit, args[1].Scalar));
        WriteUnit("BattleUnit.addStun", (_, unit, args) => SetStun(unit, Clamp(args[1].Scalar, -StunStatLimit, StunStatLimit) + unit.StunLevel));
        WriteUnit("BattleUnit.setMorale", (_, unit, args) => unit.Morale = Clamp(args[1].Scalar, 0, 100));
        WriteUnit("BattleUnit.addMorale", (_, unit, args) => unit.Morale = Clamp(Clamp(args[1].Scalar, -BaseStatLimit, BaseStatLimit) + unit.Morale, 0, 100));
        Int<BattleUnit>("BattleUnit.getMoraleMax", static (_, _, _) => 100);

        // BattleUnit::setFire: a unit that burns floors cannot be set on fire.
        WriteUnit("BattleUnit.setFire", (host, unit, args) =>
        {
            var fire = Clamp(args[1].Scalar, 0, BaseStatLimit);
            if (host.Battle.SpecialAbilityOf(unit) < 2) unit.Fire = fire;
        });

        // The armor and the wounds: a side or body part out of range does nothing.
        void SetArmor(BattleUnit unit, int side, int value) => unit.SetCurrentArmor(side, Clamp(value, 0, unit.MaxArmor[side]));
        WriteUnit("BattleUnit.setArmor", (_, unit, args) =>
        {
            if ((uint)args[1].Scalar < SideMax) SetArmor(unit, args[1].Scalar, args[2].Scalar);
        });
        WriteUnit("BattleUnit.addArmor", (_, unit, args) =>
        {
            if ((uint)args[1].Scalar < SideMax) SetArmor(unit, args[1].Scalar, Clamp(args[2].Scalar, -BaseStatLimit, BaseStatLimit) + unit.CurrentArmor[args[1].Scalar]);
        });
        WriteUnit("BattleUnit.setArmorMax", (_, unit, args) =>
        {
            var side = args[1].Scalar;
            if ((uint)side >= SideMax) return;
            unit.MaxArmor[side] = Clamp(args[2].Scalar, 0, BaseStatLimit);
            unit.SetCurrentArmor(side, Clamp(unit.CurrentArmor[side], 0, unit.MaxArmor[side]));
        });
        WriteUnit("BattleUnit.setFatalwounds", (_, unit, args) =>
        {
            if ((uint)args[1].Scalar < BodyPartMax) unit.SetFatalWounds(args[1].Scalar, Clamp(args[2].Scalar, 0, BaseStatLimit));
        });
        WriteUnit("BattleUnit.addFatalwounds", (_, unit, args) =>
        {
            if ((uint)args[1].Scalar < BodyPartMax)
                unit.SetFatalWounds(args[1].Scalar, Clamp(Clamp(args[2].Scalar, -BaseStatLimit, BaseStatLimit) + unit.FatalWounds[args[1].Scalar], 0, BaseStatLimit));
        });

        // The maximum statistics; those with a current value pull it down with them (setMaxAndCurrStatScript).
        foreach (var name in StatNames)
        {
            var stat = name;
            void SetMaximum(BattleUnit unit, int value)
            {
                value = Clamp(value, 1, BaseStatLimit);
                unit.Stats = WithStat(unit.Stats, stat, value);
                switch (stat)
                {
                    case "TimeUnits" when unit.TimeUnits > value: unit.TimeUnits = value; break;
                    case "Stamina" when unit.Energy > value: unit.Energy = value; break;
                    case "Health" when unit.Health > value: unit.Health = value; break;
                    case "ManaPool" when unit.Mana > value: unit.Mana = value; break;
                }
            }
            WriteUnit("BattleUnit.Stats.set" + stat, (_, unit, args) => SetMaximum(unit, args[1].Scalar));
            WriteUnit("BattleUnit.Stats.add" + stat, (_, unit, args) => SetMaximum(unit, Clamp(args[1].Scalar, -BaseStatLimit, BaseStatLimit) + StatOf(unit.Stats, stat)));
        }

        // The base move costs are plain fields.
        foreach (var kind in new[] { "", "Fly", "Climb", "Normal" })
        {
            var costKind = kind;
            WriteUnit($"BattleUnit.MoveCost.setBase{kind}TimePercent", (_, unit, args) => unit.MoveCosts = WithMoveCost(unit.MoveCosts, costKind, time: true, args[1].Scalar));
            WriteUnit($"BattleUnit.MoveCost.setBase{kind}EnergyPercent", (_, unit, args) => unit.MoveCosts = WithMoveCost(unit.MoveCosts, costKind, time: false, args[1].Scalar));
        }
        WriteUnit("BattleUnit.setMovementType", (_, unit, args) =>
        {
            if (args[1].Scalar is >= 0 and <= 2) unit.MovementType = args[1].Scalar;
        });

        // The spotting counters of the hostile faction (the ByFaction forms take an enum the metadata leaves out; the compiler refuses them).
        WriteUnit("BattleUnit.setTurnsSinceSpotted", (_, unit, args) => unit.TurnsSinceSpotted[(int)BattleFaction.Hostile] = (byte)Clamp(args[1].Scalar, 0, 255));
        WriteUnit("BattleUnit.setTurnsLeftSpottedForSnipers", (_, unit, args) => unit.TurnsLeftSpottedForSnipers[(int)BattleFaction.Hostile] = (byte)Clamp(args[1].Scalar, 0, 255));
        WriteUnit("BattleUnit.setTurnsSinceStunned", (_, unit, args) => unit.TurnsSinceStunned = (byte)Clamp(args[1].Scalar, 0, 255));
        WriteUnit("BattleUnit.makeVisible", (_, unit, _) => unit.SetSpottedBy(BattleFaction.Player, true));
        WriteUnit("BattleUnit.disableIndicators", (_, unit, _) => unit.DisableIndicators = true);

        // The unit a dying unit leaves behind: a unit bigger than the one it replaces is refused and clears the spawn.
        WriteUnit("BattleUnit.setSpawnUnit", (host, unit, args) =>
        {
            if (args[1].Reference is RuntimeUnitRule { Armor: { } armor } spawn && unit.ArmorSize >= host.Rules.Armors[armor].Value.Size)
                (unit.SpawnUnit, unit.Respawn, unit.SpawnUnitFaction) = (spawn.Type, true, (int)BattleFaction.Hostile);
            else
                (unit.SpawnUnit, unit.Respawn, unit.SpawnUnitFaction) = ("", false, (int)BattleFaction.Hostile);
        });
        WriteUnit("BattleUnit.setSpawnUnitInstantRespawn", (_, unit, args) =>
        {
            if (unit.SpawnUnit.Length != 0) unit.Respawn = args[1].Scalar != 0;
        });
        WriteUnit("BattleUnit.setSpawnUnitFaction", (_, unit, args) =>
        {
            if (unit.SpawnUnit.Length != 0 && args[1].Scalar is >= (int)BattleFaction.Player and <= (int)BattleFaction.Neutral) unit.SpawnUnitFaction = args[1].Scalar;
        });
        Ref<BattleUnit>("BattleUnit.getSpawnUnit", (h, u, _) => u.SpawnUnit.Length != 0 && h.Rules.Units.TryGet(u.SpawnUnit, out var spawn) ? h.Rules.Units[spawn].Value : null);
        Int<BattleUnit>("BattleUnit.getSpawnUnitInstantRespawn", (_, u, _) => u.Respawn ? 1 : 0);
        Int<BattleUnit>("BattleUnit.getSpawnUnitFaction", (_, u, _) => u.SpawnUnitFaction);
        // getVisibleUnitsCount leaves the result as it stands for a null unit.
        Raw("BattleUnit.getVisibleUnitsCount", (_, _, args) =>
        {
            if (args[0].Reference is BattleUnit unit) Set(args, unit.VisibleUnits.Count);
        });
    }

    private static void RegisterItemWrites()
    {
        // The rule's own maximum bounds each quantity; the ammunition's is at least one round (a rule with no clip size takes -1 as the bound, as std::min does).
        WriteItem("BattleItem.setAmmoQuantity", (_, item, args) => item.AmmoQuantity = Clamp(args[1].Scalar, 1, item.Rule.ClipSize));
        WriteItem("BattleItem.setFuseTimer", (_, item, args) => item.SetFuseTimer(Clamp(args[1].Scalar, -1, 100), item.BattleRule));
        WriteItem("BattleItem.setFuseEnabled", (_, item, args) =>
        {
            if (item.FuseTimer > -1) item.FuseEnabled = args[1].Scalar != 0;
        });
        WriteItem("BattleItem.setHealQuantity", (_, item, args) => item.HealQuantity = Clamp(args[1].Scalar, 0, item.BattleRule.HealQuantity));
        WriteItem("BattleItem.setPainKillerQuantity", (_, item, args) => item.PainKillerQuantity = Clamp(args[1].Scalar, 0, item.BattleRule.PainKillerQuantity));
        WriteItem("BattleItem.setStimulantQuantity", (_, item, args) => item.StimulantQuantity = Clamp(args[1].Scalar, 0, item.BattleRule.StimulantQuantity));
        WriteItem("BattleItem.InventoryMoveCost.setBaseTimePercent", (_, item, args) => item.InventoryMoveCostPercent = args[1].Scalar);
    }

    private static void RegisterTileWrites() =>
        // makeDiscoveredScript: the player's discovery; a floor brings both walls with it (Tile::setDiscovered).
        Raw("Tile.makeDiscovered", (_, _, args) =>
        {
            if (args[0].Reference is not BattleScriptTile tile) return;
            var field = tile.Battle.Field;
            if ((args[1].Scalar & 1) != 0) field.MakeDiscovered(tile.Index, BattleTilePart.Floor);
            if ((args[1].Scalar & 2) != 0) field.MakeDiscovered(tile.Index, BattleTilePart.WestWall);
            if ((args[1].Scalar & 4) != 0) field.MakeDiscovered(tile.Index, BattleTilePart.NorthWall);
            tile.Battle.MarkChanged();
        });
}
