using System.Collections.ObjectModel;
using Oxce.Formats.Yaml;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Globals;

namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// The nested parts of <c>Soldier::load</c> that a save and a soldier template share (<c>spawnedSoldier</c> is loaded by the same function):
/// the diary, the equipment layout, the tags and the interception cache. A save reads them with its soldier, a template applies them over
/// the soldier it generates (<see cref="SoldierGeneration.ApplyTemplate"/>).
/// </summary>
public static class SoldierNodeReader
{
    /// <summary><c>ModScriptGlobal::loadRuleList</c>: <c>master</c> is the first mod, <c>current</c> the last, any other name its mod's index, and a name no mod has is -1.</summary>
    public static int RuleListIndex(string name, ScriptTagCatalog tags) => name switch
    {
        "master" => 0,
        "current" => Math.Max(0, tags.RuleListNames.Count - 1),
        _ => IndexOf(tags.RuleListNames, name),
    };

    private static int IndexOf(IReadOnlyList<string> names, string name)
    {
        for (var index = 0; index < names.Count; index++)
            if (names[index] == name) return index;
        return -1;
    }

    /// <summary><c>ScriptValuesBase::loadBase</c> for an owner's <c>tags</c>; an unknown tag is skipped when <paramref name="dropUnknown"/> and told to <paramref name="unknown"/>, else it is invalid data.</summary>
    public static ReadOnlyCollection<ScriptValueEntry> ReadScriptValues(YamlMappingNode owner, ScriptTagCatalog tags, string ownerType, bool dropUnknown = false,
        Action<string>? unknown = null)
    {
        if (!owner.TryGet("tags", out var node)) return Array.AsReadOnly(Array.Empty<ScriptValueEntry>());
        // ScriptValuesBase::loadBase ignores a tags node that is not a map.
        if (node is not YamlMappingNode mapping) return Array.AsReadOnly(Array.Empty<ScriptValueEntry>());
        var type = tags.Types.FirstOrDefault(candidate => candidate.Name == ownerType) ??
            throw new InvalidDataException($"The content has no tags for the script type '{ownerType}'.");
        var values = new List<ScriptValueEntry>();
        foreach (var entry in mapping.Entries)
        {
            if (entry.ScalarKey is not { } name)
            {
                if (dropUnknown) continue;
                throw new InvalidDataException("Script tag names must be scalars.");
            }
            if (!tags.TryGetTag(type.Id, "Tag." + name, out var tag))
            {
                // ScriptValuesBase::loadBase logs an unknown tag name and skips the entry.
                if (dropUnknown)
                {
                    unknown?.Invoke(name);
                    continue;
                }
                throw new InvalidDataException($"Save references unknown {ownerType} tag '{name}'.");
            }
            if (tag!.ValueType == "RuleList")
            {
                // ModScriptGlobal::loadRuleList, for every owner: a mod's name.
                var index = RuleListIndex(YamlValueReader.ReadString(entry.Value), tags);
                values.Add(new ScriptValueEntry(name, tag.ValueType, index, tags.RuleListName(index)));
                continue;
            }
            values.Add(new ScriptValueEntry(name, tag.ValueType, YamlValueReader.ReadInt32(entry.Value)));
        }
        return Array.AsReadOnly(values.ToArray());
    }

    /// <summary>
    /// <c>Mod::getItem</c> returns null without an error for <c>Armor::NONE</c> and, through <c>getRule</c>'s <c>isEmptyRuleName</c>, for
    /// <c>Mod::STR_NULL</c>: the entry keeps an empty ammunition slot (branch audit B-L1).
    /// </summary>
    private static string NoItem(string name) => name is "STR_NONE" or "\0" ? "" : name;

    /// <summary>
    /// Soldier::load's <c>equipmentLayout</c> (or <c>personalEquipmentLayout</c>): an entry whose item, section or ammunition does not exist is told to <paramref name="leftOut"/> (with the missing name) and skipped. An entry
    /// with no item or section is skipped too, where <c>EquipmentLayoutItem::load</c> keeps it with a null type that <c>EquipmentLayoutItem::save</c> dereferences (a crash;
    /// ADR 0045, "The return-from-mission script (S10)").
    /// </summary>
    public static ReadOnlyCollection<SoldierLayoutItem> ReadEquipmentLayout(YamlMappingNode soldier, RuntimeRuleCatalog rules, string key = "equipmentLayout",
        Action<string>? leftOut = null)
    {
        var result = new List<SoldierLayoutItem>();
        foreach (var entry in Maps(soldier, key))
        {
            var item = entry.ReadString("itemType", "");
            var slot = entry.ReadString("slot", "");
            if (!rules.Items.TryGet(item, out _) || !rules.Inventories.TryGet(slot, out _))
            {
                leftOut?.Invoke(rules.Items.TryGet(item, out _) ? slot : item);
                continue;
            }
            var ammo = new string[4];
            Array.Fill(ammo, "");
            if (entry.TryGet("ammoItemSlots", out var slots))
            {
                // EquipmentLayoutItem::load takes this branch for any present node (ammoItem is then ignored) and reads up to four slots,
                // stopping at the first missing one; a node that is no sequence has none; NONE is empty.
                if (slots is YamlSequenceNode sequence)
                    for (var index = 0; index < Math.Min(4, sequence.Items.Count); index++)
                    {
                        var name = YamlValueReader.ReadString(sequence.Items[index]);
                        ammo[index] = name == "NONE" ? "" : NoItem(name);
                    }
            }
            else if (entry.TryGet("ammoItem", out var single)) ammo[0] = NoItem(YamlValueReader.ReadString(single!));
            if (ammo.FirstOrDefault(name => name.Length != 0 && !rules.Items.TryGet(name, out _)) is { } gone)
            {
                leftOut?.Invoke(gone);
                continue;
            }
            result.Add(new(item, slot, entry.ReadInt32("slotX", 0), entry.ReadInt32("slotY", 0), Array.AsReadOnly(ammo),
                entry.ReadInt32("fuseTimer", -1), entry.ReadBoolean("fixed", false)));
        }
        return result.AsReadOnly();
    }

    /// <summary>
    /// SoldierDiary::load's commendations; one whose rule no longer exists is dropped, and so is one without a name (<c>getCommendation("")</c> is
    /// null) or one that is not a mapping (it reads nothing).
    /// </summary>
    public static ReadOnlyCollection<SoldierCommendation> ReadCommendations(YamlMappingNode? diary, RuntimeRuleCatalog rules) =>
        Array.AsReadOnly(Maps(diary, "commendations").Select(c => new SoldierCommendation(
                c.ReadString("commendationName", ""),
                c.ReadString("noun", "noNoun"), c.ReadInt32("decorationLevel", 0)))
            .Where(c => rules.Commendations.TryGet(c.RuleId, out _)).ToArray());

    /// <summary>Soldier's <c>dailyDogfightExperienceCache</c>.</summary>
    public static SoldierDogfightExperience ReadDogfightExperience(YamlMappingNode soldier) =>
        !soldier.TryGet("dailyDogfightExperienceCache", out var node) ? SoldierDogfightExperience.None
        : node is YamlMappingNode cache ? new(cache.ReadInt32("firing", 0), cache.ReadInt32("reactions", 0), cache.ReadInt32("bravery", 0))
        {
            Others = new ReadOnlyDictionary<string, int>(SoldierDogfightExperience.OtherStats.Where(key => cache.TryGet(key, out _))
                .ToDictionary(static key => key, key => cache.ReadInt32(key, 0), StringComparer.Ordinal)),
        }
        : SoldierDogfightExperience.None; // read(UnitStats) on a scalar reads nothing

    /// <summary>
    /// The port wrote <c>bestSoldier</c> as a flag (<c>true</c>) before it kept the score (<c>_bestSoldier</c> is an int in the reference): a save of that time reads as 1, the least that says the soldier was the best.
    /// The reference would fail on such a file, so the writer never writes one now.
    /// </summary>
    private static bool IsLegacyFlag(YamlMappingNode diary, string key) =>
        key == "bestSoldier" && diary.TryGet(key, out var node) && node is YamlScalarNode scalar && scalar.Value is "true" or "True" or "TRUE" or "false" or "False" or "FALSE";

    /// <summary>SoldierDiary::load: the counters, the kill list and the mission IDs.</summary>
    public static SoldierDiaryState ReadDiary(YamlMappingNode? diary)
    {
        if (diary is null) return SoldierDiaryState.Empty;
        var counters = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var key in SoldierDiaryState.CounterKeys)
        {
            var value = SoldierDiaryState.IsFlag(key) || IsLegacyFlag(diary, key) ? diary.ReadBoolean(key, false) ? 1 : 0 : diary.ReadInt32(key, 0);
            if (value != 0) counters[key] = value;
        }
        // BattleUnitKills(reader) leaves an absent field unset; the port takes the default constructor's value.
        var kills = Maps(diary, "killList", keepNonMaps: true).Select(ReadKill).ToArray();
        var missions = diary.TryGet("missionIdList", out var node) && node is YamlSequenceNode
            ? YamlValueReader.ReadSequence(node, YamlValueReader.ReadInt32) : [];
        return new SoldierDiaryState
        {
            Counters = new ReadOnlyDictionary<string, int>(counters),
            Kills = Array.AsReadOnly(kills),
            MissionIds = Array.AsReadOnly(missions.ToArray()),
        };
    }

    /// <summary>BattleUnitKills::load.</summary>
    public static SoldierKill ReadKill(YamlMappingNode kill) => new(kill.ReadString("rank", ""), kill.ReadString("race", ""),
        kill.ReadString("weapon", ""), kill.ReadString("weaponAmmo", ""), kill.ReadInt32("status", SoldierKill.StatusIgnoreMe),
        kill.ReadInt32("faction", SoldierKill.FactionHostile), kill.ReadInt32("mission", 0), kill.ReadInt32("turn", 0),
        kill.ReadInt32("side", 0), kill.ReadInt32("bodypart", 0))
    {
        Type = kill.ReadString("type", ""),
        // BattleUnitKills::load reads the name only for a kill without a type.
        Name = kill.TryGet("type", out var type) && YamlValueReader.ReadString(type!).Length != 0 ? "" : kill.ReadString("name", ""),
        Id = kill.ReadInt32("id", 0),
    };

    /// <summary>SoldierDeath::load over the default constructor's zero time; a node that is not a mapping reads nothing.</summary>
    public static SoldierDeathState ReadDeath(YamlNode node)
    {
        var map = node as YamlMappingNode;
        var time = map is not null && map.TryGet("time", out var timeNode) ? timeNode as YamlMappingNode : null;
        var cause = map is not null && map.TryGet("cause", out var causeNode) ? ReadKill(causeNode as YamlMappingNode ?? new YamlMappingNode(causeNode!.Span, [])) : null;
        return new(time?.ReadInt32("second", 0) ?? 0, time?.ReadInt32("minute", 0) ?? 0, time?.ReadInt32("hour", 0) ?? 0,
            time?.ReadInt32("weekday", 0) ?? 0, time?.ReadInt32("day", 0) ?? 0, time?.ReadInt32("month", 0) ?? 0, time?.ReadInt32("year", 0) ?? 0, cause);
    }

    /// <summary>
    /// <c>children()</c> of a node: a node that is not a sequence has none. An entry that is not a mapping reads nothing: it is skipped, or
    /// (<paramref name="keepNonMaps"/>) read as an empty mapping where the reference still builds an object from it.
    /// </summary>
    private static IEnumerable<YamlMappingNode> Maps(YamlMappingNode? owner, string key, bool keepNonMaps = false)
    {
        if (owner is null || !owner.TryGet(key, out var node) || node is not YamlSequenceNode sequence) return [];
        return sequence.Items.Select(item => item as YamlMappingNode ?? (keepNonMaps ? new YamlMappingNode(item.Span, []) : null))
            .OfType<YamlMappingNode>();
    }
}
