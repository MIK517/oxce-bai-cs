using Oxce.Formats.Yaml;
using Xunit;

namespace Oxce.UnitTests.Formats;

public sealed class YamlCompatibilityWriterTests
{
    [Fact]
    public void EmitIsDeterministicAndRoundTripsMultipleDocuments()
    {
        const string yaml = """
            defaults: &defaults
              enabled: true
              label: "null"
            copy: *defaults
            emptyMap: {}
            emptySequence: []
            ---
            name: Commander
            """;
        var documents = YamlCompatibilityReader.Parse(yaml, "roundtrip.yml");

        var first = YamlCompatibilityWriter.Emit(documents);
        var second = YamlCompatibilityWriter.Emit(documents);
        var reparsed = YamlCompatibilityReader.Parse(first, "emitted.yml");

        Assert.Equal(first, second);
        Assert.Equal(2, reparsed.Documents.Count);
        Assert.Contains("---\n", first, StringComparison.Ordinal);
        var root = Assert.IsType<YamlMappingNode>(reparsed.Documents[0].Root);
        var defaults = Assert.IsType<YamlMappingNode>(Required(root, "defaults"));
        var copy = Assert.IsType<YamlMappingNode>(Required(root, "copy"));
        Assert.Same(defaults, copy);
        Assert.Equal("null", YamlValueReader.ReadString(Required(defaults, "label")));
    }

    [Fact]
    public void EmitQuotesAmbiguousAndControlScalars()
    {
        const string yaml = "plain: value\nambiguous: \"null\"\ncontrol: \"line\\nfeed\"\n";
        var documents = YamlCompatibilityReader.Parse(yaml, "quotes.yml");

        var emitted = YamlCompatibilityWriter.Emit(documents);

        Assert.Contains("plain: value\n", emitted, StringComparison.Ordinal);
        Assert.Contains("ambiguous: \"null\"\n", emitted, StringComparison.Ordinal);
        Assert.Contains("control: \"line\\nfeed\"\n", emitted, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(" leading", YamlScalarStyle.Plain)]
    [InlineData("trailing ", YamlScalarStyle.Plain)]
    [InlineData("Base:", YamlScalarStyle.Plain)]
    [InlineData("a\u007Fb", YamlScalarStyle.Plain)]
    [InlineData("c1\u0090control", YamlScalarStyle.Plain)]
    [InlineData("line\u2028separator", YamlScalarStyle.Plain)]
    [InlineData("next\u0085line", YamlScalarStyle.Plain)]
    [InlineData("bom\uFEFF", YamlScalarStyle.Plain)]
    [InlineData("two\nlines", YamlScalarStyle.SingleQuoted)]
    [InlineData("tab\there", YamlScalarStyle.SingleQuoted)]
    [InlineData("it's", YamlScalarStyle.SingleQuoted)]
    public void EmittedScalarsRoundTripExactly(string value, YamlScalarStyle style)
    {
        var span = new Oxce.Core.Diagnostics.SourceSpan("generated", new(1, 1, 0), new(1, 1, 0));
        var root = new YamlMappingNode(span,
        [
            new YamlMappingEntry(new YamlScalarNode(span, value, style), new YamlScalarNode(span, value, style)),
        ]);
        var documents = new YamlDocumentSet("generated", [new YamlDocument(root, span)]);

        var emitted = YamlCompatibilityWriter.Emit(documents);
        var reparsed = Assert.IsType<YamlMappingNode>(
            YamlCompatibilityReader.Parse(emitted, "emitted.yml").Documents[0].Root);

        var entry = Assert.Single(reparsed.Entries);
        Assert.Equal(value, YamlValueReader.ReadString(entry.Key));
        Assert.Equal(value, YamlValueReader.ReadString(entry.Value));
    }

    [Fact]
    public void EmitEnforcesByteAndDepthLimits()
    {
        var flat = YamlCompatibilityReader.Parse("value: abc\n", "flat.yml");
        var nested = YamlCompatibilityReader.Parse("outer:\n  inner:\n    value: 1\n", "nested.yml");

        Assert.Throws<YamlFormatException>(() => YamlCompatibilityWriter.Emit(
            flat,
            new YamlWriteOptions { MaxBytes = 4 }));
        Assert.Throws<YamlFormatException>(() => YamlCompatibilityWriter.Emit(
            nested,
            new YamlWriteOptions { MaxDepth = 2 }));
    }

    [Theory]
    [InlineData("a: 1\n")]
    [InlineData("defaults: &d\n  on: true\n  list: [1, [2, 3], {k: v}]\ncopy: *d\nempty: {}\nnone:\n---\n- x\n- y: [~, '']\n- - z\n")]
    [InlineData("--- []\n--- text\n")]
    public void EmitCountsNodesAsTheReaderDoes(string yaml)
    {
        var documents = YamlCompatibilityReader.Parse(yaml, "nodes.yml");
        var nodes = Enumerable.Range(1, 100).First(limit => Reads(yaml, limit));

        var emitted = YamlCompatibilityWriter.Emit(documents, new YamlWriteOptions { MaxNodes = nodes });

        Assert.True(Reads(emitted, nodes));
        if (nodes > 1)
            Assert.Throws<YamlFormatException>(() => YamlCompatibilityWriter.Emit(documents, new YamlWriteOptions { MaxNodes = nodes - 1 }));

        static bool Reads(string text, int limit)
        {
            try { YamlCompatibilityReader.Parse(text, "nodes.yml", new YamlReadOptions { MaxNodes = limit }); return true; }
            catch (YamlFormatException) { return false; }
        }
    }

    private static YamlNode Required(YamlMappingNode mapping, string key)
    {
        Assert.True(mapping.TryGet(key, out var value));
        return Assert.IsAssignableFrom<YamlNode>(value);
    }
}
