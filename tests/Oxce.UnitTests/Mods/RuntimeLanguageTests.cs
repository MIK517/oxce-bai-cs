using System.Text;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Core.Text;
using Oxce.FixtureSupport;
using Oxce.Mods;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Mods;

/// <summary>The language service: Language.cpp, Game::loadLanguages, LanguagePlurality and LocalizedText (Phase 8 branch 1 S6).</summary>
public sealed class RuntimeLanguageTests
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> NoExtra =
        new Dictionary<string, IReadOnlyDictionary<string, string>>();

    private static RuntimeLanguage Load(string option, Dictionary<string, string?[]> files,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? extra = null, int wordWrap = 0, string locale = "en-US") =>
        RuntimeLanguage.Load(option, wordWrap, locale,
            path => files.TryGetValue(path, out var slice) ? slice.Select(text => text is null ? null : Encoding.UTF8.GetBytes(text)).ToArray() : [null, null],
            path => files.TryGetValue(path, out var slice) && slice.Any(text => text is not null), extra ?? NoExtra);

    [Fact]
    public void FilesLoadInLockstepPerLayerWithTheChosenLanguageOverEnglishAndExtraStringsLast()
    {
        var language = Load("de", new()
        {
            ["Language/en-US.yml"] = ["en-US:\n  A: en0\n  B: en0\n  C: en0\n  D: en0\n", "en-US:\n  C: en1\n  G: en1\n  H: en1\n"],
            ["Language/de.yml"] = ["de:\n  A: de0\n  B: \"\"\n  C: de0\n", null],
            ["Language/OXCE/en-US.yml"] = ["en-US:\n  B: oxce-en0\n  G: oxce-en0\n", null],
            ["Language/OXCE/de.yml"] = ["de:\n  H: oxce-de0\n", null],
            ["Language/Technical/de.yml"] = [null, "D: tech-de1\n"],
        }, new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["de"] = new Dictionary<string, string> { ["E"] = "" },
            ["en-US"] = new Dictionary<string, string> { ["E"] = "extra-en", ["F"] = "f{NEWLINE}g{SMALLLINE}h{ALT}i" },
        });

        Assert.Equal("de", language.Id);
        Assert.Equal("de0", language.GetString("A").Text);
        // An empty file value is skipped; the OXCE folder's en-US comes after Language/de.yml in the same layer.
        Assert.Equal("oxce-en0", language.GetString("B").Text);
        // Lockstep: layer 1's en-US replaces layer 0's de (not all en-US first) ...
        Assert.Equal("en1", language.GetString("C").Text);
        Assert.Equal("en1", language.GetString("H").Text);
        // ... and layer 1's Language/ replaces layer 0's OXCE/ (layer-major, not folder-major).
        Assert.Equal("en1", language.GetString("G").Text);
        // A file without a language key is its own map.
        Assert.Equal("tech-de1", language.GetString("D").Text);
        // An empty extraStrings value is kept, the chosen language's after en-US's.
        Assert.Equal("", language.GetString("E").Text);
        Assert.Equal("f\ng\x02h\x01i", language.GetString("F").Text);
    }

    [Fact]
    public void TheFiveFoldersLoadInTheReferencesOrder()
    {
        // Game::loadLanguages: Language/, Android/, OXCE/, BOXCE/, Technical/. Key n is in the first n folders, so the last of them gives its value.
        string[] folders = ["", "Android/", "OXCE/", "BOXCE/", "Technical/"];
        var files = folders.Select((folder, index) => (Path: $"Language/{folder}en-US.yml",
                Text: string.Concat(Enumerable.Range(index + 1, folders.Length - index).Select(key => $"K{key}: \"{index}\"\n"))))
            .ToDictionary(static file => file.Path, static file => new string?[] { file.Text });
        var language = Load("en-US", files);

        Assert.Equal(["0", "1", "2", "3", "4"], Enumerable.Range(1, 5).Select(key => language.GetString("K" + key).Text));
    }

    [Fact]
    public void AFileThatIsNotUtf8IsReadAndReported()
    {
        var diagnostics = new Oxce.Core.Diagnostics.DiagnosticCollector();
        var language = RuntimeLanguage.Load("en-US", 0, "en-US",
            static path => path == "Language/en-US.yml" ? [[(byte)'A', (byte)':', (byte)' ', 0xE9, (byte)'\n']] : [null], static _ => true, NoExtra, diagnostics);

        Assert.Equal("\u00E9", language.GetString("A").Text);
        Assert.Equal(Oxce.Formats.Yaml.YamlCompatibilityReader.LegacyEncodingCode, Assert.Single(diagnostics.Snapshot()).Code);
    }

    [Fact]
    public void TheLanguageFallsBackToEnglishOrTheSystemLocale()
    {
        var files = new Dictionary<string, string?[]> { ["Language/en-US.yml"] = ["A: a\n", null], ["Language/de.yml"] = ["A: de\n", null], ["Language/pt.yml"] = ["A: pt\n", null] };
        Assert.Equal("en-US", Load("fr", files).Id);
        Assert.Equal("a", Load("fr", files).GetString("A").Text);
        Assert.Equal("de", RuntimeLanguage.Resolve("", "de-AT", path => files.ContainsKey(path)));
        // pt is not a supported language: pt-BR without its file falls back to en-US.
        Assert.Equal("en-US", RuntimeLanguage.Resolve("", "pt-BR", path => files.ContainsKey(path)));
        Assert.Equal("en-US", RuntimeLanguage.Resolve("", "xx-YY", path => files.ContainsKey(path)));
        files["Language/pt-BR.yml"] = ["A: br\n", null];
        Assert.Equal("pt-BR", RuntimeLanguage.Resolve("", "pt-BR", path => files.ContainsKey(path)));
        // The option is taken whenever its file exists, supported or not.
        files["Language/xx.yml"] = ["A: x\n", null];
        Assert.Equal("xx", RuntimeLanguage.Resolve("xx", "en-US", path => files.ContainsKey(path)));
    }

    [Fact]
    public void PluralFormsFallBackFromZeroToTheLanguagesFormToOther()
    {
        var language = Load("ru", new()
        {
            ["Language/en-US.yml"] = [null, null],
            ["Language/ru.yml"] = ["ru:\n  X:\n    zero: none\n    one: \"{N} one\"\n    few: \"{N} few\"\n    other: \"{N} other\"\n  Y:\n    other: \"{N} y\"\n" +
                "  M:\n    many: \"{N} many\"\n    other: \"{N} other\"\n    few: \"\"\n    one: [a]\n  Q: [a]\n  S_MALE: he\n  S_FEMALE: she\n", null],
        });

        Assert.Equal("none", language.GetString("X", 0).Text);
        Assert.Equal("21 one", language.GetString("X", 21).Text);
        Assert.Equal("22 few", language.GetString("X", 22).Text);
        // "many" is missing: _other.
        Assert.Equal("5 other", language.GetString("X", 5).Text);
        Assert.Equal("0 y", language.GetString("Y", 0).Text);
        // A singular lookup of a plural key: the form of uint.MaxValue, many in Russian, {N} left in place.
        Assert.Equal("{N} y", language.GetString("Y").Text);
        Assert.Equal("{N} many", language.GetString("M").Text);
        // An empty or non-scalar plural form is skipped; a sequence value is ignored.
        Assert.Equal("2 other", language.GetString("M", 2).Text);
        Assert.Equal("1 other", language.GetString("M", 1).Text);
        Assert.Equal("Q", language.GetString("Q").Text);
        Assert.Equal("he", language.GetString("S", female: false).Text);
        Assert.Equal("she", language.GetString("S", female: true).Text);
        Assert.Equal("", language.GetString("", 3).Text);
        Assert.Equal("Z", language.GetString("Z").Text);
        Assert.Equal("Z", language.GetString("Z", 3).Text);
        Assert.Equal("", language.GetString("").Text);
        Assert.Equal("T_MALE", language.GetString("T", female: false).Text);
    }

    [Theory]
    [InlineData("en-US", 0u, "_other")]
    [InlineData("en-US", 1u, "_one")]
    [InlineData("fr", 0u, "_one")]
    [InlineData("hu", 1u, "_other")]
    [InlineData("ru", 11u, "_many")]
    [InlineData("ru", 112u, "_many")]
    [InlineData("uk", 103u, "_few")]
    [InlineData("cs", 3u, "_few")]
    [InlineData("sk", 22u, "_other")]
    [InlineData("pl", 21u, "_many")]
    [InlineData("pl", 1u, "_one")]
    [InlineData("pl", 24u, "_few")]
    [InlineData("ro", 0u, "_few")]
    [InlineData("ro", 119u, "_few")]
    [InlineData("ro", 120u, "_other")]
    [InlineData("hr", 21u, "_one")]
    [InlineData("hr", 5u, "_other")]
    [InlineData("zh-TW", 1u, "_other")]
    [InlineData("zh-CN", 1u, "_other")]
    [InlineData("ja", 1u, "_other")]
    [InlineData("ko", 1u, "_other")]
    [InlineData("tr", 1u, "_other")]
    [InlineData("fr-CA", 0u, "_one")]
    [InlineData("fr", 2u, "_other")]
    [InlineData("hr", 3u, "_few")]
    [InlineData("hr", 13u, "_other")]
    [InlineData("cs", 1u, "_one")]
    [InlineData("sk", 1u, "_one")]
    [InlineData("ro", 1u, "_one")]
    [InlineData("ru", uint.MaxValue, "_many")]
    [InlineData("pl", uint.MaxValue, "_many")]
    public void PluralitySuffixesFollowTheLanguagesRules(string language, uint n, string suffix) =>
        Assert.Equal(suffix, LanguagePlurality.GetSuffix(language, n));

    [Fact]
    public void WrappingAndTheLanguageListFollowTheReference()
    {
        var files = new Dictionary<string, string?[]> { ["Language/ja.yml"] = ["A: a\n"] };
        Assert.Equal(TextWrapping.Letters, Load("ja", files).Wrapping);
        Assert.Equal(TextWrapping.Words, Load("ja", files, wordWrap: 1).Wrapping);
        Assert.Equal(TextWrapping.Words, Load("de", files).Wrapping);
        Assert.Equal(TextWrapping.Letters, Load("de", files, wordWrap: 2).Wrapping);
        // Another value is kept, as Language keeps it; Text wraps by neither rule.
        Assert.Equal((TextWrapping)3, Load("de", files, wordWrap: 3).Wrapping);
        // FileMap::filterFiles needs one character before ".yml" and no dot; fileNameToId upper-cases ASCII only.
        Assert.Equal([("abyml", "abyml"), ("de", "Deutsch"), ("en-US", "English (US)"), ("xx-YYé", "xx-YYé")],
            RuntimeLanguage.GetList(["en-us.yml", "de.yml", "xx-yyé.YML", "font.dat", ".yml", "abyml"]));
    }

    [Fact]
    public void ArgumentsReplaceEachMarkerInTurn()
    {
        var text = new LocalizedText("{0} {1} {0} {2}").Arg("a{1}").Arg(5).Arg("c");
        // The value of {0} is not searched again for {0}, but {1} is replaced in it afterwards.
        Assert.Equal("a5 5 a5 c", text.Text);
        // A missing marker still moves to the next one.
        Assert.Equal("x y", new LocalizedText("x {1}").Arg("skipped").Arg("y").Text);
    }

    [Fact]
    public void UnicodeHelpersFormatAndDecodeAsTheReference()
    {
        Assert.Equal("$1\u00A0234\u00A0567", UnicodeText.FormatFunding(1234567, "$"));
        Assert.Equal("-123\u20AC", UnicodeText.FormatNumber(-123, "\u20AC"));
        Assert.Equal("-1\u00A0000", UnicodeText.FormatNumber(-1000));
        Assert.Equal("12%", UnicodeText.FormatPercentage(12));
        Assert.Equal("aaXaa", UnicodeText.Replace("aXa", "X", "aXa"));
        Assert.Equal([0x41, 0x20AC, 0x1F4A9], UnicodeText.ToCodePoints("A\u20AC\U0001F4A9"));
        // A lead byte without its continuation is cut short by the next lead byte.
        Assert.Equal([0x05, 0x41], UnicodeText.ConvUtf8ToUtf32([0xC5, 0x41]));
        // A code point past U+10FFFF is dropped before a non-continuation byte and kept at the end.
        Assert.Equal([0x41], UnicodeText.ConvUtf8ToUtf32([0xF7, 0xBF, 0xBF, 0xBF, 0x41]));
        Assert.Equal([0x1FFFFF], UnicodeText.ConvUtf8ToUtf32([0xF7, 0xBF, 0xBF, 0xBF]));
        Assert.Equal("x", default(LocalizedText).Arg("x").Text + "x");
        Assert.True(UnicodeText.IsLinebreak(UnicodeText.SmallLine) && UnicodeText.IsSpace(0xA0) && !UnicodeText.IsPrintable(0xA0));
    }

    [Fact]
    public void AKeyThatIsMissingOrReadAsSingularIsWarnedAboutOnceOverEveryLanguageLoaded()
    {
        var diagnostics = new DiagnosticCollector();
        var warnings = new LanguageWarnings(diagnostics, static key => key.StartsWith("PORT_", StringComparison.Ordinal));
        RuntimeLanguage Language(string id) => RuntimeLanguage.Load(id, 0, "en-US",
            path => path is "Language/en-US.yml" ? [Encoding.UTF8.GetBytes("en-US:\n  A: a\n  P:\n    one: \"{N} p\"\n    other: \"{N} ps\"\n")] : [null],
            static _ => true, NoExtra, warnings: warnings);

        var english = Language("en-US");
        // Found, empty, the port's own, and a number in its form: no warning.
        _ = (english.GetString("A"), english.GetString(""), english.GetString("PORT_X"), english.GetString("P", 2), english.GetString("P", 0));
        Assert.Empty(diagnostics.Snapshot());

        _ = (english.GetString("MISSING"), english.GetString("MISSING"), english.GetString("P"), english.GetString("P"), english.GetString("NAME", female: true));
        var german = Language("de");
        _ = (german.GetString("MISSING", 3), german.GetString("P"), german.GetString("OTHER", 1));
        Assert.Equal(
            [
                (ModDiagnosticCodes.MissingString, "MISSING not found in en-US"),
                (ModDiagnosticCodes.PluralString, "P has plural format in ``en-US``. Code assumes singular format."),
                (ModDiagnosticCodes.MissingString, "NAME_FEMALE not found in en-US"),
                (ModDiagnosticCodes.MissingString, "OTHER not found in de"),
            ],
            diagnostics.Snapshot().Select(static item => (item.Code, item.Message)));
        Assert.All(diagnostics.Snapshot(), static item => Assert.Equal(DiagnosticSeverity.Warning, item.Severity));
    }

    [Fact]
    public void ThePresentationProjectionLoadsTheLanguageOfTheOptions()
    {
        using var fixture = new TemporaryModFixture("extraStrings:\n  - type: en-US\n    strings:\n      STR_X: \"x{ALT}\"\n");
        RuntimePresentationResourcesTests.Write(fixture, "Language/en-US.yml", Encoding.UTF8.GetBytes("en-US:\n  STR_Y: y\n"));
        var presentation = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content.Presentation;
        var language = presentation.LoadLanguage(UserOptions.Defaults.With("language", "de"), "de-DE");

        Assert.Equal("en-US", language.Id);
        Assert.Equal("x\x01", language.GetString("STR_X").Text);
        Assert.Equal("y", language.GetString("STR_Y").Text);
        // A language option the file catalog cannot look up is a missing file, as in the reference.
        foreach (var option in new[] { "a:b", "../x", "x//y" })
            Assert.Equal("en-US", presentation.LoadLanguage(UserOptions.Defaults.With("language", option), "de-DE").Id);
    }
}
