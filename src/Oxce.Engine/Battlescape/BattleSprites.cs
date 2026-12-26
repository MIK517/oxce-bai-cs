using System.Collections.Immutable;
using System.Globalization;
using Oxce.Core.Graphics;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The battle sprite service (ADR 0050): the frames of the game's and the mods' surface sets and of the terrains' data sets as
/// surfaces to draw from, the panels, and the tables of the vapour. Everything is read when it is first asked for: a set of a large
/// mod has thousands of images and a battle draws a few. A mod's sprites have the index that the rules give them, already in the mod's range.
/// </summary>
/// <remarks>For the thread that draws.</remarks>
/// <param name="content">The loaded presentation.</param>
/// <param name="look">What the rules say of which sprite a thing has.</param>
/// <param name="hairBleach">The option <c>battleHairBleach</c>.</param>
public sealed class BattleSprites(RuntimePresentationContent content, RuntimeBattleLook look, bool hairBleach)
{
    /// <summary>RuleSoldier::LookVariantBits.</summary>
    private const int LookVariantBits = 6;

    private readonly RuntimePresentationContent _content = content ?? throw new ArgumentNullException(nameof(content));
    private readonly RuntimeBattleLook _look = look ?? throw new ArgumentNullException(nameof(look));
    private readonly Dictionary<string, BattleSpriteSet?> _sets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BattleSpriteSet> _terrains = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TerrainSprites?[]> _objects = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<RuntimeTerrainObject>> _objectRules = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IndexedSurface?> _floorItems = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RuntimeHeldItemLook> _heldItems = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RuntimeHandItemLook> _handItems = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IndexedSurface> _marks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ArmorSprites> _armors = new(StringComparer.Ordinal);

    /// <summary>Mod::getSurfaceSet with <c>error</c>: a set that neither the game nor a mod has is the reference's exception.</summary>
    public BattleSpriteSet Set(string name) => Find(name) ?? new BattleSpriteSet(_content.GetSurfaceSet(name, hairBleach));

    /// <summary>Mod::getSurfaceSet without <c>error</c>.</summary>
    public BattleSpriteSet? Find(string name)
    {
        if (_sets.TryGetValue(name, out var set)) return set;
        set = _content.FindSurfaceSet(name, hairBleach) is { } loaded ? new BattleSpriteSet(loaded) : null;
        _sets.Add(name, set);
        return set;
    }

    /// <summary>MapDataSet::getSurfaceset: the sprites of a terrain's data set, which the parts' frames count from 0.</summary>
    public BattleSpriteSet Terrain(string dataSet)
    {
        if (_terrains.TryGetValue(dataSet, out var set)) return set;
        set = new BattleSpriteSet(_content.LoadTerrainSet(dataSet));
        _terrains.Add(dataSet, set);
        return set;
    }

    /// <summary>MapDataSet::getObject, as the map draws it: the object's look with its eight frames.</summary>
    public TerrainSprites TerrainObject(string dataSet, int index)
    {
        if (!_objects.TryGetValue(dataSet, out var objects))
        {
            var rules = _look.TerrainObjects(dataSet);
            _objectRules.Add(dataSet, rules);
            _objects.Add(dataSet, objects = new TerrainSprites?[rules.Count]);
        }
        if ((uint)index >= (uint)objects.Length) throw new ArgumentOutOfRangeException(nameof(index), index, $"MCD {dataSet} has no such object.");
        if (objects[index] is { } known) return known;
        var look = _objectRules[dataSet][index];
        var set = Terrain(dataSet);
        return objects[index] = new TerrainSprites(look, [.. look.Sprites.Select(set.Frame)]);
    }

    /// <summary>An item in a unit's hand.</summary>
    public RuntimeHeldItemLook HeldItem(string itemType)
    {
        if (!_heldItems.TryGetValue(itemType, out var look)) _heldItems.Add(itemType, look = _look.HeldItem(itemType));
        return look;
    }

    /// <summary>An item in a hand of the panel.</summary>
    internal RuntimeHandItemLook HandItem(string itemType)
    {
        if (!_handItems.TryGetValue(itemType, out var look)) _handItems.Add(itemType, look = _look.HandItem(itemType));
        return look;
    }

    /// <summary>An item's sounds and messages.</summary>
    internal RuntimeItemPresentation Item(string itemType) => _look.Item(itemType);

    /// <summary>The battle's sounds of the <c>constants</c> section.</summary>
    internal RuntimeBattlePresentation Constants => _look.Constants;

    /// <summary>The frame of <c>SPICONS.DAT</c> of a special weapon's button.</summary>
    internal int SpecialIcon(string itemType) => _look.Item(itemType).SpecialIconSprite;

    /// <summary>What the panel draws of a soldier's type.</summary>
    internal RuntimeSoldierLook Soldier(string soldierType) => _look.Soldier(soldierType);

    /// <summary>An armor's images of a soldier.</summary>
    internal RuntimeAvatarLook Avatar(string armorType) => _look.Avatar(armorType);

    /// <summary>The sections of an inventory in the mod's order.</summary>
    internal IReadOnlyList<RuntimeInventorySectionLook> InventorySections => _look.InventorySections;

    /// <summary>The image of the inventory's mark on a body that loses health in a battle with those enviro effects.</summary>
    internal string InventoryShockMark(string enviroEffectsId) => _look.InventoryShockMarkImage(enviroEffectsId);

    /// <summary>The palettes that take another's colours in a battle with those enviro effects.</summary>
    internal IReadOnlyList<KeyValuePair<string, string>> EnviroPalettes(string enviroEffectsId) => _look.EnviroPalettes(enviroEffectsId);

    /// <summary>A soldier in an armor, for the panel's face and the inventory's paperdoll: Soldier::getArmorLayers, or the image by the gender and the look, then by the armor alone.</summary>
    internal IEnumerable<IndexedSurface> SoldierImages(string armor, BattleSoldierLook soldier)
    {
        var look = Avatar(armor);
        var gender = soldier.Female ? "F" : "M";
        // The variant's highest bits count first: what a mod has no image for falls back to fewer of them.
        var faces = Enumerable.Range(0, LookVariantBits + 1).Select(bits => string.Create(CultureInfo.InvariantCulture, $"{gender}{soldier.Look + (soldier.LookVariant & ((1 << LookVariantBits) - 1 >> bits)) * 4}"));
        if (look.Layers is { } layers)
        {
            var found = faces.Append(gender + "0").FirstOrDefault(layers.ContainsKey) ?? throw new InvalidOperationException($"Layered armor sprite definition ({armor}) not found!");
            return layers[found].Select(Panel);
        }
        return [faces.Select(face => FindPanel($"{look.Image}{face}.SPK")).FirstOrDefault(static image => image is not null) ?? FindPanel(look.Image + ".SPK") ?? Panel(look.Image)];
    }

    /// <summary>
    /// The paperdoll of a unit that is no soldier (<c>InventoryState::init</c>): <c>spriteInv</c>, alone, as a file or with the look <c>M0</c>; null for an armor without one.
    /// </summary>
    public IndexedSurface? UnitImage(string armor) => Avatar(armor).Image is var image ? FindPanel(image) ?? FindPanel(image + ".SPK") ?? FindPanel(image + "M0.SPK") : null;

    /// <summary>
    /// The palette transformations of the battle's enviro effects (<c>BattlescapeState</c>'s constructor), one after the other: a palette that took another's colours passes them on. One that does not
    /// exist changes nothing.
    /// </summary>
    internal void ChangePalettes(ScreenContext context, string enviroEffectsId)
    {
        var changed = new Dictionary<string, ImmutableArray<Rgba32>>(StringComparer.Ordinal);
        foreach (var (name, source) in EnviroPalettes(enviroEffectsId))
        {
            if (Colors(name) is not { } old || Colors(source) is not { } taken) continue;
            // Palette::copyFrom: a longer palette keeps the rest of its colours.
            changed[name] = taken.Length >= old.Length ? taken : [.. taken, .. old.AsSpan()[taken.Length..]];
        }
        context.ChangedPalettes = changed;

        ImmutableArray<Rgba32>? Colors(string name) => changed.TryGetValue(name, out var now) ? now : context.Content.Palettes.TryGetValue(name, out var palette) ? palette.Colors : null;
    }

    /// <summary>An armor with its sheet.</summary>
    public ArmorSprites Armor(string armorType)
    {
        if (_armors.TryGetValue(armorType, out var armor)) return armor;
        var look = _look.Armor(armorType);
        _armors.Add(armorType, armor = new ArmorSprites(armorType, look, Set(look.SpriteSheet)));
        return armor;
    }

    /// <summary>The first frame of an item's floor sprite before its script, -1 for none.</summary>
    internal int FloorItemFrame(string itemType) => _look.Item(itemType).FloorSprite;

    /// <summary>BattleItem::getFloorSprite before its script (<see cref="ItemSprite"/>): null for an item without one, the reference's exception where <c>FLOOROB.PCK</c> lacks it.</summary>
    public IndexedSurface? FloorItem(string itemType)
    {
        if (_floorItems.TryGetValue(itemType, out var sprite)) return sprite;
        var index = _look.Item(itemType).FloorSprite;
        if (index != -1) sprite = Set("FLOOROB.PCK").Frame(index) ?? throw new InvalidOperationException($"Image missing in 'FLOOROB.PCK' for item '{itemType}'");
        _floorItems.Add(itemType, sprite);
        return sprite;
    }

    /// <summary>The frame of <c>FLOOROB.PCK</c> of an item that is told by its black shape alone (<see cref="BattleDarkItem"/>).</summary>
    public IndexedSurface FloorItem(int sprite) => Set("FLOOROB.PCK").Frame(sprite) ?? throw new InvalidOperationException($"Image {sprite} missing in 'FLOOROB.PCK'");

    /// <summary>A frame of <c>FLOOROB.PCK</c>, null for one that it lacks.</summary>
    internal IndexedSurface? FindFloorItem(int sprite) => Set("FLOOROB.PCK").Frame(sprite);

    /// <summary>The first of the four frames of <c>SMOKE.PCK</c> for a tile's smoke that does not burn.</summary>
    public int SmokeFrame(int smoke, int depth) => _look.Constants.SmokeFrame(smoke, depth);

    /// <summary>MapDataSet::unloadData: lets the terrains' sprites go when a battle ends.</summary>
    public void ReleaseTerrains()
    {
        _terrains.Clear();
        _objects.Clear();
        _objectRules.Clear();
    }

    /// <summary>The image of a mark over a body (<c>Map::Map</c>'s indicators).</summary>
    /// <param name="mark">The mark, not <see cref="BattleBodyMark.None"/>. The host tells only those that the mod has an image for.</param>
    /// <param name="enviroEffectsId">The battle's enviro effects, empty for none.</param>
    public IndexedSurface BodyMark(BattleBodyMark mark, string enviroEffectsId)
    {
        var name = mark switch
        {
            BattleBodyMark.Burning => "FloorBurnIndicator",
            BattleBodyMark.Wounded => "FloorWoundIndicator",
            BattleBodyMark.Shocked => _look.ShockMarkImage(enviroEffectsId),
            BattleBodyMark.Stunned => "FloorStunIndicator",
            _ => throw new ArgumentOutOfRangeException(nameof(mark)),
        };
        if (_marks.TryGetValue(name, out var known)) return known;
        var image = Surface(name);
        _marks.Add(name, known = IndexedSurface.Over(image.Width, image.Height, image.Memory));
        return known;
    }

    /// <summary>Mod::getSurface: a panel such as <c>ICONS.PCK</c>, or another image of the battle's screens.</summary>
    public RuntimeImage Surface(string name) => _content.GetSurface(name);

    /// <summary>The same to draw from; it is the content's own image, so nothing is drawn on it.</summary>
    internal IndexedSurface Panel(string name) => Over(_content.GetSurface(name));

    /// <summary>Mod::getSurface without <c>error</c>.</summary>
    internal IndexedSurface? FindPanel(string name) => _content.FindSurface(name) is { } image ? Over(image) : null;

    private static IndexedSurface Over(RuntimeImage image) => IndexedSurface.Over(image.Width, image.Height, image.Memory);

    /// <summary>Map's <c>_transparencies</c>: the vapour's table at the battle's depth; null when no vapour is drawn.</summary>
    public RuntimeTransparencyTable? Transparencies(int depth) => _content.FindTransparencies(depth);
}

/// <summary>A terrain object to draw: its look, and its sprite at each of the eight steps of the animation, null where its set has none.</summary>
public sealed record TerrainSprites(RuntimeTerrainObject Look, IReadOnlyList<IndexedSurface?> Frames)
{
    private readonly IndexedSurface?[] _frames = [.. Frames];

    internal IndexedSurface? Frame(int step) => _frames[step];
}

/// <summary>An armor to draw a unit with: its look and the sheet that its drawing routine takes the frames of.</summary>
public sealed record ArmorSprites(string Type, RuntimeArmorLook Look, BattleSpriteSet Sheet);

/// <summary>A surface set to draw from: each frame becomes a surface when it is first asked for.</summary>
public sealed class BattleSpriteSet
{
    private readonly RuntimeSurfaceSet _set;
    private readonly Dictionary<int, IndexedSurface?> _frames = [];

    internal BattleSpriteSet(RuntimeSurfaceSet set) => _set = set;

    /// <summary>SurfaceSet::getFrame: null at an index without a frame, which draws nothing. The surface is the set's own image: draw from it, not on it.</summary>
    public IndexedSurface? Frame(int index)
    {
        if (_frames.TryGetValue(index, out var frame)) return frame;
        if (_set.Find(index) is { } image) frame = IndexedSurface.Over(image.Width, image.Height, image.Memory);
        _frames.Add(index, frame);
        return frame;
    }
}
