using Oxce.Core.Random;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// BattleUnit::breathe: the bubbles of the units in the depths. In the reference it is the unit's own state (<c>_breathing</c>, <c>_breathFrame</c>), but nothing of the battle reads it and no save has it, so
/// that it is the client's here; it goes into the unit's motion, which the drawing and the scripts read.
/// </summary>
internal sealed class UnitBreath(BattlePresentationModel model)
{
    // BUBBLES_FIRST_FRAME, BUBBLES_LAST_FRAME.
    private const int FirstBubbles = 3;
    private const int LastBubbles = FirstBubbles + 15;

    /// <summary>The frame of each unit that breathes; one that does not is at 0.</summary>
    private readonly Dictionary<int, int> _frames = [];

    /// <summary>A step of the animation for one unit on the map.</summary>
    public void Animate(BattleUnitView unit, bool floorAbove, IRandomSource random)
    {
        var motion = model.MotionOf(unit.Id);
        var frame = 0;
        if (unit is { BreathChance: { } chance, IsOut: false } && motion.Motion != BattleMotion.Walking)
        {
            frame = _frames.GetValueOrDefault(unit.Id);
            if (frame != 0 || random.NextInclusive(0, 99) < chance) frame++;
            if (frame > LastBubbles) frame = 0;
        }
        Put(unit.Id, frame, motion with { FloorAbove = floorAbove });
    }

    /// <summary>The unit breathes no more until its next breath starts.</summary>
    public void Hold(int unitId) => Put(unitId, 0, model.MotionOf(unitId));

    private void Put(int unitId, int frame, BattleUnitMotion motion)
    {
        _frames[unitId] = frame;
        model.SetMotion(unitId, motion with
        {
            BreathExhaleFrame = frame >= FirstBubbles ? frame - FirstBubbles : -1,
            BreathInhaleFrame = frame is > 0 and <= FirstBubbles ? FirstBubbles - frame : -1,
        });
    }
}
