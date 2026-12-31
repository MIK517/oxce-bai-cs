using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>Where a shot aims (<c>ProjectileFlyBState::init</c>'s targeting): the target voxel, or none (no line of fire), and the origin voxel it was found from.</summary>
internal readonly record struct BattleShotTarget(BattlePosition? Voxel, BattlePosition OriginVoxel, bool SelfShot, bool Arcing)
{
    /// <summary>Whether a line of fire was found (an arcing shot decides in <see cref="BattleProjectile.CalculateThrow"/>).</summary>
    public bool HasLineOfFire => Arcing || Voxel is not null;
}

/// <summary>
/// The aiming queries (Phase 7 branch 5 S2): the target voxel of a shot (<c>ProjectileFlyBState::init</c>), and the viewer-scoped menu and cursor
/// of a weapon (<c>ActionMenuState</c>, the cursor of <c>Map::drawTerrain</c>). Both read the battle and change nothing, and both answer for a unit
/// of the viewer's side on its turn, aiming at a tile the viewer has discovered.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>
    /// ProjectileFlyBState::init's choice of the target voxel for a shot that is not forced: under <c>battleRealisticAccuracy</c> the first exposed voxel
    /// of the origin (the centre, or with <c>oxceEnableOffCentreShooting</c> the left or right when it exposes strictly more) that exposes most of the unit on the tile; under the
    /// classic accuracy the first of the voxels <c>canTargetUnit</c> finds, from the left and right origins too when the centre finds none and the option is on; for a tile
    /// without a unit the voxel <c>adjustTargetVoxelFromTileType</c> picks
    /// (its object, wall or floor, in that order). A forced shot (Ctrl), a launch and a panicked unit's shot aim at the middle of the tile; an arcing
    /// shot is aimed by <see cref="BattleProjectile.CalculateThrow"/>. <paramref name="origin"/> is the tile the shot starts from (the unit's, or a
    /// waypoint's), <paramref name="targetFloor"/> a launch whose last two waypoints are the same tile. The obstacles that stopped the lines are
    /// collected for a player's side (the no line of fire indicator).
    /// </summary>
    internal BattleShotTarget ChooseTargetVoxel(BattleAimAction action, BattlePosition origin, bool targetFloor = false,
        List<BattleObstacle>? obstacles = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        var sight = Sight();
        var actor = action.Actor;
        var isPlayer = Side == BattleFaction.Player;
        var tileCorner = new BattlePosition(action.Target.X * 16, action.Target.Y * 16, action.Target.Z * 24);
        if (action.Type == BattleActionType.Launch || action.ForceFire && isPlayer || !action.PanicHandled)
        {
            // Target nothing: the middle of the tile.
            var voxel = new BattlePosition(tileCorner.X + BattleSight.VoxelTileCenter.X, tileCorner.Y + BattleSight.VoxelTileCenter.Y, tileCorner.Z + BattleSight.VoxelTileCenter.Z);
            if (action.Type == BattleActionType.Launch)
            {
                // Launched missiles with two waypoints placed on the same tile target the floor; otherwise they go slightly higher than the middle.
                voxel = voxel with { Z = voxel.Z + (targetFloor ? -10 : 4) };
            }
            return new BattleShotTarget(voxel, sight.OriginVoxel(action, origin), false, false);
        }
        if (ArcingShot(action.Weapon, action.Type)) return new BattleShotTarget(null, sight.OriginVoxel(action, origin), false, true);

        // Aim at the centre of the unit, the object, the walls or the floor (in that priority); if there is no line of fire to the centre, try elsewhere.
        var targetTile = Map.TileIndex(action.Target);
        var originVoxel = sight.OriginVoxel(action, origin);
        var onTile = UnitOnTile(targetTile);
        if (onTile is not null && (actor.Faction != BattleFaction.Player || onTile.IsVisibleToPlayer(RequiredRules)))
        {
            if (origin == action.Target || onTile == actor)
            {
                // Don't shoot at yourself but shoot at the floor.
                return new BattleShotTarget(new BattlePosition(tileCorner.X + 8, tileCorner.Y + 8, tileCorner.Z), originVoxel, true, false);
            }
            var found = false;
            var scan = default(BattlePosition);
            if (Options.RealisticAccuracy)
            {
                // Realistic accuracy: the first exposed voxel of the origin that exposes most of them (the centre, and with off-centre shooting the left and right when they expose more).
                var exposed = new List<BattlePosition>();
                var bestOrigin = BattleActionOrigin.Centre;
                var bestOriginVoxel = originVoxel;
                var bestCount = 0;
                sight.CheckVoxelExposure(originVoxel, targetTile, actor, exposed, !isPlayer);
                if (exposed.Count > 0)
                {
                    found = true;
                    bestCount = exposed.Count;
                    scan = exposed[0];
                }
                if (Options.OffCentreShooting)
                {
                    foreach (var side in SideOrigins)
                    {
                        exposed.Clear();
                        action.RelativeOrigin = side;
                        originVoxel = sight.OriginVoxel(action, origin);
                        sight.CheckVoxelExposure(originVoxel, targetTile, actor, exposed, !isPlayer);
                        if (exposed.Count <= bestCount) continue;
                        found = true;
                        bestCount = exposed.Count;
                        bestOrigin = side;
                        bestOriginVoxel = originVoxel;
                        scan = exposed[0];
                    }
                }
                if (found)
                {
                    action.RelativeOrigin = bestOrigin;
                    originVoxel = bestOriginVoxel;
                }
            }
            else
            {
                // Classic accuracy: the first voxel canTargetUnit finds.
                found = sight.CanTargetUnit(originVoxel, targetTile, out scan, actor, null, isPlayer ? obstacles : null);
                if (!found && Options.OffCentreShooting)
                {
                    // If it can't be targeted from the standard shooting position, try a bit left and right from the centre.
                    foreach (var side in SideOrigins)
                    {
                        action.RelativeOrigin = side;
                        originVoxel = sight.OriginVoxel(action, origin);
                        found = sight.CanTargetUnit(originVoxel, targetTile, out scan, actor, null, isPlayer ? obstacles : null);
                        if (found) break;
                    }
                }
            }
            if (!found) action.RelativeOrigin = BattleActionOrigin.Centre; // reset to the normal origin
            return new BattleShotTarget(found ? scan : null, originVoxel, false, false);
        }
        return new BattleShotTarget(sight.AdjustTargetVoxelFromTileType(originVoxel, targetTile, actor, isPlayer ? obstacles : null), originVoxel, false, false);
    }

    // ---- the viewer's menu and cursor ----

    private static string AimKindName(BattleAimKind kind) => kind switch
    {
        BattleAimKind.Throw => "STR_THROW",
        BattleAimKind.Launch => "STR_LAUNCH_MISSILE",
        _ => "",
    };

    internal static BattleActionType AimType(BattleAimKind kind) => kind switch
    {
        BattleAimKind.Throw => BattleActionType.Throw,
        BattleAimKind.AutoShot => BattleActionType.AutoShot,
        BattleAimKind.SnapShot => BattleActionType.SnapShot,
        BattleAimKind.AimedShot => BattleActionType.AimedShot,
        BattleAimKind.Launch => BattleActionType.Launch,
        BattleAimKind.Hit => BattleActionType.Hit,
        BattleAimKind.Prime => BattleActionType.Prime,
        BattleAimKind.Unprime => BattleActionType.Unprime,
        BattleAimKind.MindControl => BattleActionType.MindControl,
        BattleAimKind.Panic => BattleActionType.Panic,
        BattleAimKind.Use => BattleActionType.Use,
        BattleAimKind.Turn => BattleActionType.Turn,
        BattleAimKind.Walk => BattleActionType.Walk,
        BattleAimKind.Kneel => BattleActionType.Kneel,
        BattleAimKind.Rethink => BattleActionType.Rethink,
        BattleAimKind.CloseQuarters => BattleActionType.CloseQuarters,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>The weapon the viewer's unit holds in a hand or as a special weapon, or null.</summary>
    private BattleItem? WeaponOf(BattleUnit unit, int itemId)
    {
        var item = ItemById(itemId);
        if (item is null || item.OwnerUnitId != unit.Id) return null;
        // A skill's weapon may be anywhere the unit carries it (chooseWeaponForSkill looks through the inventory).
        return item.Slot is RightHand or LeftHand || unit.SpecialWeaponIds.Contains(item.Id) || _actionSkill is { } active && active.Unit == unit ? item : null;
    }

    /// <summary>
    /// ActionMenuState's constructor for the aiming actions: a throw (an item that is not fixed with a throw cost), then, unless a psi or mana weapon
    /// the unit cannot use, the shots of a firearm in the order auto, snap, then launch or aimed (a launcher's shot shares an ammunition slot with the
    /// ones it replaces), and a hit. Each line shows the accuracy and the time units it costs.
    /// </summary>
    internal BattleAimMenuView? AimMenu(BattleResearchGate research, BattleViewer viewer, int unitId, int itemId)
    {
        ArgumentNullException.ThrowIfNull(research);
        if (ViewersUnitOnTurn(viewer, unitId) is not { } unit || WeaponOf(unit, itemId) is not { } weapon) return null;
        var rule = weapon.Rule;
        var battleRule = weapon.BattleRule;
        var costs = battleRule.ActionCosts;
        var items = new List<BattleAimMenuItem>();
        void Add(BattleAimKind kind, string name)
        {
            var type = AimType(kind);
            items.Add(new BattleAimMenuItem(kind, name, FiringAccuracy(unit, weapon, type), unit.ActionCost(costs, type).Time));
        }

        var usable = CanUseWeapon(research, weapon, unit, false, BattleActionType.None);
        if (!battleRule.Fixed && costs.Of(RuntimeItemActionCosts.Throw).Cost.Time > 0) Add(BattleAimKind.Throw, AimKindName(BattleAimKind.Throw));
        // A psi weapon needs psi skill, a mana weapon the unlocked feature: without them the menu lists the throw only.
        if (WeaponShoots(research, unit, weapon))
        {
            // The priming lines come before the shots; they show no accuracy.
            if (WeaponOffersPrime(research, unit, weapon, true))
                items.Add(new BattleAimMenuItem(BattleAimKind.Prime, battleRule.PrimeActionName, 0, unit.ActionCost(costs, BattleActionType.Prime).Time));
            if (WeaponOffersPrime(research, unit, weapon, false))
                items.Add(new BattleAimMenuItem(BattleAimKind.Unprime, battleRule.UnprimeActionName, 0, unit.ActionCost(costs, BattleActionType.Unprime).Time));
            if (rule.BattleType == RuntimeBattleItem.FirearmBattleType)
            {
                if (FirearmOffers(weapon, BattleAimKind.AutoShot)) Add(BattleAimKind.AutoShot, battleRule.Combat.Auto.Name);
                if (FirearmOffers(weapon, BattleAimKind.SnapShot)) Add(BattleAimKind.SnapShot, battleRule.Combat.Snap.Name);
                if (FirearmOffers(weapon, BattleAimKind.Launch)) Add(BattleAimKind.Launch, AimKindName(BattleAimKind.Launch));
                else if (FirearmOffers(weapon, BattleAimKind.AimedShot)) Add(BattleAimKind.AimedShot, battleRule.Combat.Aimed.Name);
            }
            if (costs.Of(RuntimeItemActionCosts.Melee).Cost.Time > 0)
            {
                var name = battleRule.Combat.Melee.Name;
                // A stun rod, or a melee weapon.
                if (name.Length == 0) name = rule.BattleType == RuntimeBattleItem.MeleeBattleType && rule.Damage.ResistType == StunResistType ? "STR_STUN" : "STR_HIT_MELEE";
                Add(BattleAimKind.Hit, name);
            }
            // The psi amp's lines show no accuracy (the menu shows it for the aimed actions only).
            if (rule.BattleType == RuntimeBattleItem.PsiAmpBattleType)
            {
                void AddPsi(BattleAimKind kind, string name)
                {
                    if (WeaponOffersPsi(research, unit, weapon, AimType(kind))) items.Add(new BattleAimMenuItem(kind, name, 0, unit.ActionCost(costs, AimType(kind)).Time));
                }
                AddPsi(BattleAimKind.MindControl, "STR_MIND_CONTROL");
                AddPsi(BattleAimKind.Panic, "STR_PANIC_UNIT");
                AddPsi(BattleAimKind.Use, battleRule.PsiAttackName);
            }
            // The medikit's, scanner's and mind probe's use lines (no accuracy; the time units show whatever the use action costs).
            else if (WeaponOffersUse(research, unit, weapon))
            {
                var name = rule.BattleType switch
                {
                    RuntimeBattleItem.MedikitBattleType => battleRule.MedikitActionName,
                    RuntimeBattleItem.ScannerBattleType => battleRule.PsiAttackName.Length == 0 ? "STR_USE_SCANNER" : battleRule.PsiAttackName,
                    _ => battleRule.PsiAttackName.Length == 0 ? "STR_USE_MIND_PROBE" : battleRule.PsiAttackName,
                };
                items.Add(new BattleAimMenuItem(BattleAimKind.Use, name, 0, unit.ActionCost(costs, BattleActionType.Use).Time));
            }
        }
        var unready = items.Any(static item => item.Kind == BattleAimKind.Launch) ? LaunchPrecheck(unit, weapon) : null;
        // handleAction asks canUseWeapon again with the line's action, whose ammunition may be for water or land alone. A throw needs no leave.
        for (var index = 0; index < items.Count; index++)
            if (items[index].Kind != BattleAimKind.Throw && CanUseWeapon(research, weapon, unit, false, AimType(items[index].Kind)) is { Usable: false } refused)
                items[index] = items[index] with { Usable = false, Reason = refused.Message };
        return new BattleAimMenuView(unit.Id, weapon.Id, items, usable.Usable, usable.Usable ? "" : usable.Message)
        {
            Waypoints = CurrentWaypoints(weapon),
            SprayWaypoints = battleRule.Combat.SprayWaypoints,
            FuseSettable = Options.FuseTypeOf(battleRule) == SetFuseType,
            FuseDefault = FuseTimerDefault(battleRule),
            IsPsiAmp = rule.BattleType == RuntimeBattleItem.PsiAmpBattleType,
            IsFirearm = rule.BattleType == RuntimeBattleItem.FirearmBattleType,
            UseAims = rule.BattleType is RuntimeBattleItem.PsiAmpBattleType or RuntimeBattleItem.MindProbeBattleType,
            LaunchRefusal = unready?.Code ?? "",
            LaunchRefusalKey = unready?.TextKey ?? "",
        };
    }

    /// <summary>ItemDamageType DT_STUN.</summary>
    private const int StunResistType = 6;

    /// <summary>SavedGame::isManaUnlocked: no research is named, or it is done (always in the debug mode).</summary>
    private bool ManaUnlocked(BattleResearchGate research)
    {
        var name = RequiredRules.Campaign.Combat.ManaUnlockResearch;
        return name.Length == 0 || name == "STR_NULL" || research.DebugMode || research.IsResearched(name);
    }

    /// <summary>The first thing <see cref="BattleActionCost.Shortfall"/> found missing, as the message <c>haveTU</c> gives ("" for an action that costs nothing).</summary>
    internal static string ShortfallMessage(BattleActionShortfall shortfall) => shortfall switch
    {
        BattleActionShortfall.TimeUnits => "STR_NOT_ENOUGH_TIME_UNITS",
        BattleActionShortfall.Energy => "STR_NOT_ENOUGH_ENERGY",
        BattleActionShortfall.Morale => "STR_NOT_ENOUGH_MORALE",
        BattleActionShortfall.Health => "STR_NOT_ENOUGH_HEALTH",
        BattleActionShortfall.Mana => "STR_NOT_ENOUGH_MANA",
        BattleActionShortfall.Stun => "STR_NOT_ENOUGH_STUN",
        _ => "",
    };

    /// <summary>
    /// What aiming the weapon at a tile shows, for a shot or a throw (a launch's waypoints and a hit's range belong to their actions): the accuracy as
    /// the cursor of <c>Map::drawTerrain</c> works it out. It is the weapon's accuracy for the action, less its dropoff past the aimed range or inside the
    /// minimum range (a throw: past 200 tiles never), times the no line of sight penalty when the unit does not see the tile, and 0 out of range; the
    /// hit chance tables then turn it into a chance to hit at the distance in tiles. Whether a line of fire reaches the tile is the one the shot would
    /// find, without drawing.
    /// </summary>
    internal BattleAimView? AimView(BattleResearchGate research, BattleViewer viewer, int unitId, int itemId, BattleAimKind kind,
        BattlePosition target, bool forceFire, string skill = "")
    {
        ArgumentNullException.ThrowIfNull(research);
        if (kind is BattleAimKind.Launch or BattleAimKind.Hit or BattleAimKind.Prime or BattleAimKind.Unprime or BattleAimKind.MindControl or BattleAimKind.Panic or BattleAimKind.Use
            or BattleAimKind.Turn or BattleAimKind.Walk or BattleAimKind.Kneel or BattleAimKind.Rethink or BattleAimKind.CloseQuarters)
            return null;
        if (ViewersUnitOnTurn(viewer, unitId) is not { } skillUnit) return null;
        if (string.IsNullOrEmpty(skill)) return AimViewOf(research, viewer, unitId, itemId, kind, target, forceFire);
        // A skill's shot (Map::drawTerrain reads the action's skillRules): the weapon is found wherever the soldier carries it and the cost is the skill's.
        if (OfferedSkill(skillUnit, skill) is not { } skillRule || (int)AimType(kind) != skillRule.TargetMode) return null;
        return RunSkillAction(skillUnit, skillRule, () => AimViewOf(research, viewer, unitId, itemId, kind, target, forceFire));
    }

    private BattleAimView? AimViewOf(BattleResearchGate research, BattleViewer viewer, int unitId, int itemId, BattleAimKind kind, BattlePosition target, bool forceFire)
    {
        if (ViewersUnitOnTurn(viewer, unitId) is not { } unit || WeaponOf(unit, itemId) is not { } weapon || !Contains(target)) return null;
        if (!ViewerKnowsTile(viewer, Map.TileIndex(target))) return null;
        return AimAt(research, unit, weapon, kind, target, forceFire, viewer: viewer.Faction);
    }

    /// <summary>
    /// The number <c>Map::drawTerrain</c>'s cursor shows under <c>battleRealisticAccuracy</c> (the accuracy before the table, the chance to hit): the accuracy less its dropoff by the
    /// distance in tiles to the target's nearest voxel (a unit the player sees: from the best of the centre, left and right origins under <c>oxceEnableOffCentreShooting</c> by the
    /// voxels exposed, else the point of the tile a shot would aim at), times the no line of sight penalty, scaled by the exposure of the target unit with the cover efficiency (not for a
    /// shotgun, an arcing shot or a spray's: <paramref name="sprayTargeting"/>, <c>action->sprayTargeting</c>), through the hit chance table of the target's size, plus half of an excess above 100 (<c>battleRealisticImprovedAimed</c>), 0 out of range. A
    /// shot at the shooter's own tile shows nothing: the reference's text is empty (<c>targetSelf</c>, <c>Map.cpp:1701-1705</c>), the query answers (0, 0), and a client shows no text when the
    /// target tile is the shooter's. With Ctrl held and voxels exposed the reference shows the exposure instead ("&gt; N% &lt;", <c>Map.cpp:1691-1700</c>), which <see cref="CursorView"/> tells.
    /// </summary>
    private CursorNumbers RealisticCursor(BattleUnit shooter, BattleItem weapon, BattleActionType type, BattlePosition target, BattleUnit? unitOnTile, bool visible, BattleSight sight, int distanceSquared, bool sprayTargeting, bool forceFire)
    {
        if (unitOnTile == shooter) return new(0, 0, BattleCursorColor.Unchanged, 0);
        var damageItem = weapon.Rule.BattleType is RuntimeBattleItem.GrenadeBattleType or RuntimeBattleItem.ProximityGrenadeBattleType or RuntimeBattleItem.PsiAmpBattleType ? weapon : AmmoForActionType(weapon, type);
        var disableRealistic = damageItem is { } ammo && ammo.BattleRule.Combat.ShotgunPellets != 0 && ammo.Rule.Damage.IsDirect || ArcingShot(weapon, type) || sprayTargeting;
        var targetTile = Map.TileIndex(target);
        var cursor = new BattleAimAction(shooter, type, weapon, target) { ForceFire = forceFire && Options.ForceFire, CtrlPressed = forceFire };
        var targetSize = 1;
        var maxVoxels = 0;
        var maxExposure = 0.0;
        int distanceVoxels;
        if (visible)
        {
            targetSize = unitOnTile!.ArmorSize;
            var targetTileOfUnit = Map.TileIndex(unitOnTile.RequiredPosition);
            cursor.Target = unitOnTile.RequiredPosition; // the direction of the origin is taken from it
            var selectedOrigin = default(BattlePosition);
            var origins = BattleSight.RealisticOrigins(Options.OffCentreShooting);
            var exposed = new List<BattlePosition>();
            foreach (var relative in origins)
            {
                exposed.Clear();
                cursor.RelativeOrigin = relative;
                var origin = sight.OriginVoxel(cursor);
                var exposure = sight.CheckVoxelExposure(origin, targetTileOfUnit, shooter, exposed, false);
                // The centre's values are kept, and better ones of a shifted origin overwrite them.
                if (relative == BattleActionOrigin.Centre || exposed.Count > maxVoxels) (selectedOrigin, maxVoxels, maxExposure) = (origin, exposed.Count, exposure);
            }
            distanceVoxels = sight.DistanceToPositionPrecise(unitOnTile, selectedOrigin) - shooter.RadiusVoxels(RequiredRules);
        }
        else
        {
            cursor.Target = target;
            var origin = sight.OriginVoxel(cursor);
            // getOriginVoxel has moved the action's target to the tile of the centre of the unit on it (a 2x2 unit's, one tile down and across), and the reference takes its tile after that call.
            var targetVoxel = sight.AdjustTargetVoxelFromTileType(origin, Map.TileIndex(cursor.Target), shooter);
            // (Position::distance is a float, and the difference truncates into an int.)
            distanceVoxels = (int)((float)Math.Sqrt(VoxelDistanceSquared(origin, targetVoxel)) - shooter.RadiusVoxels(RequiredRules));
        }

        double accuracy = FiringAccuracy(shooter, weapon, type);
        var distanceFloat = (double)distanceVoxels / BattleGeometry.VoxelsPerTile;
        var dropoff = CalculateLimits(weapon, type, out var upperLimit, out var lowerLimit, Options.ExtenderAccuracy, Depth);
        var color = BattleCursorColor.Yellow;
        if (distanceFloat > upperLimit) accuracy -= (distanceFloat - upperLimit) * dropoff;
        else if (distanceFloat < lowerLimit) accuracy -= (lowerLimit - distanceFloat) * dropoff;
        else color = BattleCursorColor.Green;
        var noLosPenalty = weapon.BattleRule.Combat.NoLosAccuracyPenalty;
        if (noLosPenalty != -1)
        {
            var hasLos = visible ? sight.Visible(shooter, targetTile) : sight.IsTileInLos(cursor, targetTile, false);
            if (!hasLos) (accuracy, color) = (accuracy * (noLosPenalty / 100.0), BattleCursorColor.Yellow);
        }
        var sniping = Round(accuracy) > 100 ? Round((accuracy - 100) / 2) : 0;
        var sniperShot = sniping > 0 && !disableRealistic;
        var coverEfficiency = BattleSight.CoverEfficiencyOf(Options.RealisticCoverEfficiency);
        if (unitOnTile is not null && maxVoxels > 0 && coverEfficiency != 0 && !disableRealistic)
        {
            var coefficient = coverEfficiency / 100.0;
            accuracy = accuracy * coefficient * maxExposure + accuracy * (1.0 - coefficient);
        }
        var accuracyInteger = Round(accuracy);
        var distance = Math.Max(Round(distanceFloat), 1);
        var hitChance = HitChance(distance, accuracyInteger, RequiredRules.Campaign.Combat.HitChances(targetSize));
        if (Options.RealisticImprovedAimed && sniperShot) hitChance += sniping;
        if (sniperShot) color = BattleCursorColor.White;
        if (IsOutOfRange(weapon, distanceSquared)) (hitChance, color) = (0, BattleCursorColor.Brown);
        else if (visible && maxVoxels == 0) color = BattleCursorColor.Brown;
        return new(accuracyInteger, hitChance, color, distance)
        {
            Exposure = maxVoxels > 0 ? Round(maxExposure * 100) : null,
            ExposureColor = disableRealistic ? BattleCursorColor.Brown : maxExposure > 0.65 ? BattleCursorColor.Green : maxExposure > 0.35 ? BattleCursorColor.Yellow : BattleCursorColor.Red,
        };
    }

    /// <summary>What the cursor's number is made of: the accuracy, the chance that it becomes, the number's colour and the distance in tiles that the damage loses power over.</summary>
    private readonly record struct CursorNumbers(int Accuracy, int HitChance, BattleCursorColor Color, int Distance)
    {
        public int? Exposure { get; init; }
        public BattleCursorColor ExposureColor { get; init; }
    }

    /// <summary>The number of <c>Map::drawTerrain</c>'s cursor under the classic accuracy (<c>Map.cpp:1422-1504</c>), for a shot or a throw.</summary>
    private CursorNumbers ClassicCursor(BattleAimAction action, BattleUnit? unitOnTile, bool visible, BattleSight sight, int distanceSquared)
    {
        var (unit, weapon, type) = (action.Actor, action.Weapon, action.Type);
        var targetTile = Map.TileIndex(action.Target);
        var distance = CursorDistance(distanceSquared);
        var accuracy = FiringAccuracy(unit, weapon, type);
        var dropoff = CalculateLimits(weapon, type, out var upperLimit, out var lowerLimit, Options.ExtenderAccuracy, Depth);
        var color = BattleCursorColor.Yellow;
        if (distance > upperLimit) accuracy -= (distance - upperLimit) * dropoff;
        else if (distance < lowerLimit) accuracy -= (lowerLimit - distance) * dropoff;
        else color = BattleCursorColor.Green;
        // The penalty for the tile out of the unit's sight (the cursor does not ask for a tile outside the unit's view, the shot does not either).
        var noLosPenalty = weapon.BattleRule.Combat.NoLosAccuracyPenalty;
        if (noLosPenalty != -1)
        {
            var hasLos = visible ? sight.Visible(unit, targetTile) : sight.IsTileInLos(action, targetTile, true);
            if (!hasLos) (accuracy, color) = (accuracy * noLosPenalty / 100, BattleCursorColor.Yellow);
        }
        if (accuracy <= 0 || !InCursorRange(weapon, type, distanceSquared)) (accuracy, color) = (0, BattleCursorColor.Red);
        // (the chance to hit replaces the accuracy only under Options::useChanceToHit, on by default)
        var hitChance = Options.UseChanceToHit ? HitChance(distance, accuracy, RequiredRules.Campaign.Combat.HitChances(visible ? unitOnTile!.ArmorSize : 1)) : accuracy;
        return new(accuracy, hitChance, color, distance);
    }

    private static int CursorDistance(int distanceSquared) => (int)Math.Ceiling(MathF.Sqrt(distanceSquared));

    private bool InCursorRange(BattleItem weapon, BattleActionType type, int distanceSquared) =>
        type == BattleActionType.Throw ? !IsOutOfThrowRange(weapon, distanceSquared, Depth) : !IsOutOfRange(weapon, distanceSquared);

    private static readonly BattleActionOrigin[] SideOrigins = [BattleActionOrigin.Left, BattleActionOrigin.Right];

    /// <summary>std::round: halves away from zero.</summary>
    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    private static int VoxelDistanceSquared(BattlePosition a, BattlePosition b)
    {
        var x = a.X - b.X;
        var y = a.Y - b.Y;
        var z = a.Z - b.Z;
        return x * x + y * y + z * z;
    }

    /// <summary>
    /// <see cref="AimViewOf"/> before the viewer's knowledge of the tile is applied (the reference's cursor reads the tile whatever the player has discovered; the query is this one
    /// with that filter, as <c>QueryReachable</c> is <c>ReachableOf</c>'s; without a <paramref name="viewer"/> a unit counts as X-COM sees it, as in the reference): what aiming <paramref name="weapon"/> at <paramref name="target"/> shows.
    /// </summary>
    internal BattleAimView AimAt(BattleResearchGate research, BattleUnit unit, BattleItem weapon, BattleAimKind kind, BattlePosition target, bool forceFire, bool sprayTargeting = false,
        BattleFaction? viewer = null)
    {
        var targetTile = Map.TileIndex(target);
        var type = AimType(kind);
        var action = new BattleAimAction(unit, type, weapon, target) { ForceFire = forceFire && Options.ForceFire, CtrlPressed = forceFire }; // (Ctrl force-fires only under Options::forceFire)
        var cost = OwnActionCost(type, unit, weapon);
        var shortfall = cost.Shortfall();
        var canPay = shortfall == BattleActionShortfall.None;
        // An item can be thrown whatever canUseWeapon says (ActionMenuState skips it for a throw).
        var usable = type == BattleActionType.Throw ? BattleWeaponUse.Allowed : CanUseWeapon(research, weapon, unit, false, type);
        var sight = Sight();

        var distanceSquared = BattleSight.DistanceSquared(unit, target);
        var unitOnTile = UnitOnTile(targetTile);
        var visible = unitOnTile is not null && (viewer is { } side ? IsShownTo(side, unitOnTile) : unitOnTile.IsVisibleToPlayer(RequiredRules));
        var outOfRange = !InCursorRange(weapon, type, distanceSquared);
        // The realistic cursor's number is its own (the range the view reports and the line of fire below stay the action's).
        var numbers = Options.RealisticAccuracy ? RealisticCursor(unit, weapon, type, target, unitOnTile, visible, sight, distanceSquared, sprayTargeting, forceFire)
            : ClassicCursor(action, unitOnTile, visible, sight, distanceSquared);

        bool lineOfFire;
        var obstacles = Side == BattleFaction.Player ? new List<BattleObstacle>() : null;
        if (type == BattleActionType.Throw || ArcingShot(weapon, type))
        {
            // ProjectileFlyBState::init lifts a throw to the level above a tile with a terrain level of -24.
            var arcAction = action;
            if (type == BattleActionType.Throw && Map.TerrainLevel(targetTile) == -24 && target.Z + 1 < Map.Height)
                arcAction = new BattleAimAction(unit, type, weapon, target with { Z = target.Z + 1 }) { ForceFire = forceFire && Options.ForceFire, CtrlPressed = forceFire };
            // ProjectileFlyBState::init looks for the target voxel of a throw too, as a shot does: it marks what stops those lines before the arcs, and the origin it leaves on the action (the left or
            // right one, with oxceEnableOffCentreShooting) is the one the arcs start from.
            if (type == BattleActionType.Throw) ChooseTargetVoxel(arcAction, unit.RequiredPosition, obstacles: obstacles);
            var projectile = new BattleProjectile(this, RequiredRules, arcAction, unit.RequiredPosition, default);
            var arc = projectile.FindArc(obstacles, out _, out _, out _, out var forced);
            lineOfFire = forced || arc != BattleVoxelType.OutOfBounds;
        }
        else
        {
            var choice = ChooseTargetVoxel(action, unit.RequiredPosition, obstacles: obstacles);
            lineOfFire = choice.HasLineOfFire;
            if (choice.Voxel is { } voxel)
            {
                // The shot's first check, on the first shot of a burst: the straight line must end on the target tile.
                action.AutoShotCounter = 1;
                lineOfFire = !new BattleProjectile(this, RequiredRules, action, unit.RequiredPosition, voxel).LineOfFireBlocked(choice.OriginVoxel);
            }
        }

        // ProjectileFlyBState::init stops on the cost and on the ammunition before it looks for a line.
        var reachesLine = canPay && !outOfRange && (ActionIndex(type) is not { } shot || AmmoForActionWithMessage(weapon, shot, out _, out _) is not null);
        return new BattleAimView(unit.Id, weapon.Id, kind, target, usable.Usable, usable.Usable ? "" : usable.Message, cost.Time, canPay, ShortfallMessage(shortfall),
            !outOfRange, lineOfFire, numbers.Accuracy, numbers.HitChance)
        {
            Obstacles = lineOfFire || !reachesLine || obstacles is null ? [] : ObstaclesKnownTo(unit.Faction, obstacles),
        };
    }

    /// <summary>
    /// The obstacles of a line of fire as <c>Map::drawTerrain</c> pulses them, each once, in the order they were met: a part the side knows, or the unit that stands on the tile if the side is shown
    /// it (a unit that only reaches up into the tile is drawn with its own, which was not marked). A line that ended in nothing or outside the map marks nothing that is drawn.
    /// </summary>
    private BattleObstacleView[] ObstaclesKnownTo(BattleFaction side, IEnumerable<BattleObstacle> obstacles)
    {
        var views = new List<BattleObstacleView>();
        foreach (var (tile, type) in obstacles.Distinct())
        {
            if (type is BattleVoxelType.Empty or BattleVoxelType.OutOfBounds) continue;
            if (type != BattleVoxelType.Unit)
            {
                if (Field.Knows(side, tile, (BattleTilePart)(int)type)) views.Add(new BattleObstacleView(Map.PositionOf(tile), (BattleTilePart)(int)type));
            }
            else if (UnitOnTile(tile) is { } unit && IsShownTo(side, unit)) views.Add(new BattleObstacleView(Map.PositionOf(tile), null, unit.Id));
        }
        return views.Count == 0 ? [] : [.. views]; // (an empty view equals another: both hold the one empty array)
    }
}
