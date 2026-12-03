using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Api;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Runtime;
using Oxce.Scripting.Types;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// A tile as a script sees it (<c>const Tile*</c>): the battle's map and the tile's index. The script host hands one out, the same object for the
/// same tile, for a tile the battle reads (the visibility script's target tile).
/// </summary>
internal sealed class BattleScriptTile(BattleState battle, int index)
{
    public BattleState Battle { get; } = battle;
    public int Index { get; } = index;
}

/// <summary>What the battle's script bindings read: the battle, and through it the rules.</summary>
internal sealed partial class BattleScriptHost(BattleState battle, ScriptTagTable? tags = null)
{
    public BattleState Battle { get; } = battle;

    /// <summary>The content's tag names, initial values and globals the <c>getTag</c> getters read; without it (a battle built by hand) a tag reads 0.</summary>
    public ScriptTagTable? Tags { get; } = tags;
    public RuntimeRuleCatalog Rules => Battle.RequiredRules;

    /// <summary>The script value for a tile index (<c>Tile*</c>), null for an index off the map.</summary>
    public BattleScriptTile? Tile(int index)
    {
        if (index < 0 || index >= Battle.Map.TileCount) return null;
        if (!_tiles.TryGetValue(index, out var tile)) _tiles[index] = tile = new BattleScriptTile(Battle, index);
        return tile;
    }

    private readonly Dictionary<int, BattleScriptTile> _tiles = [];

    private readonly Dictionary<object, ScriptHostBindings> _providers = new(ReferenceEqualityComparer.Instance);

    /// <summary>The provider of every binding of <paramref name="program"/> this host has, for the script VM; the others stay unbound.</summary>
    public ScriptHostBindings Providers(ScriptProgram program) => Providers([program]);

    /// <summary>The provider of every binding of the <paramref name="programs"/> (a script and the events around it) this host has.</summary>
    public ScriptHostBindings Providers(IReadOnlyList<ScriptProgram> programs)
    {
        ArgumentNullException.ThrowIfNull(programs);
        var builder = new ScriptHostBindingsBuilder();
        var added = new HashSet<int>();
        foreach (var program in programs)
            foreach (var declaration in program.Bindings)
            {
                if (!BattleScriptBindings.TryGet(declaration.Name, out var handler) || !BattleScriptBindings.IsBound(declaration) || !added.Add(declaration.Id.Value)) continue;
                builder.Add(declaration.Id, (_, arguments) =>
                {
                    handler(this, declaration, arguments);
                    return ScriptBindingResult.Success;
                });
            }
        return builder.Build();
    }

    /// <summary><see cref="Providers(IReadOnlyList{ScriptProgram})"/>, built once per <paramref name="key"/> (the caller's own invariant: a script and its events).</summary>
    public ScriptHostBindings ProvidersFor(object key, IReadOnlyList<ScriptProgram> programs)
    {
        if (!_providers.TryGetValue(key, out var providers)) _providers[key] = providers = Providers(programs);
        return providers;
    }
}

internal delegate void BattleScriptHandler(BattleScriptHost host, ScriptBindingDeclaration declaration, Span<ScriptRuntimeValue> arguments);

/// <summary>
/// The script host bindings of the battle's read-only object model (Phase 7 branch 6 S7), from <c>BattleUnit::ScriptRegister</c>,
/// <c>BattleItem::ScriptRegister</c>, <c>Tile::ScriptRegister</c> (with <c>Position</c>), by the catalog's binding name. A getter answers 0 (or the
/// reference's null value) for a null receiver, as the reference's wrappers do. <see cref="Reachable"/> lists what a const parser such as
/// <c>visibilityUnit</c> can call, the left-out remainder is pinned by <c>BattleScriptBindingTests</c>.
/// </summary>
internal static partial class BattleScriptBindings
{
    private delegate int Getter<in T>(BattleScriptHost host, T receiver, Span<ScriptRuntimeValue> args) where T : class;

    private static readonly Dictionary<string, BattleScriptHandler> Handlers = new(StringComparer.Ordinal);

    private static readonly string[] StatNames =
        ["Bravery", "Firing", "Health", "ManaPool", "Melee", "PsiSkill", "PsiStrength", "Reactions", "Stamina", "Strength", "Throwing", "TimeUnits"];

    private static readonly ScriptTypeId PositionType = ReferenceScriptApiCatalog.Instance.TryGetType("Position", out var position) ? position!.Id : default;

    /// <summary>UnitSide's <c>SIDE_MAX</c> and UnitBodyPart's <c>BODYPART_MAX</c>.</summary>
    private const int SideMax = 5, BodyPartMax = 6;

    public static bool TryGet(string name, out BattleScriptHandler handler) => Handlers.TryGetValue(name, out handler!);

    /// <summary>Every bound binding name.</summary>
    public static IEnumerable<string> Names => Handlers.Keys;

    static BattleScriptBindings()
    {
        RegisterPosition();
        RegisterTile();
        RegisterItem();
        RegisterUnit();
        RegisterRules();
        RegisterSoldier();
        RegisterInventory();
        RegisterTags();
        RegisterNullOnly();
    }

    /// <summary>
    /// The catalog's bindings a script of <paramref name="parser"/> can call that need no write access: those of its parser group that take no editable
    /// pointer (a const parser such as <c>visibilityUnit</c> cannot call a setter), but the ones the reference's compiler refuses.
    /// </summary>
    public static IReadOnlyList<ScriptBindingDeclaration> Reachable(ScriptApiCatalog catalog, string parser)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (!catalog.TryGetParser(parser, out _)) throw new ArgumentException($"Unknown script parser {parser}.", nameof(parser));
        // A script can declare a local pointer of any type (`var ptr BattleGame g;`, null until a binding fills it), so every const binding of the
        // parser's group is callable, not only those of the types the inputs lead to; the ones the reference cannot compile are out.
        return catalog.Bindings
            .Where(binding => binding.ParserGroups.Contains(parser) && !binding.Parameters.Any(static parameter => parameter.Type.IsEditableReference) &&
                !ScriptCompiler.ReferenceUncallableBindings.Contains(binding.Name))
            .OrderBy(static binding => binding.Id.Value)
            .ToArray();
    }

    /// <summary>
    /// The const getters of the types no binding hands a script (<c>BattleGame</c>, <c>GeoscapeGame</c>, <c>Time</c>, <c>Country</c>, <c>RuleCountry</c>):
    /// a script only holds a null of these, and a getter of a null receiver answers the default of each result (0, null, empty text).
    /// </summary>
    private static void RegisterNullOnly()
    {
        var catalog = ReferenceScriptApiCatalog.Instance;
        foreach (var binding in Reachable(catalog, "visibilityUnit"))
        {
            if (Handlers.ContainsKey(binding.Name) || !catalog.TryGetType(binding.Parameters[0].Type.Id, out var owner) ||
                owner!.Name is not ("BattleGame" or "GeoscapeGame" or "Time" or "Country" or "RuleCountry")) continue;
            Raw(binding.Name, (_, declaration, args) =>
            {
                var runtime = 0;
                foreach (var parameter in declaration.Parameters)
                {
                    if (parameter.Type.Id == ScriptPrimitiveTypes.Separator) continue;
                    if (runtime > 0 && parameter.Writable)
                        args[runtime] = parameter.Type.Id == ScriptPrimitiveTypes.Text ? ScriptRuntimeValue.FromText("")
                            : parameter.Type.IsReference ? ScriptRuntimeValue.FromReference(null)
                            : parameter.Type.Id == PositionType ? ScriptRuntimeValue.FromPosition(0, 0, 0)
                            : ScriptRuntimeValue.FromScalar(0);
                    runtime++;
                }
            });
        }
    }

    // ---- helpers ----

    private static void Raw(string name, BattleScriptHandler handler) => Handlers.Add(name, handler);

    private static int Truncate(double value) => value is > -2147483649.0 and < 2147483648.0 ? (int)value : int.MinValue;

    private static void Set(Span<ScriptRuntimeValue> args, int value) => args[1] = ScriptRuntimeValue.FromScalar(value);

    private static void Int<T>(string name, Getter<T> get, int whenNull = 0) where T : class =>
        Raw(name, (host, _, args) => Set(args, args[0].Reference is T receiver ? get(host, receiver, args) : whenNull));

    private static void Ref<T>(string name, Func<BattleScriptHost, T, Span<ScriptRuntimeValue>, object?> get) where T : class =>
        Raw(name, (host, _, args) => args[1] = ScriptRuntimeValue.FromReference(args[0].Reference is T receiver ? get(host, receiver, args) : null));

    // ---- Position (Sint16 components: the results wrap) ----

    private static short W(int value) => unchecked((short)value);

    private static ScriptRuntimeValue Pos(int x, int y, int z) => ScriptRuntimeValue.FromPosition(W(x), W(y), W(z));

    private static void RegisterPosition()
    {
        // `set` is two things: the compiler's own two-parameter assignment of a pointer or a Position (a whole-value copy, BindSet), and Position's
        // three-int constructor (BindSet and the constructor share the name in the reference).
        Raw("set", (_, declaration, args) =>
            args[0] = declaration.Parameters.Count == 2 ? args[1] : Pos(args[1].Scalar, args[2].Scalar, args[3].Scalar));
        Raw("add", (_, _, args) => args[0] = Pos(args[0].Scalar + args[1].Scalar, args[0].Y + args[1].Y, args[0].Z + args[1].Z));
        Raw("sub", (_, _, args) => args[0] = Pos(args[0].Scalar - args[1].Scalar, args[0].Y - args[1].Y, args[0].Z - args[1].Z));
        Raw("mul", (_, declaration, args) =>
        {
            var a = args[0];
            args[0] = declaration.Parameters[1].Type.Id == PositionType
                ? Pos(a.Scalar * args[1].Scalar, a.Y * args[1].Y, a.Z * args[1].Z)
                : Pos(a.Scalar * args[1].Scalar, a.Y * args[1].Scalar, a.Z * args[1].Scalar);
        });
        // To avoid overflow on Sint16 the reference multiplies in int before it divides; a zero divisor clears the position.
        Raw("muldiv", (_, _, args) =>
        {
            var (a, v, d) = (args[0], args[1].Scalar, args[2].Scalar);
            args[0] = d == 0 ? Pos(0, 0, 0) : Pos(a.Scalar * v / d, a.Y * v / d, a.Z * v / d);
        });
        Raw("Position.getX", (_, _, args) => Set(args, args[0].Scalar));
        Raw("Position.getY", (_, _, args) => Set(args, args[0].Y));
        Raw("Position.getZ", (_, _, args) => Set(args, args[0].Z));
        Raw("Position.setX", (_, _, args) => args[0] = Pos(args[1].Scalar, args[0].Y, args[0].Z));
        Raw("Position.setY", (_, _, args) => args[0] = Pos(args[0].Scalar, args[1].Scalar, args[0].Z));
        Raw("Position.setZ", (_, _, args) => args[0] = Pos(args[0].Scalar, args[0].Y, args[1].Scalar));
        Raw("Position.addX", (_, _, args) => args[0] = Pos(args[0].Scalar + args[1].Scalar, args[0].Y, args[0].Z));
        Raw("Position.addY", (_, _, args) => args[0] = Pos(args[0].Scalar, args[0].Y + args[1].Scalar, args[0].Z));
        Raw("Position.addZ", (_, _, args) => args[0] = Pos(args[0].Scalar, args[0].Y, args[0].Z + args[1].Scalar));
    }

    private static void PositionOf(Span<ScriptRuntimeValue> args, BattlePosition? at) =>
        args[1] = at is { } p ? ScriptRuntimeValue.FromPosition(W(p.X), W(p.Y), W(p.Z)) : ScriptRuntimeValue.FromPosition(0, 0, 0);

    // ---- Tile ----

    private static BattlePosition TilePosition(BattleScriptTile tile) => tile.Battle.Map.PositionOf(tile.Index);

    /// <summary>Position::distance of two tiles or voxels (a float, truncated by the int result); a voxel position wraps to Sint16 as <c>toVoxel</c> does.</summary>
    private static int Distance(BattlePosition a, BattlePosition b)
    {
        int x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z;
        return Truncate(MathF.Sqrt(x * x + y * y + z * z));
    }

    private static BattlePosition Voxel(BattlePosition tile) => new(W(tile.X * 16), W(tile.Y * 16), W(tile.Z * 24));

    private static void RegisterTile()
    {
        Raw("Tile.getPosition", (_, _, args) => PositionOf(args, args[0].Reference is BattleScriptTile t ? TilePosition(t) : null));
        Int<BattleScriptTile>("Tile.getPosition.getX", (_, t, _) => TilePosition(t).X);
        Int<BattleScriptTile>("Tile.getPosition.getY", (_, t, _) => TilePosition(t).Y);
        Int<BattleScriptTile>("Tile.getPosition.getZ", (_, t, _) => TilePosition(t).Z);
        Int<BattleScriptTile>("Tile.getFire", (_, t, _) => t.Battle.Map.Fire(t.Index));
        Int<BattleScriptTile>("Tile.getSmoke", (_, t, _) => t.Battle.Map.Smoke(t.Index));
        Int<BattleScriptTile>("Tile.getShade", (_, t, _) => t.Battle.Map.Shade(t.Index));
        // isDiscovered: floor 0x1, west wall 0x2, north wall 0x4.
        Int<BattleScriptTile>("Tile.isDiscovered", (_, t, _) =>
            (t.Battle.Map.IsDiscovered(t.Index, BattleTilePart.Floor) ? 1 : 0) | (t.Battle.Map.IsDiscovered(t.Index, BattleTilePart.WestWall) ? 2 : 0) |
            (t.Battle.Map.IsDiscovered(t.Index, BattleTilePart.NorthWall) ? 4 : 0));
        Ref<BattleScriptTile>("Tile.getUnit", (_, t, _) => t.Battle.UnitOnTile(t.Index));
        Int<BattleScriptTile>("Tile.getDistanceTile", (_, t, a) => a[2].Reference is BattleScriptTile o ? Distance(TilePosition(t), TilePosition(o)) : -1, -1);
        Int<BattleScriptTile>("Tile.getDistanceVoxel", (_, t, a) => a[2].Reference is BattleScriptTile o ? Distance(Voxel(TilePosition(t)), Voxel(TilePosition(o))) : -1, -1);
        Int<BattleScriptTile>("Tile.getFloorSpecialTileType", (_, t, _) => t.Battle.Map.FloorSpecialType(t.Index));
        Int<BattleScriptTile>("Tile.getObjectSpecialTileType", (_, t, _) => t.Battle.Map.MapData(t.Index, BattleTilePart.ObjectPart)?.SpecialType ?? 0);
    }

    // ---- BattleItem ----

    private static BattleUnit? UnitOf(BattleScriptHost host, int? id) => id is { } unitId ? host.Battle.UnitById(unitId) : null;

    private static void RegisterItem()
    {
        Int<BattleItem>("BattleItem.getId", (_, i, _) => i.Id);
        Ref<BattleItem>("BattleItem.getRuleItem", (_, i, _) => i.HasRule ? i.Rule : null);
        Ref<BattleItem>("BattleItem.getBattleUnit", (h, i, _) => UnitOf(h, i.CorpseUnitId));
        Ref<BattleItem>("BattleItem.getOwner", (h, i, _) => UnitOf(h, i.OwnerUnitId));
        Ref<BattleItem>("BattleItem.getPreviousOwner", (h, i, _) => UnitOf(h, i.PreviousOwnerUnitId));
        Ref<BattleItem>("BattleItem.getSlot", (h, i, _) => i.Slot.Length != 0 && h.Rules.Inventories.TryGet(i.Slot, out var handle) ? h.Rules.Inventories[handle].Value : null);
        Int<BattleItem>("BattleItem.getGlow", (_, i, _) => BattleState.Glows(i) ? 1 : 0);
        Int<BattleItem>("BattleItem.getTotalWeight", (h, i, _) =>
        {
            var weight = i.Rule.Weight;
            foreach (var ammo in i.AmmoSlots)
                if (ammo is { } id && id != i.Id && h.Battle.ItemById(id) is { } held) weight += held.Rule.Weight;
            return weight;
        });
        Int<BattleItem>("BattleItem.isAmmo", (_, i, _) => i.IsAmmo ? 1 : 0);
        Int<BattleItem>("BattleItem.isSpecialWeapon", (_, i, _) => i.IsSpecialWeapon ? 1 : 0);
        Int<BattleItem>("BattleItem.getAmmoQuantityMax", (_, i, _) => i.Rule.ClipSize);
        Int<BattleItem>("BattleItem.getAmmoQuantity", (_, i, _) => BattleState.AmmoQuantityOf(i));
        Int<BattleItem>("BattleItem.getFuseTimer", (_, i, _) => i.FuseTimer);
        Int<BattleItem>("BattleItem.isFuseEnabled", (_, i, _) => i.FuseEnabled ? 1 : 0);
        Int<BattleItem>("BattleItem.getHealQuantity", (_, i, _) => i.HealQuantity);
        Int<BattleItem>("BattleItem.getPainKillerQuantity", (_, i, _) => i.PainKillerQuantity);
        Int<BattleItem>("BattleItem.getStimulantQuantity", (_, i, _) => i.StimulantQuantity);
        Int<BattleItem>("BattleItem.InventoryMoveCost.getBaseTimePercent", (_, i, _) => i.InventoryMoveCostPercent);
    }

    // ---- BattleUnit ----

    private static BattleItem? Hand(BattleScriptHost host, BattleUnit unit, bool right) => host.Battle.HandItem(unit, right);

    private static int StatOf(BattleUnitStats stats, string name) => name switch
    {
        "Bravery" => stats.Bravery,
        "Firing" => stats.Firing,
        "Health" => stats.Health,
        "ManaPool" => stats.Mana,
        "Melee" => stats.Melee,
        "PsiSkill" => stats.PsiSkill,
        "PsiStrength" => stats.PsiStrength,
        "Reactions" => stats.Reactions,
        "Stamina" => stats.Stamina,
        "Strength" => stats.Strength,
        "Throwing" => stats.Throwing,
        _ => stats.TimeUnits,
    };

    private static void Status(string name, BattleUnitStatus status) =>
        Int<BattleUnit>("BattleUnit." + name, (_, u, _) => u.Status == status ? 1 : 0);

    private static void RegisterUnit()
    {
        Int<BattleUnit>("BattleUnit.getId", (_, u, _) => u.Id);
        Int<BattleUnit>("BattleUnit.getRank", (_, u, _) => u.Rank);
        Int<BattleUnit>("BattleUnit.getRankUnified", (_, u, _) => u.RankIntUnified);
        Int<BattleUnit>("BattleUnit.getGender", (_, u, _) => u.Gender);
        // getRecolor maps the pixel's colour group through the unit's recolors; no match, or a null unit, leaves the pixel.
        Raw("BattleUnit.getRecolor", (_, _, args) =>
        {
            if (args[0].Reference is not BattleUnit unit) return;
            var pixel = args[1].Scalar;
            foreach (var recolor in unit.Recolor)
                if ((pixel & 0xF0) == recolor.Group)
                {
                    args[1] = ScriptRuntimeValue.FromScalar((pixel & 0x0F) + recolor.Color);
                    return;
                }
        });
        Int<BattleUnit>("BattleUnit.isFloating", (_, u, _) => u.Floating ? 1 : 0);
        Int<BattleUnit>("BattleUnit.isKneeled", (_, u, _) => u.Kneeled ? 1 : 0);
        Status("isStunned", BattleUnitStatus.Unconscious);
        Status("isKilled", BattleUnitStatus.Dead);
        Status("isStanding", BattleUnitStatus.Standing);
        Status("isWalking", BattleUnitStatus.Walking);
        Status("isFlying", BattleUnitStatus.Flying);
        Status("isCollapsing", BattleUnitStatus.Collapsing);
        Status("isAiming", BattleUnitStatus.Aiming);
        Int<BattleUnit>("BattleUnit.isFearable", (h, u, _) => BattleState.IsFearable(BattleState.ArmorOf(h.Rules, u)) ? 1 : 0);
        Int<BattleUnit>("BattleUnit.isWoundable", (h, u, _) => BattleState.IsWoundable(BattleState.ArmorOf(h.Rules, u), u, h.Battle.Options.AlienBleeding) ? 1 : 0);
        Int<BattleUnit>("BattleUnit.getReactionScore", (_, u, _) => Truncate(u.ReactionScore));
        Int<BattleUnit>("BattleUnit.getDirection", (_, u, _) => u.Direction);
        Int<BattleUnit>("BattleUnit.getIntelligence", (_, u, _) => BattleState.IntelligenceOf(u));
        Int<BattleUnit>("BattleUnit.getAggression", (_, u, _) => u.Aggression);
        Int<BattleUnit>("BattleUnit.getTurretDirection", (_, u, _) => u.DirectionTurret);
        // The walking animation phase is client state in this port (the simulation resolves a walk whole): a unit is always at phase 0.
        Int<BattleUnit>("BattleUnit.getWalkingPhase", (_, _, _) => 0);
        Int<BattleUnit>("BattleUnit.isVisible", (h, u, _) => u.IsVisibleToPlayer(h.Rules) ? 1 : 0);
        Int<BattleUnit>("BattleUnit.getMaxViewDistanceAtDark", (h, u, a) => a[2].Reference is BattleUnit other
            ? BattleSight.MaxViewDistance(u.Vision.MaxViewDistanceAtDark, BattleState.ArmorOf(h.Rules, other).CamouflageAtDark, BattleState.ArmorOf(h.Rules, u).AntiCamouflageAtDark)
            : u.Vision.MaxViewDistanceAtDark);
        Int<BattleUnit>("BattleUnit.getMaxViewDistanceAtDay", (h, u, a) => a[2].Reference is BattleUnit other
            ? BattleSight.MaxViewDistance(u.Vision.MaxViewDistanceAtDay, BattleState.ArmorOf(h.Rules, other).CamouflageAtDay, BattleState.ArmorOf(h.Rules, u).AntiCamouflageAtDay)
            : u.Vision.MaxViewDistanceAtDay);
        Int<BattleUnit>("BattleUnit.getMaxViewDistance", (_, _, a) => BattleSight.MaxViewDistance(a[2].Scalar, a[3].Scalar, a[4].Scalar));
        Int<BattleUnit>("BattleUnit.getPsiVision", (_, u, _) => u.Vision.PsiVision);
        Int<BattleUnit>("BattleUnit.getHeatVision", (_, u, _) => u.Vision.VisibilityThroughSmoke);
        Int<BattleUnit>("BattleUnit.getVisibilityThroughFire", (_, u, _) => u.Vision.VisibilityThroughFire);
        Ref<BattleUnit>("BattleUnit.getPreviousOwner", (h, u, _) => UnitOf(h, u.PreviousOwnerId));

        Int<BattleUnit>("BattleUnit.getTimeUnits", (_, u, _) => u.TimeUnits);
        Int<BattleUnit>("BattleUnit.getTimeUnitsMax", (_, u, _) => u.Stats.TimeUnits);
        Int<BattleUnit>("BattleUnit.getHealth", (_, u, _) => u.Health);
        Int<BattleUnit>("BattleUnit.getHealthMax", (_, u, _) => u.Stats.Health);
        Int<BattleUnit>("BattleUnit.getMana", (_, u, _) => u.Mana);
        Int<BattleUnit>("BattleUnit.getManaMax", (_, u, _) => u.Stats.Mana);
        Int<BattleUnit>("BattleUnit.getEnergy", (_, u, _) => u.Energy);
        Int<BattleUnit>("BattleUnit.getEnergyMax", (_, u, _) => u.Stats.Stamina);
        Int<BattleUnit>("BattleUnit.getStun", (_, u, _) => u.StunLevel);
        Int<BattleUnit>("BattleUnit.getStunMax", (_, u, _) => u.Stats.Health * 4);
        Int<BattleUnit>("BattleUnit.getMorale", (_, u, _) => u.Morale);
        Int<BattleUnit>("BattleUnit.getFire", (_, u, _) => u.Fire);

        // An out-of-range side or body part answers 0, as the reference's wrappers do.
        Int<BattleUnit>("BattleUnit.getArmor", (_, u, a) => (uint)a[2].Scalar < SideMax ? u.CurrentArmor[a[2].Scalar] : 0);
        Int<BattleUnit>("BattleUnit.getArmorMax", (_, u, a) => (uint)a[2].Scalar < SideMax ? u.MaxArmor[a[2].Scalar] : 0);
        Int<BattleUnit>("BattleUnit.getFatalwoundsTotal", (_, u, _) => u.FatalWounds.Sum());
        Int<BattleUnit>("BattleUnit.getFatalwounds", (_, u, a) => (uint)a[2].Scalar < BodyPartMax ? u.FatalWounds[a[2].Scalar] : 0);
        Int<BattleUnit>("BattleUnit.getFatalwoundsMax", (_, _, a) => (uint)a[2].Scalar < BodyPartMax ? 100 : 0);

        foreach (var name in StatNames)
            Int<BattleUnit>("BattleUnit.Stats.get" + name, (_, u, _) => StatOf(u.Stats, name));
        foreach (var name in StatNames.Where(static name => name is "Bravery" or "Firing" or "Melee" or "PsiSkill" or "PsiStrength" or "Reactions" or "Strength" or "Throwing"))
            Int<BattleUnit>("BattleUnit.Exp.get" + name, (_, u, _) => StatOf(u.Experience, name));

        Int<BattleUnit>("BattleUnit.getMovementType", (_, u, _) => u.MovementType);
        Int<BattleUnit>("BattleUnit.getOriginalMovementType", (_, u, _) => u.OriginalMovementType);
        foreach (var kind in new[] { "", "Fly", "Climb", "Normal" })
        {
            Int<BattleUnit>($"BattleUnit.MoveCost.getBase{kind}TimePercent", (_, u, _) => MoveCost(u.MoveCosts, kind).Time);
            Int<BattleUnit>($"BattleUnit.MoveCost.getBase{kind}EnergyPercent", (_, u, _) => MoveCost(u.MoveCosts, kind).Energy);
        }

        Int<BattleUnit>("BattleUnit.getFaction", (_, u, _) => (int)u.Faction);
        Int<BattleUnit>("BattleUnit.getOriginalFaction", (_, u, _) => (int)u.OriginalFaction);
        Int<BattleUnit>("BattleUnit.getOverKillDamage", (h, u, _) => h.Battle.OverKillDamage(u));
        Ref<BattleUnit>("BattleUnit.getRuleArmor", (_, u, _) => u.Armor);
        // getUnitRules is null for a soldier; the script's RuleUnit is the family's value, not its battle projection.
        Ref<BattleUnit>("BattleUnit.getRuleUnit", (h, u, _) => u.UnitRule is not null ? h.Rules.Units.GetRequiredValue(u.UnitType) : null);
        Raw("BattleUnit.reduceByBravery", (_, _, args) =>
        {
            if (args[0].Reference is BattleUnit unit) args[1] = ScriptRuntimeValue.FromScalar(BattleState.ReduceByBravery(unit, args[1].Scalar));
        });
        Raw("BattleUnit.reduceByResistance", (h, _, args) =>
        {
            if (args[0].Reference is BattleUnit unit && (uint)args[2].Scalar < 20)
                args[1] = ScriptRuntimeValue.FromScalar(BattleState.ReduceByResistance(BattleState.ArmorOf(h.Rules, unit), args[1].Scalar, args[2].Scalar));
        });
        Ref<BattleUnit>("BattleUnit.getRightHandWeapon", (h, u, _) => Hand(h, u, right: true));
        Ref<BattleUnit>("BattleUnit.getLeftHandWeapon", (h, u, _) => Hand(h, u, right: false));
        Raw("BattleUnit.getPosition", (h, _, args) => PositionOf(args, args[0].Reference is BattleUnit u ? UnitPosition(h, u) : null));
        Int<BattleUnit>("BattleUnit.getPosition.getX", (h, u, _) => UnitPosition(h, u).X);
        Int<BattleUnit>("BattleUnit.getPosition.getY", (h, u, _) => UnitPosition(h, u).Y);
        Int<BattleUnit>("BattleUnit.getPosition.getZ", (h, u, _) => UnitPosition(h, u).Z);
        // Spotted counts are per faction; the plain forms are the hostile faction's. The ByFaction forms take an enum the script metadata leaves out, so
        // the reference never compiles a call to them; the compiler refuses them too (ScriptCompiler.ReferenceUncallableBindings).
        Int<BattleUnit>("BattleUnit.getTurnsSinceSpotted", (_, u, _) => u.TurnsSinceSpotted[(int)BattleFaction.Hostile]);
        Int<BattleUnit>("BattleUnit.getTurnsLeftSpottedForSnipers", (_, u, _) => u.TurnsLeftSpottedForSnipers[(int)BattleFaction.Hostile]);
        Int<BattleUnit>("BattleUnit.getTurnsSinceStunned", (_, u, _) => u.TurnsSinceStunned);
        Int<BattleUnit>("BattleUnit.getTileShade", (h, u, _) => BattleState.TileOf(u) is { } at ? h.Battle.Map.Shade(h.Battle.TileIndex(at)) : 0);
    }

    /// <summary><c>BattleUnit::getPosition</c>: where the unit stands, or where an out unit lies; (-1, -1, -1) only for a carried body.</summary>
    private static BattlePosition UnitPosition(BattleScriptHost h, BattleUnit unit) =>
        h.Battle.RestingPosition(unit) ?? new BattlePosition(-1, -1, -1);

    private static (int Time, int Energy) MoveCost(RuntimeArmorMoveCosts costs, string kind) => kind switch
    {
        "Fly" => costs.Fly,
        "Climb" => costs.Climb,
        "Normal" => costs.Normal,
        _ => costs.Base,
    };
}
