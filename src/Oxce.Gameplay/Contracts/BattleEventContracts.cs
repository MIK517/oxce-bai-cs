using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// A blast the explosion state set off (<c>ExplosionBState</c>): where its center is (a voxel), its power and radius, and whether a terrain
/// explosion (<c>Tile::getExplosive</c>) started it. Raised when the blast goes off, before its damage.
/// </summary>
public sealed record BattleExploded(BattlePosition Center, int Power, int Radius, bool Terrain) : ICampaignEvent
{
    /// <summary>How it looks; null for one of the generator's, before the battle has a screen.</summary>
    public BattleImpactLook? Look { get; init; }

    /// <summary>Its sound, played without a place; null for none.</summary>
    public BattleSound? Sound { get; init; }

    /// <summary>Whether another terrain explosion set it off: the camera then goes to it whether or not it follows projectiles.</summary>
    public bool Chained { get; init; }
}

/// <summary>
/// A unit took a hit (<c>TileEngine::hitUnit</c>): who, by whom (-1 for no attacker), the health it lost and what it has left. Raised after the
/// damage, so a hit that kills shows its health at or under 0 and is followed by the death.
/// </summary>
public sealed record UnitHit(int UnitId, int AttackerId, int HealthLost, int Health) : ICampaignEvent
{
    /// <summary>How far the damage that was too much burns the sprite from now until the unit collapses (<see cref="UnitCollapsed.Burn"/>), 0 to 16. Whoever sees the unit sees it.</summary>
    public int Burn { get; init; }

    /// <summary>
    /// How much it did, for the hit log: told to who sees the unit and to the attacker's side, which is told nothing else of a unit it does not see (<see cref="UnitId"/>, <see cref="HealthLost"/> and
    /// <see cref="Health"/> are -1). Null for a hit without an attacker, as by fire; an attacker that is not seen has its <see cref="AttackerId"/> blanked and leaves the size (ADR 0056).
    /// </summary>
    public BattleHitSize? Size { get; init; }
}

/// <summary>The hit log's results of a hit (<c>HITLOG_NO_DAMAGE</c>, <c>HITLOG_SMALL_DAMAGE</c>, <c>HITLOG_BIG_DAMAGE</c>): health and stun together, small up to a fifth of the unit's full health.</summary>
public enum BattleHitSize
{
    None,
    Small,
    Big,
}

/// <summary>
/// A unit is about to fire back at another that acted in its sight (<c>TileEngine::tryReaction</c>, <c>HITLOG_REACTION_FIRE</c>), before its shot or strike, which a dead target still cancels. The side of
/// the target hears of it even when it does not see the reactor, whose ID is -1 then (ADR 0056).
/// </summary>
public sealed record ReactionFireBegan(int UnitId, int TargetUnitId) : ICampaignEvent;

/// <summary>
/// A unit died (<c>checkForCasualties</c>, with the constructor of its death's state): its murderer's ID, or -1 when there is none (bleeding, fire, a terrain blast). One that a blast took is out from here on, any
/// other stands until its <see cref="UnitCollapsed"/>; the blasts that the same blast set off come between.
/// </summary>
public sealed record UnitDied(int UnitId, int KillerId) : ICampaignEvent;

/// <summary>A unit's stun reached its health and it falls unconscious, when its <see cref="UnitCollapsed"/> comes.</summary>
public sealed record UnitKnockedOut(int UnitId, int KillerId) : ICampaignEvent;

/// <summary>A unit that died or was knocked out goes down (<c>UnitDieBState::think</c>), and what follows tells its body. The states of several units run in the reference's order, the last found first.</summary>
public sealed record UnitCollapsed(int UnitId) : ICampaignEvent
{
    /// <summary>The sound of the death (<c>UnitDieBState::playDeathSound</c>), which the reference plays for an unseen unit too, as the collapse starts; null for none, as of a stunned unit.</summary>
    public BattleSound? Sound { get; init; }

    /// <summary>The frames of the collapse (the armor's <c>deathFrames</c>); 0 for a unit that is out already or that another takes the place of (<c>getRespawn</c>).</summary>
    public int Frames { get; init; }

    /// <summary>Whether the unit is out already (a blast took it): any other turns to the south east by eighths first.</summary>
    public bool Instant { get; init; }

    /// <summary>The way a unit faces when it collapses, the only one that its frames show.</summary>
    public const int Direction = 3;

    /// <summary>The milliseconds of a frame (<c>DEFAULT_ANIM_SPEED</c>), and how often the state runs once the unit is out.</summary>
    public const int Interval = 100;
    private const int CallsOut = 3;

    /// <summary>The eighths that the unit turns first; 0 for one that is out.</summary>
    public int Turns { get; init; }

    /// <summary>How long it takes a side that does not see it. A blast's victims take no interval of their own.</summary>
    public BattleUnseenTime Time => new(Frames + CallsOut, Instant ? 0 : Interval, Turns);

    /// <summary>For each frame how far the damage that was too much burns the sprite (<c>getOverKillDamage</c>, 0 to 16); the first frame's holds while the unit stands and turns too. Empty for a unit that is not burnt or has no frames.</summary>
    public IReadOnlyList<int> Burn { get; init; } = [];
}

/// <summary>A unit turned into another (<c>convertUnit</c>): the one that died and the one that stands where it was.</summary>
public sealed record UnitConverted(int UnitId, int NewUnitId) : ICampaignEvent;

/// <summary>A tile caught fire (<c>Tile::ignite</c>): where, and for how many turns it burns.</summary>
public sealed record TileIgnited(BattlePosition Position, int Turns) : ICampaignEvent;

/// <summary>
/// A tile's smoke or fire changed (<c>Tile::setSmoke</c>, <c>setFire</c>): what the tile has now. A tile that a rule writes several times is told once, with what it has at the next event.
/// A tile that catches fire raises <see cref="TileIgnited"/> after it.
/// </summary>
public sealed record TileSmokeChanged(BattlePosition Position, int Smoke, int Fire) : ICampaignEvent;

/// <summary>A part of a tile was replaced (<c>Tile::destroy</c>'s destroyed form, scorched earth, a swinging door's other form) or removed: what is there now, null for nothing.</summary>
public sealed record TilePartChanged(BattlePosition Position, BattleTilePart Part, BattleTilePartView? Now) : ICampaignEvent;

/// <summary>
/// A door opened or closed (<c>TileEngine::unitOpensDoor</c>, <c>checkAdjacentDoors</c>, <c>closeUfoDoors</c>), one event for each door part. An opened swinging door is another part:
/// its <see cref="TilePartChanged"/> events follow; a UFO door keeps its part and shows its open frame.
/// </summary>
public sealed record TileDoorChanged(BattlePosition Position, BattleTilePart Part, bool Open, bool Swinging) : ICampaignEvent;

/// <summary>
/// What a side sees changed since the event before (<c>TileEngine::calculateFOV</c>, <c>calculateLighting</c>): the tiles it knows whose discovered parts, sight, last explored turn or
/// shade differ, each as its level view shows it now (<see cref="IBattleViewQuery.QueryLevel"/>), the units it sees from now on and those it no longer sees. For that side's viewers only,
/// and raised only for a side that a player controls.
/// </summary>
public sealed record BattleSightChanged(BattleFaction Side, IReadOnlyList<BattleTileView> Tiles, IReadOnlyList<BattleUnitView> ShownUnits, IReadOnlyList<int> HiddenUnitIds) : ICampaignEvent
{
    /// <summary>The tiles with nothing to show, and so without a view, of which the side knows or sees something else than before, or whose light changed: the black shapes on them go, the fog of war asks for their sight, and a unit that flies there has their shade.</summary>
    public IReadOnlyList<BattleBareTile> BareTiles { get; init; } = [];

    /// <summary>The one of <see cref="ShownUnits"/> that the AI plays now (<see cref="AiUnitSelected"/>); null for none.</summary>
    public int? AiUnitId { get; init; }
}

/// <summary>
/// What stands or lies on tiles whose floor a side does not know changed, and with it the black shapes (<see cref="BattleDarkTerrain"/>) that it is shown there: a wall destroyed out of sight, an unseen UFO door, an
/// item taken away. For that side's viewers only, and raised only for a side that a player controls.
/// </summary>
public sealed record BattleDarkTerrainChanged(BattleFaction Side, IReadOnlyList<BattleDarkTile> Tiles) : ICampaignEvent;

/// <summary>X-COM's personal light went on or off (<c>TileEngine::togglePersonalLighting</c>); the shades and the sight it changes follow. For X-COM's viewers only.</summary>
public sealed record PersonalLightToggled(bool On) : ICampaignEvent;

/// <summary>
/// The items lying on a tile changed (<c>Tile::addItem</c>, <c>removeItem</c>: a drop, a throw that landed, a pick-up, a corpse, a spawned or destroyed item, the body of a unit that woke up):
/// what lies there now, in the tile's order, none for a tile emptied. An item that comes to lie on several tiles within one action (it falls to a floor) is told where it ends.
/// </summary>
public sealed record TileItemsChanged(BattlePosition Position, IReadOnlyList<BattleTileItemView> Items) : ICampaignEvent;

/// <summary>
/// The items a side is shown (<see cref="IBattleViewQuery.QueryItems"/>) changed since the event before: those with another value (ammunition, fuse, charges, who carries it) and those shown from now on,
/// each as the view has it now, and those no longer shown (destroyed, spent, or in the hands of another side). For that side's viewers only, and raised only for a side that a player controls.
/// </summary>
public sealed record BattleItemsChanged(BattleFaction Side, IReadOnlyList<BattleItemView> Items, IReadOnlyList<int> HiddenItemIds) : ICampaignEvent;

/// <summary>
/// The units a side is shown (<see cref="IBattleViewQuery"/>'s overview) changed since the event before, each as its view has it now: the numbers of its own units, and for any unit it sees the fire on it,
/// what it holds, whom it fights for and who commands it, where it faces, its pose and look, whether it is out and where such a unit's body is now. Where a unit stands does not raise it: the events of
/// what it does say so (a step, a fall, a death, a revival), and a unit that comes into sight is whole in <see cref="BattleSightChanged"/>. For that side's viewers only, and raised only for a side that
/// a player controls.
/// </summary>
public sealed record BattleUnitsChanged(BattleFaction Side, IReadOnlyList<BattleUnitView> Units) : ICampaignEvent;

/// <summary>
/// A unit came into the battle (<c>spawnNewUnit</c>, <c>convertUnit</c>, a wave of reinforcements): where it stands and the direction it faces. For who sees it as it comes; a side that
/// finds it later is told by its sight alone. The unit itself follows in <see cref="BattleSightChanged"/>.
/// </summary>
public sealed record UnitSpawned(int UnitId, BattlePosition Position, int Direction) : ICampaignEvent;

/// <summary>
/// An unconscious unit woke up and stands again (<c>reviveUnconsciousUnits</c>: after a blast or a hit, a medikit, at a new turn): where, which may be a tile beside the one it lay on, and the
/// direction it faces. Its body leaves its tile with <see cref="TileItemsChanged"/>, which follows.
/// </summary>
public sealed record UnitRevived(int UnitId, BattlePosition Position, int Direction) : ICampaignEvent;

/// <summary>A unit on its feet started burning (<c>BattleUnit::damage</c> set its fire): the turns it burns for. A body that catches fire shows no flames: its mark and its own side's values tell it.</summary>
public sealed record UnitIgnited(int UnitId, int Turns) : ICampaignEvent;

/// <summary>
/// A shot left the weapon (<c>ProjectileFlyBState::createNewProjectile</c>, after the ammunition was spent): the unit, the weapon, the ammunition item it fired
/// (the weapon itself for a self-fed one), the kind of shot, the voxels of the flight over the tiles the viewer's side saw when it was fired (all of them on the
/// viewer's own turn; otherwise the list can be empty or have gaps, and its last voxel need not be where the flight ended) and what it ended in (the
/// reference's <c>VoxelType</c>: -1 empty, 0 floor, 1 west wall, 2 north wall, 3 object, 4 unit, 5 out of the map). The impact follows as the blast or the hit.
/// </summary>
public sealed record UnitFired(int UnitId, int ItemId, int AmmoItemId, BattleAimKind Kind, IReadOnlyList<BattlePosition> Trajectory, int Impact) : ICampaignEvent
{
    /// <summary>How the projectile looks and flies; null for a viewer whose side saw none of its voxels.</summary>
    public BattleProjectileLook? Look { get; init; }

    /// <summary>The stretches of the flight that the viewer's side does not see, in their order: the projectile takes its time for them.</summary>
    public IReadOnlyList<BattleFlightGap> Gaps { get; init; } = [];

    /// <summary>How a projectile flies of which the side sees nothing; null for one with a <see cref="Look"/>.</summary>
    public BattleUnseenFlight? Unseen { get; init; }

    /// <summary>For each voxel of <see cref="Trajectory"/> where its shadow falls and what covers it, masked with it.</summary>
    public IReadOnlyList<BattleVoxelCover> Covers { get; init; } = [];

    /// <summary>
    /// The sound of the shot (<c>getFireSound</c>: one of the ammunition's, or of the weapon's when the ammunition has none, drawn by the host), or the mod's <c>ITEM_THROW</c> for a throw; null for none.
    /// The reference plays it for an unseen shot too.
    /// </summary>
    public BattleSound? FireSound { get; init; }

    /// <summary>The mod's <c>ITEM_DROP</c> where a throw lands, whatever the item does there; null for a shot.</summary>
    public BattleSound? LandingSound { get; init; }

    /// <summary>
    /// No shot of the same action follows, so the unit lowers its weapon after the impact (<c>noMoreShotsToShoot</c>); false for a launch that flies on from a waypoint. A burst that something stops
    /// early ends with a shot that has false here.
    /// </summary>
    public bool IsLast { get; init; }

    /// <summary>The roll of the realistic accuracy, while an option shows it, for X-COM's viewers (whose screen the reference writes it on) and the shooter's own side; else null.</summary>
    public BattleAccuracyRoll? Roll { get; init; }
}

/// <summary>
/// An attack that turned its unit stopped before it fired (<c>ProjectileFlyBState::init</c>'s checks, or the turn running out of time units): the reason is the
/// reference's message key (<c>STR_NOT_ENOUGH_TIME_UNITS</c>, <c>STR_NO_AMMUNITION_LOADED</c>, <c>STR_OUT_OF_RANGE</c>, <c>STR_NO_LINE_OF_FIRE</c>, <c>STR_NO_TRAJECTORY</c>); empty when
/// the reference gives none. An attack that stops before changing anything is a refusal instead. A shot that did fire raises it too after its last event when the action
/// ended with a message (<c>popState</c> shows it whatever the outcome): <c>STR_FAILED_CQB_CHECK</c> after a failed close quarters check on the player's turn, or
/// <c>STR_NO_LINE_OF_FIRE</c> / <c>STR_NO_TRAJECTORY</c> for a later shot of a burst. A panicking unit's arcing shot without an arc raises it too, with no reason,
/// when it has <see cref="Obstacles"/> to show.
/// </summary>
public sealed record UnitAttackStopped(int UnitId, int ItemId, BattleAimKind Kind, string Reason) : ICampaignEvent
{
    /// <summary>
    /// What stopped the lines of the first shot or the arcs of a throw of X-COM's unit on its turn, as its side knows it (<c>Map::enableObstacles</c>); empty for any other reason. An attack that is
    /// refused raises no event: <see cref="BattleAimView.Obstacles"/> has the same.
    /// </summary>
    public IReadOnlyList<BattleObstacleView> Obstacles { get; init; } = [];
}

/// <summary>
/// A close quarters combat check failed before a shot (the mod's <c>enableCloseQuartersCombat</c>): the shooter, the neighbour who struck first, the tile the shot is
/// turned to (the shooter's own, or one level up, when the roll said so), the direction the shooter now faces (its turret's for a turret unit; the turn is free) and the time units
/// and energy the neighbour paid.
/// </summary>
public sealed record UnitCloseQuartersFailed(int UnitId, int DefenderId, BattlePosition Target, int Direction, int DefenderTimeUnitsSpent, int DefenderEnergySpent) : ICampaignEvent;

/// <summary>
/// A melee hit was struck (<c>ExplosionBState</c> for <c>BA_HIT</c>, after the roll): the unit that struck (-1 for none), its weapon, the unit it struck at (-1 for terrain or
/// nobody), the voxel of the strike (null for a viewer whose side does not see its tile), the tile part a terrain attack named (0 for a unit) and whether it hit. Raised before the damage of a hit.
/// </summary>
public sealed record UnitMeleeAttacked(int UnitId, int ItemId, int TargetUnitId, BattlePosition? Voxel, int TerrainPart, bool Hit) : ICampaignEvent
{
    /// <summary>The animation at <see cref="Voxel"/>, a hit's or a miss's; null for none, or for a viewer whose side does not see the tile.</summary>
    public BattleImpactLook? Look { get; init; }

    /// <summary>The sound of the strike, and the one after its animation when it does damage (<c>meleeHitSound</c>).</summary>
    public BattleSound? Sound { get; init; }
    public BattleSound? HitSound { get; init; }

    /// <summary>The time of the animation for a viewer whose side sees one of the units but not the tile; else nothing.</summary>
    public BattleUnseenTime Time { get; init; }
}

/// <summary>
/// A psi attack was made (<c>TileEngine::psiAttack</c>, from <c>ExplosionBState</c>): the attacker (-1 for none), the weapon, the unit it was made at and the kind of
/// action (a psi amp's panic, mind control or use; a shot whose damage item is a psi amplifier), and whether it succeeded. Raised before the effects of a success.
/// </summary>
public sealed record UnitPsiAttacked(int UnitId, int ItemId, int TargetUnitId, BattleAimKind Kind, bool Success) : ICampaignEvent
{
    /// <summary>Where the animation is; null for a viewer whose side does not see the tile. A psi amp's use has its own effect instead: the <see cref="BattleExploded"/> or <see cref="AttackLanded"/> that follows.</summary>
    public BattlePosition? Voxel { get; init; }
    public BattleImpactLook? Look { get; init; }
    public BattleSound? Sound { get; init; }

    /// <summary>The time of the animation for a viewer whose side sees one of the units but not the tile; else nothing.</summary>
    public BattleUnseenTime Time { get; init; }
}

/// <summary>A mind control succeeded (<c>BA_MINDCONTROL</c>): the unit now fights for <see cref="Faction"/>, commanded through the controller's slot (-1 for the AI) until that faction's next turn starts (a hostile unit turned neutral: X-COM's).</summary>
public sealed record UnitMindControlled(int UnitId, int ControllerUnitId, BattleFaction Faction, int ControllerSlot) : ICampaignEvent;
