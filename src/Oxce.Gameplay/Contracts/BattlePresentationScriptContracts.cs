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

/// <summary>A unit's animation as it stands: the motion, the phase of its walk (0 to 7), whether a floor shows above it and its breath's frames (-1 for none).</summary>
public readonly record struct BattleUnitMotion(BattleMotion Motion, int WalkingPhase = 0, bool FloorAbove = false, int BreathExhaleFrame = -1, int BreathInhaleFrame = -1)
{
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

    /// <summary>Another number after every change of the scene but the screen's.</summary>
    long Revision { get; }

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

/// <summary>The colours that a recolour script gives a sprite's pixels, worked out when a colour is first asked for. The object is reused: it is good until the next one is asked for the same unit or item.</summary>
public abstract class BattlePixelColors
{
    private const short Unknown = -2, Unchanged = -1;
    private readonly BattleColorPages _pool;

    /// <summary>The colours of each destination that was met, one page of all for a script that does not read it.</summary>
    private short[]?[] _pages;

    protected BattlePixelColors(BattleColorPages pages, bool readsDestination)
    {
        ArgumentNullException.ThrowIfNull(pages);
        (_pool, _pages) = (pages, new short[readsDestination ? 0x100 : 1][]);
    }

    /// <summary><c>ScriptWorkerBlit::executeBlit</c> of a pixel that is not 0: the pixel to put over <paramref name="destination"/>, which is itself where the script answers 0.</summary>
    public byte this[byte source, byte destination]
    {
        get
        {
            var page = _pages[destination & (_pages.Length - 1)] ??= _pool.Take(Unknown);
            var color = page[source];
            // (A script that fails gives the pages back; the colour is then written to one that nobody holds.)
            if (color == Unknown) page[source] = color = Run(source, destination) is not 0 and var value ? (byte)value : Unchanged;
            return color == Unchanged ? destination : (byte)color;
        }
    }

    protected void Forget()
    {
        foreach (ref var page in _pages.AsSpan())
        {
            if (page is not null) _pool.Return(page);
            page = null;
        }
    }

    /// <summary>A program turned out to have failed: those that are left may read no destination.</summary>
    protected void Forget(bool readsDestination)
    {
        Forget();
        if (!readsDestination && _pages.Length != 1) _pages = new short[1][];
    }

    /// <summary>The script's answer for a pixel.</summary>
    protected abstract int Run(byte source, byte destination);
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
public sealed record BattleVaporCloud(int WeaponId, string WeaponType, int AmmoId, string AmmoType, int Count, int Distance, int DistanceMax, BattlePosition Forward, BattlePosition Right, BattlePosition Up);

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
