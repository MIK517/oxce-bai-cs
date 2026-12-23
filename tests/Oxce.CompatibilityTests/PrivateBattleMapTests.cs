using System.Globalization;
using System.Text.Json;
using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.Engine.Battlescape;
using Oxce.FixtureSupport;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The battle's map drawn of real battles (Phase 8 branch 3 S11), against the reference's own <c>Map::drawTerrain</c> (<c>tools/capture-battle-map-reference.ps1</c>,
/// <c>fixtures/reference-probes/battle/battle_map_probe.cpp</c>): 48 draws of each save, whose places, sizes, levels, cursors, fogs and animation steps the probe chose, and one
/// around each of up to 24 items after X-COM forgot the floors under them. The UFO autosave is left out, as a
/// unit panics when it loads and flees at random. The expected files are private.
/// </summary>
public sealed class PrivateBattleMapTests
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
        var (sprites, model, battle) = Load(family, save, oracle.RootElement);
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
        Assert.Equal(48 + forgotten.Length, draws.Length);
        // Rosigma has scripts for the sprites of all items (S13).
        Assert.Equal(family == "modded/rosigma", forgotten.Length == 0);
        for (var index = 0; index < draws.Length; index++)
        {
            var draw = draws[index];
            if (index == 48)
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
                map = new Map(harness.Context, sprites, model, size.Item1, size.Item2);
                map.Init();
                // The reference's maps share the tiles and the step.
                for (var step = 0; step < steps; step++) map.Animate(false);
                maps.Add(size, map);
            }
            steps += Value("steps");
            foreach (var other in maps.Values)
                for (var step = 0; step < Value("steps"); step++) other.Animate(false);
            map.Camera.MapOffset = new BattlePosition(Value("x"), Value("y"), Value("z"));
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
            map.Invalidate();
            map.Draw();
            var hash = 14695981039346656037UL;
            foreach (var pixel in map.Buffer!.Pixels) hash = unchecked((hash ^ pixel) * 1099511628211UL);
            if (Environment.GetEnvironmentVariable("OXCE_MAP_DUMP") is { Length: > 0 } folder) File.WriteAllBytes(Path.Combine(folder, $"{name}-{index}.bin"), map.Buffer.Pixels.ToArray());
            if (draw.GetProperty("hash").GetString() != hash.ToString("X16", CultureInfo.InvariantCulture)) different.Add(index.ToString(CultureInfo.InvariantCulture));
        }
        Assert.True(different.Count == 0, $"{different.Count} draws of {name} differ: {string.Join(", ", different)}");
    }

    /// <summary>The save's battle as the player is shown it, without what the probe took out.</summary>
    internal static (BattleSprites Sprites, BattlePresentationModel Model, BattleState Battle) Load(string family, string save, JsonElement? oracle)
    {
        var (content, loadOptions) = BattleOracleTests.PrivateContent(family);
        var options = BattleOracleRecord.UserOptionsOf(BattleOracleTests.ScenarioOf(BattleOracleTests.OracleOf(family, save)), content);
        var loaded = OxceSaveAdapter.LoadFile(BattleOracleTests.SavePath(family, save), content, new SplitMix64RandomSource(1), loadOptions with { UserOptions = options });
        var battle = BattleScenario.Battle(loaded.Campaign);
        return (new BattleSprites(content.Presentation, content.BattleLook, options.GetBool("battleHairBleach")), ModelOf(battle, oracle), battle);
    }

    private static BattlePresentationModel ModelOf(BattleState battle, JsonElement? oracle)
    {
        var viewer = BattleViewer.LocalPlayer;
        var overview = battle.Overview(viewer);
        var levels = Enumerable.Range(0, battle.Height).Select(level => battle.LevelView(viewer, level)!);
        var dark = battle.DarkTerrain(viewer);
        if (oracle is { } taken)
        {
            var removed = taken.GetProperty("removed").EnumerateArray().Select(static tile => tile.GetInt32()).ToHashSet();
            overview = overview with { AnimationFrame = taken.GetProperty("animationFrame").GetInt32(), MapBackgroundColor = 15 };
            var items = dark.Items.ToArray();
            foreach (var tile in removed) items[tile] = BattleDarkItem.None;
            dark = dark with { Items = items };
            levels = levels.Select(level => level with
            {
                Tiles = [.. level.Tiles.Select(tile => tile with
                {
                    UnitId = null,
                    Items = removed.Contains((tile.Position.Z * battle.Length + tile.Position.Y) * battle.Width + tile.Position.X) ? [] : tile.Items,
                })],
            });
        }
        return new BattlePresentationModel(viewer, overview, levels, battle.ItemViews(viewer), dark);
    }
}
