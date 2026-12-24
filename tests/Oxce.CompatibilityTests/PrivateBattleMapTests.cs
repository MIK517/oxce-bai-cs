using System.Globalization;
using System.Text.Json;
using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.Engine.Battlescape;
using Oxce.FixtureSupport;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Oxce.Rendering;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The battle's map drawn of real battles (Phase 8 branch 3 S11), against the reference's own <c>Map::drawTerrain</c> (<c>tools/capture-battle-map-reference.ps1</c>,
/// <c>fixtures/reference-probes/battle/battle_map_probe.cpp</c>): 48 draws of each save, whose places, sizes, levels, cursors, fogs and animation steps the probe chose, 96 with a unit between two tiles (S14), and one
/// around each of up to 24 items after X-COM forgot the floors under them. The units are drawn alone as well in random poses, as are the items (S13). The UFO autosave is left out, as a
/// unit panics when it loads and flees at random. The expected files are private.
/// </summary>
public sealed class PrivateBattleMapTests(ITestOutputHelper output)
{
    public static TheoryData<string, string> Saves() => new()
    {
        { "vanilla-ufo", "battlescape 2.sav" }, { "vanilla-ufo", "battlescape.sav" },
        { "vanilla-tftd", "battlescape 1.sav" }, { "vanilla-tftd", "battlescape 2.sav" },
        { "modded/rosigma", "_autobattle_.asav" }, { "modded/rosigma", "battlescape 1.sav" }, { "modded/rosigma", "battlescape 2.sav" },
    };

    [Theory(SkipTestWithoutData = true)]
    [MemberData(nameof(Saves))]
    public void TheTerrainIsDrawnAsTheReferenceDrawsIt(string family, string save)
    {
        var name = BattleOracleRun.NameOf(family, save);
        using var oracle = TestFixtures.ReadVerifiedExpected("battle-map-" + name, privateOracle: true);
        var (sprites, scripts, model, battle) = Load(family, save, oracle.RootElement);
        // A draw's hash does not say why it differs; the light of the tiles does, one digit for each.
        var shades = string.Concat(Enumerable.Range(0, battle.Map.TileCount).Select(tile => battle.Map.Shade(tile).ToString("X", CultureInfo.InvariantCulture)));
        Assert.Equal(oracle.RootElement.GetProperty("shades").GetString(), shades);
        var harness = new ScreenHarness();
        var different = new List<string>();
        Map? map = null;
        var maps = new Dictionary<(int, int), Map>();
        var steps = 0;
        var draws = oracle.RootElement.GetProperty("draws").EnumerateArray().ToArray();
        var forgotten = oracle.RootElement.GetProperty("forgotten").EnumerateArray().Select(static tile => tile.GetInt32()).ToArray();
        const int still = 48, forgets = still + 96;
        Assert.Equal(forgets + forgotten.Length, draws.Length);
        var moves = 0;
        // Rosigma has scripts for the sprites of all items, which the black shape of one on an unknown floor does not have (ADR 0055).
        Assert.Equal(family == "modded/rosigma", forgotten.Length == 0);
        for (var index = 0; index < draws.Length; index++)
        {
            var draw = draws[index];
            if (index == forgets)
            {
                foreach (var tile in forgotten) battle.Map.RestoreDiscovered(tile, BattleTilePart.Floor, false);
                model = ModelOf(battle, oracle.RootElement);
                maps.Clear();
            }
            int Value(string property) => draw.GetProperty(property).GetInt32();
            bool Flag(string property) => draw.GetProperty(property).GetBoolean();
            var size = (Value("width"), Value("height"));
            if (!maps.TryGetValue(size, out map))
            {
                map = new Map(harness.Context, sprites, scripts, model, oracle.RootElement.GetProperty("tftd").GetBoolean(), size.Item1, size.Item2);
                map.Init();
                // The reference's maps share the tiles and the step.
                for (var step = 0; step < steps; step++) map.Animate(false);
                maps.Add(size, map);
            }
            steps += Value("steps");
            map.Camera.MapOffset = new BattlePosition(Value("x"), Value("y"), Value("z"));
            // Whether a floor lies over a unit is the last map's word, by its own camera.
            foreach (var other in maps.Values.Where(other => other != map).Append(map))
                for (var step = 0; step < Value("steps"); step++) other.Animate(false);
            if (map.Camera.ShowAllLayers != Flag("all")) map.Camera.ToggleShowAllLayers();
            if (map.Camera.ShowSingleLayer != Flag("single")) map.Camera.ToggleShowSingleLayer();
            (harness.Context.Ui.BattleFogOfWar, harness.Context.Ui.BattleFogOfWarColor) = (Value("fog"), Value("fogColor"));
            (map.NightVisionColor, map.NightVisionFade) = (Value("night"), Value("fade"));
            map.SetCursorType((CursorType)Value("cursor"), Value("cursorSize"));
            map.SetSelectorPosition(Value("mouseX"), Value("mouseY"));
            map.ResetObstacles();
            map.MarkObstacles(draw.GetProperty("obstacles").EnumerateArray().Select(mark =>
            {
                var (tile, part) = Math.DivRem(mark.GetInt32(), 5);
                return new BattleObstacleView(new BattlePosition(tile % model.Width, tile / model.Width % model.Length, tile / model.Width / model.Length), part < 4 ? (BattleTilePart)part : null);
            }));
            if (Flag("obstaclesShown")) map.EnableObstacles();
            model.Screen = new BattleScreenState(map.AnimationFrame, Flag("alt"), Flag("ctrl"));
            foreach (var breath in draw.GetProperty("breaths").EnumerateArray())
            {
                var (id, frame) = (breath[0].GetInt32(), breath[1].GetInt32());
                if (model.Units.ContainsKey(id)) model.SetMotion(id, model.MotionOf(id) with { BreathExhaleFrame = frame >= 3 ? frame - 3 : -1, BreathInhaleFrame = frame is > 0 and <= 3 ? 3 - frame : -1 });
            }
            Action? goBack = null;
            if (draw.TryGetProperty("mover", out var mover))
            {
                goBack = Walk(battle, model, map, mover);
                moves++;
            }
            map.Invalidate();
            map.Draw();
            goBack?.Invoke();
            if (Environment.GetEnvironmentVariable("OXCE_MAP_DUMP") is { Length: > 0 } folder) File.WriteAllBytes(Path.Combine(folder, $"{name}-{index}.bin"), map.Buffer!.Pixels.ToArray());
            if (draw.GetProperty("hash").GetString() != HashOf(map.Buffer!)) different.Add(index.ToString(CultureInfo.InvariantCulture));
        }
        Assert.Equal(forgets - still, moves);
        Assert.True(different.Count == 0, $"{different.Count} draws of {name} differ: {string.Join(", ", different)}");
    }

    /// <summary>
    /// <c>UnitSprite::draw</c> of every unit in sixteen random poses, and <c>ItemSprite</c> of the items on the floors and in hands, each with the mod's scripts;
    /// in the plain games also of all their armors, with random weapons.
    /// </summary>
    [Theory(SkipTestWithoutData = true)]
    [MemberData(nameof(Saves))]
    public void UnitsAndItemsAreDrawnAsTheReferenceDrawsThem(string family, string save)
    {
        var name = BattleOracleRun.NameOf(family, save);
        using var oracle = TestFixtures.ReadVerifiedExpected("battle-map-" + name, privateOracle: true);
        var root = oracle.RootElement;
        var (sprites, scripts, model, battle) = Load(family, save, null);
        var tftd = root.GetProperty("tftd").GetBoolean();
        // A unit that X-COM does not see is drawn as its own side sees it.
        var scenes = new[] { model, ModelOf(battle, null, new BattleViewer(BattleFaction.Hostile)), ModelOf(battle, null, new BattleViewer(BattleFaction.Neutral)) }.Select(scene =>
        {
            var posed = new PosedScene(scene);
            return (Scene: posed, Scripts: scripts.Over(posed));
        }).ToArray();
        var different = new List<string>();
        var (items, poses, refused) = (0, 0, 0);
        foreach (var draw in root.GetProperty("items").EnumerateArray())
        {
            var unit = Number(draw, "unit");
            var id = Number(draw, "item");
            var (scene, run) = scenes.First(scene => unit < 0 || scene.Scene.Model.Units.ContainsKey(unit));
            scene.Pose(null, default, Number(draw, "frame"));
            var item = new ItemSprite(sprites, run);
            var patch = Patch(Number(draw, "seed"));
            var type = draw.GetProperty("type").GetString()!;
            Check(draw, patch, $"item {id} {type}", () =>
            {
                item.Draw(patch, id, type, 0, 0, Number(draw, "shade"), Number(draw, "frame"));
                item.DrawShadow(patch, id, type, 48, 50, Number(draw, "frame"));
            });
            items++;
        }
        foreach (var draw in root.GetProperty("units").EnumerateArray())
        {
            var id = Number(draw, "unit");
            var (scene, run) = scenes.First(scene => scene.Scene.Model.Units.ContainsKey(id));
            DrawPose(draw, scene, run, scene.Model.Units[id], default, $"unit {id}");
        }
        var carrier = Number(root, "carrier");
        foreach (var draw in root.GetProperty("armors").EnumerateArray())
        {
            var (scene, run) = scenes.First(scene => scene.Scene.Model.Units.ContainsKey(carrier));
            var armor = draw.GetProperty("armor").GetString()!;
            var view = scene.Model.Units[carrier];
            view = view with
            {
                Look = view.Look! with
                {
                    ArmorId = armor,
                    Size = battle.Rules!.Armors.GetRequiredValue(armor).Size,
                    TurretType = Number(draw, "turretType"),
                    Female = Flag(draw, "female"),
                    OriginalFaction = (BattleFaction)Number(draw, "faction"),
                    Flies = Flag(draw, "flies"),
                    OriginallyFlies = Flag(draw, "fliesFirst"),
                    StandHeight = Number(draw, "stand"),
                    KneelHeight = Number(draw, "kneel"),
                },
                LeftHandActive = Flag(draw, "leftActive"),
                RightHand = Held("right"),
                LeftHand = Held("left"),
            };
            DrawPose(draw, scene, run, view, new BattleUnitMotion { Overkill = Number(draw, "overkill"), MaxHealth = Number(draw, "health") }, $"armor {armor} (routine {sprites.Armor(armor).Look.DrawingRoutine})");
            BattleHeldItemView? Held(string hand) => draw.GetProperty(hand).GetString() is { Length: > 0 } type ? new BattleHeldItemView(-1, type) : null;
        }
        output.WriteLine($"{name}: {items} items, {poses} poses, {refused} refused as in the reference, {different.Count} differences");
        Assert.True(items > 0 && poses > refused * 2);
        Assert.True(different.Count == 0, $"{different.Count} of {items + poses} differ: {string.Join("; ", different.Take(12))}");

        static int Number(JsonElement draw, string property) => draw.GetProperty(property).GetInt32();
        static bool Flag(JsonElement draw, string property) => draw.GetProperty(property).GetBoolean();

        void DrawPose(JsonElement draw, PosedScene scene, IBattleSceneScripts run, BattleUnitView view, BattleUnitMotion body, string what)
        {
            var status = Number(draw, "status");
            var breath = Number(draw, "breath");
            var frame = Number(draw, "frame");
            view = view with { Direction = Number(draw, "dir"), TurretDirection = Number(draw, "turret"), Kneeled = Flag(draw, "kneeled"), Floating = Flag(draw, "floating"), Fire = Number(draw, "fire") };
            // The statuses from walking to collapsing are the motions, in their order.
            var motion = body with { Motion = (BattleMotion)status, WalkingPhase = Number(draw, "walk"), FallingPhase = Number(draw, "fall"), FloorAbove = Flag(draw, "above"), BreathExhaleFrame = breath, BreathInhaleFrame = breath == 0 ? 0 : -1 };
            scene.Pose(view, motion, frame);
            var patch = Patch(Number(draw, "seed"));
            var mask = draw.GetProperty("mask").EnumerateArray().Select(static side => side.GetInt32()).ToArray();
            var sprite = new UnitSprite(sprites, run, Flag(draw, "helmet"), tftd);
            Check(draw, patch, $"{what} at {frame}, {motion}, direction {view.Direction}", () =>
            {
                for (var part = 0; part < view.Look!.Size * view.Look.Size; part++)
                    sprite.Draw(patch, view, motion, part, 32, 40, Number(draw, "shade"), new SurfaceRegion(mask[0], mask[1], mask[2], mask[3]), Flag(draw, "facing"), frame);
            });
            poses++;
        }

        void Check(JsonElement draw, IndexedSurface patch, string what, Action paint)
        {
            string hash;
            try
            {
                paint();
                hash = HashOf(patch);
            }
            catch (InvalidOperationException)
            {
                (hash, refused) = ("error", refused + 1);
            }
            if (draw.GetProperty("hash").GetString() is var expected && expected != hash) different.Add($"{what}: {expected}, drawn {hash}");
        }
    }

    /// <summary>
    /// Takes a unit to where the probe's stands between two tiles, by what the host tells of a step (the unit, its new place and the tiles there), and gives what takes it back.
    /// </summary>
    private static Action Walk(BattleState battle, BattlePresentationModel model, Map map, JsonElement mover)
    {
        int Value(string property) => mover.GetProperty(property).GetInt32();
        BattlePosition At(string property)
        {
            var tile = Value(property);
            return new(tile % model.Width, tile / model.Width % model.Length, tile / model.Width / model.Length);
        }
        var unit = battle.UnitById(Value("unit"))!;
        var before = model.Units[unit.Id];
        var (from, at) = (unit.Position!.Value, At("at"));
        Assert.Equal(from, At("from"));
        var worn = (unit.ArmorId, unit.ArmorSize);
        var armor = mover.GetProperty("armor").GetString()!;
        // In the plain games it may be a large one, which no unit that X-COM sees has.
        var size = battle.Rules!.Armors.GetRequiredValue(armor).Size;
        Wear((armor, size), from);
        model.Apply(new BattleUnitsChanged(BattleFaction.Player, [before with { Look = before.Look! with { ArmorId = armor, Size = size }, Direction = Value("dir"), Floating = mover.GetProperty("floating").GetBoolean(), Kneeled = false }]));
        Stand(at);
        map.HoldBreath(unit.Id);
        var rest = model.MotionOf(unit.Id);
        var (diagonal, phase) = Math.DivRem(Value("phase"), 8);
        model.SetMotion(unit.Id, rest with
        {
            // The statuses from walking on are the motions, in their order.
            Motion = (BattleMotion)Value("status"),
            WalkingPhase = phase,
            DiagonalPhase = diagonal * 8,
            VerticalDirection = Value("vertical"),
            Destination = At("to"),
            LastPosition = At("from"),
        });
        map.MovingUnitId = mover.GetProperty("registered").GetBoolean() ? unit.Id : null;
        return () =>
        {
            map.MovingUnitId = null;
            model.SetMotion(unit.Id, rest);
            Stand(from);
            Wear(worn, from);
            model.Apply(new BattleUnitsChanged(BattleFaction.Player, [before]));
        };

        void Wear((string Armor, int Size) other, BattlePosition place)
        {
            battle.Field.Leave(unit);
            (unit.ArmorId, unit.ArmorSize) = other;
            battle.Field.Occupy(unit);
            size = other.Size;
            Show(place);
        }

        void Stand(BattlePosition place)
        {
            if (unit.Position == place) return;
            battle.Field.Leave(unit);
            unit.Position = place;
            battle.Field.Occupy(unit);
            model.Apply(new UnitStepped(unit.Id, from, place, 0, 0, 0));
            Show(place);
        }

        void Show(BattlePosition place)
        {
            var tiles = battle.LevelView(BattleViewer.LocalPlayer, place.Z)!.Tiles.Where(tile => tile.Position.X - place.X is var x && tile.Position.Y - place.Y is var y && x >= 0 && x < size && y >= 0 && y < size).ToArray();
            Assert.Equal(size * size, tiles.Length);
            model.Apply(new BattleSightChanged(BattleFaction.Player, tiles, [], []));
        }
    }

    private static IndexedSurface Patch(int seed)
    {
        var patch = new IndexedSurface(96, 112);
        for (var y = 0; y < patch.Height; y++)
            for (var x = 0; x < patch.Width; x++) patch.SetPixel(x, y, (byte)(x * 7 + y * 13 + seed));
        return patch;
    }

    private static string HashOf(IndexedSurface surface)
    {
        var hash = 14695981039346656037UL;
        foreach (var pixel in surface.Pixels) hash = unchecked((hash ^ pixel) * 1099511628211UL);
        return hash.ToString("X16", CultureInfo.InvariantCulture);
    }

    /// <summary>A side's battle with one unit in another pose.</summary>
    private sealed class PosedScene(BattlePresentationModel model) : IBattleScriptScene
    {
        private BattleUnitView? _unit;
        private BattleUnitMotion _motion;

        public BattlePresentationModel Model => model;
        public int Width => model.Width;
        public int Length => model.Length;
        public int Height => model.Height;
        public int Turn => model.Turn;
        public BattleFaction Side => model.Side;
        public int Depth => model.Depth;
        public bool? PersonalLight => model.PersonalLight;
        public BattleScreenState Screen { get; private set; }
        public long Revision { get; private set; }
        public long MotionRevision => Revision;
        public IReadOnlyList<int> ScriptBattleValues => model.ScriptBattleValues;

        public void Pose(BattleUnitView? unit, BattleUnitMotion motion, int frame)
        {
            (_unit, _motion, Screen) = (unit, motion, new BattleScreenState(frame));
            Revision++;
        }

        public BattleScriptUnitValues? ScriptUnit(int unitId) => ((IBattleScriptScene)model).ScriptUnit(unitId);
        public BattleScriptItemValues? ScriptItem(int itemId) => ((IBattleScriptScene)model).ScriptItem(itemId);
        public BattleUnitView? Unit(int unitId) => _unit?.Id == unitId ? _unit : ((IBattleScriptScene)model).Unit(unitId);
        public BattleUnitMotion MotionOf(int unitId) => _unit?.Id == unitId ? _motion : model.MotionOf(unitId);
        public BattleTileView? Tile(BattlePosition position) => model.Tile(position);
        public BattleTileSight SightAt(BattlePosition position) => ((IBattleScriptScene)model).SightAt(position);
        public int? UnitOn(BattlePosition position) => ((IBattleScriptScene)model).UnitOn(position);
    }

    /// <summary>The save's battle as the player is shown it, at the probe's step of the animation.</summary>
    internal static (BattleSprites Sprites, BattlePresentationScripts Scripts, BattlePresentationModel Model, BattleState Battle) Load(string family, string save, JsonElement? oracle)
    {
        var (content, loadOptions) = BattleOracleTests.PrivateContent(family);
        var options = BattleOracleRecord.UserOptionsOf(BattleOracleTests.ScenarioOf(BattleOracleTests.OracleOf(family, save)), content);
        var loaded = OxceSaveAdapter.LoadFile(BattleOracleTests.SavePath(family, save), content, new SplitMix64RandomSource(1), loadOptions with { UserOptions = options });
        var battle = BattleScenario.Battle(loaded.Campaign);
        var sprites = new BattleSprites(content.Presentation, content.BattleLook, options.GetBool("battleHairBleach"));
        var scripts = new BattlePresentationScripts(battle.CampaignLink!.Campaign!.ScriptTags, static warning => Assert.Fail(warning));
        return (sprites, scripts, ModelOf(battle, oracle), battle);
    }

    private static BattlePresentationModel ModelOf(BattleState battle, JsonElement? oracle, BattleViewer? side = null)
    {
        var viewer = side ?? BattleViewer.LocalPlayer;
        var overview = battle.Overview(viewer);
        var levels = Enumerable.Range(0, battle.Height).Select(level => battle.LevelView(viewer, level)!);
        if (oracle is { } taken) overview = overview with { AnimationFrame = taken.GetProperty("animationFrame").GetInt32(), MapBackgroundColor = 15 };
        return new BattlePresentationModel(viewer, overview, levels, battle.ItemViews(viewer), battle.DarkTerrain(viewer), battle.ScriptValuesView(viewer));
    }
}
