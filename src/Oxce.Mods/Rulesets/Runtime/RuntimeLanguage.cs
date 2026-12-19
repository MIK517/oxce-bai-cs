using System.Collections.Frozen;
using System.Globalization;
using Oxce.Core.Diagnostics;
using Oxce.Core.Text;
using Oxce.Formats.Yaml;

namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>Language.h's TextDirection.</summary>
public enum TextDirection { LeftToRight, RightToLeft }

/// <summary>
/// Language.h's TextWrapping, the <c>wordwrap</c> option's values. Another option value is kept as it is, as
/// Language's constructor keeps it; <c>Text</c> then wraps by neither rule (Text::processText takes neither branch).
/// </summary>
public enum TextWrapping { Auto = 0, Words = 1, Letters = 2 }

/// <summary>
/// Language::getString's warnings, each key once for as long as the game runs (the static <c>notFoundIds</c>): one object outlives the languages loaded one after another.
/// </summary>
/// <param name="diagnostics">Where the warnings go.</param>
/// <param name="expected">The keys whose absence is no fault: the port's own, which have their English in the code.</param>
public sealed class LanguageWarnings(IDiagnosticSink diagnostics, Func<string, bool>? expected = null)
{
    private readonly IDiagnosticSink _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);

    internal void ReportMissing(string id, string language) =>
        Report(id, ModDiagnosticCodes.MissingString, $"{id} not found in {language}");

    internal void ReportPlural(string id, string language) =>
        Report(id, ModDiagnosticCodes.PluralString, $"{id} has plural format in ``{language}``. Code assumes singular format.");

    private void Report(string id, string code, string message)
    {
        if (expected?.Invoke(id) == true) return;
        lock (_reported)
        {
            if (!_reported.Add(id)) return;
        }
        _diagnostics.Report(new DiagnosticEvent(code, DiagnosticSeverity.Warning, message));
    }
}

/// <summary>
/// Language and Game::loadLanguages: the strings of the chosen language over en-US's, from each mod's
/// <c>Language/</c>, <c>Language/Android/</c>, <c>Language/OXCE/</c>, <c>Language/BOXCE/</c> and
/// <c>Language/Technical/</c> files, then the <c>extraStrings</c> rules.
/// </summary>
public sealed class RuntimeLanguage
{
    public const string DefaultLanguage = "en-US";

    private static readonly string[] Folders = ["Language/", "Language/Android/", "Language/OXCE/", "Language/BOXCE/", "Language/Technical/"];

    /// <summary>Language::_names: the supported languages and their names.</summary>
    public static FrozenDictionary<string, string> Names { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["en-US"] = "English (US)",
        ["en-GB"] = "English (UK)",
        ["bg"] = "Български",
        ["ca-ES"] = "Català",
        ["cs"] = "Česky",
        ["cy"] = "Cymraeg",
        ["da"] = "Dansk",
        ["de"] = "Deutsch",
        ["el"] = "Ελληνικά",
        ["et"] = "Eesti",
        ["es-ES"] = "Español (ES)",
        ["es-419"] = "Español (AL)",
        ["fr"] = "Français (FR)",
        ["fr-CA"] = "Français (CA)",
        ["fi"] = "Suomi",
        ["ga"] = "Gaeilge",
        ["hr"] = "Hrvatski",
        ["hu"] = "Magyar",
        ["it"] = "Italiano",
        ["is"] = "Íslenska",
        ["ja"] = "日本語",
        ["ko"] = "한국어",
        ["lb"] = "Lëtzebuergesch",
        ["lv"] = "Latviešu",
        ["nl"] = "Nederlands",
        ["no"] = "Norsk",
        ["pl"] = "Polski",
        ["pt-BR"] = "Português (BR)",
        ["pt-PT"] = "Português (PT)",
        ["ro"] = "Română",
        ["ru"] = "Русский",
        ["sk"] = "Slovenčina",
        ["sl"] = "Slovenščina",
        ["sv"] = "Svenska",
        ["tr"] = "Türkçe",
        ["uk"] = "Українська",
        ["vi"] = "Tiếng Việt",
        ["zh-CN"] = "中文",
        ["zh-TW"] = "文言",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly string[] Cjk = ["ja", "ko", "zh-CN", "zh-TW"];

    private readonly Dictionary<string, string> _strings = new(StringComparer.Ordinal);

    private readonly LanguageWarnings? _warnings;

    private RuntimeLanguage(string id, int wordWrapOption, LanguageWarnings? warnings)
    {
        Id = id;
        _warnings = warnings;
        // Language::_rtl is empty in the reference.
        Direction = TextDirection.LeftToRight;
        Wrapping = wordWrapOption switch
        {
            0 => Cjk.Contains(id) ? TextWrapping.Letters : TextWrapping.Words,
            _ => (TextWrapping)wordWrapOption,
        };
    }

    /// <summary>The language loaded, which Game::loadLanguages writes back to the <c>language</c> option.</summary>
    public string Id { get; }

    public TextDirection Direction { get; }
    public TextWrapping Wrapping { get; }

    /// <summary>The loaded strings by key, the tokens already in place.</summary>
    public IReadOnlyDictionary<string, string> Strings => _strings;

    /// <summary>
    /// Game::loadLanguages' choice: the <c>language</c> option when its file exists, else en-US; without the option, the
    /// system locale, then its language part, when supported and present, else en-US.
    /// </summary>
    public static string Resolve(string languageOption, string systemLocale, Func<string, bool> fileExists)
    {
        ArgumentNullException.ThrowIfNull(languageOption);
        ArgumentNullException.ThrowIfNull(systemLocale);
        ArgumentNullException.ThrowIfNull(fileExists);
        if (languageOption.Length > 0)
            return fileExists("Language/" + languageOption + ".yml") ? languageOption : DefaultLanguage;
        var dash = systemLocale.IndexOf('-', StringComparison.Ordinal);
        var language = dash < 0 ? systemLocale : systemLocale[..dash];
        if (Names.ContainsKey(systemLocale) && fileExists("Language/" + systemLocale + ".yml")) return systemLocale;
        if (Names.ContainsKey(language) && fileExists("Language/" + language + ".yml")) return language;
        return DefaultLanguage;
    }

    /// <param name="languageOption">The <c>language</c> option; empty to detect it from <paramref name="systemLocale"/>.</param>
    /// <param name="wordWrapOption">The <c>wordwrap</c> option (<see cref="TextWrapping"/>).</param>
    /// <param name="systemLocale">CrossPlatform::getLocale: a name such as <c>pt-BR</c>.</param>
    /// <param name="readSlice">FileMap::getSlice: a file's bytes in each mod layer, in load order, null where absent.</param>
    /// <param name="fileExists">FileMap::fileExists.</param>
    /// <param name="extraStrings">The <c>extraStrings</c> rules by language.</param>
    /// <param name="diagnostics">Told of a file that is not UTF-8.</param>
    /// <param name="warnings">Told of the keys <see cref="GetString(string)"/> does not find.</param>
    public static RuntimeLanguage Load(string languageOption, int wordWrapOption, string systemLocale,
        Func<string, IReadOnlyList<byte[]?>> readSlice, Func<string, bool> fileExists,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> extraStrings, IDiagnosticSink? diagnostics = null,
        LanguageWarnings? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(readSlice);
        ArgumentNullException.ThrowIfNull(extraStrings);
        var current = Resolve(languageOption, systemLocale, fileExists);
        var language = new RuntimeLanguage(current, wordWrapOption, warnings);
        var twoLanguages = current != DefaultLanguage;
        var defaults = Folders.Select(folder => readSlice(folder + DefaultLanguage + ".yml")).ToArray();
        var chosen = Folders.Select(folder => twoLanguages ? readSlice(folder + current + ".yml") : []).ToArray();
        // The slices are read in lockstep: per mod layer, each folder's en-US file and then its chosen-language file.
        var layers = defaults.Max(static slice => slice.Count);
        for (var layer = 0; layer < layers; layer++)
        {
            for (var folder = 0; folder < Folders.Length; folder++)
            {
                if (layer < defaults[folder].Count && defaults[folder][layer] is { } data) language.LoadFile(data, Folders[folder] + DefaultLanguage + ".yml", diagnostics);
                if (twoLanguages && layer < chosen[folder].Count && chosen[folder][layer] is { } other) language.LoadFile(other, Folders[folder] + current + ".yml", diagnostics);
            }
        }
        language.LoadRule(extraStrings, DefaultLanguage);
        if (twoLanguages) language.LoadRule(extraStrings, current);
        return language;
    }

    /// <summary>
    /// Language::getList: the IDs of the <c>yml</c> files, sorted, and their names. The caller passes the first layer's
    /// <c>Language</c> listing, as the reference reads <c>getVFolderContents("Language", 0)</c>.
    /// </summary>
    public static IReadOnlyList<(string Id, string Name)> GetList(IEnumerable<string> languageFolderFiles)
    {
        ArgumentNullException.ThrowIfNull(languageFolderFiles);
        var ids = languageFolderFiles
            // FileMap::filterFiles: a name longer than the extension and its dot whose last three characters are yml.
            .Where(static file => file.Length > 4 && file[^3..].Equals("yml", StringComparison.OrdinalIgnoreCase))
            .Select(FileNameToId).Order(StringComparer.Ordinal).ToList();
        return ids.Select(id => (id, Names.TryGetValue(id, out var name) ? name : id)).ToList();
    }

    // fileNameToId: the base name without extension, upper-cased after its first dash.
    private static string FileNameToId(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName.Replace('\\', '/').Split('/')[^1]);
        var dash = name.IndexOf('-', StringComparison.Ordinal);
        return dash < 0 ? name : name[..(dash + 1)] + AsciiUpper(name[(dash + 1)..]);
    }

    // toupper in the C locale: ASCII letters only.
    private static string AsciiUpper(string text) =>
        string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < source.Length; i++) span[i] = source[i] is >= 'a' and <= 'z' ? (char)(source[i] - 32) : source[i];
        });

    // Language::loadFile: the first entry's map when it is one (a file under a language key), else the root; an
    // empty value is skipped, a map's entries are plural forms.
    private void LoadFile(byte[] data, string path, IDiagnosticSink? diagnostics)
    {
        using var input = new MemoryStream(data, writable: false);
        var documents = YamlCompatibilityReader.Parse(input, path);
        YamlCompatibilityReader.ReportLegacyEncoding(documents, diagnostics);
        if (documents.Documents.Count == 0 || documents.Documents[0].Root is not YamlMappingNode root) return;
        var map = root.Entries.Count > 0 && root.Entries[0].Value is YamlMappingNode first ? first : root;
        foreach (var entry in map.Entries)
        {
            var key = YamlValueReader.ReadString(entry.Key);
            if (entry.Value is YamlScalarNode or YamlNullNode)
            {
                var value = YamlValueReader.ReadString(entry.Value);
                if (value.Length > 0) _strings[key] = LoadString(value);
            }
            else if (entry.Value is YamlMappingNode plural)
            {
                foreach (var form in plural.Entries)
                {
                    var value = form.Value is YamlScalarNode or YamlNullNode ? YamlValueReader.ReadString(form.Value) : string.Empty;
                    if (value.Length > 0) _strings[key + "_" + YamlValueReader.ReadString(form.Key)] = LoadString(value);
                }
            }
        }
    }

    // Language::loadRule: an empty extraStrings value is kept.
    private void LoadRule(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> extraStrings, string id)
    {
        if (!extraStrings.TryGetValue(id, out var strings)) return;
        foreach (var pair in strings.OrderBy(static pair => pair.Key, StringComparer.Ordinal)) _strings[pair.Key] = LoadString(pair.Value);
    }

    /// <summary>Language::loadString: <c>{NEWLINE}</c>, <c>{SMALLLINE}</c> and <c>{ALT}</c> as the tokens <c>Text</c> reads.</summary>
    public static string LoadString(string text)
    {
        text = UnicodeText.Replace(text, "{NEWLINE}", "\n");
        text = UnicodeText.Replace(text, "{SMALLLINE}", UnicodeText.SmallLine.ToString());
        return UnicodeText.Replace(text, "{ALT}", UnicodeText.ColorFlip.ToString());
    }

    /// <summary>Language::getString: the ID itself when empty or missing; a key only in plural form is looked up for <see cref="uint.MaxValue"/>, the language's form of that number (<c>_many</c> in ru, uk and pl, <c>_other</c> elsewhere) with <c>{N}</c> left in place.</summary>
    public LocalizedText GetString(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (id.Length == 0) return new LocalizedText(id);
        return _strings.TryGetValue(id, out var text) ? new LocalizedText(text) : GetString(id, uint.MaxValue);
    }

    /// <summary>
    /// Language::getString for a quantity: <c>_zero</c> for 0, then the language's form, then <c>_other</c>, else the
    /// ID; <c>{N}</c> becomes the number (not for <see cref="uint.MaxValue"/>, the singular lookup's fallback).
    /// </summary>
    public LocalizedText GetString(string id, uint n)
    {
        // The reference asserts a non-empty ID; its release build looks the suffixed keys up all the same.
        ArgumentNullException.ThrowIfNull(id);
        string? text = null;
        if (n == 0) _strings.TryGetValue(id + "_zero", out text);
        if (text is null) _strings.TryGetValue(id + LanguagePlurality.GetSuffix(Id, n), out text);
        if (text is null) _strings.TryGetValue(id + "_other", out text);
        if (text is null)
        {
            _warnings?.ReportMissing(id, Id);
            return new LocalizedText(id);
        }
        if (n == uint.MaxValue)
        {
            _warnings?.ReportPlural(id, Id);
            return new LocalizedText(text);
        }
        return new LocalizedText(UnicodeText.Replace(text, "{N}", n.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Language::getString for a soldier's gender: the <c>_MALE</c> or <c>_FEMALE</c> key.</summary>
    public LocalizedText GetString(string id, bool female) => GetString(id + (female ? "_FEMALE" : "_MALE"));
}
