using System.Collections.ObjectModel;
using Oxce.Core.Diagnostics;
using Oxce.Formats.Yaml;
using Oxce.Mods.Loading;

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

        foreach (var document in documents.Documents)
        {
            var root = document.Root;
            if (root.TryGet("fontName", out var font)) fontName = YamlValueReader.ReadString(font!);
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

    // Mod::loadConstants: the cursor colours, the GEO.CAT interface sounds, the currency symbol and the battle's sounds and sprites.
    private static PresentationConstants ReadConstants(YamlMappingNode node, PresentationConstants current, string modId)
    {
        var popup = current.WindowPopup.ToArray();
        // Only a sequence's first three entries are read; a shorter one leaves the rest as they were.
        if (node.TryGet("windowPopup", out var popupNode) && popupNode is YamlSequenceNode popups)
            for (var index = 0; index < Math.Min(popup.Length, popups.Items.Count); index++)
                popup[index] = PresentationYaml.ReadIndexReference(popups.Items[index], modId);
        var battle = new Dictionary<string, RuleIndexReference>(current.BattleIndexes, StringComparer.Ordinal);
        foreach (var key in PresentationConstants.BattleKeys)
            if (node.TryGet(key, out var value)) battle[key] = PresentationYaml.ReadIndexReference(value!, modId);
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
            BattleIndexes = new ReadOnlyDictionary<string, RuleIndexReference>(battle),
        };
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

    private static SourceSpan UnknownSpan(string sourcePath)
    {
        var position = new SourcePosition(1, 1, 0);
        return new SourceSpan(sourcePath, position, position);
    }
}
