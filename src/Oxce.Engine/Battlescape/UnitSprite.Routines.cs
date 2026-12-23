using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>The drawing routines. The tables count by the direction that the unit faces, those of a walk by its phase.</summary>
public sealed partial class UnitSprite
{
    private const int ForcedMale = 1;
    private const int ForcedFemale = 2;

    /// <summary>The frames of a walk's directions in a sheet with arms and legs of their own.</summary>
    private const int WalkFrames = 24;

    // Where an item lies: a weapon for two hands that is aimed, in the right hand and in the left one, and a weapon in the left hand.
    private static ReadOnlySpan<sbyte> AimedX => [8, 10, 7, 4, -9, -11, -7, -3];
    private static ReadOnlySpan<sbyte> AimedY => [-6, -3, 0, 2, 0, -4, -7, -9];
    private static ReadOnlySpan<sbyte> AimedLeftX => [0, 6, 6, 12, -4, -5, -5, -13];
    private static ReadOnlySpan<sbyte> AimedLeftY => [-4, -4, -1, 0, 5, 0, 1, 0];
    private static ReadOnlySpan<sbyte> LeftX => [-8, 3, 5, 12, 6, -1, -5, -13];
    private static ReadOnlySpan<sbyte> LeftY => [1, -4, -2, 0, 3, 3, 5, 0];

    // A muton's: a rifle, a pistol, a weapon in the left hand and a rifle aimed there.
    private static ReadOnlySpan<sbyte> MutonRifleX => [0, 0, 2, 2, 0, 0, 0, 0];
    private static ReadOnlySpan<sbyte> MutonRifleY => [-3, -3, -1, -1, -1, -3, -3, -2];
    private static ReadOnlySpan<sbyte> MutonPistolX => [-1, 1, 1, 2, 0, -1, 0, 0];
    private static ReadOnlySpan<sbyte> MutonPistolY => [1, -1, -1, -1, -1, -1, -3, 0];
    private static ReadOnlySpan<sbyte> MutonLeftX => [-8, 2, 7, 14, 7, -2, -4, -8];
    private static ReadOnlySpan<sbyte> MutonLeftY => [-3, -3, -1, 0, 3, 3, 0, 1];
    private static ReadOnlySpan<sbyte> MutonAimedLeftX => [0, 6, 8, 12, 2, -5, -5, -13];
    private static ReadOnlySpan<sbyte> MutonAimedLeftY => [-4, -6, -1, 0, 3, 0, 1, 0];

    private static ReadOnlySpan<sbyte> FloaterLeftX => [-8, 3, 7, 13, 6, -3, -5, -13];
    private static ReadOnlySpan<sbyte> FloaterLeftY => [1, -4, -1, 0, 3, 3, 5, 0];

    // How a walk moves all but the legs up and down.
    private static ReadOnlySpan<sbyte> Bob => [1, 0, -1, 0, 1, 0, -1, 0];
    private static ReadOnlySpan<sbyte> MutonBob => [1, 1, 0, 0, 1, 1, 0, 0];
    private static ReadOnlySpan<sbyte> AquatoidBob => [1, 0, 0, 1, 2, 1, 0, 0];

    private static ReadOnlySpan<sbyte> HoverTurretX => [-2, -7, -5, 0, 5, 7, 2, 0];
    private static ReadOnlySpan<sbyte> HoverTurretY => [-1, -3, -4, -5, -4, -3, -1, -1];

    /// <summary>
    /// UnitSprite::drawRoutine0: soldiers in overalls and sectoids (0), mutons (10), aquanauts (13), calcinites, deep ones, gill men, lobster men and tasoths (14), and aquatoids (15).
    /// </summary>
    private void DrawSoldier()
    {
        const int larmStand = 0, rarmStand = 8, legsStand = 16, legsKneel = 24, larmWalk = 40, rarmWalk = 48, legsWalk = 56;
        const int kneelOffset = 4;
        var routine = _armor.Look.DrawingRoutine;
        var muton = routine == 10;
        int die, maleTorso, femaleTorso, rarm1H, larm2H, rarm2H, rarmShoot, legsFloat;
        if (routine <= 10) (die, maleTorso, femaleTorso, rarm1H, larm2H, rarm2H, rarmShoot, legsFloat) = (264, 32, 267, 232, 240, 248, 256, 275);
        else
        {
            (rarm1H, larm2H, rarm2H, rarmShoot, legsFloat) = (248, 232, 240, 240, 294);
            (die, maleTorso, femaleTorso) = routine != 13 ? (256, 32, 262)
                : underwater ? (259, 32, _armor.Look.ForcedTorso == 0 ? 32 : 286) // plastic aqua armor, else magnetic ion armor
                : (256, 270, 262);
        }

        if (DrawCollapse(die)) return;
        Part torso = new(DrawnPart.Torso), legs = new(DrawnPart.Legs), leftArm = new(DrawnPart.LeftArm), rightArm = new(DrawnPart.RightArm), itemR = new(DrawnPart.ItemRightHand), itemL = new(DrawnPart.ItemLeftHand);
        var direction = _unit.Direction;
        var phase = _motion.WalkingPhase;
        var female = routine == 0 || underwater ? _look.Female && _armor.Look.ForcedTorso != ForcedMale || _armor.Look.ForcedTorso == ForcedFemale : _look.Female;
        SelectUnit(ref torso, female ? femaleTorso : maleTorso, direction);

        var bob = 0;
        if (Walks)
        {
            bob = routine switch { 10 => MutonBob[phase], 13 or 14 => Bob[phase] + 1, 15 => AquatoidBob[phase], _ => Bob[phase] };
            torso.Y = bob;
            SelectUnit(ref legs, legsWalk, WalkFrames * direction + phase);
            SelectUnit(ref leftArm, larmWalk, WalkFrames * direction + phase);
            SelectUnit(ref rightArm, rarmWalk, WalkFrames * direction + phase);
            if (muton && direction == 3) leftArm.Y = -1;
        }
        else
        {
            SelectUnit(ref legs, _unit.Kneeled ? legsKneel : _unit.Floating && _look.Flies ? legsFloat : legsStand, direction);
            SelectUnit(ref leftArm, larmStand, direction);
            SelectUnit(ref rightArm, rarmStand, direction);
        }

        SortRifles();
        if (_right is { } right)
        {
            var twoHanded = right.Look.TwoHanded;
            if (Aims && twoHanded)
            {
                SelectItem(ref itemR, right, (direction + 2) % Directions);
                (itemR.X, itemR.Y) = (AimedX[direction], AimedY[direction]);
            }
            else
            {
                SelectItem(ref itemR, right, direction);
                if (muton) (itemR.X, itemR.Y) = twoHanded ? (MutonRifleX[direction], MutonRifleY[direction]) : (MutonPistolX[direction], MutonPistolY[direction]);
            }
            // The arms that hold it.
            if (twoHanded)
            {
                SelectUnit(ref leftArm, larm2H, direction);
                SelectUnit(ref rightArm, Aims ? rarmShoot : rarm2H, direction);
            }
            else SelectUnit(ref rightArm, muton ? rarm2H : rarm1H, direction);
            if (Walks)
            {
                itemR.Y += bob;
                rightArm.Y = bob;
                if (twoHanded) leftArm.Y = bob;
            }
        }
        if (_left is { } left)
        {
            var twoHanded = left.Look.TwoHanded;
            SelectUnit(ref leftArm, larm2H, direction);
            SelectItem(ref itemL, left, direction);
            if (!twoHanded) (itemL.X, itemL.Y) = muton ? (MutonLeftX[direction], MutonLeftY[direction]) : (LeftX[direction], LeftY[direction]);
            else SelectUnit(ref rightArm, rarm2H, direction);
            if (Aims && twoHanded)
            {
                SelectItem(ref itemL, left, (direction + 2) % Directions);
                (itemL.X, itemL.Y) = muton ? (MutonAimedLeftX[direction], MutonAimedLeftY[direction]) : (AimedLeftX[direction], AimedLeftY[direction]);
                SelectUnit(ref rightArm, rarmShoot, direction);
            }
            if (Walks)
            {
                itemL.Y += bob;
                leftArm.Y = bob;
                if (twoHanded) rightArm.Y = bob;
            }
        }

        if (_unit.Kneeled)
        {
            // The torsos of the depths are stubby.
            var lower = kneelOffset + (routine == 13 ? 1 : 0);
            leftArm.Y = rightArm.Y = torso.Y = lower;
            itemR.Y += lower;
            itemL.Y += lower;
        }
        // The items are made for a soldier's height; some aliens are smaller.
        itemR.Y += SoldierHeight - _look.StandHeight;
        itemL.Y += SoldierHeight - _look.StandHeight;
        if (itemR.Sprite is null && muton && Walks && direction == 2) rightArm.X = -6;

        // The order depends on the direction, and on whether a weapon for two hands is held.
        var rifle = !Aims && (_right is { Look.TwoHanded: true } || _left is { Look.TwoHanded: true });
        switch (direction)
        {
            case 0: BlitItem(itemR); BlitItem(itemL); BlitBody(leftArm); BlitBody(legs); BlitBody(torso); BlitBody(rightArm); break;
            case 1: BlitBody(leftArm); BlitBody(legs); BlitItem(itemL); BlitBody(torso); BlitItem(itemR); BlitBody(rightArm); break;
            case 2: BlitBody(leftArm); BlitBody(legs); BlitBody(torso); BlitItem(itemL); BlitItem(itemR); BlitBody(rightArm); break;
            case 3 when rifle: BlitBody(legs); BlitBody(torso); BlitBody(leftArm); BlitItem(itemR); BlitItem(itemL); BlitBody(rightArm); break;
            case 3: BlitBody(legs); BlitBody(torso); BlitBody(leftArm); BlitBody(rightArm); BlitItem(itemR); BlitItem(itemL); break;
            case 4: BlitBody(legs); BlitBody(rightArm); BlitBody(torso); BlitBody(leftArm); BlitItem(itemR); BlitItem(itemL); break;
            case 5 when rifle: BlitBody(rightArm); BlitBody(legs); BlitBody(torso); BlitBody(leftArm); BlitItem(itemR); BlitItem(itemL); break;
            case 5: BlitBody(rightArm); BlitBody(legs); BlitItem(itemR); BlitItem(itemL); BlitBody(torso); BlitBody(leftArm); break;
            case 6: BlitBody(rightArm); BlitItem(itemR); BlitItem(itemL); BlitBody(legs); BlitBody(torso); BlitBody(leftArm); break;
            case 7 when rifle: BlitBody(rightArm); BlitItem(itemR); BlitItem(itemL); BlitBody(leftArm); BlitBody(legs); BlitBody(torso); break;
            case 7: BlitItem(itemR); BlitItem(itemL); BlitBody(leftArm); BlitBody(rightArm); BlitBody(legs); BlitBody(torso); break;
        }
    }

    /// <summary>UnitSprite::drawRoutine1: floaters, whose sheet has the arms the other way round and no legs. (Its table of a walk's bobbing is all 0, and so left out.)</summary>
    private void DrawFloater()
    {
        const int rarm = 0, larm = 8, stand = 16, walk = 24, die = 64, larm2H = 67, rarm2H = 75, rarmShoot = 83, rarm1H = 91;
        if (DrawCollapse(die)) return;
        Part torso = new(DrawnPart.Torso), leftArm = new(DrawnPart.LeftArm), rightArm = new(DrawnPart.RightArm), itemR = new(DrawnPart.ItemRightHand), itemL = new(DrawnPart.ItemLeftHand);
        var direction = _unit.Direction;
        SelectUnit(ref leftArm, larm, direction);
        SelectUnit(ref rightArm, rarm, direction);
        // Five frames of a walk for the eight phases.
        if (Walks) SelectUnit(ref torso, walk, (int)(5 * direction + _motion.WalkingPhase / 1.6));
        else SelectUnit(ref torso, stand, direction);

        SortRifles();
        if (_right is { } right)
        {
            var aimed = Aims && right.Look.TwoHanded;
            SelectItem(ref itemR, right, aimed ? (direction + 2) % Directions : direction);
            if (aimed) (itemR.X, itemR.Y) = (AimedX[direction], AimedY[direction]);
            if (right.Look.TwoHanded)
            {
                SelectUnit(ref leftArm, larm2H, direction);
                SelectUnit(ref rightArm, aimed ? rarmShoot : rarm2H, direction);
            }
            else SelectUnit(ref rightArm, rarm1H, direction);
        }
        if (_left is { } left)
        {
            SelectUnit(ref leftArm, larm2H, direction);
            SelectItem(ref itemL, left, direction);
            if (!left.Look.TwoHanded) (itemL.X, itemL.Y) = (FloaterLeftX[direction], FloaterLeftY[direction]);
            else SelectUnit(ref rightArm, rarm2H, direction);
            if (Aims && left.Look.TwoHanded)
            {
                SelectItem(ref itemL, left, (direction + 2) % Directions);
                (itemL.X, itemL.Y) = (AimedLeftX[direction], AimedLeftY[direction]);
                SelectUnit(ref rightArm, rarmShoot, direction);
            }
        }

        switch (direction)
        {
            case 0: BlitItem(itemR); BlitItem(itemL); BlitBody(leftArm); BlitBody(torso); BlitBody(rightArm); break;
            case 1 or 2: BlitBody(leftArm); BlitBody(torso); BlitBody(rightArm); BlitItem(itemR); BlitItem(itemL); break;
            case 3 or 4: BlitBody(torso); BlitBody(leftArm); BlitBody(rightArm); BlitItem(itemR); BlitItem(itemL); break;
            case 5: BlitBody(rightArm); BlitBody(torso); BlitBody(leftArm); BlitItem(itemR); BlitItem(itemL); break;
            case 6: BlitBody(rightArm); BlitItem(itemR); BlitItem(itemL); BlitBody(torso); BlitBody(leftArm); break;
            case 7: BlitBody(rightArm); BlitItem(itemR); BlitItem(itemL); BlitBody(leftArm); BlitBody(torso); break;
        }
    }

    /// <summary>UnitSprite::drawRoutine2: X-COM's tanks, on tracks or hovering, with a turret over their last tile.</summary>
    private void DrawTank()
    {
        const int hoverSheet = 32, turrets = 64, propulsion = 104, turretHeight = 4;
        var hovers = _look.OriginallyFlies;
        if (hovers) DrawPropulsion(propulsion);
        var body = new Part(DrawnPart.LargeTorso + _tile);
        SelectUnit(ref body, (hovers ? hoverSheet : 0) + _tile * Directions, _unit.Direction);
        BlitBody(body);
        if (_tile != 3 || _look.TurretType == -1) return;
        var turret = new Part(DrawnPart.LargeTurret) { Y = -turretHeight };
        SelectUnit(ref turret, turrets + _look.TurretType * Directions, _unit.TurretDirection);
        if (hovers) (turret.X, turret.Y) = (HoverTurretX[_unit.Direction], HoverTurretY[_unit.Direction] - turretHeight);
        BlitBody(turret);
    }

    /// <summary>UnitSprite::drawRoutine3: cyberdiscs (3), with their propulsion below them, and helicopters (22), with it above.</summary>
    private void DrawCyberdisc()
    {
        const int propulsion = 32;
        var above = _armor.Look.DrawingRoutine == 22;
        if (!above) DrawPropulsion(propulsion);
        var body = new Part(DrawnPart.LargeTorso + _tile);
        SelectUnit(ref body, _tile * Directions, _unit.Direction);
        BlitBody(body);
        if (above) DrawPropulsion(propulsion);
    }

    /// <summary>The animated propulsion of a large unit: none on its first tile, where a script may give one.</summary>
    private void DrawPropulsion(int first)
    {
        var part = new Part(DrawnPart.LargePropulsion + _tile);
        SelectUnit(ref part, _tile > 0 ? first + (_tile - 1) * Directions : InvalidSprite, _animationFrame % Directions);
        BlitBody(part);
    }
}
