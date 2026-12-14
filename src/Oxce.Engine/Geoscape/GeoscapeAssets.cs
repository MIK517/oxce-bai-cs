using System.Collections.Frozen;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Geoscape;

/// <summary>
/// Indexed resources the globe draws with: PAL_GEOSCAPE and the <c>TEXTURE.DAT</c> and <c>GlobeMarkers</c> surface sets
/// of the presentation projection (<see cref="RuntimeSurfaces.LoadGlobeSet"/>).
/// </summary>
public sealed class GeoscapeAssets
{
    /// <summary>The size of a <c>TEXTURE.DAT</c> frame.</summary>
    public const int TextureSize = 32;
    private const string GeoscapePalette = "PAL_GEOSCAPE";

    public GeoscapeAssets(IndexedPalette palette, IReadOnlyDictionary<int, IndexedSurface> textures,
        IReadOnlyDictionary<int, IndexedSurface> markers, RuntimeGlobeColors colors)
    {
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentNullException.ThrowIfNull(textures);
        ArgumentNullException.ThrowIfNull(markers);
        ArgumentNullException.ThrowIfNull(colors);
        Palette = palette;
        Textures = textures.ToFrozenDictionary();
        Markers = markers.ToFrozenDictionary();
        Colors = colors;
    }

    public IndexedPalette Palette { get; }

    /// <summary>Texture frames by runtime index; vanilla frames first, then mod frames.</summary>
    public FrozenDictionary<int, IndexedSurface> Textures { get; }

    /// <summary>Globe marker frames by runtime index.</summary>
    public FrozenDictionary<int, IndexedSurface> Markers { get; }

    public RuntimeGlobeColors Colors { get; }

    /// <summary>The globe's palette, textures and markers from the presentation projection.</summary>
    public static GeoscapeAssets Load(RuntimePresentationContent presentation, RuntimeGlobe globe)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(globe);
        var palette = new IndexedPalette(presentation.GetPalette(GeoscapePalette).Colors.AsSpan());
        return new GeoscapeAssets(palette, Frames(presentation.GetSurfaceSet(RuntimeSurfaces.TextureSet)),
            Frames(presentation.GetSurfaceSet(RuntimeSurfaces.MarkerSet)), globe.Colors);
    }

    private static Dictionary<int, IndexedSurface> Frames(RuntimeSurfaceSet set)
    {
        var frames = new Dictionary<int, IndexedSurface>(set.Frames.Count);
        foreach (var (index, image) in set.Frames)
        {
            var surface = new IndexedSurface(image.Width, image.Height);
            image.Pixels.CopyTo(surface.Pixels);
            frames[index] = surface;
        }
        return frames;
    }
}
