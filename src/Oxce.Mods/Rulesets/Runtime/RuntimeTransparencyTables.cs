using Oxce.Core.Graphics;
using Oxce.Mods.Rulesets.Presentation;

namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>
/// One of <c>Mod::getLUTs</c>: for each tint of the mods' <c>transparencyLUTs</c>, each level of opacity and each colour of a
/// battle palette, the palette's colour that is nearest to the tinted one (<c>Mod::createTransparencyLUT</c>). The vapour of a projectile is drawn with it.
/// </summary>
public sealed class RuntimeTransparencyTable
{
    /// <summary>Mod::TransparenciesOpacityLevels.</summary>
    public const int OpacityLevels = 4;

    /// <summary>Mod::TransparenciesPaletteColors.</summary>
    public const int PaletteColors = 256;

    private readonly byte[] _colors;

    internal RuntimeTransparencyTable(ReadOnlySpan<Rgba32> palette, ReadOnlySpan<TransparencyTint> levels)
    {
        _colors = new byte[levels.Length * PaletteColors];
        for (var level = 0; level < levels.Length; level++) Fill(palette, levels[level], _colors.AsSpan(level * PaletteColors, PaletteColors));
    }

    /// <summary>The number of tints, the unset ones of a mod's range included; a vapour of another tint is not drawn (<c>Map::addVaporParticle</c>).</summary>
    public int Tints => _colors.Length / (OpacityLevels * PaletteColors);

    /// <summary>The colours that the palette's 256 turn into.</summary>
    /// <param name="tint">The tint, already in its mod's range.</param>
    /// <param name="opacity">The level of opacity, 0 to 3.</param>
    public ReadOnlySpan<byte> Colors(int tint, int opacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tint);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(tint, Tints);
        ArgumentOutOfRangeException.ThrowIfNegative(opacity);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(opacity, OpacityLevels);
        return _colors.AsSpan((tint * OpacityLevels + opacity) * PaletteColors, PaletteColors);
    }

    private static void Fill(ReadOnlySpan<Rgba32> palette, TransparencyTint tint, Span<byte> colors)
    {
        for (var color = 0; color < colors.Length; color++)
        {
            colors[color] = (byte)color;
            // An opacity of zero keeps the colour, and the transparent colour stays.
            if (tint.Weight == 0 || color == 0) continue;
            var red = Math.Min(255, palette[color].Red * tint.Weight / 255 + tint.Red);
            var green = Math.Min(255, palette[color].Green * tint.Weight / 255 + tint.Green);
            var blue = Math.Min(255, palette[color].Blue * tint.Weight / 255 + tint.Blue);
            var lowest = int.MaxValue;
            for (var other = 1; other < palette.Length; other++)
            {
                var (r, g, b) = (red - palette[other].Red, green - palette[other].Green, blue - palette[other].Blue);
                var difference = r * r + g * g + b * b;
                if (difference >= lowest) continue;
                (lowest, colors[color]) = (difference, (byte)other);
            }
        }
    }

    /// <summary>
    /// <c>Mod::_transparencies</c>: each mod's tints from its offset on (<c>Mod::loadResourceConfigFile</c>), with an unset tint, which
    /// changes no colour, for the rest of its range and for the mods without any; empty when no mod has the rule.
    /// </summary>
    internal static TransparencyTint[] Compose(IReadOnlyList<ModTransparencies> mods, IReadOnlyDictionary<string, int> offsets)
    {
        var all = Array.Empty<TransparencyTint>();
        foreach (var mod in mods)
        {
            var start = offsets.GetValueOrDefault(mod.ModId) / ModTransparencies.SizeReduction;
            Array.Resize(ref all, (start + mod.Limit) * OpacityLevels);
            for (var level = 0; level < mod.Levels.Count; level++) all[start * OpacityLevels + level] = mod.Levels[level];
        }
        return all;
    }

    /// <summary>
    /// Mod::getLUTs, one table for each depth of a battle: over TFTD's own palettes as its images have them, before any custom
    /// palette; without those images over the loaded battle palettes, the depths' only when all three are there.
    /// </summary>
    internal static IReadOnlyList<Lazy<RuntimeTransparencyTable>> Load(TransparencyTint[] levels, IReadOnlyList<Rgba32[]> tftdPalettes,
        IReadOnlyDictionary<string, RuntimePalette> palettes)
    {
        if (tftdPalettes.Count != 0) return [.. tftdPalettes.Select(Over)];
        if (levels.Length == 0) return [];
        var tables = new List<Lazy<RuntimeTransparencyTable>>();
        if (palettes.TryGetValue(RuntimePalettes.Battlescape, out var surface)) tables.Add(Over([.. surface.Colors]));
        var depths = RuntimePalettes.BattlescapeDepths.Select(palettes.GetValueOrDefault).OfType<RuntimePalette>().ToArray();
        if (depths.Length == RuntimePalettes.BattlescapeDepths.Length) tables.AddRange(depths.Select(palette => Over([.. palette.Colors])));
        return tables;

        Lazy<RuntimeTransparencyTable> Over(Rgba32[] palette) => new(() => new RuntimeTransparencyTable(palette, levels));
    }
}
