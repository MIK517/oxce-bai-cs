using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// How the battle's outcomes look and sound (ADR 0055, "Payload fields"): the animations and sounds that <c>ExplosionBState</c>, <c>UnitDieBState</c>, <c>UnitWalkBState</c> and <c>UnitTurnBState</c> choose from the
/// rules, for the events. Nothing here changes the battle or draws from its streams.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>A unit's gender in a save (<c>GENDER_FEMALE</c>).</summary>
    private const int FemaleGender = 1;

    private const int BlastFrames = 8;

    /// <summary>The power up to which a blast sounds small.</summary>
    private const int SmallExplosionPower = 80;

    /// <summary>The chain of terrain explosions after which the blasts run at full speed.</summary>
    private const int LongExplosionChain = 6;

    private RuntimeBattlePresentation Constants => RequiredRules.Battle.Presentation;

    /// <summary>The sound at a tile, or with no tile one played without a place; null for no sound (below 0).</summary>
    private static BattleSound? SoundAt(int index, BattlePosition? tile) => index < 0 ? null : new BattleSound(index, tile is { } at ? at.X - at.Y : null);

    /// <summary><c>ExplosionBState::optValue</c>: the new value when there is one (not -1).</summary>
    private static int Optional(int value, int next) => next != -1 ? next : value;

    private static RuntimeItemAnimation Optional(RuntimeItemAnimation value, RuntimeItemAnimation next) => new(Optional(value.Sprite, next.Sprite), Optional(value.Frames, next.Frames));

    /// <summary>The milliseconds of a frame: half of <c>DEFAULT_ANIM_SPEED</c>, ten less for each point of the item's <c>explosionSpeed</c>, never under 1.</summary>
    private static int FrameInterval(int explosionSpeed) => Math.Max(1, 50 - 10 * explosionSpeed);

    /// <summary>The animation and sound of a blast (<c>ExplosionBState::init</c>): the item's, or the mod's for a terrain explosion; <paramref name="chain"/> counts the terrain explosions before it.</summary>
    private (BattleImpactLook Look, BattleSound? Sound) BlastEffect(BattleItem? item, int power, int chain)
    {
        var rule = item?.BattleRule.Presentation;
        if (rule is { PowerForAnimation: > 0 }) power = rule.PowerForAnimation;
        var animation = rule?.Hit ?? new RuntimeItemAnimation(Constants.ExplosionSprite, -1);
        var sound = power <= SmallExplosionPower ? Constants.SmallExplosionSound : Constants.LargeExplosionSound;
        if (rule is not null) sound = Optional(sound, DrawSound(rule.ExplosionHitSounds));
        var frames = animation.Frames > 0 ? animation.Frames : BlastFrames;
        // The depths' sprites are the ones before the surface's.
        var sprite = Depth > 0 ? animation.Sprite - frames : animation.Sprite;
        return (new BattleImpactLook(BattleImpactKind.Blast, sprite, frames, chain > LongExplosionChain ? 1 : FrameInterval(rule?.ExplosionSpeed ?? 0), power), SoundAt(sound, null));
    }

    /// <summary>
    /// The animation and sound of an impact that is no blast (<c>ExplosionBState::init</c>'s bullet hit): a hit's from the weapon and then the ammunition it strikes with, a psi attack's from the weapon, any other from the
    /// item that does the damage; a miss replaces what the rules give for it. No animation is no look.
    /// </summary>
    private (BattleImpactLook? Look, BattleSound? Sound) ImpactEffect(BattleItem weaponItem, BattleItem damageItem, BattlePosition voxel, bool hit, bool psi, bool miss)
    {
        var item = damageItem.BattleRule.Presentation;
        var weapon = weaponItem.BattleRule.Presentation;
        var ammo = weaponItem != damageItem ? item : null;
        RuntimeItemAnimation animation;
        int sound;
        if (psi)
        {
            animation = Optional(weapon.Melee, weapon.Psi);
            sound = Optional(DrawSound(weapon.HitSounds), DrawSound(weapon.PsiSounds));
            if (miss)
            {
                animation = Optional(Optional(animation, weapon.MeleeMiss), weapon.PsiMiss);
                sound = Optional(Optional(sound, DrawSound(weapon.HitMissSounds)), DrawSound(weapon.PsiMissSounds));
            }
        }
        else if (hit)
        {
            animation = weapon.Melee;
            sound = MeleeSound(weapon);
            if (ammo is not null)
            {
                animation = Optional(animation, ammo.Melee);
                sound = Optional(sound, MeleeSound(ammo));
            }
            if (miss)
            {
                animation = Optional(animation, weapon.MeleeMiss);
                sound = Optional(sound, DrawSound(weapon.MeleeMissSounds));
                if (ammo is not null)
                {
                    animation = Optional(animation, ammo.MeleeMiss);
                    sound = Optional(sound, DrawSound(ammo.MeleeMissSounds));
                }
            }
        }
        else
        {
            animation = item.Hit;
            sound = DrawSound(item.HitSounds);
            if (miss)
            {
                animation = Optional(animation, item.HitMiss);
                sound = Optional(sound, DrawSound(item.HitMissSounds));
            }
        }

        var kind = hit || psi ? BattleImpactKind.Strike : BattleImpactKind.Hit;
        var look = animation.Sprite == -1 ? null
            : new BattleImpactLook(kind, animation.Sprite, animation.Frames > 0 ? animation.Frames : kind == BattleImpactKind.Strike ? 4 : 10, FrameInterval(item.ExplosionSpeed));
        return (look, SoundAt(sound, BattleGeometry.TileOfVoxel(voxel)));
    }

    /// <summary><c>RuleItem::getMeleeSound</c>: sound 39 for an item that lists none, so ammunition without a sound of its own plays that one over the weapon's.</summary>
    private int MeleeSound(RuntimeItemPresentation item) => item.MeleeSounds.Count == 0 ? RuntimeItemPresentation.DefaultMeleeSound : DrawSound(item.MeleeSounds);

    /// <summary>The second sound of a hit that did damage, after its animation (<c>ExplosionBState::explode</c>'s <c>getMeleeHitSound</c>).</summary>
    private BattleSound? MeleeHitSound(BattleItem weaponItem, BattleItem damageItem, BattlePosition voxel)
    {
        var sound = DrawSound(weaponItem.BattleRule.Presentation.MeleeHitSounds);
        if (weaponItem != damageItem) sound = Optional(sound, DrawSound(damageItem.BattleRule.Presentation.MeleeHitSounds));
        return SoundAt(sound, BattleGeometry.TileOfVoxel(voxel));
    }

    /// <summary>The sound of the door a unit opened, where the unit stands (<c>UnitWalkBState::think</c>, <c>UnitTurnBState::init</c>).</summary>
    internal BattleSound? DoorSound(BattleUnit unit, BattleDoorResult door) => door switch
    {
        BattleDoorResult.Opened => SoundAt(Constants.DoorOpenSound, unit.Position),
        BattleDoorResult.UfoDoorOpened => SoundAt(Constants.SlidingDoorOpenSound, unit.Position),
        _ => null,
    };

    /// <summary>
    /// The state of a unit that goes down starts to think: how it shows and sounds from here on (ADR 0055). One without a tile, a body that is carried or lies there, has nothing to show, and is only heard.
    /// </summary>
    private void TellCollapse(PendingDeath death)
    {
        var unit = death.Unit;
        var sound = DeathSound(death);
        if (unit.Position is null)
        {
            if (sound is { } cry) Events.Add(new BattleSoundHeard(cry));
            return;
        }
        // (getRespawn runs through the collapse's frames at once.)
        var frames = unit.IsOut || unit.Respawn ? 0 : CollapseFrames(unit);
        var overkill = OverKillDamage(unit);
        Events.Add(new UnitCollapsed(unit.Id)
        {
            Sound = sound,
            Frames = frames,
            Instant = unit.IsOut,
            Turns = unit.IsOut ? 0 : UnitCollapsed.Direction - unit.Direction & 7,
            Burn = overkill == 0 ? [] : Array.AsReadOnly([.. Enumerable.Range(0, frames).Select(frame => BurnShade(overkill, unit.Stats.Health, frame, frames))]),
        });
    }

    /// <summary>How far a unit is burnt before it collapses, when its falling phase is 0.</summary>
    private int StandingBurn(BattleUnit unit) => BurnShade(OverKillDamage(unit), unit.Stats.Health, 0, CollapseFrames(unit));

    /// <summary>The frames of a unit's collapse, at least one: with an armor of <c>deathFrames: 0</c> the reference divides by zero, or never ends the collapse (ADR 0055).</summary>
    private static int CollapseFrames(BattleUnit unit) => Math.Max(1, unit.Armor!.Script.DeathFrames);

    /// <summary><c>UnitSprite::draw</c>: how far a frame of the collapse is burnt by the damage that was too much.</summary>
    internal static int BurnShade(int overkill, int maxHealth, int frame, int frames) => overkill == 0 ? 0
        : overkill > maxHealth ? BurnShades * (frame + 1) / frames : BurnShades * overkill * (frame + 1) / frames / maxHealth;

    private const int BurnShades = 16;

    /// <summary>
    /// The sound of a death (<c>UnitDieBState::playDeathSound</c>): the armor's by gender, else the soldier's or the unit's. A unit that is out when its state thinks makes one only when no direct damage
    /// killed it (the state's last branch); a stun has none (<see cref="PendingDeath.NoSound"/>).
    /// </summary>
    private BattleSound? DeathSound(PendingDeath death)
    {
        var unit = death.Unit;
        if (death.NoSound || IsBeforeGame || unit.IsOut && death.Type.IsDirect) return null;
        var female = unit.Gender == FemaleGender;
        var sounds = ArmorOf(unit).Presentation.DeathSounds.For(female);
        if (sounds.Count == 0)
            sounds = unit.SoldierId is null ? unit.UnitRule?.DeathSounds ?? []
                : RequiredRules.Battle.Equipment.SoldierDeathSounds.TryGetValue(unit.UnitType, out var soldier) ? soldier.For(female) : [];
        // (Units that one blast kills pick from the same state of the stream: their IDs tell their picks apart.)
        return SoundAt(DrawSound(sounds, unit.Id), RestingPosition(unit));
    }

    /// <summary>What the client needs for the sounds of a step from one tile to another (<c>UnitWalkBState::playMovementSound</c>).</summary>
    private BattleStepSounds StepSounds(BattleUnit unit, BattlePosition from, BattlePosition to, (bool From, bool To) walks, BattleActionMove move)
    {
        var sound = ArmorOf(unit).Presentation.MoveSound;
        // (A soldier's rule has no move sound.)
        if (sound == -1 && unit.SoldierId is null) sound = unit.UnitRule?.MoveSound ?? -1;
        return new BattleStepSounds(sound, FootstepAt(from), FootstepAt(to), walks.From, walks.To, unit.MovementType == MovementTypeFly, (BattleMoveKind)move, Constants.WalkSound, Constants.FlyingSound);
    }

    /// <summary><c>Tile::getFootstepSound</c>: the object's when it is no big wall and has one, else the floor's; over a hole the object's that fills the tile below.</summary>
    private int FootstepAt(BattlePosition position)
    {
        var tile = Map.TileIndex(position);
        var floor = Map.MapData(tile, BattleTilePart.Floor);
        var item = Map.MapData(tile, BattleTilePart.ObjectPart);
        if (item is { BigWall: <= 1, FootstepSound: > -1 }) return item.FootstepSound;
        if (floor is not null) return floor.FootstepSound;
        if (item is null && position.Z > 0)
        {
            var below = Map.TileIndex(position with { Z = position.Z - 1 });
            if (Map.TerrainLevel(below) == -24 && Map.MapData(below, BattleTilePart.ObjectPart) is { } step) return step.FootstepSound;
        }
        return -1;
    }
}
