using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>What <see cref="BattleState.UnitOpensDoor"/> did.</summary>
internal readonly record struct BattleDoorAttempt(BattleDoorResult Result, int DoorsOpened, BattlePosition? Centre, int TimeUnitsSpent, bool Changed, string Warning = "")
{
    /// <summary>Nothing happened.</summary>
    internal static readonly BattleDoorAttempt None = new(BattleDoorResult.None, 0, null, 0, false);
}

/// <summary>
/// A unit opens a door (Phase 7 branch 4 S6): <c>TileEngine::unitOpensDoor</c>, with what the door costs and the reserve. The doors themselves are
/// <see cref="BattleField"/>'s. The reference opens a UFO door over animation frames and the walk waits for it; the port collapses the animation, so a UFO door is open
/// (frame 7) as soon as it starts to open and the reference's result 3 (still opening) never happens.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>
    /// <c>TileEngine::unitOpensDoor(unit, rClick, dir)</c> (<paramref name="direction"/> -1 is the unit's own): looks for the first door part
    /// in front of the unit it could open, from the tile above when it stands on stairs, opens it, pays and updates light and sight through the
    /// doorway. Like the reference, the door is opened before the reserved time units are checked, so a result of
    /// <see cref="BattleDoorResult.ReservedTimeUnits"/> leaves it open and unpaid. Returns no refusal now (S16 retired the one for the hostile
    /// side's reserve). The AI's reactivation after the right click is the AI's turn's (<see cref="AiTurn"/>).
    /// </summary>
    internal CampaignReason? UnitOpensDoor(BattleUnit unit, bool rightClick, int direction, out BattleDoorAttempt attempt)
    {
        ArgumentNullException.ThrowIfNull(unit);
        attempt = BattleDoorAttempt.None;
        var origin = unit.Position!.Value;
        var size = unit.ArmorSize;
        var stairs = Map.TerrainLevel(Map.TileIndex(origin)) < -12 ? 1 : 0;
        var facing = direction == -1 ? unit.Direction : direction;

        // The search: the first part, in the reference's order, that answers anything but -1. Nothing changes until one is found.
        for (var x = 0; x < size; x++)
            for (var y = 0; y < size; y++)
            {
                var unitTile = new BattlePosition(origin.X + x, origin.Y + y, origin.Z + stairs);
                if (Map.TileAt(unitTile.X, unitTile.Y, unitTile.Z) < 0) continue;
                foreach (var (dx, dy, part) in BattleField.DoorChecks(facing, x, y, rightClick))
                {
                    var at = new BattlePosition(unitTile.X + dx, unitTile.Y + dy, unitTile.Z);
                    var tile = Map.TileAt(at.X, at.Y, at.Z);
                    if (tile < 0) continue;
                    var answer = Field.AskDoor(tile, part, unit, CanPayForDoor(tile, part, unit, rightClick));
                    if (answer == BattleDoorAnswer.None) continue;
                    attempt = FinishDoor(unit, tile, at, part, answer, rightClick);
                    return null;
                }
            }
        return null;
    }

    /// <summary>The rest of <c>unitOpensDoor</c> once a part answered: the door opens, the cost is worked out, reserved and paid.</summary>
    private BattleDoorAttempt FinishDoor(BattleUnit unit, int tile, BattlePosition at, BattleTilePart part, BattleDoorAnswer answer, bool rightClick)
    {
        if (answer == BattleDoorAnswer.NotEnoughTimeUnits)
            return new(BattleDoorResult.NotEnoughTimeUnits, 0, null, 0, false, BattleMovementReasons.TimeUnitsKey);
        var movement = unit.MovementType;
        // Result 1 is worked out with the door closed: the reference reads the cost with the door at frame 1, which still costs.
        var cost = answer == BattleDoorAnswer.UfoDoorOpens ? Map.TimeUnitCost(tile, part, movement) : 0;
        var doorsOpened = 0;
        BattlePosition centre = at;
        Field.OpenDoor(tile, part);
        if (answer == BattleDoorAnswer.Opens)
        {
            doorsOpened++;
            if (rightClick)
            {
                // The reference prices the other wall of the tile (a door that has moved to another part leaves this one for its other half).
                var other = part == BattleTilePart.WestWall ? BattleTilePart.NorthWall : BattleTilePart.WestWall;
                cost = Map.TimeUnitCost(tile, other, movement);
            }
        }
        else
        {
            var (adjacent, adjacentCentre) = Field.OpenAdjacentDoors(at, part);
            doorsOpened += adjacent + 1;
            centre = adjacentCentre;
        }

        if (CheckReservedTimeUnits(unit, cost, 0, false) is { Allowed: false } kept)
            return new(BattleDoorResult.ReservedTimeUnits, doorsOpened, centre, 0, true, kept.Key);
        if (!unit.SpendTimeUnits(cost))
            return new(BattleDoorResult.NotEnoughTimeUnits, doorsOpened, centre, 0, true, BattleMovementReasons.TimeUnitsKey);
        Field.CalculateLighting(BattleLightLayer.Fire, centre, doorsOpened, true);
        // Update the field of view through the doorway.
        Sight().CalculateFov(centre, doorsOpened, true, true);
        Field.ResetVisibilityCache();
        unit.UpdateEnemyKnowledge(Map.TileIndex(unit.Position!.Value), door: true);
        return new(answer == BattleDoorAnswer.Opens ? BattleDoorResult.Opened : BattleDoorResult.UfoDoorOpened, doorsOpened, centre, cost, true);
    }

    /// <summary>
    /// Whether the unit can pay for a door part, as <c>Tile::openDoor</c> asks: the part's cost, the action it reserves time units for and the kneel it reserves
    /// (and half the part's cost in energy without the right click).
    /// </summary>
    private bool CanPayForDoor(int tile, BattleTilePart part, BattleUnit unit, bool rightClick)
    {
        if (Map.MapData(tile, part) is not { } data) return true;
        var partCost = BattleMap.MovementCost(data, unit.MovementType);
        var cost = BattleActionCost.For(RequiredRules, (BattleActionType)TimeUnitsReserved, unit, MainHandWeapon(unit, quickest: false));
        partCost += ReservedKneelCost(unit);
        cost.Time += partCost;
        if (!rightClick) cost.Energy += partCost / 2;
        return cost.Time == 0 || cost.HaveTimeUnits();
    }
}
