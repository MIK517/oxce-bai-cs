using System.Collections.ObjectModel;
using Oxce.Core.Diagnostics;
using Oxce.Formats.Yaml;
using Oxce.Mods.Discovery;
using Oxce.Mods.Files;
using Oxce.Mods.Loading;
using Oxce.Mods.Metadata;

namespace Oxce.Mods.Rulesets.Presentation;

internal static class PresentationSpecialRulesComposer
{
    public static PresentationSpecialRules Compose(ModLoadPlan plan, RulesetCompositionOptions options)
        => Compose(RulesetDocumentCatalog.Parse(plan, options), options);

    public static PresentationSpecialRules Compose(RulesetDocumentCatalog documents, RulesetCompositionOptions options)
    {
        var strings = new Dictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);
        var sprites = new Dictionary<string, List<ExtraSpriteDeclaration>>(StringComparer.Ordinal);
        var sounds = new List<ExtraSoundDeclaration>();
        var operations = 0;
        var fontName = "Font.dat";
        var constants = PresentationConstants.Default;
        var backgrounds = new List<string>();
        var transparencies = new List<ModTransparencies>();
        var disableUnderwaterSounds = false;
        IReadOnlyList<RuleIndexReference> dogfightStart = [];
        IReadOnlyList<RuleIndexReference> baseSelect = [];
        var responds = false;
        var frequencies = UnitResponseRules.Default.Frequencies.ToArray();
        var responses = new Dictionary<string, Dictionary<string, IReadOnlyList<RuleIndexReference>>>(StringComparer.Ordinal);

        foreach (var document in documents.Documents)
        {
            var root = document.Root;
            // Only a mod's resourceConfig file is read for them.
            if (IsResourceConfig(document.Mod, document.File) && root.TryGet("transparencyLUTs", out var tints))
                transparencies.Add(ReadTransparencies(tints!, document.Mod.Metadata));
            if (root.TryGet("fontName", out var font)) fontName = YamlValueReader.ReadString(font!);
            disableUnderwaterSounds = YamlValueReader.ReadBoolean(root, "disableUnderwaterSounds", disableUnderwaterSounds);
            if (root.TryGet("startDogfightSound", out var starts)) dogfightStart = PersonnelTactical.PersonnelTacticalYaml.IndexList(starts!, document.Mod.Metadata.Id);
            if (root.TryGet("selectBaseSound", out var selects)) baseSelect = PersonnelTactical.PersonnelTacticalYaml.IndexList(selects!, document.Mod.Metadata.Id);
            responds = YamlValueReader.ReadBoolean(root, "enableUnitResponseSounds", responds);
            // A shorter list leaves the rest as they were.
            if (root.TryGet("unitResponseSoundsFrequency", out var chances) && chances is YamlSequenceNode percents)
                for (var index = 0; index < Math.Min(frequencies.Length, percents.Items.Count); index++) frequencies[index] = YamlValueReader.ReadInt32(percents.Items[index]);
            ReadSequence(root, "unitResponseSounds", item =>
            {
                Count(item);
                ReadResponses(item, document.Mod.Metadata.Id, responses);
            });
            if (root.TryGet("hiddenMovementBackgrounds", out var hidden))
                CampaignStart.CampaignStartYaml.ApplyEditableNames(backgrounds, hidden!, unique: false);
            // Mod::loadFile: the constants section, a mapping or (the backward compatible form) a sequence of mappings.
            if (root.TryGet("constants", out var constantsNode))
                foreach (var node in constantsNode is YamlSequenceNode list ? list.Items : [constantsNode!])
                    if (node is YamlMappingNode mapping) constants = ReadConstants(mapping, constants, document.Mod.Metadata.Id);
            ReadSequence(root, "extraStrings", item =>
            {
                Count(item);
                ReadStrings(item, strings);
            });
            ReadSequence(root, "extraSprites", item =>
            {
                Count(item);
                ReadSprite(item, document.Mod.Metadata.Id, document.File.Provenance.LayerId,
                    document.File.SourcePath, sprites);
            });
            ReadSequence(root, "extraSounds", item =>
            {
                Count(item);
                sounds.Add(ReadSound(item, document.Mod.Metadata.Id, document.File.Provenance.LayerId,
                    document.File.SourcePath));
            });
        }

        return new PresentationSpecialRules(strings, sprites, sounds)
        {
            FontName = fontName,
            Constants = constants,
            HiddenMovementBackgrounds = Array.AsReadOnly(backgrounds.ToArray()),
            Transparencies = transparencies.AsReadOnly(),
            DisableUnderwaterSounds = disableUnderwaterSounds,
            DogfightStartSounds = Array.AsReadOnly(dogfightStart.ToArray()),
            BaseSelectSounds = Array.AsReadOnly(baseSelect.ToArray()),
            UnitResponses = new UnitResponseRules(responds, Array.AsReadOnly(frequencies), new ReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<RuleIndexReference>>>(
                responses.ToDictionary(static name => name.Key, static name => (IReadOnlyDictionary<string, IReadOnlyList<RuleIndexReference>>)name.Value.AsReadOnly(), StringComparer.Ordinal))),
        };

        void Count(YamlMappingNode item)
        {
            operations = checked(operations + 1);
            if (operations > options.MaximumRuleOperations)
            {
                throw new YamlFormatException(
                    $"Ruleset input exceeds the {options.MaximumRuleOperations}-operation limit.", item.Span);
            }
        }
    }

    /// <summary>Whether a rule file is its mod's <c>resourceConfig</c>.</summary>
    internal static bool IsResourceConfig(ModCandidate mod, VirtualFileEntry file) =>
        mod.Metadata.ResourceConfigFile.Length != 0 && file.CanonicalPath == VirtualPath.NormalizeFile(mod.Metadata.ResourceConfigFile);

    // Mod::loadResourceConfigFile's transparencyLUTs.
    private static ModTransparencies ReadTransparencies(YamlNode node, ModMetadata mod)
    {
        const int opacityLevels = Runtime.RuntimeTransparencyTable.OpacityLevels;
        var limit = mod.ReservedSpace * 1000 / ModTransparencies.SizeReduction;
        var levels = new List<TransparencyTint>();
        foreach (var lut in node switch { YamlSequenceNode list => list.Items, YamlMappingNode map => map.Entries.Select(static entry => entry.Value), _ => [] })
        {
            if (lut is not YamlMappingNode entry || !entry.TryGet("colors", out var colors) || colors is not YamlSequenceNode tints)
                throw new YamlFormatException("unknown transparencyLUTs node type", lut.Span);
            foreach (var tint in tints.Items)
            {
                if (levels.Count == limit * opacityLevels) throw new YamlFormatException("transparencyLUTs mod limit reach", tint.Span);
                if (tint is not YamlSequenceNode values) throw new YamlFormatException("transparencyLUTs: a tint is a list.", tint.Span);
                if (values.Items is [YamlScalarNode, ..])
                {
                    var (red, green, blue, strength) = (Byte(values, 0), Byte(values, 1), Byte(values, 2), values.Items.Count > 3 ? Byte(values, 3) : 2);
                    // The reference's stand-in for a mix with the tint: like TFTD's own for a small strength, nearer to the tint for a large one.
                    for (var opacity = 1; opacity <= opacityLevels; opacity++)
                    {
                        var share = Math.Min(opacity * strength, 64);
                        var kept = 1.0f - share / 64.0f * (share / 64.0f);
                        levels.Add(new TransparencyTint((byte)Math.Min(red * share, 255), (byte)Math.Min(green * share, 255),
                            (byte)Math.Min(blue * share, 255), (byte)(255 * kept)));
                    }
                }
                else
                {
                    // Each level written out, the most opaque one first.
                    for (var opacity = opacityLevels - 1; opacity >= 0; opacity--)
                    {
                        if (opacity >= values.Items.Count || values.Items[opacity] is not YamlSequenceNode level)
                            throw new YamlFormatException("transparencyLUTs: a tint has four numbers or four levels of four.", tint.Span);
                        levels.Add(new TransparencyTint((byte)Byte(level, 0), (byte)Byte(level, 1), (byte)Byte(level, 2), (byte)(255 - Byte(level, 3))));
                    }
                }
            }
        }
        return new ModTransparencies(mod.Id, limit, levels.AsReadOnly());

        // A value outside 0 to 255 stops the load, as checkForSoftError does at the default validation level.
        static int Byte(YamlSequenceNode values, int index) =>
            (index < values.Items.Count ? YamlValueReader.ReadInt32(values.Items[index]) : -1) is >= 0 and <= 255 and var value
                ? value : throw new YamlFormatException("transparencyLUTs: value outside allowed range", values.Span);
    }

    // Mod::loadConstants: the cursor colours, the GEO.CAT interface sounds, the currency symbol, the debriefing's music and the battle's sounds and sprites.
    private static PresentationConstants ReadConstants(YamlMappingNode node, PresentationConstants current, string modId)
    {
        var popup = current.WindowPopup.ToArray();
        // Only a sequence's first three entries are read; a shorter one leaves the rest as they were.
        if (node.TryGet("windowPopup", out var popupNode) && popupNode is YamlSequenceNode popups)
            for (var index = 0; index < Math.Min(popup.Length, popups.Items.Count); index++)
                popup[index] = PresentationYaml.ReadIndexReference(popups.Items[index], modId);
        return current with
        {
            GeoscapeCursor = YamlValueReader.ReadInt32(node, "geoscapeCursor", current.GeoscapeCursor),
            BasescapeCursor = YamlValueReader.ReadInt32(node, "basescapeCursor", current.BasescapeCursor),
            BattlescapeCursor = YamlValueReader.ReadInt32(node, "battlescapeCursor", current.BattlescapeCursor),
            UfopaediaCursor = YamlValueReader.ReadInt32(node, "ufopaediaCursor", current.UfopaediaCursor),
            GraphsCursor = YamlValueReader.ReadInt32(node, "graphsCursor", current.GraphsCursor),
            ButtonPress = node.TryGet("buttonPress", out var press) ? PresentationYaml.ReadIndexReference(press!, modId) : current.ButtonPress,
            // A read-only collection, as the cache restores it, so a restored content compares equal.
            WindowPopup = Array.AsReadOnly(popup),
            CurrencySymbol = YamlValueReader.ReadString(node, "extendedCurrencySymbol", current.CurrencySymbol),
            ExtendedSmokeOffset = YamlValueReader.ReadInt32(node, "extendedSmokeOffset", current.ExtendedSmokeOffset),
            GoodDebriefingMusic = YamlValueReader.ReadString(node, "goodDebriefingMusic", current.GoodDebriefingMusic),
            BadDebriefingMusic = YamlValueReader.ReadString(node, "badDebriefingMusic", current.BadDebriefingMusic),
            BattleIndexes = Indexes(PresentationConstants.BattleKeys, current.BattleIndexes),
            DogfightSounds = Indexes(PresentationConstants.DogfightKeys, current.DogfightSounds),
        };

        ReadOnlyDictionary<string, RuleIndexReference> Indexes(string[] keys, IReadOnlyDictionary<string, RuleIndexReference> before)
        {
            var indexes = new Dictionary<string, RuleIndexReference>(before, StringComparer.Ordinal);
            foreach (var key in keys)
                if (node.TryGet(key, out var value)) indexes[key] = PresentationYaml.ReadIndexReference(value!, modId);
            return new ReadOnlyDictionary<string, RuleIndexReference>(indexes);
        }
    }

    private static void ReadSequence(YamlMappingNode root, string key, Action<YamlMappingNode> read)
    {
        if (!root.TryGet(key, out var node)) return;
        if (node is not YamlSequenceNode sequence)
        {
            throw new YamlFormatException($"Rule section '{key}' must be a sequence.", node!.Span);
        }
        foreach (var item in sequence.Items)
        {
            if (item is not YamlMappingNode mapping)
            {
                throw new YamlFormatException($"Entries in rule section '{key}' must be mappings.", item.Span);
            }
            read(mapping);
        }
    }

    // Each response has a map of its own by the names in the reference: a later entry of a name replaces only those that it has.
    private static void ReadResponses(YamlMappingNode item, string modId, Dictionary<string, Dictionary<string, IReadOnlyList<RuleIndexReference>>> destination)
    {
        var name = RequiredString(item, "name");
        foreach (var key in Runtime.RuntimeUnitResponses.Keys)
        {
            if (!item.TryGet(key + "Sound", out var node)) continue;
            if (!destination.TryGetValue(name, out var sounds)) destination.Add(name, sounds = new(StringComparer.Ordinal));
            sounds[key] = PersonnelTactical.PersonnelTacticalYaml.IndexList(node!, modId).AsReadOnly();
        }
    }

    private static void ReadStrings(
        YamlMappingNode item,
        Dictionary<string, SortedDictionary<string, string>> destination)
    {
        var type = RequiredString(item, "type");
        if (!destination.TryGetValue(type, out var language))
        {
            language = new SortedDictionary<string, string>(StringComparer.Ordinal);
            destination.Add(type, language);
        }

        if (!item.TryGet("strings", out var node) || node is not YamlMappingNode mapping)
        {
            return;
        }

        foreach (var entry in mapping.Entries)
        {
            var key = YamlValueReader.ReadString(entry.Key);
            if (entry.Value is YamlMappingNode plural)
            {
                foreach (var form in plural.Entries)
                {
                    language[key + "_" + YamlValueReader.ReadString(form.Key)] =
                        YamlValueReader.ReadString(form.Value);
                }
            }
            else
            {
                language[key] = YamlValueReader.ReadString(entry.Value);
            }
        }
    }

    private static void ReadSprite(
        YamlMappingNode item,
        string modId,
        string layerId,
        string sourcePath,
        Dictionary<string, List<ExtraSpriteDeclaration>> destination)
    {
        if (item.TryGet("delete", out var deleted))
        {
            destination.Remove(YamlValueReader.ReadString(deleted!));
            return;
        }

        var type = item.ReadString("type", string.Empty);
        var single = false;
        var files = new SortedDictionary<int, string>();
        if (type.Length == 0)
        {
            type = item.ReadString("typeSingle", string.Empty);
            single = type.Length != 0;
            var fileSingle = item.ReadString("fileSingle", string.Empty);
            if (fileSingle.Length != 0) files[0] = fileSingle;
        }
        if (type.Length == 0)
        {
            throw new YamlFormatException("extraSprites entry is missing 'type' or 'typeSingle'.", item.Span);
        }
        if (item.TryGet("files", out var fileNode))
        {
            files = YamlValueReader.ReadMap(
                fileNode!, YamlValueReader.ReadInt32, YamlValueReader.ReadString);
        }

        var declaration = new ExtraSpriteDeclaration(
            type,
            OptionalInt(item, "width", 320),
            OptionalInt(item, "height", 200),
            OptionalBoolean(item, "singleImage", single),
            OptionalInt(item, "subX", 0),
            OptionalInt(item, "subY", 0),
            new System.Collections.ObjectModel.ReadOnlyDictionary<int, string>(files),
            Source(item, modId, layerId, sourcePath));
        if (!destination.TryGetValue(type, out var list))
        {
            list = [];
            destination.Add(type, list);
        }
        list.Add(declaration);
    }

    private static ExtraSoundDeclaration ReadSound(
        YamlMappingNode item,
        string modId,
        string layerId,
        string sourcePath)
    {
        var type = RequiredString(item, "type");
        var files = item.TryGet("files", out var node)
            ? YamlValueReader.ReadMap(node!, YamlValueReader.ReadInt32, YamlValueReader.ReadString)
            : new SortedDictionary<int, string>();
        return new ExtraSoundDeclaration(
            type,
            new System.Collections.ObjectModel.ReadOnlyDictionary<int, string>(files),
            Source(item, modId, layerId, sourcePath));
    }

    private static RuleOperationSource Source(YamlMappingNode item, string modId, string layerId, string sourcePath) =>
        new(layerId, modId, sourcePath, item.Span);

    private static string RequiredString(YamlMappingNode mapping, string key) =>
        mapping.TryGet(key, out var node) && node is not YamlNullNode
            ? YamlValueReader.ReadString(node!)
            : throw new YamlFormatException($"Rule entry is missing '{key}'.", mapping.Span);

    private static int OptionalInt(YamlMappingNode mapping, string key, int defaultValue) =>
        mapping.TryGet(key, out var node) ? YamlValueReader.ReadInt32(node!) : defaultValue;

    private static bool OptionalBoolean(YamlMappingNode mapping, string key, bool defaultValue) =>
        mapping.TryGet(key, out var node) ? YamlValueReader.ReadBoolean(node!) : defaultValue;
}
