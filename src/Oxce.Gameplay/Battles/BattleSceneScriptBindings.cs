using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Api;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The bindings of the presentation scripts over a scene (Phase 8 branch 3 S12). What an animation or the screen changes, and what the views have, is answered from the scene; the rest are the host's values
/// (<see cref="BattleScriptFields"/>), and what reads the rules or computes runs the battle's own handler (<see cref="BattleScriptBindings"/>). An object that the viewer is not shown is null, and a null receiver answers what
/// the battle's handler does.
/// </summary>
internal sealed partial class BattleSceneScripts
{
    private delegate void SceneHandler(BattleSceneScripts scripts, Span<ScriptRuntimeValue> arguments);

    private static readonly Dictionary<string, SceneHandler> Handlers = new(StringComparer.Ordinal);

    /// <summary>The handlers that ask for a unit's motion.</summary>
    private static readonly HashSet<string> MotionNames = new(StringComparer.Ordinal);

    /// <summary>One object for each unit, item and tile, since a script compares pointers.</summary>
    private readonly Dictionary<int, SceneUnit> _units = [];
    private readonly Dictionary<int, SceneItem> _items = [];
    private readonly Dictionary<BattlePosition, SceneTile> _tiles = [];
    private readonly SceneGame _game;
    private readonly SceneGeoscape _geoscape;
    private readonly SceneTime _time;
    private readonly BattleScriptRandom _random = new(null);

    /// <summary>The animation frame of the run.</summary>
    private int _frame;

    private sealed class SceneGame;

    private sealed class SceneGeoscape;

    private sealed class SceneTime;

    private sealed class SceneTile(BattlePosition position)
    {
        public BattlePosition Position { get; } = position;
    }

    private sealed class SceneSoldier(SceneUnit unit)
    {
        public SceneUnit Unit { get; } = unit;
    }

    private sealed class SceneItem(IBattleScriptScene scene, int id, string type, RuntimeItemRule? rule)
    {
        public int Id { get; } = id;
        public string Type { get; } = type;
        public RuntimeItemRule? Rule { get; } = rule;
        public IReadOnlyList<int>? Values => scene.ScriptItem(Id)?.Values;
    }

    private sealed class SceneUnit
    {
        private readonly IBattleScriptScene _scene;

        public SceneUnit(IBattleScriptScene scene, int id) => (_scene, Id, Soldier) = (scene, id, new SceneSoldier(this));

        public int Id { get; }
        public SceneSoldier Soldier { get; }

        /// <summary>The unit as it is shown, or by its body.</summary>
        public BattleUnitView? View => _scene.Unit(Id) ?? _scene.ScriptUnit(Id)?.Body;

        public IReadOnlyList<int>? Values => _scene.ScriptUnit(Id)?.Values;
        public string ArmorId => View?.Look?.ArmorId ?? "";
        public BattleUnitMotion Motion => _scene.MotionOf(Id);
        public BattlePosition Position => View is { } view ? view.Position ?? view.Whereabouts ?? Nowhere : Nowhere;

        private static readonly BattlePosition Nowhere = new(-1, -1, -1);
    }

    /// <summary>The object of a unit, null for one the viewer is not shown.</summary>
    private SceneUnit? Unit(int id)
    {
        if (_scene.Unit(id) is null && _scene.ScriptUnit(id)?.Body is null) return null;
        if (!_units.TryGetValue(id, out var unit)) _units[id] = unit = new SceneUnit(_scene, id);
        return unit;
    }

    private SceneItem Item(int id, string type)
    {
        if (!_items.TryGetValue(id, out var item) || item.Type != type)
            _items[id] = item = new SceneItem(_scene, id, type, _rules.Rules.Items.TryGet(type, out var handle) ? _rules.Rules.Items[handle].Value : null);
        return item;
    }

    private SceneItem? Item(BattleHeldItemView? held) => held is null ? null : Item(held.ItemId, held.ItemType);

    private SceneTile? Tile(int x, int y, int z)
    {
        if ((uint)x >= (uint)_scene.Width || (uint)y >= (uint)_scene.Length || (uint)z >= (uint)_scene.Height) return null;
        var at = new BattlePosition(x, y, z);
        if (!_tiles.TryGetValue(at, out var tile)) _tiles[at] = tile = new SceneTile(at);
        return tile;
    }

    /// <summary>Whether a binding asks for a unit's motion (<see cref="IBattleScriptScene.MotionOf"/>).</summary>
    internal static bool IsOfMotion(string name) => name == BattleScriptFields.Standing || MotionNames.Contains(name);

    /// <summary>Whether the scene itself answers a binding.</summary>
    internal static bool Answers(string name) => Handlers.ContainsKey(name);

    /// <summary>The providers of the programs' bindings; every one has one, as the scan leaves the others out.</summary>
    private ScriptHostBindings ProvidersOf(IReadOnlyList<ScriptProgram> programs)
    {
        var builder = new ScriptHostBindingsBuilder();
        var added = new HashSet<int>();
        foreach (var declaration in programs.SelectMany(static program => program.Bindings))
        {
            if (!added.Add(declaration.Id.Value)) continue;
            if (Handlers.TryGetValue(declaration.Name, out var scene))
            {
                builder.Add(declaration.Id, (_, arguments) =>
                {
                    scene(this, arguments);
                    return ScriptBindingResult.Success;
                });
                continue;
            }
            if (!BattleScriptBindings.TryGet(declaration.Name, out var handler)) continue;
            if (BattleScriptFields.IsOfTheContent(declaration.Name))
                builder.Add(declaration.Id, (_, arguments) =>
                {
                    handler(_rules, declaration, arguments);
                    return ScriptBindingResult.Success;
                });
            else
            {
                var reference = BattleScriptFields.ReferenceOf(declaration);
                var standing = declaration.Name == BattleScriptFields.Standing;
                builder.Add(declaration.Id, (_, arguments) =>
                {
                    if (arguments[0].Reference is null) handler(_rules, declaration, arguments);
                    else if (standing && arguments[0].Reference is SceneUnit { Motion.Motion: not BattleMotion.None }) arguments[1] = ScriptRuntimeValue.FromScalar(0);
                    else Field(declaration, reference, arguments);
                    return ScriptBindingResult.Success;
                });
            }
        }
        return builder.Build();
    }

    /// <summary>A value that the host told. The list comes from another process, so a place it does not have reads as nothing.</summary>
    private void Field(ScriptBindingDeclaration declaration, string? reference, Span<ScriptRuntimeValue> arguments)
    {
        var argument = arguments.Length < 3 ? 0 : arguments[2].Reference is string topic ? IndexOf(_content.Fields.Topics, topic) : arguments[2].Scalar;
        var place = _content.Fields.PlaceOf(declaration.Id, argument);
        var values = arguments[0].Reference switch
        {
            SceneUnit unit => unit.Values,
            SceneSoldier soldier => soldier.Unit.Values,
            SceneItem item => item.Values,
            _ => _scene.ScriptBattleValues,
        };
        var told = values is not null && (uint)place < (uint)values.Count;
        var value = told ? values![place] : reference is null ? 0 : -1;
        if (reference is null)
        {
            arguments[1] = ScriptRuntimeValue.FromScalar(value);
            return;
        }
        arguments[1] = ScriptRuntimeValue.FromReference(value < 0 ? null : reference switch
        {
            "BattleUnit" => Unit(value),
            "BattleItem" => _scene.ScriptItem(value) is { } item ? Item(value, item.ItemType) : null,
            "GeoscapeSoldier" => (arguments[0].Reference as SceneUnit)?.Soldier,
            "RuleArmor" => Rule(_rules.Rules.Armors.Rules, value),
            "RuleInventory" => Rule(_rules.Rules.Inventories.Rules, value),
            "RuleItem" => Rule(_rules.Rules.Items.Rules, value),
            "RuleSoldier" => Rule(_rules.Rules.Soldiers.Rules, value),
            _ => Rule(_rules.Rules.Units.Rules, value),
        });
    }

    private static int IndexOf(IReadOnlyList<string> topics, string topic)
    {
        for (var index = 0; index < topics.Count; index++)
            if (topics[index] == topic) return index;
        return -1;
    }

    private static T? Rule<T>(IReadOnlyList<RuntimeRule<T>> rules, int index) where T : class => index < rules.Count ? rules[index].Value : null;

    // ---- what the scene answers ----

    private static void Int<T>(string name, Func<BattleSceneScripts, T, int> get) where T : class =>
        Handlers.Add(name, (scripts, args) => args[1] = ScriptRuntimeValue.FromScalar(args[0].Reference is T receiver ? get(scripts, receiver) : 0));

    private static void Flag<T>(string name, Func<BattleSceneScripts, T, bool> get) where T : class => Int<T>(name, (scripts, receiver) => get(scripts, receiver) ? 1 : 0);

    private static void Ref<T>(string name, Func<BattleSceneScripts, T, object?> get) where T : class =>
        Handlers.Add(name, (scripts, args) => args[1] = ScriptRuntimeValue.FromReference(args[0].Reference is T receiver ? get(scripts, receiver) : null));

    private static void Place<T>(string name, Func<T, BattlePosition> get) where T : class
    {
        Handlers.Add(name, (_, args) => args[1] = args[0].Reference is T receiver ? ValueOf(get(receiver)) : ScriptRuntimeValue.FromPosition(0, 0, 0));
        Int<T>(name + ".getX", (_, receiver) => get(receiver).X);
        Int<T>(name + ".getY", (_, receiver) => get(receiver).Y);
        Int<T>(name + ".getZ", (_, receiver) => get(receiver).Z);
    }

    static BattleSceneScripts()
    {
        Handlers.Add("add_burn_shade", static (_, args) => args[0] = ScriptRuntimeValue.FromScalar(BurnShade(args[0].Scalar, args[1].Scalar, args[2].Scalar)));

        // The battle.
        Int<SceneGame>("BattleGame.getAnimFrame", static (s, _) => s._frame);
        Int<SceneGame>("BattleGame.getDepth", static (s, _) => s._scene.Depth);
        Int<SceneGame>("BattleGame.getSize.getX", static (s, _) => s._scene.Width);
        Int<SceneGame>("BattleGame.getSize.getY", static (s, _) => s._scene.Length);
        Int<SceneGame>("BattleGame.getSize.getZ", static (s, _) => s._scene.Height);
        Int<SceneGame>("BattleGame.getTurn", static (s, _) => s._scene.Turn);
        Int<SceneGame>("BattleGame.getTurnSide", static (s, _) => (int)s._scene.Side);
        Flag<SceneGame>("BattleGame.isPersonalLightEnabled", static (s, _) => s._scene.PersonalLight ?? false);
        Flag<SceneGame>("BattleGame.isAltPressed", static (s, _) => s._scene.Screen.Alt);
        Flag<SceneGame>("BattleGame.isCtrlPressed", static (s, _) => s._scene.Screen.Ctrl);
        Flag<SceneGame>("BattleGame.isShiftPressed", static (s, _) => s._scene.Screen.Shift);
        Int<SceneGame>("BattleGame.getDebugVisionMode", static (s, _) => s._scene.Screen.DebugVision);
        Flag<SceneGame>("BattleGame.isNightVisionEnabled", static (s, _) => s._scene.Screen.NightVision);
        Int<SceneGame>("BattleGame.getNightVisionColor", static (s, _) => s._scene.Screen.NightVisionColor);
        Ref<SceneGame>("BattleGame.getSelectedUnit", static (s, _) => s.Unit(s._scene.SelectedUnitId));
        Ref<SceneGame>("BattleGame.getGeoscapeGame", static (s, _) => s._geoscape);
        Ref<SceneGeoscape>("GeoscapeGame.getTime", static (s, _) => s._time);
        Handlers.Add("BattleGame.getTile", static (s, args) =>
            args[1] = ScriptRuntimeValue.FromReference(args[0].Reference is SceneGame ? s.Tile(args[2].Scalar, args[3].Scalar, args[4].Scalar) : null));

        // A tile, as the side knows it.
        Place<SceneTile>("Tile.getPosition", static tile => tile.Position);
        Int<SceneTile>("Tile.getFire", static (s, tile) => s._scene.Tile(tile.Position)?.Fire ?? 0);
        Int<SceneTile>("Tile.getSmoke", static (s, tile) => s._scene.Tile(tile.Position)?.Smoke ?? 0);
        Int<SceneTile>("Tile.getShade", static (s, tile) => s._scene.Tile(tile.Position)?.Shade ?? s._scene.SightAt(tile.Position).Shade);
        Int<SceneTile>("Tile.isDiscovered", static (s, tile) => s._scene.SightAt(tile.Position) is var sight
            ? (sight.FloorKnown ? 1 : 0) | (sight.KnownWalls.HasFlag(BattleKnownWalls.West) ? 2 : 0) | (sight.KnownWalls.HasFlag(BattleKnownWalls.North) ? 4 : 0) : 0);
        Ref<SceneTile>("Tile.getUnit", static (s, tile) => s._scene.UnitOn(tile.Position) is { } id ? s.Unit(id) : null);
        Handlers.Add("Tile.getDistanceTile", static (_, args) => args[1] = ScriptRuntimeValue.FromScalar(args[0].Reference is SceneTile a && args[2].Reference is SceneTile b ? BattleScriptBindings.Distance(a.Position, b.Position) : -1));
        Handlers.Add("Tile.getDistanceVoxel", static (_, args) => args[1] = ScriptRuntimeValue.FromScalar(args[0].Reference is SceneTile a && args[2].Reference is SceneTile b
            ? BattleScriptBindings.Distance(BattleScriptBindings.Voxel(a.Position), BattleScriptBindings.Voxel(b.Position)) : -1));

        Int<SceneItem>("BattleItem.getId", static (_, item) => item.Id);
        Ref<SceneItem>("BattleItem.getRuleItem", static (_, item) => item.Rule);

        // A unit: who it is, its look and its pose.
        Int<SceneUnit>("BattleUnit.getId", static (_, unit) => unit.Id);
        Int<SceneUnit>("BattleUnit.getFaction", static (_, unit) => (int)(unit.View?.Faction ?? 0));
        Int<SceneUnit>("BattleUnit.getDirection", static (_, unit) => unit.View?.Direction ?? 0);
        Int<SceneUnit>("BattleUnit.getTurretDirection", static (_, unit) => unit.View?.TurretDirection ?? 0);
        Flag<SceneUnit>("BattleUnit.isKneeled", static (_, unit) => unit.View?.Kneeled ?? false);
        Flag<SceneUnit>("BattleUnit.isFloating", static (_, unit) => unit.View?.Floating ?? false);
        Place<SceneUnit>("BattleUnit.getPosition", static unit => unit.Position);
        Int<SceneUnit>("BattleUnit.getTileShade", static (s, unit) => unit.View?.Position is { } at ? s._scene.Tile(at)?.Shade ?? s._scene.SightAt(at).Shade : 0);
        Ref<SceneUnit>("BattleUnit.getRuleArmor", static (s, unit) => s._rules.Rules.Armors.TryGet(unit.ArmorId, out var armor) ? s._rules.Rules.Armors[armor].Value : null);
        Ref<SceneUnit>("BattleUnit.getRightHandWeapon", static (s, unit) => s.Item(unit.View?.RightHand));
        Ref<SceneUnit>("BattleUnit.getLeftHandWeapon", static (s, unit) => s.Item(unit.View?.LeftHand));
        Handlers.Add("BattleUnit.getRecolor", static (_, args) =>
        {
            if (args[0].Reference is not SceneUnit { View.Look.Recolors: { } recolors }) return;
            var pixel = args[1].Scalar;
            for (var index = 0; index < recolors.Count; index++)
            {
                if ((pixel & 0xF0) != recolors[index].Group) continue;
                args[1] = ScriptRuntimeValue.FromScalar((pixel & 0x0F) + recolors[index].Color);
                return;
            }
        });
        Handlers.Add("BattleUnit.getMaxViewDistance", static (_, args) => args[1] = ScriptRuntimeValue.FromScalar(args[0].Reference is SceneUnit ? BattleSight.MaxViewDistance(args[2].Scalar, args[3].Scalar, args[4].Scalar) : 0));

        // Its status is its animation's. (Whether one at rest stands or its panic waits is the host's: isStanding, in ProvidersOf.)
        Motion("isWalking", static motion => motion.Motion == BattleMotion.Walking ? 1 : 0);
        Motion("isFlying", static motion => motion.Motion == BattleMotion.Flying ? 1 : 0);
        Motion("isAiming", static motion => motion.Motion == BattleMotion.Aiming ? 1 : 0);
        Motion("isCollapsing", static motion => motion.Motion == BattleMotion.Collapsing ? 1 : 0);
        Motion("getWalkingPhase", static motion => motion.WalkingPhase);
        Motion("isFloorAbove", static motion => motion.FloorAbove ? 1 : 0);
        Motion("getBreathExhaleFrame", static motion => motion.BreathExhaleFrame);
        Motion("getBreathInhaleFrame", static motion => motion.BreathInhaleFrame);

        static void Motion(string name, Func<BattleUnitMotion, int> get)
        {
            MotionNames.Add("BattleUnit." + name);
            Int<SceneUnit>("BattleUnit." + name, (_, unit) => get(unit.Motion));
        }
    }

    /// <summary><c>burnShadeScript</c> (<c>helper::BurnShade</c> with the pixel as source and target): a body burnt by overkill darkens to black, and past that the pixel is as it was; without a burn it is <c>StandardShade</c>.</summary>
    private static int BurnShade(int pixel, int burn, int shade)
    {
        var source = (byte)pixel;
        if (source == 0) return 0;
        if (burn == 0) return StandardShade(source, shade);
        var burnt = (byte)((source & 0x0F) + burn);
        return burnt > 26 ? source : burnt > 15 ? StandardShade(0x0F, shade) : StandardShade((byte)((source & 0xF0) + burnt), shade);
    }

    private static byte StandardShade(byte source, int shade)
    {
        var shaded = unchecked((byte)(source + shade));
        return ((shaded ^ source) & 0xF0) != 0 ? (byte)0x0F : shaded;
    }
}
