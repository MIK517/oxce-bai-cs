using System.Collections.Frozen;
using Oxce.Core.Compatibility;
using Oxce.Core.Text;
using Oxce.Formats.Binary;
using Oxce.Formats.Images;
using Oxce.Formats.Terrain;
using Oxce.Mods.Resources;
using Oxce.Mods.Rulesets.Presentation;

namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>
/// A surface set of <c>Mod::_sets</c>: its frames by runtime index, the game's first, then the mods'. A mod's image is read when
/// one of its frames is first asked for, as the sets of a large mod are hundreds of megabytes (ADR 0055).
/// </summary>
public sealed class RuntimeSurfaceSet
{
    private readonly FrozenDictionary<int, FrameSource> _frames;

    internal RuntimeSurfaceSet(string name, IEnumerable<KeyValuePair<int, FrameSource>> frames)
    {
        Name = name;
        _frames = frames.ToFrozenDictionary();
    }

    public string Name { get; }

    /// <summary>The indices that have a frame, in no order.</summary>
    public IReadOnlyList<int> Indexes => _frames.Keys;

    /// <summary>SurfaceSet::getFrame: the frame, or <see langword="null"/> at an index without one.</summary>
    public RuntimeImage? Find(int index) => _frames.TryGetValue(index, out var frame) ? frame.Image : null;

    /// <summary>A frame that is there already or is read when it is asked for.</summary>
    internal abstract class FrameSource
    {
        public abstract RuntimeImage Image { get; }
        public virtual (int Width, int Height) Size => (Image.Width, Image.Height);
    }

    /// <summary>A frame of the game's file, or one image of a folder.</summary>
    internal sealed class LoadedFrame(RuntimeImage image) : FrameSource
    {
        public override RuntimeImage Image => image;
    }

    /// <summary>A whole image, which takes the place of the frame with its own size (Surface::loadImage).</summary>
    internal sealed class FileFrame(Func<RuntimeImage> load) : FrameSource
    {
        private readonly Lazy<RuntimeImage> _image = new(load);
        public override RuntimeImage Image => _image.Value;
    }

    /// <summary>A cell of a subdivided image, drawn into the frame it replaces or into a new one of the set's size.</summary>
    internal sealed class CellFrame(Sheet sheet, int x, int y, FrameSource? replaced, (int Width, int Height) setSize) : FrameSource
    {
        private volatile RuntimeImage? _image;

        public override (int Width, int Height) Size => replaced?.Size ?? setSize;

        /// <summary>Whether a later pack replaced the frame, so that nobody asks for it.</summary>
        public bool Replaced { get; set; }

        public override RuntimeImage Image
        {
            get
            {
                if (_image is null) sheet.Read();
                return _image!;
            }
        }

        public void Cut(RuntimeImage image)
        {
            var (width, height) = Size;
            _image = RuntimeImage.Copy(image.Pixels, image.Width, image.Height, x, y, width, height);
        }
    }

    /// <summary>A subdivided image: read once, for all of its cells, and not kept. One that cannot be read keeps its exception, as a whole image does.</summary>
    internal sealed class Sheet
    {
        private readonly Lazy<bool> _read;
        private List<CellFrame> _cells = [];

        public Sheet(Func<RuntimeImage> load) => _read = new(() =>
        {
            var cells = _cells;
            _cells = [];
            var image = load();
            foreach (var cell in cells)
                if (!cell.Replaced) cell.Cut(image);
            return true;
        });

        public void Add(CellFrame cell) => _cells.Add(cell);

        public void Read() => _ = _read.Value;
    }
}

/// <summary>What the map's drawing reads of a terrain object (<c>MapData</c>).</summary>
/// <param name="Sprites">The frames of its data set's sprites that it shows at each of the eight steps of the animation (<c>getSprite</c>).</param>
/// <param name="YOffset">How many pixels higher it is drawn (<c>Tile::getYOffset</c>).</param>
/// <param name="BigWall"><c>getBigWall</c>.</param>
/// <param name="IsDoor">A swinging door.</param>
/// <param name="IsUfoDoor">A door that slides, whose frames move only while it opens.</param>
/// <param name="SpecialType"><c>getSpecialType</c>.</param>
public sealed record RuntimeTerrainObject(IReadOnlyList<int> Sprites, int YOffset, int BigWall, bool IsDoor, bool IsUfoDoor, int SpecialType)
{
    private const int StartPoint = 1;

    /// <summary><c>isNoFloor</c>: as a floor it holds nothing, and shows what stands below it.</summary>
    public bool HasNoFloor { get; init; }

    /// <summary><c>getMiniMapIndex</c>: its frame of <c>SCANG.DAT</c>, counted from the 35th, on the minimap; 0 for none.</summary>
    public int MiniMapIndex { get; init; }

    /// <summary><c>getTerrainLevel</c>: how high it lifts what stands on it, 0 to -24.</summary>
    public int TerrainLevel { get; init; }

    /// <summary>MapData::isBackTileObject: as an object it is drawn behind what stands on the tile, unless it is a wall on the tile's east or south.</summary>
    public bool IsBackObject => BigWall is < 6 or 9;

    /// <summary>A door of X-COM's craft, whose opening skips from its third frame to its last (<c>Tile::animate</c>).</summary>
    public bool OpensAtOnce => SpecialType == StartPoint;
}

/// <summary>
/// Builds the surface sets: the game's as <c>Mod::loadVanillaResources</c> and <c>Mod::loadBattlescapeResources</c> do, the hair of
/// the option <c>battleHairBleach</c>, then the mods' <c>extraSprites</c> (<c>ExtraSprites::loadSurfaceSet</c>).
/// </summary>
/// <param name="readFile">The bytes of a file in the virtual file system, or <see langword="null"/> when absent.</param>
/// <param name="listFiles">The file names of a virtual folder.</param>
/// <param name="sprites">The <c>extraSprites</c> packs by type, in load order.</param>
/// <param name="resources">Each mod's offset and each set's count of shared frames.</param>
/// <param name="validationMode">Whether a PCK file that ends early is refused or read as far as it goes (ADR 0026).</param>
/// <param name="warn">Told of each image of a folder that cannot be read, which the reference logs and leaves out.</param>
public sealed class RuntimeSurfaceSetLoader(Func<string, byte[]?> readFile, Func<string, IReadOnlyList<string>> listFiles,
    IReadOnlyDictionary<string, IReadOnlyList<ExtraSpriteDeclaration>> sprites, ResolvedResourceCatalog? resources,
    InputValidationMode validationMode = InputValidationMode.Strict, Action<string>? warn = null)
{
    // The sets that the reference opens by name, with their frames' size; one without a file starts empty. A PCK file's offsets are in the TAB file beside it.
    private static readonly FrozenDictionary<string, (string? File, int Width, int Height)> GameSets = new Dictionary<string, (string?, int, int)>
    {
        ["GlobeMarkers"] = (null, 3, 3),
        ["CustomArmorPreviews"] = (null, 12, 20),
        ["CustomItemPreviews"] = (null, 12, 20),
        ["TinyRanks"] = (null, 7, 7),
        ["Touch"] = (null, 32, 24),
        ["BASEBITS.PCK"] = ("GEOGRAPH/BASEBITS.PCK", 32, 40),
        ["INTICON.PCK"] = ("GEOGRAPH/INTICON.PCK", 32, 40),
        ["TEXTURE.DAT"] = ("GEOGRAPH/TEXTURE.DAT", 32, 32),
        ["SCANG.DAT"] = ("GEODATA/SCANG.DAT", 4, 4),
        ["SPICONS.DAT"] = ("UFOGRAPH/SPICONS.DAT", 32, 24),
        ["CURSOR.PCK"] = ("UFOGRAPH/CURSOR.PCK", 32, 40),
        ["SMOKE.PCK"] = ("UFOGRAPH/SMOKE.PCK", 32, 40),
        ["HIT.PCK"] = ("UFOGRAPH/HIT.PCK", 32, 40),
        ["X1.PCK"] = ("UFOGRAPH/X1.PCK", 128, 64),
        ["MEDIBITS.DAT"] = ("UFOGRAPH/MEDIBITS.DAT", 52, 58),
        ["DETBLOB.DAT"] = ("UFOGRAPH/DETBLOB.DAT", 16, 16),
        ["Projectiles"] = (null, 3, 3),
        ["UnderwaterProjectiles"] = (null, 3, 3),
        ["BLANKS.PCK"] = ("TERRAIN/BLANKS.PCK", 32, 40),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>The sets whose file Mod::loadVanillaResources and Mod::loadBattlescapeResources open by name, in their order.</summary>
    private static readonly string[] OpenedByName = ["BASEBITS.PCK", "INTICON.PCK", "TEXTURE.DAT", "SCANG.DAT", "SPICONS.DAT", "CURSOR.PCK", "SMOKE.PCK", "HIT.PCK",
        "X1.PCK", "MEDIBITS.DAT", "DETBLOB.DAT", "BLANKS.PCK"];

    private readonly Lazy<FrozenDictionary<string, string>> _units = new(() => listFiles("UNITS")
        .Where(static name => name.EndsWith(".pck", StringComparison.OrdinalIgnoreCase))
        .GroupBy(static name => name.ToUpperInvariant(), StringComparer.Ordinal)
        .ToFrozenDictionary(static names => names.Key, static names => names.Last(), StringComparer.Ordinal));

    /// <summary>
    /// Mod::getSurfaceSet: the set, or null when neither the game nor a pack has it. A game file that is missing gives the
    /// reference's exception; the application asks for all of them at the start (<see cref="RequireGameFiles"/>), a rule-only build does not (ADR 0049).
    /// </summary>
    /// <param name="name">The set.</param>
    /// <param name="hairBleach">The option <c>battleHairBleach</c>, which changes the game's soldiers and no mod's sprite.</param>
    public RuntimeSurfaceSet? Load(string name, bool hairBleach)
    {
        ArgumentNullException.ThrowIfNull(name);
        var game = LoadGameSet(name, hairBleach);
        var packs = sprites.GetValueOrDefault(name)?.Where(static pack => !pack.SingleImage).ToArray() ?? [];
        if (game is null && packs.Length == 0) return null;
        var frames = new Dictionary<int, RuntimeSurfaceSet.FrameSource>();
        foreach (var (index, image) in game?.Frames ?? []) frames[index] = new RuntimeSurfaceSet.LoadedFrame(image);
        var size = game?.Size;
        foreach (var pack in packs) AddPack(pack, frames, ref size);
        return new RuntimeSurfaceSet(name, frames);
    }

    /// <summary>MapDataSet::loadData's sprites: the frames of a terrain's data set, which no <c>extraSprites</c> change.</summary>
    public RuntimeSurfaceSet LoadTerrain(string dataSet) =>
        new(dataSet, ReadPck($"TERRAIN/{dataSet}.PCK", 32, 40).Select(static frame =>
            KeyValuePair.Create(frame.Key, (RuntimeSurfaceSet.FrameSource)new RuntimeSurfaceSet.LoadedFrame(frame.Value))));

    /// <summary>What <c>MapDataSet::loadData</c> gives the drawing of a data set's objects, with the four of its patch's keys that change it (<c>MCDPatch::modifyData</c>).</summary>
    public IReadOnlyList<RuntimeTerrainObject> LoadTerrainObjects(string dataSet, RuntimeMcdPatch? patch)
    {
        var records = McdTerrainCodec.Decode(new BinaryDataReader(Require($"TERRAIN/{dataSet}.MCD"))).Records;
        var objects = new RuntimeTerrainObject[records.Count];
        for (var index = 0; index < objects.Length; index++)
        {
            var record = records[index];
            int[] frames = [.. record.Frames.Span];
            // The offset is kept in a signed byte (TileObjectCache).
            objects[index] = new(Array.AsReadOnly(frames), unchecked((sbyte)record.PositionLevel), record.BigWall, record.IsDoor, record.IsUfoDoor, record.TargetType) { HasNoFloor = record.HasNoFloor, TerrainLevel = record.TerrainLevel, MiniMapIndex = record.MiniMapIndex };
        }
        foreach (var entry in patch?.Entries ?? [])
        {
            if (entry.Index >= (ulong)objects.Length) throw new InvalidDataException($"MCD {dataSet} has no object {entry.Index}");
            ref var target = ref objects[entry.Index];
            if (entry.Integers.TryGetValue("bigWall", out var bigWall)) target = target with { BigWall = bigWall };
            if (entry.Integers.TryGetValue("specialType", out var special)) target = target with { SpecialType = special };
            if (entry.Integers.TryGetValue("terrainHeight", out var level)) target = target with { TerrainLevel = level };
            if (entry.Booleans.TryGetValue("noFloor", out var noFloor)) target = target with { HasNoFloor = noFloor };
        }
        return Array.AsReadOnly(objects);
    }

    /// <summary>
    /// Finds the files that the reference opens by name for its sets and surfaces while loading, without reading them: a missing one is its exception, so
    /// that it stops the start and not a battle.
    /// </summary>
    /// <param name="exists">Whether the virtual file system has a file.</param>
    public void RequireGameFiles(Func<string, bool> exists)
    {
        ArgumentNullException.ThrowIfNull(exists);
        // The two surfaces that are opened by name too, whatever image a mod gives in their place.
        foreach (var file in OpenedByName.Select(static name => GameSets[name].File!).Prepend(RuntimeSurfaceCatalog.InterwinFile)) RequireSet(file);
        foreach (var file in _units.Value.Values.Order(StringComparer.Ordinal)) RequireSet("UNITS/" + file);
        RequireSet(RuntimeSurfaceCatalog.BattleWindowBackgroundFile);
        foreach (var name in RequiredUnits)
            if (!_units.Value.ContainsKey(name)) throw SetMissing(name);

        void RequireSet(string file)
        {
            foreach (var path in file.EndsWith(".PCK", StringComparison.OrdinalIgnoreCase) ? new[] { Path.ChangeExtension(file, ".TAB"), file } : [file])
                if (!exists(path)) throw RuntimeSurfaces.FileNotFound(path);
        }
    }

    private static readonly string[] RequiredUnits = ["BIGOBS.PCK", "FLOOROB.PCK", "HANDOB.PCK"];

    private static InvalidOperationException SetMissing(string name) => new($"Surface set {name} not found.");

    private ((int Width, int Height) Size, Dictionary<int, RuntimeImage> Frames)? LoadGameSet(string name, bool hairBleach)
    {
        // The sets of UNITS are loaded last, each under its name in capitals.
        if (_units.Value.TryGetValue(name, out var unitFile))
        {
            var height = name == "BIGOBS.PCK" ? 48 : 40;
            var frames = ReadPck("UNITS/" + unitFile, 32, height);
            if (hairBleach) RuntimeHairBleach.Apply(name, frames);
            return ((32, height), frames);
        }
        if (RequiredUnits.Contains(name)) throw SetMissing(name);
        if (!GameSets.TryGetValue(name, out var set)) return null;
        var size = (set.Width, set.Height);
        if (set.File is null) return (size, []);
        if (set.File.EndsWith(".PCK", StringComparison.Ordinal)) return (size, ReadPck(set.File, set.Width, set.Height));
        var dat = new Dictionary<int, RuntimeImage>();
        RuntimeImage.ReadDatFrames(Require(set.File), set.Width, set.Height, dat);
        return (size, dat);
    }

    private Dictionary<int, RuntimeImage> ReadPck(string path, int width, int height)
    {
        // SurfaceSet::loadPck opens the offsets first.
        var offsets = new BinaryDataReader(Require(Path.ChangeExtension(path, ".TAB")));
        var frames = PckSpriteSetCodec.Decode(new BinaryDataReader(Require(path)), offsets, width, height, validationMode: validationMode);
        var images = new Dictionary<int, RuntimeImage>(frames.Count);
        for (var index = 0; index < frames.Count; index++) images[index] = new RuntimeImage(width, height, frames[index]);
        return images;
    }

    private byte[] Require(string path) => readFile(path) ?? throw RuntimeSurfaces.FileNotFound(path);

    private RuntimeImage ReadImage(string path) => RuntimeSurfaces.ReadImage(readFile, path);

    /// <summary>ExtraSprites::loadSurfaceSet.</summary>
    private void AddPack(ExtraSpriteDeclaration pack, Dictionary<int, RuntimeSurfaceSet.FrameSource> frames, ref (int Width, int Height)? size)
    {
        var subdivision = pack.SubX != 0 && pack.SubY != 0;
        // A set without a frame takes the pack's size, as a set that the pack makes does.
        if (size is null || frames.Count == 0) size = subdivision ? (pack.SubX, pack.SubY) : (pack.Width, pack.Height);
        var (setSize, set) = (size.Value, pack.Type);
        // A set that the reference gives no count shares every index: a mod's frame replaces the game's or lies beside it.
        var shared = resources is null ? int.MaxValue : ResourceDescriptorResolver.SharedFrames(resources.SharedSpriteCounts, set);
        var offset = pack.Source is { } source ? resources?.ModOffsets.GetValueOrDefault(source.ModId) ?? 0 : 0;
        foreach (var (start, file) in pack.Files.OrderBy(static file => file.Key))
        {
            var index = start;
            if (file.EndsWith('/'))
            {
                // An image that cannot be read leaves its index to the next one, so they are read here.
                foreach (var name in listFiles(file).Where(ResourceDescriptorResolver.IsImageFile).Order(NaturalOrder.Instance))
                {
                    try
                    {
                        Put(index, new RuntimeSurfaceSet.LoadedFrame(ReadImage(file + name)));
                        index++;
                    }
                    catch (InvalidDataException error)
                    {
                        warn?.Invoke(error.Message);
                        frames.Remove(At(index));
                    }
                }
            }
            else if (!subdivision)
            {
                Put(index, new RuntimeSurfaceSet.FileFrame(() => ReadImage(file)));
            }
            else
            {
                var sheet = new RuntimeSurfaceSet.Sheet(() => ReadImage(file));
                for (var y = 0; y < pack.Height / pack.SubY; y++)
                {
                    for (var x = 0; x < pack.Width / pack.SubX; x++, index++)
                    {
                        var cell = new RuntimeSurfaceSet.CellFrame(sheet, x * pack.SubX, y * pack.SubY, frames.GetValueOrDefault(At(index)), setSize);
                        sheet.Add(cell);
                        Put(index, cell);
                    }
                }
            }
        }

        // ExtraSprites::getFrame.
        int At(int index) => index >= shared ? checked(index + offset) : index;

        void Put(int index, RuntimeSurfaceSet.FrameSource frame)
        {
            if (frames.TryGetValue(At(index), out var replaced) && replaced is RuntimeSurfaceSet.CellFrame cell) cell.Replaced = true;
            frames[At(index)] = frame;
        }
    }
}

/// <summary>
/// The option <c>battleHairBleach</c>: <c>Mod::loadBattlescapeResources</c>' "fix" of the colours in the original soldiers' sprites, so
/// that the hair of a soldier can be recoloured apart from the face and the armor. A frame that the game's file lacks is left out, where the reference reads a null one.
/// </summary>
internal static class RuntimeHairBleach
{
    private const int ShadeMax = 15;
    private const int UfoHair = 9 << 4, UfoFace = 6 << 4;
    private const int TftdManHair = 4 << 4, TftdWomanHair = 1 << 4, TftdFace = 10 << 4, TftdPink = 14 << 4, TftdIonArmor = 8 << 4;

    /// <summary>Whether the option changes the set.</summary>
    public static bool Changes(string set) => set is "XCOM_1.PCK" or "TDXCOM_0.PCK" or "TDXCOM_1.PCK" or "TDXCOM_2.PCK";

    public static void Apply(string set, IReadOnlyDictionary<int, RuntimeImage> frames)
    {
        switch (set)
        {
            case "XCOM_1.PCK":
                PersonalArmor(frames);
                break;
            case "TDXCOM_0.PCK" or "TDXCOM_1.PCK" or "TDXCOM_2.PCK":
                TftdArmor(frames, ionArmor: set == "TDXCOM_2.PCK");
                break;
        }
    }

    private static void PersonalArmor(IReadOnlyDictionary<int, RuntimeImage> frames)
    {
        for (var i = 0; i < 8; i++)
        {
            // The chest.
            Recolor(frames, 4 * 8 + i, 0, 32, 6, 9, static color => UfoHairOf(color, UfoFace + 5));
            Recolor(frames, 4 * 8 + i, 0, 32, 9, 10, static color => UfoHairOf(color, UfoFace + 6));
        }
        // The fall.
        for (var i = 0; i < 3; i++) Recolor(frames, 264 + i, 11, 20, 0, 24, static color => UfoHairOf(color, UfoFace + 6));
    }

    private static void TftdArmor(IReadOnlyDictionary<int, RuntimeImage> frames, bool ionArmor)
    {
        for (var i = 0; i < 16; i++)
        {
            // The chests without a helmet: the women's come first.
            if (i < 8)
            {
                Recolor(frames, 262 + i, 0, 32, 6, 18, static color => IsShadeOf(color, TftdWomanHair) ? TftdManHair + (color & ShadeMax) : color);
                // Pixels of the ion armor that were no hair.
                if (ionArmor && frames.TryGetValue(262 + i, out var chest))
                {
                    if (i == 0) chest.Put(18, 14, 16);
                    else if (i == 3) chest.Put(19, 12, 20);
                    else if (i == 6) chest.Put(13, 14, 16);
                }
            }
            Recolor(frames, 262 + i, 0, 32, 0, 40, PinkFace);
        }
        // The fall's first two frames. (The reference has other rows for a fourth armor, which it never reaches.)
        for (var i = 0; i < 2; i++)
        {
            Recolor(frames, 256 + i, 0, 32, 0, 17, static color => color == 151 ? TftdPink + (color & ShadeMax) + 2
                : IsShadeOf(color, TftdIonArmor) ? TftdPink + (color & ShadeMax) : color);
            Recolor(frames, 256 + i, 0, 32, 0, 40, PinkFace);
        }
        if (!ionArmor) return;
        foreach (var index in frames.Keys)
            Recolor(frames, index, 0, 32, 0, 40, static color => color switch
            {
                153 => TftdIonArmor + 12,
                151 => TftdIonArmor + 10,
                148 => TftdIonArmor + 4,
                147 => TftdIonArmor + 2,
                _ => IsShadeOf(color, TftdWomanHair) ? TftdIonArmor + (color & ShadeMax) : color,
            });
    }

    private static int UfoHairOf(int color, int cutoff) => color > cutoff && color <= UfoFace + ShadeMax ? UfoHair + (color & ShadeMax) - 6 : color;

    // Pink, so that the face is not taken for the ion armor's backpack, which has the same colours.
    private static int PinkFace(int color) => IsShadeOf(color, TftdFace) ? TftdPink + (color & ShadeMax) : color;

    private static bool IsShadeOf(int color, int group) => color >= group && color <= group + ShadeMax;

    private static void Recolor(IReadOnlyDictionary<int, RuntimeImage> frames, int index, int left, int right, int top, int bottom, Func<int, int> recolor)
    {
        if (!frames.TryGetValue(index, out var frame)) return;
        for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++) frame.Put(x, y, (byte)recolor(frame.GetPixel(x, y)));
    }
}
