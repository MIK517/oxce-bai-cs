using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The classic AI's working state of one unit (<c>AIModule</c>'s unsaved fields): the five moves it has set up (<c>_escapeAction</c>, <c>_ambushAction</c>,
/// <c>_attackAction</c>, <c>_patrolAction</c> and <c>_psiAction</c>; each starts as a <c>BattleAction</c> with no type), the time units of the escape and the ambush that
/// <c>reset</c> clears every turn, and what the last think found. The fields a think reads before it sets them hold the previous think's, as the reference's do.
/// </summary>
internal sealed class ClassicAiMemory(BattleUnit unit)
{
    /// <summary>AIMode: <c>AI_PATROL</c>, <c>AI_AMBUSH</c>, <c>AI_COMBAT</c> and <c>AI_ESCAPE</c> are the values of <see cref="BattleAiState.Mode"/>.</summary>
    public const int Patrol = 0, Ambush = 1, Combat = 2, Escape = 3;

    public BattleAiAction EscapeAction { get; } = new(unit, 0);
    public BattleAiAction AmbushAction { get; } = new(unit, 0);
    public BattleAiAction AttackAction { get; } = new(unit, 0);
    public BattleAiAction PatrolAction { get; } = new(unit, 0);

    /// <summary><c>_psiAction</c>, which S20's <c>psiAction</c> fills; until then it has no type.</summary>
    public BattleAiAction PsiAction { get; } = new(unit, 0);

    /// <summary>Scratch the moves reuse: the shuffled 11x11 search (<c>getTileSearch</c> copied) and a copied path.</summary>
    internal int[] TileSearchOrder { get; } = new int[121];

    internal List<int> PathBuffer { get; } = [];

    /// <summary>Scratch of the attacks (S19): the costs of the firing modes, the throw and the melee, the grenade's own action and the sniper's targets with the attack each would use.</summary>
    internal BattleActionCost CostAuto { get; } = new(unit);

    internal BattleActionCost CostSnap { get; } = new(unit);
    internal BattleActionCost CostAimed { get; } = new(unit);
    internal BattleActionCost CostThrow { get; } = new(unit);
    internal BattleActionCost CostMelee { get; } = new(unit);
    internal BattleActionCost CostLaunch { get; } = new(unit);

    /// <summary>Scratch of <c>psiAction</c> (S20): the costs of the amp's use, panic and mind control.</summary>
    internal BattleActionCost[] PsiCosts { get; } = [new(unit), new(unit), new(unit)];
    internal BattleAiAction GrenadeAttack { get; } = new(unit, 0);
    internal List<BattleUnit> SniperTargets { get; } = [];
    internal List<BattleActionType> SniperTypes { get; } = [];

    public int EscapeTimeUnits { get; set; }
    public int AmbushTimeUnits { get; set; }
    public bool DidPsi { get; set; }
    public bool FoundBaseModuleToDestroy { get; set; }

    public int KnownEnemies { get; set; }
    public int VisibleEnemies { get; set; }
    public int SpottingEnemies { get; set; }

    /// <summary><c>_closestDist</c>: the distance of the nearest visible target that <c>selectNearestTarget</c> kept (100 for none).</summary>
    public int ClosestDistance { get; set; } = 100;

    /// <summary><c>_aggroTarget</c>.</summary>
    public BattleUnit? AggroTarget { get; set; }

    public bool Melee { get; set; }
    public bool Rifle { get; set; }
    public bool Blaster { get; set; }
    public bool Grenade { get; set; }
    public bool RanOutOfTimeUnits { get; set; }

    /// <summary><c>_reachable</c> and <c>_reachableWithAttack</c>: the tiles the unit can reach (with the attack's cost kept back), cheapest first.</summary>
    public IReadOnlyList<int> Reachable { get; set; } = [];

    public IReadOnlyList<int> ReachableWithAttack { get; set; } = [];

    /// <summary><c>_attackAction.diff</c>: the campaign's difficulty coefficient.</summary>
    public int Difficulty { get; set; }

    /// <summary>The pathfinder of the think in progress (the melee point search and the moves share it).</summary>
    public BattlePathfinder? Pathfinder { get; set; }

    /// <summary>
    /// The brutal think's fields (S22): <c>_allPathFindingNodes</c> (every tile of the map the unit can walk to, cheapest first, a snapshot of the think's search; the reference's are live pointers into the pathfinder's nodes, which a later search with no alternate start resets, so the snapshot is exact for S22's readers only),
    /// the time units and energy to the nearest tile that breaks the enemies' line of sight (<c>-1</c> for none), <c>_allowedToCheckAttack</c> and <c>_positionAtStartOfTurn</c>. The module's
    /// <c>_tuWhenChecking</c>, which depends on when the module was made, is <see cref="BattleAiState.TimeUnitsWhenChecking"/>.
    /// </summary>
    internal IReadOnlyList<BattleReachableNode> AllPathFindingNodes { get; set; } = [];

    internal int TimeUnitsToBreakLineOfSight { get; set; } = -1;
    internal int EnergyToBreakLineOfSight { get; set; } = -1;
    internal bool AllowedToCheckAttack { get; set; }
    internal BattlePosition PositionAtStartOfTurn { get; set; }

    /// <summary><c>AIModule::reset</c>: the escape and the ambush are set up again.</summary>
    public void Reset() => (EscapeTimeUnits, AmbushTimeUnits) = (0, 0);
}

/// <summary>
/// The moves the classic AI sets up for its decision (S18): <c>setupEscape</c>, <c>setupAmbush</c>, <c>setupAttack</c>, <c>setupPatrol</c> and <c>findFirePoint</c>. Each reads
/// and fills the unit's <see cref="ClassicAiMemory"/> (its escape, ambush, attack and patrol actions and their time units).
/// </summary>
internal interface IClassicAiMoves
{
    void SetupEscape(BattleState battle, BattleUnit unit, ClassicAiMemory memory);

    void SetupAmbush(BattleState battle, BattleUnit unit, ClassicAiMemory memory);

    void SetupAttack(BattleState battle, BattleUnit unit, ClassicAiMemory memory);

    void SetupPatrol(BattleState battle, BattleUnit unit, ClassicAiMemory memory);

    /// <summary><c>findFirePoint</c>: true when a position was found (it fills the attack action).</summary>
    bool FindFirePoint(BattleState battle, BattleUnit unit, ClassicAiMemory memory);
}

/// <summary>
/// The classic AI as a decider (Phase 7 branch 6 S17): <c>AIModule::think</c> for the units that are not brutal. The brutal AI (S21) refuses; the Leeroy path is S20's; the moves
/// come from <see cref="IClassicAiMoves"/> (S18 on). A running game thinks with it for every unit that is not brutal.
/// </summary>
internal sealed class ClassicAiDecider(IClassicAiMoves moves) : IBattleAiDecider
{
    public void Think(BattleState battle, BattleAiAction action) => battle.ClassicThink(action.Actor, action, moves);
}

internal sealed partial class BattleState
{
    private const int AiIgnored = 0;

    private static int Scale(int value, double factor) => (int)(value * factor);

    /// <summary>
    /// <c>BattleUnit::isLeeroyJenkins</c>: the unit rule's, or for a soldier the geoscape soldier's flag (true by default, as <c>Soldier::_isLeeroyJenkins</c>; true too for a
    /// soldier the link does not know), until a player sets the unit's; any hostile unit when the options' <c>brutalAI</c> or <c>brutalCivilians</c> is 2.
    /// </summary>
    private bool IsLeeroyJenkins(BattleUnit unit) =>
        (unit.LeeroyJenkins ?? (unit.SoldierId is { } soldierId ? CampaignLink?.SoldierOf(soldierId)?.Personal.IsLeeroyJenkins ?? true : unit.UnitRule is { IsLeeroyJenkins: true })) ||
        unit.Faction == BattleFaction.Hostile && Options.Pathing.HostileLeeroyJenkins;

    /// <summary>
    /// <c>AIModule::validTarget</c>: a unit that is not out, stands on no dangerous tile (when assessing danger), is not one the AI ignores (the player's side is never ignored) and weighs
    /// more than nothing (with civilians) or than the mod's threat threshold.
    /// </summary>
    internal bool ValidAiTarget(BattleUnit unit, BattleUnit target, bool assessDanger, bool includeCivilians)
    {
        if (target.IsOut || assessDanger && target.Position is { } position && Map.Dangerous(Map.TileIndex(position)) ||
            target.Faction != BattleFaction.Player && IgnoredByAi(target))
            return false;
        return TargetAttackWeight(unit, target) > (includeCivilians ? AiIgnored : RequiredRules.Campaign.Combat.AiTargetWeightThreatThreshold);
    }

    /// <summary><c>AIModule::visibleToAnyFriend</c>: a player's unit sees what its side sees; another side's unit what its faction saw this turn.</summary>
    internal bool VisibleToAnyFriend(BattleUnit unit, BattleUnit target) =>
        unit.Faction == BattleFaction.Player ? target.IsVisibleToPlayer(RequiredRules) : target.TurnsSinceSeenBy[(int)unit.Faction] == 0;

    /// <summary><c>AIModule::countKnownTargets</c>: the hostile side's count of valid targets (danger assessed, civilians included); 0 for another side.</summary>
    internal int CountKnownTargets(BattleUnit unit)
    {
        if (unit.Faction != BattleFaction.Hostile) return 0;
        var known = 0;
        foreach (var other in _units)
            if (ValidAiTarget(unit, other, true, true)) known++;
        return known;
    }

    /// <summary>
    /// <c>AIModule::getSpottingUnits</c>: how many opposing units within 20 tiles (valid threats, no civilians) can aim at the position from their eyes; for a position the unit
    /// does not occupy, as if it stood there.
    /// </summary>
    internal int AiSpottingUnits(BattleUnit unit, BattlePosition position)
    {
        var checking = position != unit.RequiredPosition;
        var tile = Map.TileIndex(position);
        var sight = Sight();
        var tally = 0;
        foreach (var other in _units)
        {
            if (!ValidAiTarget(unit, other, false, false)) continue;
            if (Distance2d(position, other.RequiredPosition) > 20) continue;
            var origin = sight.SightOriginVoxel(other);
            origin = origin with { Z = origin.Z - 2 };
            if (sight.CanTargetUnit(origin, tile, out _, other, checking ? unit : null)) tally++;
        }
        return tally;
    }

    /// <summary>
    /// <c>AIModule::selectNearestTarget</c>: the nearest valid visible target (civilians included) that the unit can shoot at (a firearm user) or reach to strike (a melee user), kept
    /// as the aggro target; the number of valid visible targets, 0 when none can be attacked.
    /// </summary>
    internal int SelectNearestTarget(BattleUnit unit, ClassicAiMemory memory)
    {
        var tally = 0;
        memory.ClosestDistance = 100;
        memory.AggroTarget = null;
        var sight = Sight();
        foreach (var other in _units)
        {
            if (!ValidAiTarget(unit, other, true, true) || other.Position is not { } position || !sight.Visible(unit, Map.TileIndex(position))) continue;
            tally++;
            var distance = Distance2d(unit.RequiredPosition, other.RequiredPosition);
            if (distance >= memory.ClosestDistance) continue;
            bool valid;
            if (memory.Rifle || !memory.Melee)
            {
                // The reference measures the origin with an action of no type and the attack action's weapon (the realistic accuracy's origin is the classic one for an arcing weapon).
                valid = sight.CanTargetUnit(sight.OriginVoxel(unit, BattleActionType.None, other.RequiredPosition, arcing: memory.AttackAction.Weapon is { } weapon && ArcingShot(weapon, BattleActionType.None)), Map.TileIndex(position), out _, unit);
            }
            else if (SelectPointNearTarget(unit, memory, other, unit.TimeUnits))
            {
                var direction = BattleGeometry.DirectionTo(memory.AttackAction.Target, other.RequiredPosition);
                valid = ValidMeleeRange(memory.AttackAction.Target, direction, unit, other, out _);
            }
            else valid = false;
            if (valid)
            {
                memory.ClosestDistance = distance;
                memory.AggroTarget = other;
            }
        }
        return memory.AggroTarget is not null ? tally : 0;
    }

    /// <summary><c>AIModule::selectClosestKnownEnemy</c>: the nearest valid target (danger assessed, no civilians) becomes the aggro target.</summary>
    internal bool SelectClosestKnownEnemy(BattleUnit unit, ClassicAiMemory memory)
    {
        memory.AggroTarget = null;
        var minimum = 255;
        foreach (var other in _units)
        {
            if (!ValidAiTarget(unit, other, true, false)) continue;
            var distance = Distance2d(other.RequiredPosition, unit.RequiredPosition);
            if (distance < minimum)
            {
                minimum = distance;
                memory.AggroTarget = other;
            }
        }
        return memory.AggroTarget is not null;
    }

    /// <summary><c>AIModule::selectRandomTarget</c>: of the valid targets (civilians included) the one with the best draw of 0 to 20 less its distance.</summary>
    internal bool SelectRandomTarget(BattleUnit unit, ClassicAiMemory memory)
    {
        var farthest = -100;
        memory.AggroTarget = null;
        foreach (var other in _units)
        {
            if (!ValidAiTarget(unit, other, true, true)) continue;
            var score = Random.NextInclusive(0, 20) - Distance2d(unit.RequiredPosition, other.RequiredPosition);
            if (score > farthest)
            {
                farthest = score;
                memory.AggroTarget = other;
            }
        }
        return memory.AggroTarget is not null;
    }

    /// <summary>
    /// <c>AIModule::selectPointNearTarget</c>: of the reachable tiles around the target (a level above and below too) from which the unit could strike it and fit, that are not dangerous and
    /// are within <paramref name="maxTimeUnits"/> of path, the one with the shortest path, less what the target's melee dodge would let it strike from behind (the difficulty's weight of the
    /// arc between the approach and the target's facing); it becomes the attack action's target.
    /// </summary>
    internal bool SelectPointNearTarget(BattleUnit unit, ClassicAiMemory memory, BattleUnit target, int maxTimeUnits)
    {
        var size = unit.ArmorSize;
        var sizeTarget = target.ArmorSize;
        var targetDirection = target.Direction;
        var dodgeChanceDiff = MeleeDodge(target) * ArmorOf(target).MeleeDodgeBackPenalty * memory.Difficulty / 160.0f;
        var found = false;
        var distance = 1000;
        var targetPosition = target.RequiredPosition;
        var pathfinder = memory.Pathfinder ??= AiPathfinder;
        for (var z = -1; z <= 1; z++)
        {
            for (var x = -size; x <= sizeTarget; x++)
            {
                for (var y = -size; y <= sizeTarget; y++)
                {
                    if (x == 0 && y == 0) continue;
                    var check = new BattlePosition(targetPosition.X + x, targetPosition.Y + y, targetPosition.Z + z);
                    if (!Contains(check)) continue;
                    var tile = Map.TileIndex(check);
                    if (!ListContains(memory.Reachable, tile)) continue;
                    var direction = BattleGeometry.DirectionTo(check, targetPosition);
                    var valid = ValidMeleeRange(check, direction, unit, target, out _);
                    var fits = BattlePlacement.TryPosition(Map, unit, check) is not null;
                    if (!valid || !fits || Map.Dangerous(tile)) continue;
                    pathfinder.Plan(unit, check, BattleActionMove.Normal, maxTimeUnits);
                    // For 100% dodge on the 4th difficulty this lets aliens move 10 squares around to attack from behind.
                    var current = (int)(pathfinder.PathLength - dodgeChanceDiff * ArcDirection(direction - 4, targetDirection));
                    if (pathfinder.StartDirection != -1 && current < distance)
                    {
                        memory.AttackAction.Target = check;
                        found = true;
                        distance = current;
                    }
                    pathfinder.AbortPath();
                }
            }
        }
        return found;
    }

    private static bool ListContains(IReadOnlyList<int> tiles, int tile)
    {
        for (var i = 0; i < tiles.Count; i++)
            if (tiles[i] == tile) return true;
        return false;
    }

    /// <summary>
    /// <c>AIModule::think</c> for a unit that is not brutal: the counts of enemies known, visible and spotting it, the weapon it can use, the moves set up (escape when spotted, ambush when it
    /// knows of enemies and is no melee unit, attack, patrol), whether to evaluate the mode again, and the action of the mode it is in. A unit that charges (<c>dont_think</c>) is thought for by the Leeroy path; a charge on a
    /// target that is out is cleared after the counts and before the moves.
    /// </summary>
    internal void ClassicThink(BattleUnit unit, BattleAiAction action, IClassicAiMoves moves)
    {
        if (UsesBrutalAi(unit)) throw new InvalidOperationException($"Unit {unit.Id} uses the brutal AI; the classic decision does not think for it.");
        var (ai, memory) = BeginThink(unit, action);

        // Brutal gets priority over Leeroy (the brutal unit was refused above).
        if (IsLeeroyJenkins(unit))
        {
            DontThink(unit, action, ai, memory, moves);
            return;
        }

        ReadThinkWeapon(unit, action, memory, false);

        if (memory.SpottingEnemies != 0 && memory.EscapeTimeUnits == 0) moves.SetupEscape(this, unit, memory);
        if (memory.KnownEnemies != 0 && !memory.Melee && memory.AmbushTimeUnits == 0) moves.SetupAmbush(this, unit, memory);
        moves.SetupAttack(this, unit, memory);
        moves.SetupPatrol(this, unit, memory);
        ClassicThinkAction(unit, action, ai, memory, moves);
    }

    /// <summary>
    /// The start of <c>AIModule::think</c> that the classic and the brutal AI share: the action is a rethink with the main hand weapon, the module's counts of the enemies known, visible and
    /// spotting the unit, the weapon kinds it may use, the tiles it can reach (<c>_reachable</c>), and a charge on a target that is out cleared. Returns the unit's AI state and its memory.
    /// </summary>
    private (BattleAiState Ai, ClassicAiMemory Memory) BeginThink(BattleUnit unit, BattleAiAction action)
    {
        var ai = unit.Ai ??= new BattleAiState(unit.OriginalFaction, unit.TimeUnits);
        var memory = ai.Classic ??= new ClassicAiMemory(unit);
        action.Type = BattleActionType.Rethink;
        action.Weapon = MainHandWeapon(unit, false);
        memory.Difficulty = RequiredRules.Campaign.Interception.DifficultyCoefficient(CampaignLink?.Difficulty ?? 0);
        memory.AttackAction.Weapon = action.Weapon;
        memory.AttackAction.Number = action.Number;
        memory.AttackAction.Run = false;
        memory.EscapeAction.Number = action.Number;
        memory.Pathfinder = AiPathfinder;
        memory.KnownEnemies = CountKnownTargets(unit);
        memory.VisibleEnemies = SelectNearestTarget(unit, memory);
        memory.SpottingEnemies = AiSpottingUnits(unit, unit.RequiredPosition);
        memory.Melee = UtilityWeapon(unit, RuntimeBattleItem.MeleeBattleType) is not null;
        memory.Rifle = false;
        memory.Blaster = false;
        memory.Reachable = memory.Pathfinder.FindReachable(unit, new BattleActionCost(unit), out var ranOut);
        memory.RanOutOfTimeUnits = ranOut;
        ai.WasHitBy.Clear();
        memory.FoundBaseModuleToDestroy = false;
        if (unit.Charging is { IsOut: true }) unit.Charging = null;
        return (ai, memory);
    }

    /// <summary>
    /// The weapon part of <c>AIModule::think</c> (after the Leeroy branch): the main hand weapon, when the unit can use it here, says whether the unit has a rifle, a blaster or a melee
    /// weapon (and, for the classic AI, which tiles it reaches with the attack's cost kept back), or is dropped from the action; the unit holds a grenade or not.
    /// </summary>
    private void ReadThinkWeapon(BattleUnit unit, BattleAiAction action, ClassicAiMemory memory, bool brutal)
    {
        if (action.Weapon is { } weapon)
        {
            if (CanUseWeapon(ResearchGate, weapon, unit, false, BattleActionType.None).Usable)
            {
                if (weapon.Rule.BattleType == RuntimeBattleItem.FirearmBattleType)
                {
                    var blaster = CurrentWaypoints(weapon) != 0;
                    (memory.Blaster, memory.Rifle) = (blaster, !blaster);
                    if (!brutal)
                        memory.ReachableWithAttack = memory.Pathfinder!.FindReachable(unit,
                            BattleActionCost.For(RequiredRules, blaster ? BattleActionType.AimedShot : BattleActionType.SnapShot, unit, weapon), out _);
                }
                else if (weapon.Rule.BattleType == RuntimeBattleItem.MeleeBattleType)
                {
                    memory.Melee = true;
                    if (!brutal)
                        memory.ReachableWithAttack = memory.Pathfinder!.FindReachable(unit, BattleActionCost.For(RequiredRules, BattleActionType.Hit, unit, weapon), out _);
                }
            }
            else action.Weapon = null;
        }
        memory.Grenade = GrenadeFromBelt(unit) is not null;
    }

    /// <summary>The rest of <c>AIModule::think</c> after the moves are set up: the psi attack, whether to evaluate the mode again, and the action of the mode the unit is in.</summary>
    private void ClassicThinkAction(BattleUnit unit, BattleAiAction action, BattleAiState ai, ClassicAiMemory memory, IClassicAiMoves moves)
    {
        var psi = memory.PsiAction;
        if (psi.Type != BattleActionType.None && !memory.DidPsi && Turn >= psi.Weapon!.BattleRule.Combat.AiUseDelay)
        {
            memory.DidPsi = true;
            action.Type = psi.Type;
            action.Target = psi.Target;
            action.Number--;
            action.Weapon = psi.Weapon;
            return;
        }
        memory.DidPsi = false;

        var evaluate = false;
        switch (ai.Mode)
        {
            case ClassicAiMemory.Patrol:
                evaluate = memory.SpottingEnemies != 0 || memory.VisibleEnemies != 0 || memory.KnownEnemies != 0 || RandomPercent(10);
                break;
            case ClassicAiMemory.Ambush:
                evaluate = !memory.Rifle || memory.AmbushTimeUnits == 0 || memory.VisibleEnemies != 0;
                break;
            case ClassicAiMemory.Combat:
                evaluate = memory.AttackAction.Type == BattleActionType.Rethink;
                break;
            case ClassicAiMemory.Escape:
                evaluate = memory.SpottingEnemies == 0 || memory.KnownEnemies == 0;
                break;
        }
        if (ai.WeaponPickedUp)
        {
            evaluate = true;
            ai.WeaponPickedUp = false;
        }
        else if (memory.SpottingEnemies > 2 || unit.Health < 2 * unit.Stats.Health / 3) evaluate = true;
        if (IsCheating && ai.Mode != ClassicAiMemory.Combat) evaluate = true;
        if (evaluate) EvaluateAiMode(unit, ai, memory, moves);

        ai.Reserve = BattleActionType.None;
        switch (ai.Mode)
        {
            case ClassicAiMemory.Escape:
                unit.Charging = null;
                action.Type = memory.EscapeAction.Type;
                action.Target = memory.EscapeAction.Target;
                // End this unit's turn, ignore new targets, and spin 180 at the end of the route.
                action.FinalAction = true;
                action.Desperate = true;
                // If the armor allows running, run away from there.
                action.Run = memory.EscapeAction.Run;
                unit.IsHiding = true;
                break;
            case ClassicAiMemory.Patrol:
                unit.Charging = null;
                if (action.Weapon is { } held && held.Rule.BattleType == RuntimeBattleItem.FirearmBattleType)
                {
                    switch (unit.Aggression)
                    {
                        case 0:
                            ai.Reserve = BattleActionType.AimedShot;
                            break;
                        case 1:
                            ai.Reserve = BattleActionType.AutoShot;
                            break;
                        case 2:
                            ai.Reserve = BattleActionType.SnapShot;
                            break;
                    }
                }
                action.Type = memory.PatrolAction.Type;
                action.Target = memory.PatrolAction.Target;
                break;
            case ClassicAiMemory.Combat:
                var attack = memory.AttackAction;
                action.Type = attack.Type;
                action.Target = attack.Target;
                // This may have changed to a grenade.
                action.Weapon = attack.Weapon;
                if (action.Weapon is { } thrown && action.Type == BattleActionType.Throw &&
                    thrown.Rule.BattleType is RuntimeBattleItem.GrenadeBattleType or RuntimeBattleItem.ProximityGrenadeBattleType)
                {
                    unit.SpendCost(BattleActionCost.For(RequiredRules, BattleActionType.Prime, unit, thrown));
                    unit.SpendTimeUnits(4);
                }
                // If this is a firepoint action, set our facing.
                action.FinalFacing = attack.FinalFacing;
                if (action.Type == BattleActionType.Walk && memory.Rifle && ArmorOf(unit).AllowsMoving &&
                    // So long as we can take a shot afterwards: a find fire point action does not count in the AI's counter.
                    BattleActionCost.For(RequiredRules, BattleActionType.SnapShot, unit, action.Weapon).HaveTimeUnits())
                    action.Number--;
                else if (action.Type == BattleActionType.Launch)
                {
                    action.Waypoints.Clear();
                    action.Waypoints.AddRange(attack.Waypoints);
                }
                else if (action.Type is BattleActionType.AimedShot or BattleActionType.AutoShot) action.Kneel = RuntimeBattleArmor.Allows(ArmorOf(unit).AllowsKneeling, false);
                break;
            case ClassicAiMemory.Ambush:
                unit.Charging = null;
                action.Type = memory.AmbushAction.Type;
                action.Target = memory.AmbushAction.Target;
                // Face where we think our target will appear and end this unit's turn.
                action.FinalFacing = memory.AmbushAction.FinalFacing;
                action.FinalAction = true;
                action.Kneel = RuntimeBattleArmor.Allows(ArmorOf(unit).AllowsKneeling, false);
                break;
        }

        if (action.Type == BattleActionType.Walk)
        {
            // If we're moving, we'll have to re-evaluate our escape and ambush position.
            if (action.Target != unit.RequiredPosition) memory.Reset();
            else action.Type = BattleActionType.None;
        }
    }

    /// <summary>
    /// <c>AIModule::evaluateAIMode</c>: the odds of escape, ambush, combat and patrol from what the unit knows, its health, its aggression, its spotters and the enemies it sees, one draw among
    /// them, and the fallback of a mode that cannot be carried out (combat to patrol, patrol to ambush, ambush to escape).
    /// </summary>
    internal void EvaluateAiMode(BattleUnit unit, BattleAiState ai, ClassicAiMemory memory, IClassicAiMoves moves)
    {
        // A unit that charges keeps at it until the attack has nothing to do.
        if (unit.Charging is not null && memory.AttackAction.Type != BattleActionType.Rethink)
        {
            ai.Mode = ClassicAiMemory.Combat;
            return;
        }
        var stats = unit.Stats;
        var escapeOdds = memory.Melee ? 12 : 15;
        // Don't try to run away as often with 50% or more time units remaining, or when charging.
        if (unit.Faction == BattleFaction.Hostile && (unit.TimeUnits > stats.TimeUnits / 2 || unit.Charging is not null)) escapeOdds = 5;
        var ambushOdds = 12;
        var combatOdds = 20;
        // We're less likely to patrol if we see enemies.
        var patrolOdds = memory.VisibleEnemies != 0 ? 15 : 30;

        // The enemy sees us: take retreat into consideration, and forget about patrolling for now.
        if (memory.SpottingEnemies != 0)
        {
            patrolOdds = 0;
            if (memory.EscapeTimeUnits == 0) moves.SetupEscape(this, unit, memory);
        }

        // Melee and blaster units shouldn't consider ambush.
        if (!memory.Rifle || memory.AmbushTimeUnits == 0)
        {
            ambushOdds = 0;
            if (memory.Melee) combatOdds = Scale(combatOdds, 1.3);
        }

        // If we know there are enemies around...
        if (memory.KnownEnemies != 0)
        {
            if (memory.KnownEnemies == 1) combatOdds = Scale(combatOdds, 1.2);
            if (memory.EscapeTimeUnits == 0)
            {
                if (SelectClosestKnownEnemy(unit, memory)) moves.SetupEscape(this, unit, memory);
                else escapeOdds = 0;
            }
        }
        else if (unit.Faction == BattleFaction.Hostile)
        {
            combatOdds = 0;
            escapeOdds = 0;
        }

        // Take our current mode into consideration.
        switch (ai.Mode)
        {
            case ClassicAiMemory.Patrol:
                patrolOdds = Scale(patrolOdds, 1.1);
                break;
            case ClassicAiMemory.Ambush:
                ambushOdds = Scale(ambushOdds, 1.1);
                break;
            case ClassicAiMemory.Combat:
                combatOdds = Scale(combatOdds, 1.1);
                break;
            case ClassicAiMemory.Escape:
                escapeOdds = Scale(escapeOdds, 1.1);
                break;
        }

        // Take our overall health into consideration.
        if (unit.Health < stats.Health / 3)
        {
            escapeOdds = Scale(escapeOdds, 1.7);
            combatOdds = Scale(combatOdds, 0.6);
            ambushOdds = Scale(ambushOdds, 0.75);
        }
        else if (unit.Health < 2 * (stats.Health / 3))
        {
            escapeOdds = Scale(escapeOdds, 1.4);
            combatOdds = Scale(combatOdds, 0.8);
            ambushOdds = Scale(ambushOdds, 0.8);
        }
        else if (unit.Health < stats.Health) escapeOdds = Scale(escapeOdds, 1.1);

        // Take our aggression into consideration.
        switch (unit.Aggression)
        {
            case 0:
                escapeOdds = Scale(escapeOdds, 1.4);
                combatOdds = Scale(combatOdds, 0.7);
                break;
            case 1:
                ambushOdds = Scale(ambushOdds, 1.1);
                break;
            case 2:
                combatOdds = Scale(combatOdds, 1.4);
                escapeOdds = Scale(escapeOdds, 0.7);
                break;
            default:
                combatOdds = Scale(combatOdds, Math.Clamp(1.2 + unit.Aggression / 10.0, 0.1, 2.0));
                escapeOdds = Scale(escapeOdds, Math.Clamp(0.9 - unit.Aggression / 10.0, 0.1, 2.0));
                break;
        }

        if (ai.Mode == ClassicAiMemory.Combat) ambushOdds = Scale(ambushOdds, 1.5);

        // Factor in the spotters.
        if (memory.SpottingEnemies != 0)
        {
            escapeOdds = 10 * escapeOdds * (memory.SpottingEnemies + 10) / 100;
            combatOdds = 5 * combatOdds * (memory.SpottingEnemies + 20) / 100;
        }
        else escapeOdds /= 2;

        // Factor in visible enemies.
        if (memory.VisibleEnemies != 0)
        {
            combatOdds = 10 * combatOdds * (memory.VisibleEnemies + 10) / 100;
            if (memory.ClosestDistance < 5) ambushOdds = 0;
        }
        // Make sure we have an ambush lined up, or don't even consider it.
        ambushOdds = memory.AmbushTimeUnits != 0 ? Scale(ambushOdds, 1.7) : 0;

        // Factor in mission type.
        if (MissionType == BaseDefenseMissionType)
        {
            escapeOdds = Scale(escapeOdds, 0.75);
            ambushOdds = Scale(ambushOdds, 0.6);
        }

        // No weapons, not psychic? Don't pick combat or ambush.
        if (!memory.Melee && !memory.Rifle && !memory.Blaster && !memory.Grenade && stats.PsiSkill == 0)
        {
            combatOdds = 0;
            ambushOdds = 0;
        }
        // Generate a random number to represent our decision.
        var decision = Random.NextInclusive(1, Math.Max(1, patrolOdds + ambushOdds + escapeOdds + combatOdds));
        if (decision > escapeOdds)
        {
            if (decision > escapeOdds + ambushOdds) ai.Mode = decision > escapeOdds + ambushOdds + combatOdds ? ClassicAiMemory.Patrol : ClassicAiMemory.Combat;
            else ai.Mode = ClassicAiMemory.Ambush;
        }
        else ai.Mode = ClassicAiMemory.Escape;

        // If the aliens are cheating, or the unit is charging, enforce combat as a priority.
        if (unit.Faction == BattleFaction.Hostile && IsCheating || unit.Charging is not null) ai.Mode = ClassicAiMemory.Combat;

        // Enforce the validity of our decision, and try fallback behaviour according to priority.
        var attack = memory.AttackAction;
        if (ai.Mode == ClassicAiMemory.Combat)
        {
            var throwingGrenadeOrProxy = attack.Type == BattleActionType.Throw && attack.Weapon is { } thrown &&
                thrown.Rule.BattleType is RuntimeBattleItem.GrenadeBattleType or RuntimeBattleItem.ProximityGrenadeBattleType;
            if (Contains(attack.Target) && (UnitOnTile(Map.TileIndex(attack.Target)) is not null || throwingGrenadeOrProxy))
            {
                if (attack.Type != BattleActionType.Rethink) return;
                if (moves.FindFirePoint(this, unit, memory)) return;
            }
            else if (SelectRandomTarget(unit, memory) && moves.FindFirePoint(this, unit, memory)) return;
            ai.Mode = ClassicAiMemory.Patrol;
        }

        if (ai.Mode == ClassicAiMemory.Patrol)
        {
            if (ai.ToNode >= 0 || memory.FoundBaseModuleToDestroy) return;
            // Base defense mission protocol: the patrol action becomes an attack action when base modules are sighted.
            if (memory.PatrolAction.Type == BattleActionType.SnapShot) return;
            ai.Mode = ClassicAiMemory.Ambush;
        }

        if (ai.Mode == ClassicAiMemory.Ambush)
        {
            if (memory.AmbushTimeUnits != 0) return;
            ai.Mode = ClassicAiMemory.Escape;
        }
    }
}
