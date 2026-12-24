using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The reference's <c>UnitSprite</c>: a unit put together from the frames of its armor's sheet and of what it holds, by the drawing routine of the armor. The scripts choose each part's frame and its colours.
/// </summary>
/// <remarks>One is kept for a map and drawn with again and again.</remarks>
/// <param name="sprites">The battle's sprites.</param>
/// <param name="scripts">The scripts over the battle that is drawn.</param>
/// <param name="underwater">The battle is in the depths (<c>_helmet</c>): aquanauts wear their helmets, and units breathe bubbles.</param>
/// <param name="tftd">The mod <c>xcom2</c> is active, whose arrows have other colours.</param>
public sealed partial class UnitSprite(BattleSprites sprites, IBattleSceneScripts scripts, bool underwater, bool tftd)
{
    /// <summary>A frame that no sheet has: the part is drawn only where a script gives another.</summary>
    private const int InvalidSprite = -256;

    /// <summary>Position::TileZ less two: the height (22) that the items' sprites are made for.</summary>
    private const int SoldierHeight = 22;

    private const int Directions = 8;

    /// <summary>The last of UnitSprite::draw's 23 drawing routines.</summary>
    private const int LastRoutine = 22;

    /// <summary>The first three burnt shades end at this.</summary>
    private const int BurnShades = 16;

    // ArrowColorsUFO and ArrowColorsTFTD of Map.cpp, for a neutral and for a hostile unit; groups of the palette counted from 1.
    private readonly int _neutralArrow = tftd ? 11 : 3;
    private readonly int _hostileArrow = tftd ? 16 : 14;

    private BattleSpriteSet? _handSprites, _fireSprites, _breathSprites, _arrowSprites;
    private bool _breathSought;

    // The unit that is drawn.
    private IndexedSurface _target = null!;
    private BattleUnitView _unit = null!;
    private BattleUnitLook _look = null!;
    private BattleUnitMotion _motion;
    private ArmorSprites _armor = null!;
    private (BattleHeldItemView View, RuntimeHeldItemLook Look)? _right, _left;
    private int _tile, _x, _y, _shade, _burn, _animationFrame;
    private SurfaceRegion _mask;

    /// <summary>A part of the sprite: its frame, null to draw nothing, and where it lies.</summary>
    private struct Part(DrawnPart body)
    {
        public readonly int Body = (int)body;
        public IndexedSurface? Sprite;
        public int X, Y;
    }

    private bool Walks => _motion.Motion == BattleMotion.Walking;
    private bool Aims => _motion.Motion == BattleMotion.Aiming;

    /// <summary>UnitSprite::draw.</summary>
    /// <param name="target">What is drawn on.</param>
    /// <param name="unit">The unit as the player is shown it.</param>
    /// <param name="motion">Its animation.</param>
    /// <param name="tile">Which of its tiles is drawn, 0 to 3 for a large unit.</param>
    /// <param name="x">The place of the sprite.</param>
    /// <param name="y">The place of the sprite.</param>
    /// <param name="shade">The shade of the unit.</param>
    /// <param name="mask">The part of the target that may be drawn on.</param>
    /// <param name="facing">Draws the arrow that shows where the unit faces.</param>
    /// <param name="animationFrame">The map's animation frame.</param>
    public void Draw(IndexedSurface target, BattleUnitView unit, BattleUnitMotion motion, int tile, int x, int y, int shade, SurfaceRegion mask, bool facing, int animationFrame)
    {
        // One that is out is drawn as an item.
        if (unit.IsOut || unit.Look is not { } look) return;
        (_target, _unit, _look, _motion, _tile, _x, _y, _shade, _mask, _animationFrame) = (target, unit, look, motion, tile, x, y, shade, mask, animationFrame);
        _armor = sprites.Armor(look.ArmorId);
        (_right, _left) = (Held(unit.RightHand), Held(unit.LeftHand));
        _burn = motion.Overkill == 0 ? 0 : BurnShades * Math.Min(motion.Overkill, motion.MaxHealth) * (motion.FallingPhase + 1) / _armor.Look.DeathFrames / motion.MaxHealth;

        switch (_armor.Look.DrawingRoutine)
        {
            case 0 or 10 or 13 or 14 or 15: DrawSoldier(); break;
            case 1: DrawFloater(); break;
            case 2: DrawTank(); break;
            case 3 or 22: DrawCyberdisc(); break;
            case 4 or 17 or 18: DrawCivilian(); break;
            // Sectopods and reapers, whose walk has four frames.
            case 5: DrawLargeBody(Walks ? 32 + _tile * 4 : _tile * Directions, Walks ? 16 * unit.Direction + motion.WalkingPhase / 2 : unit.Direction); break;
            case 6: DrawSnakeman(); break;
            case 7: DrawChryssalid(); break;
            case 8: DrawBlob(die: 6); break;
            case 9: DrawBlob(die: 25); break;
            case 11: DrawDepthsTank(); break;
            // Hallucinoids.
            case 12: DrawLargeBody(tile * Directions, animationFrame % Directions); break;
            case 16: DrawBlob(die: 8); break;
            case 19: DrawTentaculat(); break;
            // Triscenes, five frames for each tile and phase, and xarquids.
            case 20: DrawLargeBody(tile * 5, 20 * unit.Direction + (Walks ? motion.WalkingPhase / 2 : 0)); break;
            case 21: DrawLargeBody(tile * 4, 16 * unit.Direction + animationFrame % 4); break;
            // The reference reads past its table of routines there (ADR 0055).
            default: throw new InvalidOperationException($"Armor '{_armor.Type}' has the drawing routine {_armor.Look.DrawingRoutine}, and there are only 0 to {LastRoutine}.");
        }

        // The reference follows a null pointer where SMOKE.PCK or DETBLOB.DAT lacks a frame of the flames or the arrow; here the unit is drawn without them.
        if (unit.Fire > 0 && (_fireSprites ??= sprites.Set("SMOKE.PCK")).Frame(4 + animationFrame / 2 % 4) is { } fire) target.BlitShaded(fire, x, y, 0, mask);
        if (!_breathSought) (_breathSprites, _breathSought) = (sprites.Find("BREATH-1.PCK"), true);
        if (underwater && motion.BreathExhaleFrame >= 0 && _armor.Look.DrawBubbles && !motion.FloorAbove && _breathSprites?.Frame(motion.BreathExhaleFrame) is { } bubbles)
            // Lower for a unit that is short or kneels.
            target.BlitShaded(bubbles, x, y - 30 + (SoldierHeight - (unit.Kneeled ? look.KneelHeight : look.StandHeight)), shade, mask);
        if (facing && tile == 0 && (_arrowSprites ??= sprites.Set("DETBLOB.DAT")).Frame(7 + (unit.Direction + 1) % Directions) is { } arrow)
            target.BlitShaded(arrow, x, y, 0, replacementColorGroup: look.OriginalFaction switch
            {
                BattleFaction.Player => -1,
                BattleFaction.Hostile => _hostileArrow - 1,
                _ => _neutralArrow - 1,
            });
    }

    /// <summary>getIfVisible: a built-in weapon is not drawn, unless its rule says so.</summary>
    private (BattleHeldItemView, RuntimeHeldItemLook)? Held(BattleHeldItemView? item) => item is not null && sprites.HeldItem(item.ItemType) is { IsDrawn: true } look ? (item, look) : null;

    /// <summary>UnitSprite::selectUnit: the frame that the armor's script makes of the routine's.</summary>
    private void SelectUnit(ref Part part, int sprite, int offset)
    {
        if (sprite != InvalidSprite && _armor.Sheet.Frame(sprite + offset) is null)
            throw new InvalidOperationException($"Frame(s) missing in '{_armor.Look.SpriteSheet}' for armor '{_armor.Type}'");
        part.Sprite = _armor.Sheet.Frame(scripts.UnitSprite(_unit.Id, sprite, offset, part.Body, _animationFrame, _shade));
    }

    /// <summary>UnitSprite::selectItem.</summary>
    private void SelectItem(ref Part part, (BattleHeldItemView View, RuntimeHeldItemLook Look) item, int direction)
    {
        var hands = _handSprites ??= sprites.Set("HANDOB.PCK");
        if (hands.Frame(item.Look.HandSprite + direction) is null) throw new InvalidOperationException($"Frame(s) missing in 'HANDOB.PCK' for item '{item.View.ItemType}'");
        part.Sprite = hands.Frame(scripts.ItemSprite(item.View.ItemId, item.View.ItemType, item.Look.HandSprite, direction, part.Body, _animationFrame, _shade));
    }

    /// <summary>UnitSprite::blitBody.</summary>
    private void BlitBody(in Part part)
    {
        if (part.Sprite is not { } sprite) return;
        ItemSprite.Blit(_target, sprite, _x + part.X, _y + part.Y, _mask, scripts.UnitColors(_unit.Id, part.Body, _animationFrame, _shade, _burn));
    }

    /// <summary>UnitSprite::blitItem.</summary>
    private void BlitItem(in Part part)
    {
        if (part.Sprite is not { } sprite || (part.Body == (int)DrawnPart.ItemRightHand ? _right : _left) is not { } item) return;
        ItemSprite.Blit(_target, sprite, _x + part.X, _y + part.Y, _mask, scripts.ItemColors(item.View.ItemId, item.View.ItemType, part.Body, _animationFrame, _shade));
    }

    /// <summary>A unit that collapses: one frame, whatever it faces.</summary>
    private bool DrawCollapse(int firstFrame)
    {
        if (_motion.Motion != BattleMotion.Collapsing) return false;
        var fallen = new Part(DrawnPart.Collapsing);
        SelectUnit(ref fallen, firstFrame, _motion.FallingPhase);
        BlitBody(fallen);
        return true;
    }

    /// <summary>UnitSprite::sortRifles: of a weapon for two hands and another item one is drawn, unless the unit aims.</summary>
    private void SortRifles()
    {
        if (_right is { Look.TwoHanded: true })
        {
            if (_left is { Look.TwoHanded: true }) (_right, _left) = (_unit.LeftHandActive ? _left : _right, null);
            else if (!Aims) _left = null;
        }
        else if (_left is { Look.TwoHanded: true } && !Aims) _right = null;
    }
}
