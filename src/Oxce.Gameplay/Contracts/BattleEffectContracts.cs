using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// A sound the reference plays, picked by the host: its index in <c>BATTLE.CAT</c> (<c>BATTLE2.CAT</c> in the depths, <c>getSoundByDepth</c>) and where it comes from. <see cref="Across"/> is all that
/// <c>Map::getSoundAngle</c> reads of the place, how far right on the screen it is: the tile's X less its Y, in half tiles from the map's top corner. It is null for a sound played without a place, in the middle.
/// A viewer that does not see the place hears the sound from there all the same, as the reference plays it, but in a turn that the AI plays for another side: the reference has its camera there then, and the sound
/// comes without a place.
/// </summary>
public readonly record struct BattleSound(int Index, int? Across);

/// <summary>
/// The time that something takes which the viewer does not see: the calls of its state and the milliseconds between two of them, 0 for those of what was shown before it. The sound is heard at once, or for a unit that
/// goes down with the first of the calls, once it has made its <see cref="Turns"/> eighths of a turn, each a call of a third of the interval.
/// </summary>
public readonly record struct BattleUnseenTime(int Calls, int Interval, int? Turns = null)
{
    /// <summary>An impact's: a call for each frame, one where the rules give no animation.</summary>
    public static BattleUnseenTime Of(BattleImpactLook? look) => look is null ? new(1, BattleImpactLook.DefaultInterval) : new(look.Frames, look.Interval);
}

/// <summary>
/// What is left of an event for a side that sees neither its units nor its place (a death, a hit, a melee or psi attack, a door, a medikit): its sound, null for none, and the time that it takes, as the reference plays
/// both whether X-COM sees anything or not. <see cref="Then"/> follows once the hit's animation, which nobody sees, is done. The UFO doors that close at the end of a turn raise it for everyone.
/// </summary>
public sealed record BattleSoundHeard(BattleSound? Sound, BattleSound? Then = null) : ICampaignEvent
{
    public BattleUnseenTime Time { get; init; }
}

/// <summary>Which set an impact's sprites are of (<c>Explosion</c>'s big and hit flags), with its own number of frames where the rules give none.</summary>
public enum BattleImpactKind
{
    /// <summary>A bullet's hit: <c>SMOKE.PCK</c>, 10 frames.</summary>
    Hit,

    /// <summary>A melee or psi attack: <c>HIT.PCK</c>, 4 frames.</summary>
    Strike,

    /// <summary>A blast: <c>X1.PCK</c>, 8 frames.</summary>
    Blast,
}

/// <summary>
/// The animation of an impact (<c>ExplosionBState::init</c>, <c>Explosion</c>): the set, the first sprite in it, how many frames there are and the milliseconds a frame takes. A blast draws <see cref="Sprites"/>
/// of them, whose places around its center are the client's own to roll, up to <see cref="Spread"/> voxels off along X and Y.
/// </summary>
public sealed record BattleImpactLook(BattleImpactKind Kind, int Sprite, int Frames, int Interval, int Power = 0)
{
    /// <summary>The milliseconds of a frame where no rule says another number (half of <c>DEFAULT_ANIM_SPEED</c>).</summary>
    public const int DefaultInterval = 50;

    public int Sprites => Kind == BattleImpactKind.Blast ? Math.Max(1, Power / 5) : 1;

    public int Spread => Power / 2;

    /// <summary>The frames the sprite at <paramref name="index"/> waits before it starts: a fifth of the sprites start together, and the first of all with them.</summary>
    public int DelayOf(int index) => index <= 0 ? 0 : (index - 1) / Math.Max(1, Power / 5 / 5);
}

/// <summary>
/// A shot or a thrown item hit where it ended without a blast (the bullet hit of <c>ExplosionBState::init</c>), or a psi attack met nobody: whose it was, with what, the voxel, the animation (null for none) and the sound.
/// Raised before what the hit changes. A shot that blows up raises <see cref="BattleExploded"/> instead, a melee or psi attack on a unit <see cref="UnitMeleeAttacked"/> or <see cref="UnitPsiAttacked"/>, and a
/// shotgun's other pellets <see cref="UnitPelletLanded"/>, which have no sound of their own.
/// </summary>
public sealed record AttackLanded(int UnitId, int ItemId, int AmmoItemId, BattlePosition Voxel, BattleImpactLook? Look, BattleSound? Sound) : ICampaignEvent;

/// <summary>How a unit moves along its path (<c>BattleActionMove</c>, whose values the <c>selectMoveSoundUnit</c> script reads).</summary>
public enum BattleMoveKind
{
    Normal = 0,
    Run = 1,
    Strafe = 2,
    Sneak = 3,
}

/// <summary>
/// What <c>UnitWalkBState::playMovementSound</c> reads during a step, for the client that plays its phases: the unit's own sound (-1 for none), the footstep of the ground it leaves and of the one it reaches
/// (<c>Tile::getFootstepSound</c>, -1 for none), whether it walks on each (else it flies), whether its movement is flying, how it moves, and the mod's <c>walkOffset</c> and <c>flyingSound</c>.
/// </summary>
public sealed record BattleStepSounds(int UnitSound, int FromFootstep, int ToFootstep, bool WalksFrom, bool WalksTo, bool Flies, BattleMoveKind Move, int WalkOffset, int FlyingSound)
{
    /// <summary>The footstep of a phase of the walk (0 to 7) on the ground the unit is on then, -1 for none: the third phase's and the seventh's, one sound apart.</summary>
    public int FootstepAt(int phase, bool arrived)
    {
        var footstep = arrived ? ToFootstep : FromFootstep;
        return footstep <= -1 || phase is not (3 or 7) ? -1 : WalkOffset + footstep * 2 + (phase == 7 ? 1 : 0);
    }

    /// <summary>
    /// The sound of a phase of the walk before the armor's script changes it, -1 for none: the unit's own when a cycle of eight phases is full, or the footsteps, or in flight the mod's flying sound.
    /// <paramref name="arrived"/> is whether the unit is on the step's new tile, <paramref name="standing"/> whether the step is over (its last phase is phase 0).
    /// </summary>
    public int DefaultAt(int phase, bool arrived, bool standing = false)
    {
        if (UnitSound != -1) return phase == 0 ? UnitSound : -1;
        if (!standing && (arrived ? WalksTo : WalksFrom)) return FootstepAt(phase, arrived);
        return Flies && phase == 1 ? FlyingSound : -1;
    }
}

/// <summary>What a unit of the player's answers to (<c>playUnitResponseSound</c>), by the reference's numbers, in the order of the rules' chances (<see cref="Oxce.Mods.Rulesets.Runtime.RuntimeUnitResponses"/>).</summary>
public enum BattleUnitResponse
{
    /// <summary>A click on the map selected it.</summary>
    SelectUnit = 0,

    /// <summary>It was sent to walk.</summary>
    StartMoving = 1,

    /// <summary>The menu of one of its firearms was opened.</summary>
    SelectWeapon = 2,

    /// <summary>A click on the map met it though it was selected already.</summary>
    Annoyed = 3,
}
