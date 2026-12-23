using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Oxce.Core.Graphics;
using Oxce.Formats.Binary;
using Oxce.Formats.Images;
using Oxce.Mods.Rulesets.Presentation;

namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>A named palette as <c>Mod::_palettes</c> holds it (Palette.cpp): its colour count is the file's.</summary>
public sealed class RuntimePalette
{
    internal RuntimePalette(string name, Rgba32[] colors)
    {
        Name = name;
        Colors = ImmutableArray.Create(colors);
    }

    public string Name { get; }

    public ImmutableArray<Rgba32> Colors { get; }
}

/// <summary>
/// The palettes the screens read, built as the reference builds <c>Mod::_palettes</c>: the game's from
/// <c>GEODATA/PALETTES.DAT</c> and <c>BACKPALS.DAT</c> (<c>Mod::loadVanillaResources</c>), TFTD's battlescape
/// palettes from <c>UFOGRAPH/D0-D3.LBM</c> (<c>Mod::loadBattlescapeResources</c>), then the <c>customPalettes</c>
/// rules and the <c>BACKUP_</c> copies of every <c>PAL_</c> palette (<c>Mod::loadExtraResources</c>). A file the
/// game lacks leaves its palettes out, as an empty folder does in the reference's file map.
/// </summary>
public static class RuntimePalettes
{
    public const string BackgroundPalettes = "BACKPALS.DAT";
    public const string Battlescape = "PAL_BATTLESCAPE";
    public const string BackupPrefix = "BACKUP_";
    private const string PalettePath = "GEODATA/PALETTES.DAT";
    private const string BackgroundPalettePath = "GEODATA/BACKPALS.DAT";
    private const int BackgroundColorCount = 128;
    private const int ColorCount = 256;

    /// <summary>Mod::loadVanillaResources: palettes 0-4 of PALETTES.DAT, in this order.</summary>
    public static ImmutableArray<string> GamePalettes { get; } =
        ["PAL_GEOSCAPE", "PAL_BASESCAPE", "PAL_GRAPHS", "PAL_UFOPAEDIA", "PAL_BATTLEPEDIA"];

    private static readonly string[] TftdImages = ["D0.LBM", "D1.LBM", "D2.LBM", "D3.LBM"];

    /// <summary>The battle's palettes of the depths, 1 to 3.</summary>
    internal static ImmutableArray<string> BattlescapeDepths { get; } = ["PAL_BATTLESCAPE_1", "PAL_BATTLESCAPE_2", "PAL_BATTLESCAPE_3"];
    private static readonly string[] TftdPalettes = [Battlescape, .. BattlescapeDepths];
    private static readonly Rgba32[] TftdBackColors = [new(0, 5, 4), new(0, 10, 34), new(2, 9, 24), new(2, 0, 24)];

    /// <summary>Mod::loadVanillaResources: PAL_BATTLESCAPE's last 16 colours are a greyish gradient.</summary>
    private static readonly Rgba32[] BattlescapeGradient =
    [
        new(140, 152, 148), new(132, 136, 140), new(116, 124, 132), new(108, 116, 124),
        new(92, 104, 108), new(84, 92, 100), new(76, 80, 92), new(56, 68, 84),
        new(48, 56, 68), new(40, 48, 56), new(32, 36, 48), new(24, 28, 32),
        new(16, 20, 24), new(8, 12, 16), new(3, 4, 8), new(3, 3, 6),
    ];

    /// <param name="readFile">The bytes of a file in the virtual file system, or <see langword="null"/> when absent.</param>
    /// <param name="customPalettes">The <c>customPalettes</c> rules by ID; applied in ID order, as the reference walks its <c>std::map</c>.</param>
    /// <param name="refuse">
    /// Told the rule ID and the reason of a custom palette the port refuses (a colour outside its palette, a missing JASC
    /// file); the rule is skipped whole. Without it a refusal throws <see cref="InvalidDataException"/>.
    /// </param>
    public static FrozenDictionary<string, RuntimePalette> Load(
        Func<string, byte[]?> readFile, IEnumerable<KeyValuePair<string, CustomPaletteRule>> customPalettes,
        Action<string, string>? refuse = null)
    {
        ArgumentNullException.ThrowIfNull(readFile);
        ArgumentNullException.ThrowIfNull(customPalettes);
        refuse ??= static (_, reason) => throw new InvalidDataException(reason);
        var palettes = new SortedDictionary<string, Rgba32[]>(StringComparer.Ordinal);
        if (readFile(PalettePath) is { } paletteData)
        {
            for (var index = 0; index < GamePalettes.Length; index++)
                palettes[GamePalettes[index]] = LoadDat(paletteData, ColorCount, XcomPaletteCodec.GetPaletteOffset(index));
            var battlescape = LoadDat(paletteData, ColorCount, XcomPaletteCodec.GetPaletteOffset(4));
            BattlescapeGradient.CopyTo(battlescape, XcomPaletteCodec.BackgroundColorStart + XcomPaletteCodec.ColorsPerBlock);
            palettes[Battlescape] = battlescape;
        }
        if (readFile(BackgroundPalettePath) is { } backgroundData)
            palettes[BackgroundPalettes] = LoadDat(backgroundData, BackgroundColorCount, 0);

        foreach (var (name, colors) in LoadTftdBattlescape(readFile)) palettes[name] = colors;

        foreach (var (id, rule) in customPalettes.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            if (Refusal(palettes, rule, readFile, out var data) is { } reason) refuse(id, reason);
            else ApplyCustom(palettes, rule, data);
        }

        foreach (var name in palettes.Keys.Where(static name => name.StartsWith("PAL_", StringComparison.Ordinal)).ToArray())
        {
            var backup = InitBlack();
            var source = palettes[name];
            for (var index = 0; index < source.Length; index++)
                SetColor(backup, index, source[index].Red, source[index].Green, source[index].Blue);
            palettes[BackupPrefix + name] = backup;
        }
        return palettes.ToFrozenDictionary(static pair => pair.Key, static pair => new RuntimePalette(pair.Key, pair.Value),
            StringComparer.Ordinal);
    }

    /// <summary>Mod::loadBattlescapeResources: TFTD's palettes of the battle by depth, as its images have them.</summary>
    internal static List<KeyValuePair<string, Rgba32[]>> LoadTftdBattlescape(Func<string, byte[]?> readFile)
    {
        var palettes = new List<KeyValuePair<string, Rgba32[]>>();
        for (var index = 0; index < TftdImages.Length; index++)
        {
            if (readFile("UFOGRAPH/" + TftdImages[index]) is not { } image) continue;
            var colors = new Rgba32[ColorCount];
            var source = IndexedLbmCodec.Decode(new BinaryDataReader(image)).Palette;
            for (var color = 0; color < Math.Min(source.Count, ColorCount); color++) colors[color] = source[color];
            colors[ColorCount - 1] = TftdBackColors[index];
            palettes.Add(new(TftdPalettes[index], SetColors(colors)));
        }
        return palettes;
    }

    /// <summary>The file a game palette is read from (Mod::loadVanillaResources), or <see langword="null"/> for any other.</summary>
    public static string? GameFileOf(string name)
    {
        if (name.StartsWith(BackupPrefix, StringComparison.Ordinal)) name = name[BackupPrefix.Length..];
        return name == BackgroundPalettes ? BackgroundPalettePath
            : name == Battlescape || GamePalettes.Contains(name) ? PalettePath : null;
    }


    /// <summary>Palette::loadDat: 6-bit colours scaled by four, colour 0 transparent, missing colours zero.</summary>
    private static Rgba32[] LoadDat(byte[] data, int count, int offset)
    {
        var colors = new Rgba32[count];
        for (var index = 0; index < count && offset + index * 3 + 3 <= data.Length; index++)
        {
            var at = offset + index * 3;
            colors[index] = new Rgba32(unchecked((byte)(data[at] * 4)), unchecked((byte)(data[at + 1] * 4)),
                unchecked((byte)(data[at + 2] * 4)));
        }
        colors[0] = colors[0] with { Alpha = 0 };
        return colors;
    }

    /// <summary>Palette::setColors: every colour but colour 0 opaque, with the black disambiguation of <see cref="SetColor"/>.</summary>
    private static Rgba32[] SetColors(Rgba32[] colors)
    {
        for (var index = 0; index < colors.Length; index++)
            colors[index] = Disambiguate(colors, index, colors[index] with { Alpha = byte.MaxValue });
        colors[0] = colors[0] with { Alpha = 0 };
        return colors;
    }

    /// <summary>Palette::initBlack: 256 opaque black colours, colour 0 transparent.</summary>
    private static Rgba32[] InitBlack()
    {
        var colors = new Rgba32[ColorCount];
        Array.Fill(colors, new Rgba32(0, 0, 0));
        colors[0] = colors[0] with { Alpha = 0 };
        return colors;
    }

    /// <summary>Palette::setColor: the colour's alpha is kept.</summary>
    private static void SetColor(Rgba32[] palette, int index, int red, int green, int blue) =>
        palette[index] = Disambiguate(palette, index,
            new Rgba32(unchecked((byte)red), unchecked((byte)green), unchecked((byte)blue), palette[index].Alpha));

    /// <summary>
    /// Palette::setColor and setColors: a colour past the first 16 equal to colour 0 is raised by one in each channel,
    /// so the reference's SDL colour matching does not turn its pixels transparent.
    /// </summary>
    private static Rgba32 Disambiguate(Rgba32[] palette, int index, Rgba32 color)
    {
        var zero = index == 0 ? color : palette[0];
        return index > 15 && color.Red == zero.Red && color.Green == zero.Green && color.Blue == zero.Blue
            ? color with { Red = unchecked((byte)(color.Red + 1)), Green = unchecked((byte)(color.Green + 1)), Blue = unchecked((byte)(color.Blue + 1)) }
            : color;
    }

    /// <summary>
    /// Why the port refuses a custom palette, or <see langword="null"/>. The reference writes a colour past its palette's
    /// end (undefined behaviour) and throws on a missing file; the port skips the rule with a diagnostic (ADR 0049).
    /// </summary>
    private static string? Refusal(SortedDictionary<string, Rgba32[]> palettes, CustomPaletteRule rule,
        Func<string, byte[]?> readFile, out byte[]? data)
    {
        data = null;
        var count = palettes.TryGetValue(rule.Target, out var target) ? target.Length : ColorCount;
        if (rule.File.Length == 0)
        {
            foreach (var index in rule.Palette.Keys)
            {
                if ((uint)index >= (uint)count)
                    return string.Create(CultureInfo.InvariantCulture,
                        $"Custom palette colour {index} is outside palette '{rule.Target}' of {count} colours.");
            }
            return null;
        }
        if (count < ColorCount)
            return string.Create(CultureInfo.InvariantCulture,
                $"Custom palette file '{rule.File}' sets 256 colours of palette '{rule.Target}' of {count} colours.");
        data = readFile(rule.File);
        return data is null ? $"Custom palette file '{rule.File}' for palette '{rule.Target}' is missing." : null;
    }

    private static void ApplyCustom(SortedDictionary<string, Rgba32[]> palettes, CustomPaletteRule rule, byte[]? data)
    {
        if (!palettes.TryGetValue(rule.Target, out var target))
        {
            target = InitBlack();
            palettes[rule.Target] = target;
        }
        if (data is null)
        {
            foreach (var (index, color) in rule.Palette) SetColor(target, index, color.Red, color.Green, color.Blue);
            return;
        }
        var lines = Encoding.Latin1.GetString(data).Split('\n');
        int red = 0, green = 0, blue = 0;
        // JASC-PAL: a header, the format and the colour count, then one "r g b" line per colour. A line past the
        // file's end reads as empty, so it repeats the colour before it.
        for (var index = 0; index < ColorCount; index++)
        {
            var line = index + 3 < lines.Length ? lines[index + 3] : string.Empty;
            ReadJascColor(line, ref red, ref green, ref blue);
            SetColor(target, index, red, green, blue);
        }
    }

    /// <summary>
    /// <c>ss &gt;&gt; r; ss &gt;&gt; g; ss &gt;&gt; b</c> on one line, the variables kept across lines. A read whose stream
    /// has failed or reached the line's end (only whitespace left) leaves its variable unchanged. A read of a character
    /// that is not a number stores 0, and one out of the int range stores the nearest limit; both fail the reads after
    /// them, as does a number that ends the line.
    /// </summary>
    internal static void ReadJascColor(string line, ref int red, ref int green, ref int blue)
    {
        var position = 0;
        var failed = false;
        red = Next(line, ref position, ref failed, red);
        green = Next(line, ref position, ref failed, green);
        blue = Next(line, ref position, ref failed, blue);
    }

    private static int Next(string line, ref int position, ref bool failed, int current)
    {
        if (failed) return current;
        // The "C" locale's isspace.
        while (position < line.Length && line[position] is ' ' or '\t' or '\n' or '\v' or '\f' or '\r') position++;
        if (position == line.Length)
        {
            failed = true;
            return current;
        }
        var start = position;
        if (line[position] is '-' or '+') position++;
        var digits = position;
        while (position < line.Length && char.IsAsciiDigit(line[position])) position++;
        if (position == digits)
        {
            failed = true;
            return 0;
        }
        if (position == line.Length) failed = true;
        if (int.TryParse(line.AsSpan(start, position - start), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
            return value;
        failed = true;
        return line[start] == '-' ? int.MinValue : int.MaxValue;
    }
}
