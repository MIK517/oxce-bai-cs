using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Oxce.Scripting.Api;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Runtime;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S7 (first part): the battle's read-only script object model (<c>BattleUnit</c>, <c>BattleItem</c>, <c>Tile</c> and <c>Position</c> of
/// <c>src/Savegame/*::ScriptRegister</c>) as <c>visibilityUnit</c> reaches it. Each test runs a compiled script with the parser's inputs against a
/// generated battle and compares the answer with the battle's own value or a value worked out from the reference.
/// </summary>
public sealed partial class BattleScriptBindingTests
{
    private const string Parser = "visibilityUnit";

    private static ScriptProgram Compile(string body)
    {
        var compiled = ScriptCompiler.Compile(body, ScriptParserDefinition.FromCatalog(Parser));
        Assert.True(compiled.Succeeded, string.Join("; ", compiled.Diagnostics.Select(static diagnostic => diagnostic.Message)));
        return compiled.Program!;
    }

    /// <summary>Runs a visibilityUnit script and returns its two outputs (<c>current_visibility</c>, <c>visibility_mode</c>).</summary>
    private static (int Visibility, int Mode) Run(Arena arena, string body, BattleUnit? observer = null, BattleUnit? target = null, int tile = 0)
    {
        var program = Compile(body);
        var host = new BattleScriptHost(arena.Battle);
        var inputs = program.Registers.Where(static register => register.IsInput).Select(register => register.Name switch
        {
            "observer_unit" => ScriptRuntimeValue.FromReference(observer ?? arena.Soldier),
            "target_unit" => ScriptRuntimeValue.FromReference(target ?? arena.Alien),
            "target_tile" => ScriptRuntimeValue.FromReference(host.Tile(tile)),
            "rules" => ScriptRuntimeValue.FromReference(arena.Rules),
            _ => ScriptRuntimeValue.FromScalar(0),
        }).ToArray();
        var outputs = new ScriptRuntimeValue[2];
        var frame = new ScriptExecutionFrame();
        frame.Prepare(program);
        var outcome = ScriptVm.ExecuteWithInputs(program, outputs, inputs, outputs, frame, hostBindings: host.Providers(program));
        Assert.True(outcome.Succeeded, outcome.FailureMessage);
        return (outputs[0].Scalar, outputs[1].Scalar);
    }

    internal static int Answer(Arena arena, string statement, BattleUnit? observer = null, BattleUnit? target = null, int tile = 0) =>
        Run(arena, statement + " return current_visibility visibility_mode;", observer, target, tile).Visibility;

    internal static Arena Make() => Flat(distance: 5);

    [Fact]
    public void ABoundUnitGetterAnswersTheUnitsOwnValue()
    {
        var arena = Make();
        var soldier = arena.Soldier;
        soldier.Fire = 3;
        soldier.Morale = 77;
        soldier.StunLevel = 5;
        soldier.CurrentArmor[BattleUnit.SideRear] = 12;
        soldier.MaxArmor[BattleUnit.SideRear] = 30;
        soldier.CurrentArmor[5] = 7; // past SIDE_MAX: the array is longer than the sides
        soldier.FatalWounds[BattleUnit.BodyPartLeftLeg] = 2;
        soldier.FatalWounds[BattleUnit.BodyPartHead] = 1;
        (string Statement, int Expected)[] cases =
        [
            ("observer_unit.getId current_visibility;", soldier.Id),
            ("observer_unit.getHealth current_visibility;", soldier.Health),
            ("observer_unit.getHealthMax current_visibility;", soldier.Stats.Health),
            ("observer_unit.getTimeUnits current_visibility;", soldier.TimeUnits),
            ("observer_unit.getTimeUnitsMax current_visibility;", soldier.Stats.TimeUnits),
            ("observer_unit.getEnergyMax current_visibility;", soldier.Stats.Stamina),
            ("observer_unit.getStunMax current_visibility;", soldier.Stats.Health * 4),
            ("observer_unit.getStun current_visibility;", 5),
            ("observer_unit.getMorale current_visibility;", 77),
            ("observer_unit.getFire current_visibility;", 3),
            ("observer_unit.getFaction current_visibility;", (int)BattleFaction.Player),
            ("observer_unit.getOriginalFaction current_visibility;", (int)BattleFaction.Player),
            ("observer_unit.getDirection current_visibility;", soldier.Direction),
            ("observer_unit.getPosition.getX current_visibility;", 10),
            ("observer_unit.getPosition.getY current_visibility;", 10),
            ("observer_unit.getPosition.getZ current_visibility;", 0),
            ("observer_unit.getArmor current_visibility 3;", 12),
            ("observer_unit.getArmorMax current_visibility 3;", 30),
            ("observer_unit.getArmor current_visibility 9;", 0), // SIDE_MAX is 9: out of range answers 0
            ("observer_unit.getArmor current_visibility -1;", 0),
            ("observer_unit.getFatalwounds current_visibility 5;", 2),
            ("observer_unit.getFatalwounds current_visibility 6;", 0),
            ("observer_unit.getFatalwoundsMax current_visibility 0;", 100),
            ("observer_unit.getFatalwoundsMax current_visibility 6;", 0),
            ("observer_unit.getFatalwoundsTotal current_visibility;", 3),
            ("observer_unit.Stats.getReactions current_visibility;", soldier.Stats.Reactions),
            ("observer_unit.Stats.getManaPool current_visibility;", soldier.Stats.Mana),
            ("observer_unit.Stats.getStamina current_visibility;", soldier.Stats.Stamina),
            ("observer_unit.Exp.getFiring current_visibility;", soldier.Experience.Firing),
            ("observer_unit.isStanding current_visibility;", 1),
            ("observer_unit.isKilled current_visibility;", 0),
            ("observer_unit.isVisible current_visibility;", 1),
            ("observer_unit.getTurnsSinceStunned current_visibility;", soldier.TurnsSinceStunned),
            ("observer_unit.getWalkingPhase current_visibility;", 0),
        ];
        foreach (var (statement, expected) in cases)
            Assert.True(expected == Answer(arena, statement), statement);
    }

    [Fact]
    public void AStatusGetterReadsTheUnitsStatus()
    {
        var arena = Make();
        foreach (var (name, status) in Statuses)
        {
            arena.Alien.Status = status;
            foreach (var (other, _) in Statuses)
                Assert.Equal(other == name ? 1 : 0, Answer(arena, $"target_unit.{other} current_visibility;"));
        }
    }

    private static readonly (string Name, BattleUnitStatus Status)[] Statuses =
    [
        ("isStunned", BattleUnitStatus.Unconscious), ("isKilled", BattleUnitStatus.Dead), ("isStanding", BattleUnitStatus.Standing),
        ("isWalking", BattleUnitStatus.Walking), ("isFlying", BattleUnitStatus.Flying), ("isCollapsing", BattleUnitStatus.Collapsing),
        ("isAiming", BattleUnitStatus.Aiming),
    ];

    [Fact]
    public void TheViewDistanceGettersReadTheUnitsVisionAndApplyTheCamouflageRule()
    {
        var arena = Make();
        var soldier = arena.Soldier;
        Assert.Equal(soldier.Vision.MaxViewDistanceAtDark, Answer(arena, "observer_unit.getMaxViewDistanceAtDark current_visibility null;"));
        Assert.Equal(soldier.Vision.MaxViewDistanceAtDay, Answer(arena, "observer_unit.getMaxViewDistanceAtDay current_visibility null;"));
        Assert.Equal(soldier.Vision.PsiVision, Answer(arena, "observer_unit.getPsiVision current_visibility;"));
        Assert.Equal(soldier.Vision.VisibilityThroughSmoke, Answer(arena, "observer_unit.getHeatVision current_visibility;"));
        Assert.Equal(soldier.Vision.VisibilityThroughFire, Answer(arena, "observer_unit.getVisibilityThroughFire current_visibility;"));
        // getMaxViewDistance(base, nerf, buff): a positive nerf sets the distance, a negative one cuts it (at least 1), the buff gives back up to base.
        (int Base, int Nerf, int Buff, int Expected)[] distances = [(20, 0, 0, 20), (20, 5, 0, 5), (20, -8, 0, 12), (20, -30, 0, 1), (20, -30, 4, 5), (20, -8, 9, 20), (9, 0, 3, 9)];
        foreach (var (baseDistance, nerf, buff, expected) in distances)
            Assert.Equal(expected, Answer(arena, $"observer_unit.getMaxViewDistance current_visibility {baseDistance} {nerf} {buff};"));
    }

    [Fact]
    public void ANullReceiverAnswersZeroOrTheReferencesNullValue()
    {
        var arena = Make();
        // A null pointer is the literal null: the target tile of a script with no tile, a unit that is not there.
        Assert.Equal(0, Answer(arena, "var ptr BattleUnit none null; none.getHealth current_visibility;"));
        Assert.Equal(-1, Answer(arena, "var ptr Tile none null; none.getDistanceTile current_visibility target_tile;"));
        Assert.Equal(7, Answer(arena, "var ptr BattleUnit none null; set current_visibility 7; none.getRecolor current_visibility;"));
        Assert.Equal(1, Answer(arena, "var ptr BattleUnit none null; var ptr BattleItem item; none.getRightHandWeapon item; if eq item null; set current_visibility 1; end;"));
    }

    [Fact]
    public void PositionValuesWrapToSint16AndTheOperationsFollowTheReference()
    {
        var arena = Make();
        (string Script, int Expected)[] cases =
        [
            ("var Position p; set p 1 2 3; p.getX current_visibility;", 1),
            ("var Position p; set p 1 2 3; p.getZ current_visibility;", 3),
            ("var Position p; set p 1 2 3; add p p; p.getY current_visibility;", 4),
            ("var Position p; var Position q; set p 5 6 7; set q 1 2 3; sub p q; p.getZ current_visibility;", 4),
            ("var Position p; set p 1 2 3; mul p 4; p.getY current_visibility;", 8),
            ("var Position p; var Position q; set p 2 3 4; set q 5 6 7; mul p q; p.getZ current_visibility;", 28),
            ("var Position p; set p 6 7 8; muldiv p 3 2; p.getY current_visibility;", 10),
            ("var Position p; set p 6 7 8; muldiv p 3 0; p.getX current_visibility;", 0),
            ("var Position p; set p 6 7 8; p.setY 40; p.addY 2; p.getY current_visibility;", 42),
            ("var Position p; set p 32767 0 0; p.addX 1; p.getX current_visibility;", -32768), // Sint16 wraps
            ("var Position p; set p 300 0 0; mul p 300; p.getX current_visibility;", 24464), // 90000 as Sint16
            ("var Position p; observer_unit.getPosition p; p.getX current_visibility;", 10),
            ("var Position p; target_tile.getPosition p; p.getY current_visibility;", 0),
        ];
        foreach (var (script, expected) in cases)
            Assert.True(expected == Answer(arena, script), script);
        // A script that moves a position leaves the registers beside it alone.
        Assert.Equal(11, Answer(arena, "var int a 5; var int b 6; var Position p; set p 1 2 3; add p p; add a b; set current_visibility a;"));
    }

    [Fact]
    public void AnOutUnitReadsWhereItLies()
    {
        var arena = Make();
        var alien = arena.Alien;
        var lies = alien.Position!.Value;
        alien.SavedPosition = lies;
        alien.Position = null;
        alien.Health = 0;
        Assert.Equal(lies.X, Answer(arena, "target_unit.getPosition.getX current_visibility;"));
        Assert.Equal(lies.Y, Answer(arena, "target_unit.getPosition.getY current_visibility;"));
        Assert.Equal(lies.Z, Answer(arena, "target_unit.getPosition.getZ current_visibility;"));
        Assert.Equal(lies.Y, Answer(arena, "var Position p; target_unit.getPosition p; p.getY current_visibility;"));
    }

    [Fact]
    public void TheTileGettersReadTheMapAtTheTargetTile()
    {
        var arena = Make();
        var tile = arena.Tile(12, 7, 0);
        arena.Map.SetSmoke(tile, 9);
        arena.Map.SetFire(tile, 4);
        arena.Map.SetDiscovered(tile, BattleTilePart.NorthWall, true);
        var floorOnly = arena.Tile(13, 7, 0);
        arena.Map.SetDiscovered(floorOnly, BattleTilePart.Floor, true);
        arena.Put(12, 7, 0, BattleTilePart.ObjectPart, Objective);
        (string Statement, int Expected)[] cases =
        [
            ("target_tile.getPosition.getX current_visibility;", 12),
            ("target_tile.getPosition.getY current_visibility;", 7),
            ("target_tile.getSmoke current_visibility;", 9),
            ("target_tile.getFire current_visibility;", 4),
            ("target_tile.getShade current_visibility;", arena.Map.Shade(tile)),
            ("target_tile.isDiscovered current_visibility;", 4), // the north wall only
            ("target_tile.getFloorSpecialTileType current_visibility;", 0),
            ("target_tile.getObjectSpecialTileType current_visibility;", 7),
        ];
        foreach (var (statement, expected) in cases)
            Assert.True(expected == Answer(arena, statement, tile: tile), statement);
        // Tile::setDiscovered(true, O_FLOOR) discovers both walls with the floor.
        Assert.Equal(7, Answer(arena, "target_tile.isDiscovered current_visibility;", tile: floorOnly));
        // getDistanceTile is the 3-d distance of the tile positions, getDistanceVoxel the same between the voxel positions (16 per tile, 24 per
        // level); a null other tile answers -1. The script has one tile input, so these call the bindings with two tiles directly.
        var host = new BattleScriptHost(arena.Battle);
        int Distance(string name, BattleScriptTile? other)
        {
            Assert.True(BattleScriptBindings.TryGet(name, out var handler));
            Span<ScriptRuntimeValue> args = [ScriptRuntimeValue.FromReference(host.Tile(tile)), ScriptRuntimeValue.FromScalar(0), ScriptRuntimeValue.FromReference(other)];
            handler(host, null!, args);
            return args[1].Scalar;
        }
        Assert.Equal(5, Distance("Tile.getDistanceTile", host.Tile(arena.Tile(15, 11, 0))));
        Assert.Equal(80, Distance("Tile.getDistanceVoxel", host.Tile(arena.Tile(15, 11, 0))));
        Assert.Equal(1, Distance("Tile.getDistanceTile", host.Tile(arena.Tile(12, 7, 1))));
        Assert.Equal(24, Distance("Tile.getDistanceVoxel", host.Tile(arena.Tile(12, 7, 1))));
        Assert.Equal(-1, Distance("Tile.getDistanceTile", null));
    }

    [Fact]
    public void ATilesUnitIsTheUnitStandingOnIt()
    {
        var arena = Make();
        Assert.Equal(arena.Alien.Id, Answer(arena, "var ptr BattleUnit u; target_tile.getUnit u; u.getId current_visibility;", tile: arena.Tile(15, 10, 0)));
        Assert.Equal(0, Answer(arena, "var ptr BattleUnit u; target_tile.getUnit u; u.getId current_visibility;", tile: arena.Tile(3, 3, 0)));
    }

    [Fact]
    public void TheItemGettersReadTheItemsAndTheUnitsHandsAndOwner()
    {
        var arena = Make();
        var soldier = arena.Soldier;
        var item = arena.Battle.InventoryOf(soldier).First();
        item.AmmoQuantity = 3;
        item.HealQuantity = 2;
        item.FuseEnabled = true;
        item.FuseTimer = 4;
        var right = arena.Battle.Inventory.HandItem(soldier, right: true);
        if (right is not null)
        {
            Assert.Equal(right.Id, Answer(arena, "var ptr BattleItem i; observer_unit.getRightHandWeapon i; i.getId current_visibility;"));
            Assert.Equal(soldier.Id, Answer(arena, "var ptr BattleItem i; observer_unit.getRightHandWeapon i; var ptr BattleUnit o; i.getOwner o; o.getId current_visibility;"));
            Assert.Equal(right.AmmoQuantity, Answer(arena, "var ptr BattleItem i; observer_unit.getRightHandWeapon i; i.getAmmoQuantity current_visibility;"));
            Assert.Equal(right.Rule.ClipSize, Answer(arena, "var ptr BattleItem i; observer_unit.getRightHandWeapon i; i.getAmmoQuantityMax current_visibility;"));
            Assert.Equal(right.FuseTimer, Answer(arena, "var ptr BattleItem i; observer_unit.getRightHandWeapon i; i.getFuseTimer current_visibility;"));
        }
        // The inventory slot is the section's rule: its id is a text, so compare it with the rules' own through a reference test.
        Assert.Equal(1, Answer(arena, "var ptr BattleItem i; observer_unit.getRightHandWeapon i; var ptr RuleItem r; i.getRuleItem r; if neq r null; set current_visibility 1; end;"));
    }

    [Fact]
    public void ExactlyTheCatalogBindingsOfTheBoundOwnersAreBoundAndTheRestAreNamed()
    {
        var reachable = BattleScriptBindings.Reachable(ReferenceScriptApiCatalog.Instance, Parser);
        var names = reachable.Select(static binding => binding.Name).ToHashSet(StringComparer.Ordinal);
        // The stat bonus functions (S5) belong to the bonus parsers' group.
        names.UnionWith(BattleScriptBindings.Reachable(ReferenceScriptApiCatalog.Instance, "damageBonusBonusStats").Where(static binding => binding.Name.EndsWith("BonusStats", StringComparison.Ordinal))
            .Select(static binding => binding.Name));
        // The soldier bonus's own getters (S9) belong to applySoldierBonuses' group, and every one of them is bound.
        var soldierBonus = BattleScriptBindings.Reachable(ReferenceScriptApiCatalog.Instance, "applySoldierBonuses").Where(static binding => binding.Name.StartsWith("RuleSoldierBonus.", StringComparison.Ordinal)).ToArray();
        Assert.Equal(13, soldierBonus.Length);
        Assert.All(soldierBonus, static binding => Assert.True(BattleScriptBindings.IsBound(binding), binding.Name));
        names.UnionWith(soldierBonus.Select(static binding => binding.Name));
        // The StatAdjustment getters (S10) belong to returnFromMissionUnit's group, and every one of them is bound.
        var adjustment = BattleScriptBindings.Reachable(ReferenceScriptApiCatalog.Instance, "returnFromMissionUnit").Where(static binding => binding.Name.StartsWith("StatAdjustment.", StringComparison.Ordinal)).ToArray();
        Assert.Equal(12, adjustment.Length);
        Assert.All(adjustment, static binding => Assert.True(BattleScriptBindings.IsBound(binding), binding.Name));
        names.UnionWith(adjustment.Select(static binding => binding.Name));
        // Every bound name is a catalog binding a const visibilityUnit script can call, an editable binding of the write side (S2 and later), or the hidden loop start of a bound list.
        var editable = ReferenceScriptApiCatalog.Instance.Bindings.Where(static binding => binding.Parameters.Any(static parameter => parameter.Type.IsEditableReference))
            .Select(static binding => binding.Name).ToHashSet(StringComparer.Ordinal);
        Assert.Equal("", string.Join(",", BattleScriptBindings.Names.Where(name => !names.Contains(name) && !editable.Contains(name) &&
            !(name.EndsWith(".init", StringComparison.Ordinal) && (names.Contains(name[..^5] + ".list") || editable.Contains(name[..^5] + ".list"))))));
        var unbound = reachable.Where(static binding => !BattleScriptBindings.IsBound(binding)).ToArray();
        Assert.Equal(382, reachable.Count);
        // The host leaves nothing out of the visibility group (S3 bound the mod's sound and sprite offsets and the geoscape soldier's own tags).
        Assert.Empty(unbound);
    }

    /// <summary>
    /// Phase 7 branch 8 S11: no binding of any battle parser group is unbound (the reads and the writes of every group the battle runs: the visibility, combat, reaction, AI-weight, experience, new-turn, creation,
    /// soldier-bonus and return-from-mission scripts and the bonus stats). The battle screen's reads (<c>BattleGame.getSelectedUnit</c>, <c>isAltPressed</c> and the like) belong to the sprite
    /// parsers' groups alone, so no battle parser calls them.
    /// </summary>
    [Fact]
    public void NoBindingOfABattleParserGroupIsUnbound()
    {
        var catalog = ReferenceScriptApiCatalog.Instance;
        string[] groups =
        [
            "visibilityUnit", "healUnit", "skillUseUnit", "newTurnUnit", "newTurnItem", "createUnit", "createItem", "applySoldierBonuses", "returnFromMissionUnit",
            "hitUnit", "damageUnit", "damageSpecialUnit", "tryPsiAttackUnit", "tryPsiAttackItem", "tryMeleeAttackUnit", "tryMeleeAttackItem",
            "reactionWeaponAction", "reactionUnitAction", "reactionUnitReaction", "aiCalculateTargetWeight", "awardExperience",
            .. catalog.Parsers.Select(static parser => parser.Name).Where(static name => name.EndsWith("BonusStats", StringComparison.Ordinal)),
        ];
        var parsers = groups.Where(group => catalog.TryGetParser(group, out _)).ToArray();
        Assert.Equal("", string.Join(",", groups.Except(parsers)));
        Assert.Contains("visibilityUnit", parsers);
        Assert.Contains("returnFromMissionUnit", parsers);
        var unbound = catalog.Bindings
            .Where(binding => binding.ParserGroups.Any(parsers.Contains) && !ScriptCompiler.ReferenceUncallableBindings.Contains(binding.Name) && !BattleScriptBindings.IsBound(binding))
            .Select(static binding => binding.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal("", string.Join(",", unbound));
    }

    /// <summary>Phase 7 branch 8 S11: no script refusal is left in the code (the retired codes <c>battle.*-script-unsupported</c> are named nowhere in the port's sources).</summary>
    [Fact]
    public void NoScriptRefusalCodeIsLeftInTheSources()
    {
        var found = Directory.EnumerateFiles(TestFixtures.RepositoryPath("src"), "*.cs", SearchOption.AllDirectories)
            .Where(static file => File.ReadAllText(file).Contains("-script-unsupported", StringComparison.Ordinal))
            .Select(static file => Path.GetFileName(file)).ToArray();
        Assert.Empty(found);
    }
}
