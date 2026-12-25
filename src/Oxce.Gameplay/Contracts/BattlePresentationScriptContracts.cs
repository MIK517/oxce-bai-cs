using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// What the content's presentation scripts read of the battle and that no other view has (ADR 0055, "Presentation scripts"): numbers in the order of a list that host and client each make from the same content,
/// so that nothing here names what it is. A client without that list has no use for them. Null for content whose scripts read nothing of the kind, as the plain games'.
/// </summary>
/// <param name="Battle">The battle's and the campaign's values.</param>
/// <param name="Units">The units the viewer sees, and those whose bodies it is shown.</param>
/// <param name="Items">The items the viewer is shown, what a unit it sees has in hand, and the ammunition in it.</param>
public sealed record BattleScriptValuesView(IReadOnlyList<int> Battle, IReadOnlyList<BattleScriptUnitValues> Units, IReadOnlyList<BattleScriptItemValues> Items);

/// <summary>A unit's values. <see cref="Body"/> is the unit itself where the viewer is shown its body but not it: an item's script reaches it from the body.</summary>
public sealed record BattleScriptUnitValues(int UnitId, IReadOnlyList<int> Values, BattleUnitView? Body = null)
{
    /// <summary>Equal by the values.</summary>
    public bool Equals(BattleScriptUnitValues? other) => other is not null && UnitId == other.UnitId && Body == other.Body && Values.SequenceEqual(other.Values);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(UnitId, Values.Count);
}

/// <summary>An item's type and values.</summary>
public sealed record BattleScriptItemValues(int ItemId, string ItemType, IReadOnlyList<int> Values)
{
    /// <summary>Equal by the values.</summary>
    public bool Equals(BattleScriptItemValues? other) => other is not null && (ItemId, ItemType) == (other.ItemId, other.ItemType) && Values.SequenceEqual(other.Values);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(ItemId, ItemType);
}

/// <summary>
/// What a side's <see cref="BattleScriptValuesView"/> has changed since the event before: the battle's values (null when they are the same), the units and items with other values or new to it, and those that left it.
/// For that side's viewers only, and raised only for a side that a player controls and for content whose scripts read such values.
/// </summary>
public sealed record BattleScriptValuesChanged(BattleFaction Side, IReadOnlyList<int>? Battle, IReadOnlyList<BattleScriptUnitValues> Units, IReadOnlyList<BattleScriptItemValues> Items,
    IReadOnlyList<int> HiddenUnitIds, IReadOnlyList<int> HiddenItemIds) : ICampaignEvent;

/// <summary>What of the screen the scripts ask for (<c>SavedBattleGame::ScriptRegisterUnitAnimations</c>): the map's animation frame, the held keys, the debug vision's step, the night vision and its colour, and the selected unit (-1 for none).</summary>
public readonly record struct BattleScreenState(int AnimationFrame, bool Alt = false, bool Ctrl = false, bool Shift = false, int DebugVision = 0, bool NightVision = false, int NightVisionColor = 0, int SelectedUnitId = -1);

/// <summary>What a unit's animation makes of its status (<c>UnitStatus</c>); the simulation resolves an action whole, so only the client knows. A unit at rest (<see cref="None"/>) stands, or its panic waits for its turn, which the host tells.</summary>
public enum BattleMotion
{
    None,
    Walking,
    Flying,
    Turning,
    Aiming,
    Collapsing,
}

/// <summary>A unit's animation as it stands: the motion, the phase of its walk (0 to 7), whether a floor shows above it, its breath's frames (-1 for none) and the frame of its collapse.</summary>
public readonly record struct BattleUnitMotion(BattleMotion Motion, int WalkingPhase = 0, bool FloorAbove = false, int BreathExhaleFrame = -1, int BreathInhaleFrame = -1, int FallingPhase = 0)
{
    /// <summary>How far the sprite of a unit that is dying is burnt, 0 to 16, from the hit on (<see cref="UnitHit.Burn"/>, <see cref="UnitCollapsed.Burn"/>).</summary>
    public int Burn { get; init; }

    /// <summary>
    /// Of a unit that walks or flies: 8 in the second half of a diagonal step (<c>getDiagonalWalkingPhase</c>), 8 or 9 for one straight up or down (<c>getVerticalDirection</c>), and where the step leads and began
    /// (<c>getDestination</c>, <c>getLastPosition</c>). The unit itself moves to the destination in the middle of the step (<c>BattleUnit::keepWalking</c>).
    /// </summary>
    public int DiagonalPhase { get; init; }
    public int VerticalDirection { get; init; }
    public BattlePosition Destination { get; init; }
    public BattlePosition LastPosition { get; init; }

    /// <summary>It is between two tiles.</summary>
    public bool IsMoving => Motion is BattleMotion.Walking or BattleMotion.Flying;

    public static BattleUnitMotion Rest { get; } = new(BattleMotion.None);
}

/// <summary>The battle as a client shows it, which its scripts are run over. What the viewer is not shown is null.</summary>
public interface IBattleScriptScene
{
    int Width { get; }
    int Length { get; }
    int Height { get; }
    int Turn { get; }
    BattleFaction Side { get; }
    int Depth { get; }
    bool? PersonalLight { get; }
    BattleScreenState Screen { get; }

    /// <summary>SavedBattleGame::getSelectedUnit: the player's selection in the turn of its side; in another side's the unit that the AI plays, or -1 for none and for one that the side does not see.</summary>
    int SelectedUnitId { get; }

    /// <summary>Another number after every change of the scene but the screen's animation frame and the units' motions.</summary>
    long Revision { get; }

    /// <summary>Another number after every change of a unit's motion (<see cref="MotionOf"/>).</summary>
    long MotionRevision { get; }

    /// <summary><see cref="BattleScriptValuesView.Battle"/>; the same list while no value changes.</summary>
    IReadOnlyList<int> ScriptBattleValues { get; }
    BattleScriptUnitValues? ScriptUnit(int unitId);
    BattleScriptItemValues? ScriptItem(int itemId);
    BattleUnitView? Unit(int unitId);
    BattleUnitMotion MotionOf(int unitId);
    BattleTileView? Tile(BattlePosition position);
    BattleTileSight SightAt(BattlePosition position);
    int? UnitOn(BattlePosition position);
}

/// <summary>What the colour of a pixel depended on beside the pixel itself, which decides how long it is kept and for which pixels under it.</summary>
[Flags]
public enum BattleColorInfluence : byte
{
    None = 0,

    /// <summary>The animation's frame.</summary>
    Frame = 1,

    /// <summary>The pixel that it is drawn over.</summary>
    Destination = 2,
}

/// <summary>
/// The colours that a recolour script gives a sprite's pixels, worked out when a colour is first asked for. The object is reused: it is good until the next one is asked for the same unit or item.
/// A colour that did not depend on the pixel under it is kept once for all of them, and one that did not depend on the animation's frame stays over a new frame (ADR 0055, "Presentation scripts").
/// </summary>
public abstract class BattlePixelColors
{
    private const short Unknown = -3, Mixed = -2, Unchanged = -1;
    private readonly BattleColorPages _pool;

    /// <summary>The colour of each pixel, or <see cref="Mixed"/> for one whose colour depends on the pixel under it.</summary>
    private short[]? _colors;

    /// <summary>The mixed colours by the pixel under them: those that stay over a new frame, and those that do not. Made for the first one.</summary>
    private short[]?[]? _mixed, _mixedOfFrame;

    /// <summary>The pixels whose colour is this frame's alone.</summary>
    private byte[]? _ofFrame;
    private int _ofFrameCount;
    private bool _hasFrame;

    protected BattlePixelColors(BattleColorPages pages) => _pool = pages ?? throw new ArgumentNullException(nameof(pages));

    /// <summary><c>ScriptWorkerBlit::executeBlit</c> of a pixel that is not 0: the pixel to put over <paramref name="destination"/>, which is itself where the script answers 0.</summary>
    public byte this[byte source, byte destination]
    {
        get
        {
            var color = _colors is { } colors ? colors[source] : Unknown;
            if (color == Mixed) color = Known(_mixed, source, destination) is not Unknown and var kept ? kept : Known(_mixedOfFrame, source, destination);
            if (color == Unknown) color = Ask(source, destination);
            return color == Unchanged ? destination : (byte)color;
        }
    }

    private static short Known(short[]?[]? pages, byte source, byte destination) => pages?[destination] is { } page ? page[source] : Unknown;

    private short Ask(byte source, byte destination)
    {
        // (A script that fails forgets the colours, so they are looked for after it.)
        var color = Run(source, destination, out var influence) is not 0 and var value ? (short)(byte)value : Unchanged;
        var colors = _colors ??= _pool.Take(Unknown);
        var ofFrame = (influence & BattleColorInfluence.Frame) != 0;
        _hasFrame |= ofFrame;
        if (ofFrame && colors[source] == Unknown) (_ofFrame ??= new byte[0x100])[_ofFrameCount++] = source;
        if ((influence & BattleColorInfluence.Destination) == 0) return colors[source] = color;
        colors[source] = Mixed;
        var pages = ofFrame ? _mixedOfFrame ??= new short[0x100][] : _mixed ??= new short[0x100][];
        return (pages[destination] ??= _pool.Take(Unknown))[source] = color;
    }

    /// <summary>Another frame: the colours that depended on it are asked for again.</summary>
    protected void ForgetFrame()
    {
        if (!_hasFrame) return;
        for (var index = 0; index < _ofFrameCount; index++) _colors![_ofFrame![index]] = Unknown;
        (_ofFrameCount, _hasFrame) = (0, false);
        Return(_mixedOfFrame);
    }

    protected void Forget()
    {
        if (_colors is not null) _pool.Return(_colors);
        (_colors, _ofFrameCount, _hasFrame) = (null, 0, false);
        Return(_mixed);
        Return(_mixedOfFrame);
    }

    private void Return(short[]?[]? pages)
    {
        foreach (ref var page in pages.AsSpan())
        {
            if (page is not null) _pool.Return(page);
            page = null;
        }
    }

    /// <summary>The script's answer for a pixel, and what it depended on.</summary>
    protected abstract int Run(byte source, byte destination, out BattleColorInfluence influence);
}

/// <summary>The pages of 256 colours that a scene's tables share: a table that starts anew gives its pages back, so there are no more than were in use at once.</summary>
public sealed class BattleColorPages
{
    private readonly Stack<short[]> _free = new();

    /// <summary>The pages that were made.</summary>
    public int Made { get; private set; }

    internal short[] Take(short fill)
    {
        if (!_free.TryPop(out var page))
        {
            page = new short[0x100];
            Made++;
        }
        Array.Fill(page, fill);
        return page;
    }

    internal void Return(short[] page) => _free.Push(page);
}

/// <summary>A particle of a shot's vapour as its scripts leave it (<c>Projectile::addVaporCloud</c>): the vapour table's index (-1 for no particle), and in sub-voxels its place, speed, acceleration and drift, its density and its life.</summary>
public readonly record struct BattleVaporParticle(int Color, BattlePosition Offset, BattlePosition Velocity, BattlePosition Acceleration, int Drift, int Density, int Lifetime);

/// <summary>What the particles of one cloud have in common: the weapon and its ammunition, how many there are, and in sub-voxels the way flown, the whole way and the flight's three directions.</summary>
public readonly record struct BattleVaporCloud(int WeaponId, string WeaponType, int AmmoId, string AmmoType, int Count, int Distance, int DistanceMax, BattlePosition Forward, BattlePosition Right, BattlePosition Up);

/// <summary>The presentation scripts over one scene (ADR 0055): <c>selectUnitSprite</c>, <c>recolorUnitSprite</c> and the others, each with its mod's events and default. None changes anything, and one that fails is replaced by its default.</summary>
public interface IBattleSceneScripts
{
    /// <summary><c>UnitSprite::selectUnit</c>: the frame for a body part (<c>UnitBodyPartEx</c>) from its base frame and offset.</summary>
    int UnitSprite(int unitId, int sprite, int offset, int part, int animationFrame, int shade);

    /// <summary><c>UnitSprite::selectItem</c>, <c>BattleItem::getFloorSprite</c>, <c>getBigSprite</c>: the frame of an item in a hand, on a floor or in an inventory.</summary>
    int ItemSprite(int itemId, string itemType, int sprite, int offset, int part, int animationFrame, int shade);

    /// <summary><c>BattleUnit::ScriptFill</c>: the colours of a unit's body part.</summary>
    BattlePixelColors UnitColors(int unitId, int part, int animationFrame, int shade, int burn);

    /// <summary><c>BattleItem::ScriptFill</c>: the colours of an item.</summary>
    BattlePixelColors ItemColors(int itemId, string itemType, int part, int animationFrame, int shade);

    /// <summary><c>UnitWalkBState::playMovementSound</c>: the sound of a phase of a walk, -1 for none (<see cref="BattleStepSounds.DefaultAt"/> before the script).</summary>
    int MoveSound(int unitId, int phase, BattleStepSounds sounds, bool arrived, bool standing = false);

    /// <summary><c>vaporParticleAmmo</c>, then <c>vaporParticleWeapon</c>, on one particle of a cloud. <paramref name="random"/> is the client's own stream, never the game's.</summary>
    BattleVaporParticle Vapor(BattleVaporCloud cloud, int number, BattleVaporParticle start, IRandomSource random);
}

/// <summary>The content's presentation scripts, linked once.</summary>
public interface IBattlePresentationScripts
{
    IBattleSceneScripts Over(IBattleScriptScene scene);
}
