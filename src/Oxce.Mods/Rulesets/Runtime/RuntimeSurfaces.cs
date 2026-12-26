using System.Collections.Concurrent;
using System.Collections.Frozen;
using Oxce.Formats.Binary;
using Oxce.Formats.Images;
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

    /// <summary>The same pixels for a surface that draws from the image without copying it.</summary>
    public ReadOnlyMemory<byte> Memory => _pixels;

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

/// <summary>
/// <c>Mod::_surfaces</c> as the screens read it so far, each surface built when it is first asked for (Mod::getSurface with
/// the reference's default <c>lazyLoadResources</c>): the game's image (<c>Mod::loadVanillaResources</c>'
/// <c>GEODATA/INTERWIN.DAT</c> and every <c>GEOGRAPH</c> SCR, BDY and SPK image, then <c>Mod::loadBattlescapeResources</c>'
/// panels and inventory images of <c>UFOGRAPH</c>), the single-image <c>extraSprites</c> replacing or adding it (<c>Mod::loadExtraSprite</c>), then <c>Mod::modResources</c>'
/// fix-ups. A surface that cannot be built fails for itself only.
/// </summary>
public sealed class RuntimeSurfaceCatalog
{
    private const int ScreenWidth = 320;
    private const int ScreenHeight = 200;
    private const string BattleWindowBackground = "TAC00.SCR";
    internal const string BattleWindowBackgroundFile = "UFOGRAPH/TAC00.SCR";
    internal const string InterwinFile = "GEODATA/INTERWIN.DAT";

    private readonly Func<string, byte[]?> _readFile;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<ExtraSpriteDeclaration>> _sprites;
    private readonly bool _manaEnabled;
    private readonly Lazy<FrozenDictionary<string, string>> _geographFiles;
    private readonly Lazy<FrozenDictionary<string, string>> _ufographFiles;
    private readonly ConcurrentDictionary<string, Lazy<RuntimeImage?>> _loaded = new(StringComparer.Ordinal);

    /// <param name="readFile">The bytes of a file in the virtual file system, or <see langword="null"/> when absent.</param>
    /// <param name="listFiles">The file names of a virtual folder.</param>
    /// <param name="sprites">The <c>extraSprites</c> packs by type, in load order.</param>
    /// <param name="manaEnabled">The <c>mana</c> section's <c>enabled</c>, which sets the row height of BACK06.SCR and UNIBORD.PCK.</param>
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
        _ufographFiles = new(() => ListPanels(listFiles("UFOGRAPH").Order(StringComparer.Ordinal).ToArray()));
    }

    /// <summary>
    /// Mod::loadBattlescapeResources' surfaces by name, each with its file: the panels that are SPK images under another name, the
    /// BDY images of TFTD under the name that UFO's image has, and the inventory's SPK images; a later one replaces an earlier.
    /// </summary>
    private static FrozenDictionary<string, string> ListPanels(string[] names)
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var panel in new[] { "TAC01.SCR", "DETBORD.PCK", "DETBORD2.PCK", "ICONS.PCK", "MEDIBORD.PCK", "SCANBORD.PCK", "UNIBORD.PCK" })
            if (names.Contains(panel, StringComparer.OrdinalIgnoreCase)) files[panel] = panel;
        foreach (var name in names.Where(static name => name.EndsWith(".bdy", StringComparison.OrdinalIgnoreCase)))
        {
            var stem = name.ToUpperInvariant()[..^3];
            files[stem + (stem.StartsWith("MAN", StringComparison.Ordinal) ? "SPK" : stem == "TAC01." ? "SCR" : "PCK")] = name;
        }
        foreach (var name in names.Where(static name => name.EndsWith(".spk", StringComparison.OrdinalIgnoreCase)))
            files[name.ToUpperInvariant()] = name;
        return files.ToFrozenDictionary(StringComparer.Ordinal);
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
            "UNIBORD.PCK" when surface is not null => RedrawUnibord(surface),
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
            surface = RuntimeSurfaces.ReadImage(_readFile, file);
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
        if (_ufographFiles.Value.TryGetValue(name, out var panel) && _readFile("UFOGRAPH/" + panel) is { } panelData)
            return Packed(panelData, bdy: panel.EndsWith(".bdy", StringComparison.OrdinalIgnoreCase));
        var kind = Path.GetExtension(name);
        if (kind is not (".SCR" or ".BDY" or ".SPK") || !_geographFiles.Value.TryGetValue(name, out var file) ||
            _readFile("GEOGRAPH/" + file) is not { } data)
            return null;
        return kind == ".SCR" ? Raw(data, ScreenWidth, ScreenHeight) : Packed(data, bdy: kind == ".BDY");
    }

    /// <summary>Surface::loadBdy and loadSpk, on a surface of the screen's size.</summary>
    private static RuntimeImage Packed(byte[] data, bool bdy)
    {
        var image = new byte[ScreenWidth * ScreenHeight];
        if (bdy) BdyImageCodec.Decode(new BinaryDataReader(data), image, ScreenWidth);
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

    /// <summary>Mod::modResources' BACK06.SCR: the stat rows redrawn for the mana setting.</summary>
    private RuntimeImage RedrawBack06(RuntimeImage back06)
    {
        var rowHeight = _manaEnabled ? 10 : 11;
        for (var y = 91; y < 199; y += 12) for (var x = 0; x < 149; ++x) back06.CopyPixel(x, y, x, y + 2);
        for (var y = 89; y < 199; y += rowHeight) for (var x = 0; x < 149; ++x) back06.CopyPixel(x, y, x, 199);
        if (!_manaEnabled)
            for (var y = 72; y < 80; ++y) for (var x = 0; x < ScreenWidth; ++x) back06.CopyPixel(x, y, x, y + (y == 79 ? 2 : 1));
        return back06;
    }

    /// <summary>Mod::modResources' UNIBORD.PCK, the battle's unit info screen: its stat rows moved closer together, and without mana the graph's top moved down.</summary>
    private RuntimeImage RedrawUnibord(RuntimeImage unibord)
    {
        for (var y = 39; y < 199; y += 10) for (var x = 0; x < 169; ++x) unibord.CopyPixel(x, y, x, 30);
        for (var y = _manaEnabled ? 191 : 190; y > (_manaEnabled ? 28 : 37); y -= 9) for (var x = 0; x < 169; ++x) unibord.CopyPixel(x, y, x, 199);
        if (_manaEnabled)
        {
            for (var x = 0; x < ScreenWidth; ++x) unibord.CopyPixel(x, 199, x, 30);
            return unibord;
        }
        for (var y = 37; y > 29; --y)
        {
            for (var x = 0; x < ScreenWidth; ++x)
            {
                unibord.CopyPixel(x, y, x, y - 8);
                unibord.Put(x, y - 8, 0);
            }
        }
        return unibord;
    }

    /// <summary>Surface::loadRaw: the file's bytes fill the surface row by row; a short file leaves the rest 0.</summary>
    private static RuntimeImage Raw(byte[] data, int width, int height)
    {
        var pixels = new byte[width * height];
        RawIndexedImageCodec.Decode(new BinaryDataReader(data), pixels);
        return new RuntimeImage(width, height, pixels);
    }
}

/// <summary>The globe's sets and the reference's exceptions for a resource that is not there.</summary>
public static class RuntimeSurfaces
{
    public const string TextureSet = "TEXTURE.DAT";
    public const string MarkerSet = "GlobeMarkers";

    /// <summary>FileRecord::at's exception for a file the virtual file system lacks (FileMap.cpp).</summary>
    public static InvalidOperationException FileNotFound(string path) => new($"FileRecord::at({path}): requested file not found.");

    /// <summary>Surface::loadImage by a file's name, which its exceptions begin with.</summary>
    internal static RuntimeImage ReadImage(Func<string, byte[]?> readFile, string path)
    {
        var data = readFile(path) ?? throw FileNotFound(path);
        try
        {
            return RuntimeImage.Decode(data);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException or OverflowException)
        {
            throw new InvalidDataException($"{path}: {error.Message}", error);
        }
    }

    /// <summary>Mod::getRule's exception for a surface no file and no pack gives.</summary>
    internal static InvalidOperationException SpriteNotFound(string name) => new($"Sprite {name} not found");

    /// <summary>Mod::getRule's exception for a surface set no file and no pack gives.</summary>
    internal static InvalidOperationException SetNotFound(string name) => new($"Sprite Set {name} not found");
}
