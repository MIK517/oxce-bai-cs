using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The movement queries a battlescape client asks (Phase 7 branch 4 S10): the previewed path with its time unit and energy markers
/// (<c>Pathfinding::calculate</c> and <c>Pathfinding::refreshPath</c>) and the reachable tiles (<c>Pathfinding::findReachable</c>). Both read the
/// battle and change nothing, and both answer from what the viewer knows: only for a unit of the viewer's side on turn, and only over discovered tiles.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>
    /// Whether the viewer's faction has discovered the tile's floor (or explored it, for the sides whose discovery the port keeps as
    /// exploration): what <see cref="LevelView"/> shows of a tile's floor.
    /// </summary>
    private bool ViewerKnowsTile(BattleViewer viewer, int tile) =>
        viewer.Faction != BattleFaction.Player && Field.LastExplored(tile, viewer.Faction) > 0 || Map.IsDiscovered(tile, BattleTilePart.Floor, viewer.Faction);

    /// <summary>The viewer's own live unit on the map, on its side's turn, or null.</summary>
    private BattleUnit? ViewersUnitOnTurn(BattleViewer viewer, int unitId)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        if (viewer.Faction != Side) return null;
        // A query is no command: it leaves the command's actor as it was (reaction fire reads it before the saved selection).
        var actor = _commandActor;
        var refused = SelectionUnit(unitId, out var found) is not null;
        _commandActor = actor;
        return refused || found!.Position is null ? null : found;
    }

    /// <summary>
    /// The path <see cref="Walk"/> would calculate to <paramref name="target"/>, marked as <c>refreshPath</c> does: the time units and energy the
    /// unit would have left after each step (the kneel's standing up and, for an armor that turns before its first step, that turn paid first), and
    /// whether the step stays clear of the reserve (checked with an auto shot reserve when none is set, as the reference does for the preview).
    /// </summary>
    internal BattlePathView? PathView(BattleViewer viewer, int unitId, BattlePosition target, BattleMoveType move)
    {
        if (ViewersUnitOnTurn(viewer, unitId) is not { } unit || !Contains(target)) return null;
        // What the steps cost follows from the tiles, all that the unit stands on: from the first that the viewer has not discovered only the direction is told, which the walk shows too.
        return PathPreview(unit, target, move, position =>
        {
            for (var x = 0; x < unit.ArmorSize; x++)
                for (var y = 0; y < unit.ArmorSize; y++)
                    if (position with { X = position.X + x, Y = position.Y + y } is var at && (!Contains(at) || !ViewerKnowsTile(viewer, Map.TileIndex(at)))) return false;
            return true;
        });
    }

    /// <summary>
    /// The path preview of <see cref="PathView"/>: what <c>calculate</c> and <c>refreshPath</c> give the unit, up to the first place that is not <paramref name="known"/> to the viewer; without it
    /// the whole path (the reference oracle compares it, S19b).
    /// </summary>
    internal BattlePathView PathPreview(BattleUnit unit, BattlePosition target, BattleMoveType asked, Func<BattlePosition, bool>? known = null)
    {
        var refusal = ResolveMove(unit, target, asked, out var move);
        BattlePathView None(string code) => new(unit.Id, target, move, [], 0, 0, code);
        if (refusal is not null) return None(refusal.Code);
        var armor = ArmorOf(unit);

        // refreshPath prices the steps on the pathfinder that calculated them: a one-step strafe (StrafeMove) costs one more.
        var pathfinder = new BattlePathfinder(this, RequiredRules);
        var path = pathfinder.Calculate(unit, target, (BattleActionMove)move);
        if (path.Count == 0) return None(BattleMovementReasons.WalkNoPath.Code);

        var timeUnits = unit.TimeUnits;
        var energy = unit.Energy;
        var total = 0;
        if (unit.Kneeled)
        {
            timeUnits -= BattleUnit.KneelUpCost;
            total = BattleUnit.KneelUpCost;
        }
        if (armor.TurnBeforeFirstStep && path[0] != unit.Direction)
        {
            var turn = Math.Abs(unit.Direction - path[0]);
            if (turn > 4) turn = 8 - turn;
            turn *= unit.TurnCost(RequiredRules);
            timeUnits -= turn;
            total += turn;
        }
        // The preview checks the reserve as if an auto shot were reserved when nothing is.
        int? reserved = TimeUnitsReserved == (int)BattleActionType.None ? (int)BattleActionType.AutoShot : null;
        var steps = new List<BattlePathStepView>(path.Count);
        int? goesOn = null;
        var position = unit.RequiredPosition;
        foreach (var direction in path)
        {
            var step = pathfinder.GetTuCost(position, direction, unit, (BattleActionMove)move);
            position = step.Position;
            if (known?.Invoke(position) == false)
            {
                goesOn = direction;
                break;
            }
            energy -= step.Cost.Energy;
            timeUnits -= step.Cost.Time;
            total += step.Cost.Time;
            var check = CheckReservedTimeUnits(unit, total, unit.Energy - energy, true, reserved);
            var marker = timeUnits >= 0 && energy >= 0 ? check.Allowed ? BattlePathMarker.Affordable : BattlePathMarker.ReservedTimeUnits : BattlePathMarker.Unaffordable;
            // refreshPath's test of a unit that fell: a step that costs nothing, but for one that flies (Pathfinding::getMovementType: who sneaks does not).
            var falls = step.Cost.Time == 0 && (move == BattleMoveType.Sneak || unit.MovementType != MovementTypeFly);
            steps.Add(new BattlePathStepView(position, direction, Math.Max(0, timeUnits), Math.Max(0, energy), marker) { Falls = falls });
        }
        return new BattlePathView(unit.Id, target, move, steps, total, unit.Energy - energy, "") { GoesOn = goesOn };
    }

    /// <summary>The tiles the unit can reach (<see cref="BattlePathfinder.FindReachable"/>, no action's cost kept back) that the viewer has discovered.</summary>
    internal BattleReachableView? ReachableView(BattleViewer viewer, int unitId)
    {
        if (ViewersUnitOnTurn(viewer, unitId) is not { } unit || ReachableOf(unit) is not { } reachable) return null;
        return new BattleReachableView(unit.Id, [.. reachable.Nodes.Where(node => ViewerKnowsTile(viewer, Map.TileIndex(node.Position))).Select(static node => node.Position)]);
    }

    /// <summary>The nodes <see cref="ReachableView"/> lists before the viewer's knowledge is applied, or null for an armor that does not move (the reference oracle compares them with their costs, S19b).</summary>
    internal BattleReachability? ReachableOf(BattleUnit unit) =>
        ArmorOf(unit).AllowsMoving ? new BattlePathfinder(this, RequiredRules).FindReachableNodes(unit, new BattleActionCost(unit)) : null;

    /// <summary>Whether the unit up (or down) button is legal (<c>btnUnitUpClick</c>): a level lies there and <c>validateUpDown</c> accepts. An armor that does not move is not looked at: the walk the button starts ends at once, after a kneeled unit has stood up (<see cref="MoveUpDown"/>).</summary>
    private bool UpDownLegal(BattleUnit unit, bool up)
    {
        if (unit.Position is not { } position) return false;
        if (!Contains(position with { Z = position.Z + (up ? 1 : -1) })) return false;
        return new BattlePathfinder(this, RequiredRules).ValidateUpDown(unit, position, up ? BattleUnit.DirectionUp : BattleUnit.DirectionDown);
    }
}
