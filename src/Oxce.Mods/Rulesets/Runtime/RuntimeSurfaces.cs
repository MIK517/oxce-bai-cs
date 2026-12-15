using System.Collections.Frozen;
using Oxce.Formats.Binary;
using Oxce.Formats.Images;
using Oxce.Mods.Resources;
using Oxce.Mods.Rulesets.Presentation;

namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>An 8-bit indexed image of the presentation projection: a surface of <c>Mod::_surfaces</c> or a frame of a set.</summary>
public sealed class RuntimeImage
{
    private readonly byte[] _pixels;

    internal RuntimeImage(int width, int height, byte[]? pixels = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        Width = width;
        Height = height;
        _pixels = pixels ?? new byte[checked(width * height)];
        if (_pixels.Length != width * height) throw new ArgumentException("The pixels must fill the image.", nameof(pixels));
    }

    public int Width { get; }
    public int Height { get; }

    /// <summary>The pixels, row by row.</summary>
    public ReadOnlySpan<byte> Pixels => _pixels;

    /// <summary>Surface::getPixel: a pixel outside the image is 0.</summary>
    public byte GetPixel(int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height ? (byte)0 : _pixels[y * Width + x];

    /// <summary>Surface::setPixel: a pixel outside the image is ignored.</summary>
    private void SetPixel(int x, int y, byte value)
    {
        if (x >= 0 && y >= 0 && x < Width && y < Height) _pixels[y * Width + x] = value;
    }

    /// <summary>Surface::loadImage: an image file of a known format at its own size.</summary>
    public static RuntimeImage Decode(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var image = IndexedImageCodec.Decode(new BinaryDataReader(data));
        return new RuntimeImage(image.Width, image.Height, image.Pixels.ToArray());
    }

    /// <summary>Copies a cell of an image; cell pixels outside the image stay 0.</summary>
    public static RuntimeImage Copy(ReadOnlySpan<byte> pixels, int imageWidth, int imageHeight, int x, int y, int width, int height)
    {
        var surface = new RuntimeImage(width, height);
        var columns = Math.Min(imageWidth - x, width);
        var rows = Math.Min(imageHeight - y, height);
        for (var row = 0; row < rows && columns > 0; row++)
            pixels.Slice((y + row) * imageWidth + x, columns).CopyTo(surface._pixels.AsSpan(row * width, columns));
        return surface;
    }

    /// <summary>SurfaceSet::loadDat: whole frames of row-major pixels; a trailing partial frame is ignored.</summary>
    public static void ReadDatFrames(ReadOnlySpan<byte> data, int width, int height, IDictionary<int, RuntimeImage> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        var frameBytes = checked(width * height);
        for (var frame = 0; (frame + 1) * frameBytes <= data.Length; frame++)
            frames[frame] = new RuntimeImage(width, height, data.Slice(frame * frameBytes, frameBytes).ToArray());
    }

    internal RuntimeImage Clone() => new(Width, Height, (byte[])_pixels.Clone());

    internal void CopyPixel(int x, int y, int fromX, int fromY) => SetPixel(x, y, GetPixel(fromX, fromY));

    internal void Put(int x, int y, byte value) => SetPixel(x, y, value);
}

/// <summary>A surface set of <c>Mod::_sets</c>: its frames by runtime index, the game's first, then the mods'.</summary>
public sealed class RuntimeSurfaceSet(string name, FrozenDictionary<int, RuntimeImage> frames)
{
    public string Name { get; } = name;
    public FrozenDictionary<int, RuntimeImage> Frames { get; } = frames;
}

/// <summary>
/// The surfaces and surface sets the screens read so far, built as the reference builds them:
/// <c>Mod::loadVanillaResources</c>' surfaces (<c>GEODATA/INTERWIN.DAT</c> and every <c>GEOGRAPH</c> SCR, BDY and SPK
/// image), the single-image <c>extraSprites</c> replacing or adding a surface (<c>Mod::loadExtraSprite</c>), then
/// <c>Mod::modResources</c>' geoscape fix-ups; and the globe's sets, <c>TEXTURE.DAT</c> and <c>GlobeMarkers</c>.
/// </summary>
public static class RuntimeSurfaces
{
    public const string TextureSet = "TEXTURE.DAT";
    public const string MarkerSet = "GlobeMarkers";
    private const int ScreenWidth = 320;
    private const int ScreenHeight = 200;
    private const int TextureSize = 32;
    private const string BattleWindowBackground = "TAC00.SCR";
    private const string BattleWindowBackgroundFile = "UFOGRAPH/TAC00.SCR";

    /// <summary>
    /// Mod::loadBattlescapeResources' fixed surfaces: the battle renderer's (branch 3), refused here. <c>TAC00.SCR</c>, the
    /// battle's window background, is loaded with the screens' surfaces (Phase 8 branch 1 S16).
    /// </summary>
    private static readonly FrozenSet<string> BattlescapeSurfaces = FrozenSet.ToFrozenSet(
        ["TAC01.SCR", "DETBORD.PCK", "DETBORD2.PCK", "ICONS.PCK", "MEDIBORD.PCK", "SCANBORD.PCK", "UNIBORD.PCK"],
        StringComparer.Ordinal);

    /// <summary>
    /// Whether <c>Mod::loadBattlescapeResources</c> owns the surface: its fixed names, a <c>UFOGRAPH</c> BDY image's name
    /// (<c>MAN*.SPK</c>, <c>TAC01.SCR</c> or <c>*.PCK</c>) or a <c>UFOGRAPH</c> SPK image's.
    /// </summary>
    internal static bool IsBattlescapeSurface(string name, Func<string, IReadOnlyList<string>> listFiles)
    {
        if (BattlescapeSurfaces.Contains(name)) return true;
        foreach (var file in listFiles("UFOGRAPH"))
        {
            var upper = file.ToUpperInvariant();
            if (upper.EndsWith(".SPK", StringComparison.Ordinal) && upper == name) return true;
            if (!upper.EndsWith(".BDY", StringComparison.Ordinal)) continue;
            var stem = upper[..^3];
            if ((stem.StartsWith("MAN", StringComparison.Ordinal) ? stem + "SPK" : stem == "TAC01." ? stem + "SCR" : stem + "PCK") == name)
                return true;
        }
        return false;
    }

    /// <param name="readFile">The bytes of a file in the virtual file system, or <see langword="null"/> when absent.</param>
    /// <param name="listFiles">The file names of a virtual folder.</param>
    /// <param name="manaEnabled">The <c>mana</c> section's <c>enabled</c>, which sets BACK06.SCR's row height.</param>
    public static FrozenDictionary<string, RuntimeImage> LoadSurfaces(Func<string, byte[]?> readFile,
        Func<string, IReadOnlyList<string>> listFiles, IReadOnlyDictionary<string, IReadOnlyList<ExtraSpriteDeclaration>> sprites,
        bool manaEnabled)
    {
        ArgumentNullException.ThrowIfNull(readFile);
        ArgumentNullException.ThrowIfNull(listFiles);
        ArgumentNullException.ThrowIfNull(sprites);
        var surfaces = new Dictionary<string, RuntimeImage>(StringComparer.Ordinal);
        if (readFile("GEODATA/INTERWIN.DAT") is { } interwin) surfaces["INTERWIN.DAT"] = Raw(interwin, 160, 600);
        // The folder's files in name order; a name differing only in case is one surface, the later one winning.
        foreach (var name in listFiles("GEOGRAPH").Order(StringComparer.Ordinal))
        {
            var upper = name.ToUpperInvariant();
            if (readFile("GEOGRAPH/" + name) is not { } data) continue;
            if (upper.EndsWith(".SCR", StringComparison.Ordinal)) surfaces[upper] = Raw(data, ScreenWidth, ScreenHeight);
        }
        foreach (var name in listFiles("GEOGRAPH").Order(StringComparer.Ordinal))
        {
            var upper = name.ToUpperInvariant();
            if (!upper.EndsWith(".BDY", StringComparison.Ordinal) || readFile("GEOGRAPH/" + name) is not { } data) continue;
            var image = new byte[ScreenWidth * ScreenHeight];
            BdyImageCodec.Decode(new BinaryDataReader(data), image, ScreenWidth);
            surfaces[upper] = new RuntimeImage(ScreenWidth, ScreenHeight, image);
        }
        foreach (var name in listFiles("GEOGRAPH").Order(StringComparer.Ordinal))
        {
            var upper = name.ToUpperInvariant();
            if (!upper.EndsWith(".SPK", StringComparison.Ordinal) || readFile("GEOGRAPH/" + name) is not { } data) continue;
            var image = new byte[ScreenWidth * ScreenHeight];
            SpkImageCodec.Decode(new BinaryDataReader(data), image);
            surfaces[upper] = new RuntimeImage(ScreenWidth, ScreenHeight, image);
        }
        // Mod::loadBattlescapeResources' TAC00.SCR, the battle's window background (loadScr: raw 320x200).
        if (readFile(BattleWindowBackgroundFile) is { } tac00) surfaces[BattleWindowBackground] = Raw(tac00, ScreenWidth, ScreenHeight);
        // Mod::loadExtraSprite: each single-image pack replaces the surface with its first file at the file's size.
        foreach (var pair in sprites.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            foreach (var declaration in pair.Value)
            {
                if (!declaration.SingleImage) continue;
                // The reference reads the first file of an empty map (undefined behaviour); the port refuses (ADR 0049).
                if (declaration.Files.Count == 0)
                    throw new InvalidDataException($"Single image {declaration.Type} lists no files.");
                var file = declaration.Files.MinBy(static file => file.Key).Value;
                surfaces[declaration.Type] = RuntimeImage.Decode(readFile(file) ?? throw FileNotFound(file));
            }
        }
        ModResources(surfaces, readFile, manaEnabled);
        return surfaces.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>
    /// Mod::modResources' geoscape surfaces: ALTGEOBORD.SCR mirrored from GEOBORD.SCR, ALTBACK07.SCR from the game's
    /// BACK07.SCR with its rows moved down, and BACK06.SCR's stat rows redrawn for the mana setting. The battlescape's
    /// UNIBORD.PCK is branch 3's. The reference throws when GEOBORD.SCR, BACK07.SCR or BACK06.SCR is missing; the port
    /// leaves that fix-up out and throws when its surface is asked for (<see cref="GameFileOf"/>, ADR 0049).
    /// </summary>
    private static void ModResources(Dictionary<string, RuntimeImage> surfaces, Func<string, byte[]?> readFile, bool manaEnabled)
    {
        if (!surfaces.ContainsKey("ALTGEOBORD.SCR") && surfaces.TryGetValue("GEOBORD.SCR", out var oldGeo))
        {
            const int newWidth = ScreenWidth - 64, newHeight = ScreenHeight;
            var newGeo = new RuntimeImage(newWidth * 3, newHeight * 3);
            for (var x = 0; x < newWidth; ++x)
            {
                for (var y = 0; y < newHeight; ++y)
                {
                    var pixel = oldGeo.GetPixel(x, y);
                    for (var row = 0; row < 3; row++)
                    {
                        var py = row switch { 0 => newHeight + y, 1 => newHeight - y - 1, _ => newHeight * 3 - y - 1 };
                        newGeo.Put(newWidth + x, py, pixel);
                        newGeo.Put(newWidth - x - 1, py, pixel);
                        newGeo.Put(newWidth * 3 - x - 1, py, pixel);
                    }
                }
            }
            surfaces["ALTGEOBORD.SCR"] = newGeo;
        }
        if (!surfaces.ContainsKey("ALTBACK07.SCR") && readFile("GEOGRAPH/BACK07.SCR") is { } back07)
        {
            var alt = Raw(back07, ScreenWidth, ScreenHeight);
            for (var y = 172; y >= 152; --y) for (var x = 5; x <= 314; ++x) alt.CopyPixel(x, y + 4, x, y);
            for (var y = 147; y >= 134; --y) for (var x = 5; x <= 314; ++x) alt.CopyPixel(x, y + 9, x, y);
            for (var y = 132; y >= 109; --y) for (var x = 5; x <= 314; ++x) alt.CopyPixel(x, y + 10, x, y);
            surfaces["ALTBACK07.SCR"] = alt;
        }
        if (surfaces.TryGetValue("BACK06.SCR", out var loaded))
        {
            // The surfaces are the projection's own; a copy keeps a shared single image unchanged.
            var back06 = loaded.Clone();
            var rowHeight = manaEnabled ? 10 : 11;
            for (var y = 91; y < 199; y += 12) for (var x = 0; x < 149; ++x) back06.CopyPixel(x, y, x, y + 2);
            for (var y = 89; y < 199; y += rowHeight) for (var x = 0; x < 149; ++x) back06.CopyPixel(x, y, x, 199);
            if (!manaEnabled)
                for (var y = 72; y < 80; ++y) for (var x = 0; x < ScreenWidth; ++x) back06.CopyPixel(x, y, x, y + (y == 79 ? 2 : 1));
            surfaces["BACK06.SCR"] = back06;
        }
    }

    /// <summary>FileRecord::at's exception for a file the virtual file system lacks (FileMap.cpp).</summary>
    public static InvalidOperationException FileNotFound(string path) => new($"FileRecord::at({path}): requested file not found.");

    /// <summary>
    /// The game file a geoscape surface of <c>Mod::loadVanillaResources</c> or <c>Mod::modResources</c> needs, which the
    /// reference throws for while loading; the port throws when the surface is asked for (ADR 0049).
    /// </summary>
    internal static string? GameFileOf(string surface) => surface switch
    {
        "INTERWIN.DAT" => "GEODATA/INTERWIN.DAT",
        "GEOBORD.SCR" or "ALTGEOBORD.SCR" => "GEOGRAPH/GEOBORD.SCR",
        "BACK07.SCR" or "ALTBACK07.SCR" => "GEOGRAPH/BACK07.SCR",
        "BACK06.SCR" => "GEOGRAPH/BACK06.SCR",
        BattleWindowBackground => BattleWindowBackgroundFile,
        _ => null,
    };

    /// <summary>
    /// The sets <c>Mod::loadVanillaResources</c> builds for the geoscape's and basescape's screens (the <c>GEOGRAPH</c>
    /// sets and the empty sets mods fill), refused until branches 7 and 8; every other set is the battle's (branch 3).
    /// </summary>
    private static readonly FrozenSet<string> GeoscapeSets = FrozenSet.ToFrozenSet(
        ["BASEBITS.PCK", "INTICON.PCK", "SCANG.DAT", "CustomArmorPreviews", "CustomItemPreviews", "TinyRanks", "Touch"],
        StringComparer.Ordinal);

    /// <summary>
    /// A globe surface set: <c>TEXTURE.DAT</c>'s 32x32 frames of <c>GEOGRAPH/TEXTURE.DAT</c> (SurfaceSet::loadDat), then
    /// each set's <c>extraSprites</c> frames at their resolved indices (ExtraSprites::loadSurfaceSet), a cell of a
    /// subdivided image or a whole image at its own size.
    /// </summary>
    public static RuntimeSurfaceSet LoadGlobeSet(string name, Func<string, byte[]?> readFile, ResolvedResourceCatalog? resources)
    {
        ArgumentNullException.ThrowIfNull(readFile);
        if (name is not (TextureSet or MarkerSet))
            throw new NotSupportedException(GeoscapeSets.Contains(name)
                ? $"Surface set {name} requires the geoscape's and basescape's surface sets (Phase 8 branches 7 and 8)."
                : $"Surface set {name} requires the battlescape's surface sets (Phase 8 branch 3).");
        var frames = new Dictionary<int, RuntimeImage>();
        if (name == TextureSet)
        {
            // SurfaceSet::loadDat: the file map throws for a missing file, which stops the reference's load.
            const string path = "GEOGRAPH/TEXTURE.DAT";
            RuntimeImage.ReadDatFrames(readFile(path) ?? throw FileNotFound(path), TextureSize, TextureSize, frames);
        }
        var decoded = new Dictionary<string, RuntimeImage>(StringComparer.Ordinal);
        foreach (var descriptor in resources?.Descriptors ?? [])
        {
            if (descriptor.Kind != ResourceKind.Sprite || descriptor.RuntimeIndex is not { } index ||
                descriptor.OwnerSection != "extraSprites" || descriptor.OwnerId != name) continue;
            if (!decoded.TryGetValue(descriptor.CanonicalPath, out var image))
                decoded[descriptor.CanonicalPath] = image = RuntimeImage.Decode(readFile(descriptor.CanonicalPath)
                    ?? throw FileNotFound(descriptor.CanonicalPath));
            frames[index] = descriptor.SubFrame is { } cell
                ? RuntimeImage.Copy(image.Pixels, image.Width, image.Height, cell.X, cell.Y, cell.Width, cell.Height)
                : image;
        }
        return new RuntimeSurfaceSet(name, frames.ToFrozenDictionary());
    }

    /// <summary>Surface::loadRaw: the file's bytes fill the surface row by row; a short file leaves the rest 0.</summary>
    private static RuntimeImage Raw(byte[] data, int width, int height)
    {
        var pixels = new byte[width * height];
        RawIndexedImageCodec.Decode(new BinaryDataReader(data), pixels);
        return new RuntimeImage(width, height, pixels);
    }
}
