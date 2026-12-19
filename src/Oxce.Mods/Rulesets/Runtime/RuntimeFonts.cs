using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text;
using Oxce.Formats.Yaml;

namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>Where a character is drawn from: an image of its font and the character's rectangle in it (Font::init).</summary>
public readonly record struct RuntimeFontGlyph(int Image, int X, int Y, int Width, int Height);

/// <summary>One image of a font (Font.cpp's <c>FontImage</c>): the cell size, the spacing and the image's pixels.</summary>
public sealed class RuntimeFontImage
{
    internal RuntimeFontImage(int width, int height, int spacing, RuntimeImage image)
    {
        Width = width;
        Height = height;
        Spacing = spacing;
        Image = image;
    }

    /// <summary>The cell width; the image itself keeps its file's size.</summary>
    public int Width { get; }

    public int Height { get; }
    public int Spacing { get; }
    public RuntimeImage Image { get; }
}

/// <summary>A font of <c>Mod::_fonts</c> (Font.cpp): its images and the glyph of each character.</summary>
public sealed class RuntimeFont
{
    /// <summary>Unicode::TOK_NBSP, the non-breaking space.</summary>
    public const int NonBreakingSpace = 0xA0;

    internal RuntimeFont(string id, bool monospace, ImmutableArray<RuntimeFontImage> images, FrozenDictionary<int, RuntimeFontGlyph> glyphs)
    {
        Id = id;
        Monospace = monospace;
        Images = images;
        Glyphs = glyphs;
    }

    private static readonly Lazy<RuntimeFont> LoadedTerminal = new(RuntimeFonts.LoadTerminal);

    /// <summary>Font::loadTerminal: the start screen's monospace font of 9x16 cells in colour 1, embedded, as it is drawn before any content is loaded.</summary>
    public static RuntimeFont Terminal => LoadedTerminal.Value;

    public string Id { get; }
    public bool Monospace { get; }
    public ImmutableArray<RuntimeFontImage> Images { get; }

    /// <summary>The glyph of each mapped character (a UTF-32 code point).</summary>
    public FrozenDictionary<int, RuntimeFontGlyph> Glyphs { get; }

    /// <summary>Font::getWidth, getHeight and getSpacing: the first image's.</summary>
    public int Width => Images[0].Width;

    public int Height => Images[0].Height;
    public int Spacing => Images[0].Spacing;

    /// <summary>Font::getChar: an unmapped character draws as <c>?</c>.</summary>
    public RuntimeFontGlyph GetChar(int character) =>
        Glyphs.TryGetValue(character, out var glyph) ? glyph
        : Glyphs.TryGetValue('?', out glyph) ? glyph
        : throw new InvalidOperationException($"Font {Id} maps neither U+{character:X4} nor '?'.");

    /// <summary>Font::getCharSize: a printable character's glyph plus its image's spacing, else the blank widths.</summary>
    public (int Width, int Height) GetCharSize(int character)
    {
        if (character > 32 && character != NonBreakingSpace)
        {
            var glyph = GetChar(character);
            var spacing = Images[glyph.Image].Spacing;
            return (glyph.Width + spacing, glyph.Height + spacing);
        }
        var width = Monospace ? Width + Spacing
            : character == NonBreakingSpace ? Width / 4
            : character == '\t' ? Width * 3 / 4
            : Width / 2;
        return (width, Height + Spacing);
    }
}

/// <summary>
/// Mod::loadExtraResources' fonts: the <c>fonts</c> list of <c>Language/&lt;fontName&gt;</c>, each read by Font::load
/// with its images from <c>Language/</c>, and Font::init's glyph rectangles.
/// </summary>
public static class RuntimeFonts
{
    private const string TerminalChars =
        " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~";

    internal static RuntimeFont LoadTerminal()
    {
        const int width = 288, height = 48, stride = width / 8, headerSize = 62;
        using var stream = typeof(RuntimeFonts).Assembly.GetManifestResourceStream("DosFont.bmp")
            ?? throw new InvalidOperationException("The terminal font is not embedded.");
        var data = new byte[headerSize + stride * height];
        stream.ReadExactly(data);
        // A bottom-up 1-bit BMP of black and white, which SDL maps to TerminalColors' two.
        var pixels = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            var row = data.AsSpan(headerSize + (height - 1 - y) * stride, stride);
            for (var x = 0; x < width; x++) pixels[y * width + x] = (byte)(row[x / 8] >> (7 - x % 8) & 1);
        }
        var image = new RuntimeFontImage(9, 16, 0, new RuntimeImage(width, height, pixels));
        var glyphs = new Dictionary<int, RuntimeFontGlyph>();
        Init(0, image, TerminalChars, monospace: true, glyphs);
        return new RuntimeFont("terminal", monospace: true, [image], glyphs.ToFrozenDictionary());
    }

    /// <param name="readFile">The bytes of a file in the virtual file system, or <see langword="null"/> when absent.</param>
    /// <returns>
    /// The fonts by ID; none when the font file is absent, as rule-only builds and fixture mods have none
    /// (<see cref="RuntimePresentationContent.GetFont"/> then throws the file map's exception, ADR 0049).
    /// </returns>
    public static FrozenDictionary<string, RuntimeFont> Load(string fontName, Func<string, byte[]?> readFile)
    {
        ArgumentNullException.ThrowIfNull(fontName);
        ArgumentNullException.ThrowIfNull(readFile);
        var path = "Language/" + fontName;
        if (readFile(path) is not { } data) return FrozenDictionary<string, RuntimeFont>.Empty;
        var documents = YamlCompatibilityReader.Parse(Encoding.UTF8.GetString(data), path);
        var fonts = new Dictionary<string, RuntimeFont>(StringComparer.Ordinal);
        if (documents.Documents.Count == 0 || documents.Documents[0].Root is not YamlMappingNode root ||
            !root.TryGet("fonts", out var list) || list is not YamlSequenceNode sequence)
            return fonts.ToFrozenDictionary(StringComparer.Ordinal);
        foreach (var item in sequence.Items)
        {
            if (item is not YamlMappingNode node) throw new YamlFormatException("Each font must be a mapping.", item.Span);
            var id = YamlValueReader.ReadString(node.TryGet("id", out var idNode) ? idNode!
                : throw new YamlFormatException("A font is missing 'id'.", node.Span));
            // Mod::loadExtraResources: a later font of the same ID replaces the earlier one.
            fonts[id] = Load(id, node, readFile);
        }
        return fonts.ToFrozenDictionary(StringComparer.Ordinal);
    }

    // Font::load: the font's width, height and spacing are the defaults of each image's own.
    private static RuntimeFont Load(string id, YamlMappingNode node, Func<string, byte[]?> readFile)
    {
        var width = YamlValueReader.ReadInt32(node, "width", 0);
        var height = YamlValueReader.ReadInt32(node, "height", 0);
        var spacing = YamlValueReader.ReadInt32(node, "spacing", 0);
        var monospace = node.TryGet("monospace", out var mono) && YamlValueReader.ReadBoolean(mono!);
        var images = ImmutableArray.CreateBuilder<RuntimeFontImage>();
        var glyphs = new Dictionary<int, RuntimeFontGlyph>();
        if (node.TryGet("images", out var list) && list is YamlSequenceNode sequence)
        {
            foreach (var item in sequence.Items)
            {
                if (item is not YamlMappingNode imageNode) throw new YamlFormatException("Each font image must be a mapping.", item.Span);
                var file = "Language/" + YamlValueReader.ReadString(imageNode, "file", string.Empty);
                var data = readFile(file) ?? throw RuntimeSurfaces.FileNotFound(file);
                var image = new RuntimeFontImage(YamlValueReader.ReadInt32(imageNode, "width", width),
                    YamlValueReader.ReadInt32(imageNode, "height", height), YamlValueReader.ReadInt32(imageNode, "spacing", spacing),
                    RuntimeImage.Decode(data));
                images.Add(image);
                Init(images.Count - 1, image, YamlValueReader.ReadString(imageNode, "chars", string.Empty), monospace, glyphs);
            }
        }
        if (images.Count == 0) throw new InvalidDataException($"Font {id} has no images.");
        return new RuntimeFont(id, monospace, images.ToImmutable(), glyphs.ToFrozenDictionary());
    }

    /// <summary>
    /// Font::init: the characters fill the image's cells row by row. A monospace glyph is its whole cell; otherwise the
    /// glyph spans the cell's first to last column holding a non-zero pixel (left and right stay -1 in an empty cell).
    /// </summary>
    private static void Init(int index, RuntimeFontImage image, string chars, bool monospace, Dictionary<int, RuntimeFontGlyph> glyphs)
    {
        if (image.Width <= 0 || image.Height <= 0)
            throw new InvalidDataException($"A font image needs a positive cell size, not {image.Width}x{image.Height}.");
        var length = image.Image.Width / image.Width;
        if (length <= 0) throw new InvalidDataException($"A font image of width {image.Image.Width} holds no {image.Width}-pixel cell.");
        var i = 0;
        foreach (var rune in chars.EnumerateRunes())
        {
            var startX = i % length * image.Width;
            var startY = i / length * image.Height;
            i++;
            if (monospace)
            {
                glyphs[rune.Value] = new RuntimeFontGlyph(index, startX, startY, image.Width, image.Height);
                continue;
            }
            int left = -1, right = -1;
            for (var x = startX; x < startX + image.Width; ++x)
                for (var y = startY; y < startY + image.Height && left == -1; ++y)
                    if (image.Image.GetPixel(x, y) != 0) left = x;
            for (var x = startX + image.Width - 1; x >= startX; --x)
                for (var y = startY + image.Height; y-- != startY && right == -1;)
                    if (image.Image.GetPixel(x, y) != 0) right = x;
            glyphs[rune.Value] = new RuntimeFontGlyph(index, left, startY, right - left + 1, image.Height);
        }
    }
}
