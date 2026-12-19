using System.Collections.Concurrent;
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
/// <c>Mod::_surfaces</c> as the screens read it so far, each surface built when it is first asked for (Mod::getSurface with
/// the reference's default <c>lazyLoadResources</c>): the game's image (<c>Mod::loadVanillaResources</c>'
/// <c>GEODATA/INTERWIN.DAT</c> and every <c>GEOGRAPH</c> SCR, BDY and SPK image, and <c>UFOGRAPH/TAC00.SCR</c>), the
/// single-image <c>extraSprites</c> replacing or adding it (<c>Mod::loadExtraSprite</c>), then <c>Mod::modResources</c>'
/// geoscape fix-ups. A surface that cannot be built fails for itself only.
/// </summary>
public sealed class RuntimeSurfaceCatalog
{
    private const int ScreenWidth = 320;
    private const int ScreenHeight = 200;
    private const string BattleWindowBackground = "TAC00.SCR";
    private const string BattleWindowBackgroundFile = "UFOGRAPH/TAC00.SCR";
    private const string InterwinFile = "GEODATA/INTERWIN.DAT";

    private readonly Func<string, byte[]?> _readFile;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<ExtraSpriteDeclaration>> _sprites;
    private readonly bool _manaEnabled;
    private readonly Lazy<FrozenDictionary<string, string>> _geographFiles;
    private readonly ConcurrentDictionary<string, Lazy<RuntimeImage?>> _loaded = new(StringComparer.Ordinal);

    /// <param name="readFile">The bytes of a file in the virtual file system, or <see langword="null"/> when absent.</param>
    /// <param name="listFiles">The file names of a virtual folder.</param>
    /// <param name="sprites">The <c>extraSprites</c> packs by type, in load order.</param>
    /// <param name="manaEnabled">The <c>mana</c> section's <c>enabled</c>, which sets BACK06.SCR's row height.</param>
    public RuntimeSurfaceCatalog(Func<string, byte[]?> readFile, Func<string, IReadOnlyList<string>> listFiles,
        IReadOnlyDictionary<string, IReadOnlyList<ExtraSpriteDeclaration>> sprites, bool manaEnabled)
    {
        ArgumentNullException.ThrowIfNull(listFiles);
        _readFile = readFile ?? throw new ArgumentNullException(nameof(readFile));
        _sprites = sprites ?? throw new ArgumentNullException(nameof(sprites));
        _manaEnabled = manaEnabled;
        _geographFiles = new(() =>
        {
            // A name differing only in case is one surface, the later one in name order winning.
            var files = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var name in listFiles("GEOGRAPH").Order(StringComparer.Ordinal)) files[name.ToUpperInvariant()] = name;
            return files.ToFrozenDictionary(StringComparer.Ordinal);
        });
    }

    /// <summary>
    /// Mod::getSurface: the surface, built on the first call, or null when neither the game's files nor the packs have it. A
    /// surface <c>Mod::modResources</c> makes from another throws the reference's exception when that one is missing.
    /// </summary>
    public RuntimeImage? Find(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _loaded.GetOrAdd(name, key => new Lazy<RuntimeImage?>(() => Load(key))).Value;
    }

    private RuntimeImage Require(string name) => Find(name) ?? throw RuntimeSurfaces.SpriteNotFound(name);

    private RuntimeImage? Load(string name)
    {
        var surface = LoadExtraSprites(name) ?? LoadGameImage(name);
        return name switch
        {
            "ALTGEOBORD.SCR" => surface ?? MirrorGeobord(Require("GEOBORD.SCR")),
            "ALTBACK07.SCR" => surface ?? MoveBack07Rows(),
            "BACK06.SCR" when surface is not null => RedrawBack06(surface),
            _ => surface,
        };
    }

    /// <summary>Mod::loadExtraSprite: each single-image pack replaces the surface with its first file at the file's size.</summary>
    private RuntimeImage? LoadExtraSprites(string name)
    {
        if (!_sprites.TryGetValue(name, out var packs)) return null;
        RuntimeImage? surface = null;
        foreach (var pack in packs)
        {
            if (!pack.SingleImage) continue;
            // The reference reads the first file of an empty map (undefined behaviour); the port refuses (ADR 0049).
            if (pack.Files.Count == 0) throw new InvalidDataException($"Single image {pack.Type} lists no files.");
            var file = pack.Files.MinBy(static file => file.Key).Value;
            surface = RuntimeImage.Decode(_readFile(file) ?? throw RuntimeSurfaces.FileNotFound(file));
        }
        return surface;
    }

    private RuntimeImage? LoadGameImage(string name)
    {
        // Mod::loadBattlescapeResources' TAC00.SCR, the battle's window background (loadScr: raw 320x200). The file map throws
        // for a missing one of these two.
        if (name == BattleWindowBackground)
            return Raw(_readFile(BattleWindowBackgroundFile) ?? throw RuntimeSurfaces.FileNotFound(BattleWindowBackgroundFile), ScreenWidth, ScreenHeight);
        if (name == "INTERWIN.DAT") return Raw(_readFile(InterwinFile) ?? throw RuntimeSurfaces.FileNotFound(InterwinFile), 160, 600);
        var kind = Path.GetExtension(name);
        if (kind is not (".SCR" or ".BDY" or ".SPK") || !_geographFiles.Value.TryGetValue(name, out var file) ||
            _readFile("GEOGRAPH/" + file) is not { } data)
            return null;
        if (kind == ".SCR") return Raw(data, ScreenWidth, ScreenHeight);
        var image = new byte[ScreenWidth * ScreenHeight];
        if (kind == ".BDY") BdyImageCodec.Decode(new BinaryDataReader(data), image, ScreenWidth);
        else SpkImageCodec.Decode(new BinaryDataReader(data), image);
        return new RuntimeImage(ScreenWidth, ScreenHeight, image);
    }

    /// <summary>Mod::modResources' ALTGEOBORD.SCR: GEOBORD.SCR without its sidebar, mirrored around itself.</summary>
    private static RuntimeImage MirrorGeobord(RuntimeImage oldGeo)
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
        return newGeo;
    }

    /// <summary>
    /// Mod::modResources' ALTBACK07.SCR: the game's BACK07.SCR file, whatever a mod made of the surface, with its rows moved down.
    /// The surface is asked for first, so without either the missing sprite is the exception, and the file map's only with a mod's.
    /// </summary>
    private RuntimeImage MoveBack07Rows()
    {
        const string file = "GEOGRAPH/BACK07.SCR";
        Require("BACK07.SCR");
        var alt = Raw(_readFile(file) ?? throw RuntimeSurfaces.FileNotFound(file), ScreenWidth, ScreenHeight);
        for (var y = 172; y >= 152; --y) for (var x = 5; x <= 314; ++x) alt.CopyPixel(x, y + 4, x, y);
        for (var y = 147; y >= 134; --y) for (var x = 5; x <= 314; ++x) alt.CopyPixel(x, y + 9, x, y);
        for (var y = 132; y >= 109; --y) for (var x = 5; x <= 314; ++x) alt.CopyPixel(x, y + 10, x, y);
        return alt;
    }

    /// <summary>Mod::modResources' BACK06.SCR: the stat rows redrawn for the mana setting. The battlescape's UNIBORD.PCK is branch 3's.</summary>
    private RuntimeImage RedrawBack06(RuntimeImage back06)
    {
        var rowHeight = _manaEnabled ? 10 : 11;
        for (var y = 91; y < 199; y += 12) for (var x = 0; x < 149; ++x) back06.CopyPixel(x, y, x, y + 2);
        for (var y = 89; y < 199; y += rowHeight) for (var x = 0; x < 149; ++x) back06.CopyPixel(x, y, x, 199);
        if (!_manaEnabled)
            for (var y = 72; y < 80; ++y) for (var x = 0; x < ScreenWidth; ++x) back06.CopyPixel(x, y, x, y + (y == 79 ? 2 : 1));
        return back06;
    }

    /// <summary>Surface::loadRaw: the file's bytes fill the surface row by row; a short file leaves the rest 0.</summary>
    private static RuntimeImage Raw(byte[] data, int width, int height)
    {
        var pixels = new byte[width * height];
        RawIndexedImageCodec.Decode(new BinaryDataReader(data), pixels);
        return new RuntimeImage(width, height, pixels);
    }
}

/// <summary>
/// The battlescape's surface names, and the globe's surface sets, <c>TEXTURE.DAT</c> and <c>GlobeMarkers</c>, built as
/// <c>Mod::loadVanillaResources</c> and <c>ExtraSprites::loadSurfaceSet</c> build them.
/// </summary>
public static class RuntimeSurfaces
{
    public const string TextureSet = "TEXTURE.DAT";
    public const string MarkerSet = "GlobeMarkers";
    private const int TextureSize = 32;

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

    /// <summary>FileRecord::at's exception for a file the virtual file system lacks (FileMap.cpp).</summary>
    public static InvalidOperationException FileNotFound(string path) => new($"FileRecord::at({path}): requested file not found.");

    /// <summary>Mod::getRule's exception for a surface no file and no pack gives.</summary>
    internal static InvalidOperationException SpriteNotFound(string name) => new($"Sprite {name} not found");

    /// <summary>
    /// The sets <c>Mod::loadVanillaResources</c> builds for the geoscape's and basescape's screens (the <c>GEOGRAPH</c>
    /// sets and the empty sets mods fill), refused until branches 7 and 8; every other set is the battle's (branch 3).
    /// </summary>
    private static readonly FrozenSet<string> GeoscapeSets = FrozenSet.ToFrozenSet(
        ["BASEBITS.PCK", "INTICON.PCK", "SCANG.DAT", "CustomArmorPreviews", "CustomItemPreviews", "TinyRanks", "Touch"],
        StringComparer.Ordinal);

    /// <summary>
    /// A globe surface set: <c>TEXTURE.DAT</c>'s 32x32 frames of <c>GEOGRAPH/TEXTURE.DAT</c> (SurfaceSet::loadDat), then
    /// each set's <c>extraSprites</c> frames at their resolved indices (ExtraSprites::loadSurfaceSet): a whole image at its own
    /// size, or a subdivided image drawn from the cell's corner into the frame it replaces, or into a new frame of the set's
    /// size. <c>GlobeMarkers</c> starts empty, so its first pack that is no single image gives the set's size.
    /// </summary>
    /// <param name="name">The set.</param>
    /// <param name="readFile">The bytes of a file in the virtual file system, or <see langword="null"/> when absent.</param>
    /// <param name="resources">The resolved frames.</param>
    /// <param name="packs">The set's <c>extraSprites</c> packs, in load order.</param>
    public static RuntimeSurfaceSet LoadGlobeSet(string name, Func<string, byte[]?> readFile, ResolvedResourceCatalog? resources,
        IReadOnlyList<ExtraSpriteDeclaration>? packs = null)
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
        var (setWidth, setHeight) = name == TextureSet ? (TextureSize, TextureSize)
            : packs?.FirstOrDefault(static pack => !pack.SingleImage) is { } first
                ? first.SubX != 0 && first.SubY != 0 ? (first.SubX, first.SubY) : (first.Width, first.Height)
                : (0, 0);
        var decoded = new Dictionary<string, RuntimeImage>(StringComparer.Ordinal);
        foreach (var descriptor in resources?.Descriptors ?? [])
        {
            if (descriptor.Kind != ResourceKind.Sprite || descriptor.RuntimeIndex is not { } index ||
                descriptor.OwnerSection != "extraSprites" || descriptor.OwnerId != name) continue;
            if (!decoded.TryGetValue(descriptor.CanonicalPath, out var image))
                decoded[descriptor.CanonicalPath] = image = RuntimeImage.Decode(readFile(descriptor.CanonicalPath)
                    ?? throw FileNotFound(descriptor.CanonicalPath));
            if (descriptor.SubFrame is not { } cell)
            {
                frames[index] = image;
                continue;
            }
            var (width, height) = frames.TryGetValue(index, out var replaced) ? (replaced.Width, replaced.Height) : (setWidth, setHeight);
            frames[index] = RuntimeImage.Copy(image.Pixels, image.Width, image.Height, cell.X, cell.Y, width, height);
        }
        return new RuntimeSurfaceSet(name, frames.ToFrozenDictionary());
    }
}
