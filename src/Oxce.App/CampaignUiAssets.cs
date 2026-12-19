using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Core.Text;
using Oxce.Formats.Binary;
using Oxce.Formats.Images;
using Oxce.Formats.Yaml;
using Oxce.Mods.Files;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

/// <summary>
/// What the 640x400 screens draw text with until their branches rebuild them on the layer (Phase 8 plan, "Hand-off"): the
/// small font and the strings of the one <see cref="RuntimeLanguage"/> the layer's screens read too.
/// </summary>
internal sealed record CampaignUiAssets(IndexedSpriteFont Font, RuntimeLanguage Language)
{
    /// <summary>
    /// The legacy screens' strings: Language::getString's, on one line and in one colour, as those screens know neither the line
    /// breaks nor <c>{ALT}</c>. The layer's screens take the language itself.
    /// </summary>
    public Func<string, string> Localize { get; } = key => UnicodeText.Flatten(Language.GetString(key).Text);

    /// <summary>
    /// Loads the language of the options (Game::loadLanguages) and the small font through the layered virtual files, which
    /// already map <c>common</c> below the game data and mods (FileMap::getSlice/getYAML).
    /// </summary>
    public static CampaignUiAssets Load(VirtualFileCatalog files, RuntimePresentationContent special, UserOptions options,
        string systemLocale, IDiagnosticSink? diagnostics = null, LanguageWarnings? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(special);
        return new(LoadFont(), special.LoadLanguage(options, systemLocale, diagnostics, warnings));

        IndexedSpriteFont LoadFont()
        {
            var fontPath = "Language/" + special.FontName;
            using var input = Open(fontPath);
            if (input is null) return IndexedInterfaceFont.Create();
            var root = ReadMap(input, fontPath, diagnostics);
            if (!root.TryGet("fonts", out var node) || node is not YamlSequenceNode sequence)
                throw new InvalidDataException("Font.dat requires a fonts sequence.");
            var definition = sequence.Items.OfType<YamlMappingNode>().FirstOrDefault(m => m.ReadString("id", "") == "FONT_SMALL");
            if (definition is null) return IndexedInterfaceFont.Create();
            var width = definition.ReadInt32("width", 0);
            var height = definition.ReadInt32("height", 0);
            var spacing = definition.ReadInt32("spacing", 0);
            if (!definition.TryGet("images", out node) || node is not YamlSequenceNode images)
                throw new InvalidDataException("FONT_SMALL requires an images sequence.");
            var projected = new List<IndexedSpriteFontImage>();
            foreach (var image in images.Items)
            {
                var map = image as YamlMappingNode ?? throw new InvalidDataException("Font images must be mappings.");
                var path = "Language/" + map.ReadString("file", "");
                using var bytes = Open(path) ?? throw new FileNotFoundException("Font image is missing.", path);
                var data = BinaryDataReader.FromStream(bytes);
                var decoded = path.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase)
                    ? IndexedBmpCodec.Decode(data) : IndexedPngCodec.Decode(data);
                var surface = new IndexedSurface(decoded.Width, decoded.Height);
                decoded.Pixels.Span.CopyTo(surface.Pixels);
                projected.Add(new(surface, map.ReadInt32("width", width), map.ReadInt32("height", height),
                    map.ReadInt32("spacing", spacing), map.ReadString("chars", "").TrimEnd('\r', '\n')));
            }
            var mono = definition.TryGet("monospace", out var monospace) && YamlValueReader.ReadBoolean(monospace!);
            return new(projected, mono);
        }

        Stream? Open(string relativePath)
        {
            return files.TryGet(relativePath, out var file) ? file!.OpenRead() : null;
        }
    }

    private static YamlMappingNode ReadMap(Stream input, string name, IDiagnosticSink? diagnostics)
    {
        var document = YamlCompatibilityReader.Parse(input, name);
        YamlCompatibilityReader.ReportLegacyEncoding(document, diagnostics);
        return document.Documents.Count == 1 && document.Documents[0].Root is YamlMappingNode map
            ? map : throw new InvalidDataException($"'{name}' requires one YAML mapping.");
    }
}
