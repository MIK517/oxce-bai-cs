using System.Collections.ObjectModel;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// A <c>RandomState</c> as a script holds it (<c>GeoscapeGame.getRandomState</c>, the state the hit scripts and the tries hand over): the battle's stream, in call order, with no
/// extra draw (ADR 0045; the reference's global stream and its sub-sequences both draw from the one stream here).
/// </summary>
internal sealed class BattleScriptRandom(BattleState? battle)
{
    /// <summary>The client's own stream, for the presentation scripts, which have no battle.</summary>
    public IRandomSource? Given { get; set; }

    public IRandomSource Source => battle?.Random ?? Given ?? throw new InvalidOperationException("The script has no random stream.");
}

internal sealed partial class BattleScriptHost
{
    private BattleScriptRandom? _random;

    /// <summary>The one <c>RandomState</c> a script of this battle is handed.</summary>
    public BattleScriptRandom RandomState => _random ??= new BattleScriptRandom(Battle);
}

/// <summary>
/// The write side of <c>BattleGame</c>, <c>GeoscapeGame</c>, <c>RandomState</c>, <c>GeoscapeSoldier</c> and <c>RuleMod</c> (Phase 7 branch 8 S3), from
/// <c>SavedBattleGame::ScriptRegister</c> (<c>SavedBattleGame.cpp:3489-3790</c>), <c>SavedGame.cpp:3486-3540</c>, <c>Soldier::ScriptRegister</c> (<c>Soldier.cpp:2348</c>),
/// <c>Mod::ScriptRegister</c>'s offsets (<c>Mod.cpp:6602-6723</c>) and <c>getRandomDamageScript</c> (<c>RuleItem.cpp:2860</c>); the tags are in <c>BattleScriptTagBindings.cs</c>.
/// A write to a null receiver does nothing.
/// </summary>
internal static partial class BattleScriptBindings
{
    private static void RegisterGameWrites()
    {
        RegisterRandom();
        RegisterBattleGameWrites();
        RegisterGameLists();
        RegisterSoldierWrites();
        RegisterOffsets();
    }

    // ---- randomness ----

    private static void RegisterRandom()
    {
        // BattleGame (RNG::percent, RNG::generate): the result replaces the argument, 0 for a null game or an empty range.
        Raw("BattleGame.randomChance", static (_, _, args) => Set(args, args[0].Reference is BattleState battle && Chance(battle.Random, args[1].Scalar) ? 1 : 0));
        Raw("BattleGame.randomRange", static (_, _, args) =>
            Set(args, args[0].Reference is BattleState battle && args[3].Scalar >= args[2].Scalar ? battle.Random.NextInclusive(args[2].Scalar, args[3].Scalar) : 0));

        // The geoscape game hands out the stream; a RandomState draws from it.
        Ref<CampaignState>("GeoscapeGame.getRandomState", static (host, _, _) => host.RandomState);
        Raw("RandomState.randomChance", static (_, _, args) => Set(args, args[0].Reference is BattleScriptRandom random && Chance(random.Source, args[1].Scalar) ? 1 : 0));
        Raw("RandomState.randomRange", static (_, _, args) =>
            Set(args, args[0].Reference is BattleScriptRandom random && args[3].Scalar >= args[2].Scalar ? random.Source.NextInclusive(args[2].Scalar, args[3].Scalar) : 0));
        Raw("RandomState.randomRangeSymmetric", static (_, _, args) =>
            Set(args, args[0].Reference is BattleScriptRandom random && args[2].Scalar >= 0 ? random.Source.NextInclusive(-args[2].Scalar, args[2].Scalar) : 0));
        // getRandomDamageScript: 0 unless both the damage type and the state are given.
        Raw("RuleDamageType.getRandomDamage", static (host, _, args) =>
            Set(args, args[0].Reference is RuntimeItemDamageRule damage && args[3].Reference is BattleScriptRandom random
                ? damage.RandomDamage(args[2].Scalar, host.Rules.Campaign.Interception, random.Source) : 0));
    }

    /// <summary><c>RandomState::percent</c>: always draws, even for a chance of 0 or 100.</summary>
    private static bool Chance(IRandomSource random, int percent) => random.NextInclusive(0, 99) < percent;

    // ---- BattleGame ----

    private static void RegisterBattleGameWrites()
    {
        // The item levels are kept within the mod's table, one past its last row as the reference's Clamp does.
        Raw("BattleGame.setAlienItemLevel", static (host, _, args) =>
        {
            if (args[0].Reference is not BattleState battle) return;
            battle.AlienItemLevel = Clamp(args[1].Scalar, 0, host.Rules.Campaign.AlienItemLevels.Count);
            battle.MarkChanged();
        });
        Raw("BattleGame.setReinforcementsItemLevel", static (host, _, args) =>
        {
            if (args[0].Reference is not BattleState battle) return;
            battle.ReinforcementsItemLevel = Clamp(args[1].Scalar, 0, host.Rules.Campaign.AlienItemLevels.Count);
            battle.MarkChanged();
        });
        // TileEngine::tryConcealUnit: refused while a unit of another faction sees the unit; else every other faction loses track of it.
        Raw("BattleGame.tryConcealUnit", static (_, _, args) =>
        {
            var concealed = args[0].Reference is BattleState battle && args[1].Reference is BattleUnit unit && TryConceal(battle, unit);
            args[2] = ScriptRuntimeValue.FromScalar(concealed ? 1 : 0);
        });
        Raw("BattleGame.flashMessage", static (host, _, args) => Flash(host, args, @long: false));
        Raw("BattleGame.flashLongMessage", static (host, _, args) => Flash(host, args, @long: true));
    }

    private static bool TryConceal(BattleState battle, BattleUnit unit)
    {
        foreach (var other in battle.Units)
            if (other.Faction != unit.Faction && other.HasVisibleUnit(unit)) return false;
        unit.TurnsSinceSpotted[(int)BattleFaction.Hostile] = 255;
        for (var faction = 0; faction < unit.TurnsSinceSeenBy.Length; faction++)
            if (faction != (int)unit.Faction) unit.TurnsSinceSeenBy[faction] = 255;
        unit.TurnsLeftSpottedForSnipers[(int)BattleFaction.Hostile] = 0;
        battle.MarkChanged();
        return true;
    }

    /// <summary>
    /// <c>flashMessageVariadicScriptImpl</c>: the message and its up to four arguments go to the client as an event (it translates the key); a battle that has not
    /// confirmed its briefing has no screen, and flashes nothing. A message is no state of the battle: it is not saved and does not change the battle.
    /// </summary>
    private static void Flash(BattleScriptHost host, Span<ScriptRuntimeValue> args, bool @long)
    {
        // No screen to show it before the briefing is confirmed (generation, the spawns from primed items): the reference returns when the battle has no BattleState yet.
        if (args[0].Reference is not BattleState { Phase: not BattlePhase.Briefing } battle) return;
        var arguments = new int[args.Length - 2];
        for (var index = 0; index < arguments.Length; index++) arguments[index] = args[index + 2].Scalar;
        battle.Events.Add(new BattleMessageFlashed(args[1].Text ?? "", Array.AsReadOnly(arguments), @long));
    }

    // ---- the unit and item loops ----

    private static void RegisterGameLists()
    {
        // filterUnitScript, filterUnitFactionScript, filterItemScript: the loop skips what a script must not see (units out of the game or dead, items of a unit out of the game).
        FilteredList("BattleGame.getUnits", 0, static battle => battle.Units, static (_, unit, _) => unit.Status is not (BattleUnitStatus.IgnoreMe or BattleUnitStatus.Dead));
        FilteredList("BattleGame.getUnits.byFaction", 1, static battle => battle.Units,
            static (_, unit, args) => unit.Status is not (BattleUnitStatus.IgnoreMe or BattleUnitStatus.Dead) && (int)unit.Faction == args[1].Scalar);
        FilteredList("BattleGame.getItems", 0, static battle => battle.Items, static (battle, item, _) => !battle.OwnerIgnored(item));
    }

    /// <summary>
    /// <c>addList</c> with a filter (<c>BindListInit</c> and <c>BindListLoop</c>): the hidden <c>.init</c> yields the first index the filter keeps and the whole list's size as the limit,
    /// and each <c>.list</c> step yields the item at the counter and moves it to the next index the filter keeps (the counter stands at the size when none is left).
    /// <paramref name="extra"/> is the number of arguments between the receiver and the counter.
    /// </summary>
    private static void FilteredList<T>(string name, int extra, Func<BattleState, IReadOnlyList<T>> items, Func<BattleState, T, Span<ScriptRuntimeValue>, bool> keep) where T : class
    {
        var counter = 1 + extra;
        Raw(name + ".init", (_, _, args) =>
        {
            var (count, current) = (0, 0);
            if (args[0].Reference is BattleState battle)
            {
                var list = items(battle);
                count = list.Count;
                while (current < count && !keep(battle, list[current], args)) current++;
            }
            args[counter] = ScriptRuntimeValue.FromScalar(current);
            args[counter + 1] = ScriptRuntimeValue.FromScalar(count);
        });
        Raw(name + ".list", (_, _, args) =>
        {
            if (args[0].Reference is not BattleState battle)
            {
                (args[counter], args[counter + 1], args[counter + 2]) = (ScriptRuntimeValue.FromScalar(0), ScriptRuntimeValue.FromScalar(0), ScriptRuntimeValue.FromReference(null));
                return;
            }
            var list = items(battle);
            var current = args[counter].Scalar;
            args[counter + 2] = ScriptRuntimeValue.FromReference((uint)current < (uint)list.Count ? list[current] : null);
            current = unchecked(current + 1);
            while ((uint)current < (uint)list.Count && !keep(battle, list[current], args)) current++;
            args[counter] = ScriptRuntimeValue.FromScalar(current);
        });
    }

    // ---- GeoscapeSoldier ----

    /// <summary>The soldier's personal state, changed in the campaign (a trial copy's link drops the write); the script's object follows the new state.</summary>
    private static void ChangeSoldier(BattleScriptHost host, BattleScriptSoldier soldier, Func<SoldierPersonalState, SoldierPersonalState> change)
    {
        if (host.Battle.CampaignLink is not { } link) return;
        link.ChangeSoldier(soldier.Id, change);
        if (link.SoldierOf(soldier.Id) is { } current) soldier.Soldier = current;
        host.Battle.MarkChanged();
    }

    private static void SoldierWrite(string name, Func<SoldierPersonalState, int, SoldierPersonalState> apply) =>
        Raw("GeoscapeSoldier." + name, (host, _, args) =>
        {
            if (args[0].Reference is not BattleScriptSoldier soldier) return;
            var value = args[1].Scalar;
            ChangeSoldier(host, soldier, personal => apply(personal, value));
        });

    private static SoldierPersonalState WithStat(SoldierPersonalState personal, string key, int value) =>
        personal with { CurrentStats = new ReadOnlyDictionary<string, short>(new Dictionary<string, short>(personal.CurrentStats, StringComparer.Ordinal) { [key] = (short)value }) };

    private static void RegisterSoldierWrites()
    {
        // setMaxStatScript and addMaxStatScript: 1 to 8000, the soldier has no current value to pull down.
        foreach (var (name, key) in SoldierStatKeys)
        {
            var stat = key;
            SoldierWrite("Stats.set" + name, (personal, value) => WithStat(personal, stat, Clamp(value, 1, BaseStatLimit)));
            SoldierWrite("Stats.add" + name, (personal, value) =>
                WithStat(personal, stat, Clamp(Clamp(value, -BaseStatLimit, BaseStatLimit) + personal.CurrentStats.GetValueOrDefault(stat), 1, BaseStatLimit)));
        }
        SoldierWrite("setHealthMissing", static (personal, value) => personal with { HealthMissing = Math.Max(value, 0) });
        SoldierWrite("setManaMissing", static (personal, value) => personal with { ManaMissing = Math.Max(value, 0) });
        SoldierWrite("setWoundRecovery", static (personal, value) => personal with { Recovery = Math.Max(value, 0) });
    }

    // ---- RuleMod's offsets ----

    /// <summary>
    /// <c>offset&lt;&amp;Mod::_soundOffsetBattle&gt;</c> and its kin: a sound or sprite index at or above the set's shared count moves into the mod's range. The reference adds the
    /// second argument, which a script takes from <c>RuleList</c> (the mod's offset there); the port's <c>RuleList</c> value is the mod's index in load order (ADR 0045), so an
    /// index names the mod and the offset comes from the load order (<c>ModData::offset</c>, 1000 times the earlier mods' reserved space). A value no mod has is added as it stands.
    /// </summary>
    private static void RegisterOffsets()
    {
        foreach (var name in OffsetSets.Keys)
        {
            var binding = name;
            Raw("RuleMod." + binding, (host, _, args) =>
            {
                if (args[0].Reference is not RuntimeRuleCatalog || host.Tags is not { } tags) return;
                args[1] = ScriptRuntimeValue.FromScalar(OffsetOf(binding, tags.Catalog, tags.Resources.SharedSoundCounts, tags.Resources.SharedSpriteCounts, tags.Resources.ModOffsets, args[1].Scalar, args[2].Scalar));
            });
        }
    }

    /// <summary>The set each offset binding moves an index of (<c>Mod.cpp:2253-2261</c>, <c>6716-6723</c>), and whether it is a sound set.</summary>
    internal static readonly IReadOnlyDictionary<string, (string Set, bool Sound)> OffsetSets = new Dictionary<string, (string, bool)>
    {
        ["getSoundOffsetBattle"] = ("BATTLE.CAT", true),
        ["getSoundOffsetGeo"] = ("GEO.CAT", true),
        ["getSpriteOffsetBasebits"] = ("BASEBITS.PCK", false),
        ["getSpriteOffsetBigobs"] = ("BIGOBS.PCK", false),
        ["getSpriteOffsetFloorob"] = ("FLOOROB.PCK", false),
        ["getSpriteOffsetHandob"] = ("HANDOB.PCK", false),
        ["getSpriteOffsetHit"] = ("HIT.PCK", false),
        ["getSpriteOffsetSmoke"] = ("SMOKE.PCK", false),
    };

    /// <summary>What an offset binding (<c>getSoundOffsetBattle</c> and its kin) answers for an index and the mod its second argument names.</summary>
    internal static int OffsetOf(string binding, Oxce.Scripting.Globals.ScriptTagCatalog catalog, IReadOnlyDictionary<string, int> soundCounts, IReadOnlyDictionary<string, int> spriteCounts,
        IReadOnlyDictionary<string, int> modOffsets, int index, int mod)
    {
        var (set, sound) = OffsetSets[binding];
        return RuntimeIndex(catalog, sound ? soundCounts : spriteCounts, modOffsets, set, index, mod);
    }

    /// <summary>The runtime index of a mod's sound or sprite index in a set (see <see cref="RegisterOffsets"/>): unchanged below the set's shared count.</summary>
    internal static int RuntimeIndex(Oxce.Scripting.Globals.ScriptTagCatalog catalog, IReadOnlyDictionary<string, int> sharedCounts, IReadOnlyDictionary<string, int> modOffsets, string set, int index, int mod)
    {
        var shared = sharedCounts.GetValueOrDefault(set);
        if (index < shared) return index;
        var offset = catalog.RuleListName(mod) is { } id && modOffsets.TryGetValue(id, out var modOffset) ? modOffset : mod;
        return unchecked(index + offset);
    }
}
