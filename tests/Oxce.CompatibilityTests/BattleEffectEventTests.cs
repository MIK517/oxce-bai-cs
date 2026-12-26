using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 3 S6: how the battle's outcomes look and sound in its events (<c>ExplosionBState::init</c> and <c>explode</c>, <c>UnitDieBState::playDeathSound</c>, <c>UnitWalkBState::playMovementSound</c>, the
/// doors, <c>UnitFallBState</c>), what a side that sees nothing of them hears, and the free turns. The arenas are those of the tests of the rules themselves.
/// </summary>
public sealed class BattleEffectEventTests
{
    private const string Flat3 = "\ndamageAlter: {RandomType: 3}";
    private const string GunText = "- type: GUN\n    battleType: 1\n    compatibleAmmo: [CLIP]\n    weight: 1";
    private const string Butt = "meleePower: 30\ncostMelee: {time: 20}\naccuracyMelee: 100\nmeleeType: 1\nmeleeAlter: {RandomType: 3}";
    private const string SuitText = "  - type: SUIT\n";
    private const string AlienText = "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n";
    private const string SmallArmorText = "  - type: SMALL_VEHICLE_ARMOR\n";

    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    private static BattlePosition Center(int x, int y) => new(x * 16 + 8, y * 16 + 8, 12);

    private static BattleSound Heard(int index, int x, int y) => new(index, x - y);

    private static string Extended(string rules, string at, string keys) => keys.Length == 0 ? rules : Replaced(rules, at, at + keys);

    // ---- a blast ----

    /// <summary>The event of a grenade that goes off at (20, 18), away from everyone.</summary>
    private static BattleExploded Blast(string keys, int depth = 0, string global = "")
    {
        var arena = Duel(grenade: "damageType: 3" + Flat3 + "\n" + keys, global: global);
        arena.Battle.Depth = depth;
        var grenade = arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "GRENADE"), At(20, 18));
        var random = new SplitMix64RandomSource(7);
        arena.Battle.Random = random;
        var seedless = new ScriptedDraws();
        arena.Battle.Seedless = seedless;
        arena.Battle.PushExplosion(new BattleAttack(BattleActionType.Throw, arena.Soldier, grenade, grenade), Center(20, 18));
        arena.Battle.RunStates();
        Assert.Empty(seedless.Calls);
        return Assert.Single(arena.Battle.Events.Of<BattleExploded>());
    }

    [Fact]
    public void ABlastHasTheItemsAnimationAndSoundOrTheModsByItsPower()
    {
        var small = Blast("power: 80");
        Assert.Equal((new BattleImpactLook(BattleImpactKind.Blast, 0, 8, 50, 80), new BattleSound(2, null), false), (small.Look, small.Sound, small.Chained));
        Assert.Equal(5, Blast("power: 81").Sound!.Value.Index);
        var own = Blast("power: 80\nexplosionHitSound: 7\nhitAnimation: 16\nhitAnimFrames: 3\nexplosionSpeed: 2");
        Assert.Equal((new BattleImpactLook(BattleImpactKind.Blast, 16, 3, 30, 80), new BattleSound(7, null)), (own.Look, own.Sound));
        // The depths' frames come before the surface's, and the interval never falls under a millisecond.
        Assert.Equal((13, 1), (Blast("power: 80\nhitAnimation: 16\nhitAnimFrames: 3\nexplosionSpeed: 5", depth: 2).Look!.Sprite, Blast("power: 80\nexplosionSpeed: 5").Look!.Interval));
        // powerForAnimation shows and sounds another power, and changes none.
        var shown = Blast("power: 100\npowerForAnimation: 10");
        Assert.Equal((100, 10, 2), (shown.Power, shown.Look!.Power, shown.Sound!.Value.Index));
        var mod = "constants:\n  - smallExplosion: 11\n    largeExplosion: 12";
        Assert.Equal((11, 12), (Blast("power: 80", global: mod).Sound!.Value.Index, Blast("power: 81", global: mod).Sound!.Value.Index));
        Assert.Null(Blast("power: 80", global: "constants:\n  - smallExplosion: -1").Sound);
    }

    [Fact]
    public void AChainOfTerrainExplosionsSaysThatItFollowsAndSpeedsUpAfterTheSixth()
    {
        var arena = Duel(grenade: "damageType: 3" + Flat3 + "\npower: 80\nhitAnimation: 24\nexplosionHitSound: 9", global: "constants:\n  - explosionOffset: 5");
        for (var x = 18; x < 27; x++) arena.Put(x, 20, 0, BattleTilePart.ObjectPart, Powder);
        var grenade = arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "GRENADE"), At(14, 20));
        arena.Battle.PushExplosion(new BattleAttack(BattleActionType.Throw, arena.Soldier, grenade, grenade), Center(14, 20));
        arena.Battle.RunStates();
        var blasts = arena.Battle.Events.Of<BattleExploded>().ToList();
        Assert.Equal(10, blasts.Count);
        Assert.Equal([false, .. Enumerable.Repeat(true, 9)], blasts.Select(static blast => blast.Chained));
        Assert.Equal([50, 50, 50, 50, 50, 50, 50, 1, 1, 1], blasts.Select(static blast => blast.Look!.Interval));
        // Terrain has the mod's sprites and sounds, whatever the item before it had.
        Assert.Equal((24, 9), (blasts[0].Look!.Sprite, blasts[0].Sound!.Value.Index));
        Assert.All(blasts.Skip(1), static blast => Assert.Equal((5, 8, 2), (blast.Look!.Sprite, blast.Look.Frames, blast.Sound!.Value.Index)));
    }

    [Fact]
    public void ABlastsLookGivesTheNumberSpreadAndDelaysOfItsSprites()
    {
        var look = new BattleImpactLook(BattleImpactKind.Blast, 0, 8, 50, 80);
        // 80 / 5 sprites, three of which start together after the first.
        Assert.Equal((16, 40), (look.Sprites, look.Spread));
        Assert.Equal([0, 0, 0, 0, 1, 1, 1, 2], Enumerable.Range(0, 8).Select(look.DelayOf));
        var weak = look with { Power = 4 };
        Assert.Equal((1, 2, 1), (weak.Sprites, weak.Spread, weak.DelayOf(2)));
        Assert.Equal(1, (look with { Kind = BattleImpactKind.Hit }).Sprites);
    }

    // ---- a bullet's hit ----

    [Fact]
    public void AHitHasTheAmmunitionsAnimationAndSoundWhereItEnds()
    {
        const string Looks = "\nhitAnimation: 30\nhitAnimFrames: 6\nhitSound: 13\nexplosionSpeed: 1\nhitMissAnimation: 40\nhitMissSound: 14";
        AttackLanded Landed(string clip, string gun = "")
        {
            var (arena, held, round) = BattleShootingTests.Load(gun: "costAimed: {time: 30}\naccuracyAimed: 100\nhitAnimation: 1\nhitSound: 2" + gun, clip: "damageType: 1" + Flat3 + clip);
            Assert.Null(BattleShootingTests.Fire(arena, held));
            var events = arena.Battle.Events.Drain();
            var landed = Assert.IsType<AttackLanded>(events[1]);
            Assert.Equal((arena.Soldier.Id, held.Id, round.Id, ((UnitFired)events[0]).Trajectory[^1]), (landed.UnitId, landed.ItemId, landed.AmmoItemId, landed.Voxel));
            return landed;
        }

        var hit = Landed("\npower: 10" + Looks);
        Assert.Equal((new BattleImpactLook(BattleImpactKind.Hit, 30, 6, 40), Heard(13, 15, 10)), (hit.Look, hit.Sound));
        // Ammunition without power is no miss, and ten frames is the set's own number.
        var weak = Landed("\npower: 0\nhitAnimation: 30\nhitSound: 13\nhitMissSound: 14");
        Assert.Equal((new BattleImpactLook(BattleImpactKind.Hit, 30, 10, 50), Heard(13, 15, 10)), (weak.Look, weak.Sound));
    }

    [Fact]
    public void AFirearmThatIsItsOwnAmmunitionAndHasNoPowerMisses()
    {
        AttackLanded Landed(string gun)
        {
            var arena = Duel(gun: "damageType: 1\nhitAnimation: 30\nhitSound: 13" + gun);
            var weapon = Shot(arena).Gun;
            arena.Battle.PushExplosion(new BattleAttack(BattleActionType.AimedShot, arena.Soldier, weapon, weapon), Center(20, 18));
            arena.Battle.RunStates();
            return Assert.Single(arena.Battle.Events.Of<AttackLanded>());
        }

        const string Miss = "\nhitMissAnimation: 40\nhitMissAnimFrames: 3\nhitMissSound: 14";
        var missed = Landed("\npower: 0" + Miss);
        Assert.Equal((new BattleImpactLook(BattleImpactKind.Hit, 40, 3, 50), Heard(14, 20, 18)), (missed.Look, missed.Sound));
        Assert.Equal((30, 13), (Landed("\npower: 1" + Miss).Look!.Sprite, Landed("\npower: 1" + Miss).Sound!.Value.Index));
        // What the miss does not give stays the hit's.
        Assert.Equal((30, 13), (Landed("\npower: 0").Look!.Sprite, Landed("\npower: 0").Sound!.Value.Index));
    }

    [Fact]
    public void AHitWithNeitherAnimationNorSoundTellsNothing()
    {
        var (arena, gun, _) = BattleShootingTests.Load(clip: "power: 10\ndamageType: 1\nhitAnimation: -1" + Flat3);
        Assert.Null(BattleShootingTests.Fire(arena, gun));
        Assert.Empty(arena.Battle.Events.Of<AttackLanded>());
        Assert.NotEmpty(arena.Battle.Events.Of<UnitHit>());
    }

    // ---- melee ----

    private static UnitMeleeAttacked Strike(Arena arena, int draw = 0)
    {
        arena.Battle.Random = new ScriptedDraws(draw);
        Assert.Null(arena.Battle.MeleeAttackAction(BattleResearchGate.Everything, arena.Soldier.Id, Shot(arena).Gun.Id, false));
        Assert.Empty(arena.Battle.Events.Of<AttackLanded>());
        return Assert.Single(arena.Battle.Events.Of<UnitMeleeAttacked>());
    }

    [Fact]
    public void AStrikeHasTheWeaponsAnimationAndSoundsAndASecondSoundWhenItHurts()
    {
        var plain = Strike(BattleMeleeTests.Arm());
        Assert.Equal((new BattleImpactLook(BattleImpactKind.Strike, 0, 4, 50), Heard(39, 11, 10), null), (plain.Look, plain.Sound, plain.HitSound));
        const string Looks = "\nmeleeAnimation: 12\nmeleeAnimFrames: 5\nmeleeSound: 6\nmeleeHitSound: 7\nmeleeMissAnimation: 20\nmeleeMissSound: 8";
        var hit = Strike(BattleMeleeTests.Arm(gun: Butt + Looks));
        Assert.Equal((new BattleImpactLook(BattleImpactKind.Strike, 12, 5, 50), Heard(6, 11, 10), Heard(7, 11, 10)), (hit.Look, hit.Sound, hit.HitSound));
        var missed = Strike(BattleMeleeTests.Arm(gun: Butt.Replace("accuracyMelee: 100", "accuracyMelee: 50", StringComparison.Ordinal) + Looks), draw: 99);
        Assert.Equal((new BattleImpactLook(BattleImpactKind.Strike, 20, 5, 50), Heard(8, 11, 10), null), (missed.Look, missed.Sound, missed.HitSound));
    }

    [Fact]
    public void TheAmmunitionAStrikeUsesReplacesTheWeaponsLookWithItsDefaultSoundToo()
    {
        const string Weapon = "    meleeAnimation: 12\n    meleeSound: 6\n    meleeHitSound: 7\n";
        // getMeleeSound gives 39 for ammunition that lists none, which is a sound as good as any other.
        var bare = Strike(BattleMeleeTests.Rod(gunExtra: Weapon, clipExtra: "    meleeAnimation: -1\n"));
        Assert.Equal((12, 39, 7), (bare.Look!.Sprite, bare.Sound!.Value.Index, bare.HitSound!.Value.Index));
        var own = Strike(BattleMeleeTests.Rod(gunExtra: Weapon, clipExtra: "    meleeAnimation: 16\n    meleeSound: 9\n    meleeHitSound: 10\n    explosionSpeed: 3\n"));
        Assert.Equal((new BattleImpactLook(BattleImpactKind.Strike, 16, 4, 20), 9, 10), (own.Look, own.Sound!.Value.Index, own.HitSound!.Value.Index));
        // A miss asks the weapon, then the ammunition.
        foreach (var (clip, sprite, sound) in new[] { ("", 20, 8), ("    meleeMissAnimation: 24\n    meleeMissSound: 11\n", 24, 11) })
        {
            var arena = BattleMeleeTests.Rod(gunExtra: Weapon + "    meleeMissAnimation: 20\n    meleeMissSound: 8\n", clipExtra: clip);
            arena.Soldier.Stats = arena.Soldier.Stats with { Melee = 50 };
            var missed = Strike(arena, draw: 99);
            Assert.Equal((sprite, sound, null), (missed.Look!.Sprite, missed.Sound!.Value.Index, missed.HitSound));
        }
    }

    // ---- psi ----

    private const string PsiLooks = "\n    psiAnimation: 12\n    psiAnimFrames: 6\n    psiSound: 6\n    psiMissAnimation: 20\n    psiMissSound: 8";

    private static UnitPsiAttacked Attack(string looks, int roll, BattleAimKind kind = BattleAimKind.Panic)
    {
        var (arena, amp) = BattlePsiTests.Psi(BattlePsiTests.Amp + looks);
        arena.Battle.Random = new ScriptedDraws(roll);
        Assert.Null(BattlePsiTests.Act(arena, amp, kind));
        Assert.Empty(arena.Battle.Events.Of<AttackLanded>());
        var attacked = Assert.Single(arena.Battle.Events.Of<UnitPsiAttacked>());
        Assert.Equal(roll == 10, attacked.Success);
        return attacked;
    }

    [Fact]
    public void APsiAttackHasTheAmpsAnimationAndSoundAtItsTargetAndAFailedOneItsMiss()
    {
        var hit = Attack(PsiLooks, 10);
        Assert.Equal((new BattleImpactLook(BattleImpactKind.Strike, 12, 6, 50), Heard(6, 15, 10)), (hit.Look, hit.Sound));
        Assert.Equal(At(15, 10), BattleGeometry.TileOfVoxel(hit.Voxel!.Value));
        var missed = Attack(PsiLooks, 0);
        Assert.Equal((new BattleImpactLook(BattleImpactKind.Strike, 20, 6, 50), Heard(8, 15, 10)), (missed.Look, missed.Sound));
        // The melee animation, the bullet's hit sound and the misses of both stand in for what the amp does not give.
        const string Others = "\n    meleeAnimation: 14\n    hitSound: 3\n    meleeMissAnimation: 22\n    hitMissSound: 4";
        Assert.Equal((14, 3), (Attack(Others, 10).Look!.Sprite, Attack(Others, 10).Sound!.Value.Index));
        Assert.Equal((22, 4), (Attack(Others, 0).Look!.Sprite, Attack(Others, 0).Sound!.Value.Index));
        Assert.Null(Attack("", 10).Sound);
    }

    [Fact]
    public void AUseShowsItsEffectInAnEventOfItsOwn()
    {
        var (arena, amp) = BattlePsiTests.Psi(BattlePsiTests.Amp + PsiLooks + "\n    psiAttackName: STR_PSI_STUFF\n    costUse: {time: 30}\n    power: 40\n    damageType: 1\n    damageAlter: {RandomType: 3}\n    hitAnimation: 30\n    hitSound: 13");
        Assert.Null(BattlePsiTests.Act(arena, amp, BattleAimKind.Use));
        var events = arena.Battle.Events.Drain();
        var attacked = Assert.IsType<UnitPsiAttacked>(events[0]);
        Assert.Equal((null, null, null), (attacked.Voxel, attacked.Look, attacked.Sound));
        var landed = Assert.Single(events.OfType<AttackLanded>());
        Assert.Equal((new BattleImpactLook(BattleImpactKind.Hit, 30, 10, 50), Heard(13, 15, 10)), (landed.Look, landed.Sound));
    }

    [Fact]
    public void APsiAttackOnNobodyShowsItsMissWhereItEnds()
    {
        var (arena, amp) = BattlePsiTests.Psi(BattlePsiTests.Amp + PsiLooks);
        arena.Battle.PushExplosion(new BattleAttack(BattleActionType.Panic, arena.Soldier, amp, amp), Center(20, 18));
        arena.Battle.RunStates();
        Assert.Empty(arena.Battle.Events.Of<UnitPsiAttacked>());
        Assert.Equal(new AttackLanded(arena.Soldier.Id, amp.Id, amp.Id, Center(20, 18), new BattleImpactLook(BattleImpactKind.Strike, 20, 6, 50), Heard(8, 20, 18)),
            Assert.Single(arena.Battle.Events.Of<AttackLanded>()));
    }

    [Fact]
    public void AShotWithPsiAmmunitionHasTheWeaponsPsiAnimationAndSoundAtTheAmmunitionsSpeed()
    {
        static UnitPsiAttacked Shoot(int roll)
        {
            var (arena, weapon) = BattlePsiTests.Psi(BattlePsiTests.Amp + PsiLooks + "\n    explosionSpeed: 1", more: static rules => rules.Replace("- type: CLIP\n",
                "- type: AMMO_PSI\n    battleType: 9\n    weight: 1\n    psiAnimation: 32\n    psiAnimFrames: 7\n    psiSound: 16\n    psiMissAnimation: 40\n    psiMissSound: 18\n    explosionSpeed: 3\n  - type: CLIP\n", StringComparison.Ordinal));
            var ammo = new BattleItem(arena.Battle.TakeItemId(), "AMMO_PSI") { IsAmmo = true, AmmoQuantity = 1 };
            arena.Battle.AddItem(ammo);
            arena.Battle.Random = new ScriptedDraws(roll);
            arena.Battle.PushExplosion(new BattleAttack(BattleActionType.AimedShot, arena.Soldier, weapon, ammo), Center(15, 10));
            arena.Battle.RunStates();
            return Assert.Single(arena.Battle.Events.Of<UnitPsiAttacked>());
        }

        var hit = Shoot(55);
        Assert.Equal((true, new BattleImpactLook(BattleImpactKind.Strike, 12, 6, 20), Heard(6, 15, 10)), (hit.Success, hit.Look, hit.Sound));
        var missed = Shoot(0);
        Assert.Equal((false, new BattleImpactLook(BattleImpactKind.Strike, 20, 6, 20), Heard(8, 15, 10)), (missed.Success, missed.Look, missed.Sound));
    }

    // ---- deaths ----

    /// <summary>The death of the soldier (a RECRUIT in a SUIT) or of the alien by a shot (or another type of damage), with the sounds the rules give.</summary>
    private static UnitCollapsed Death(bool soldier, string suit = "", string recruit = "", string unit = "", string alienArmor = "", Action<BattleUnit>? before = null, int damage = 1)
    {
        var arena = Duel(more: rules =>
        {
            rules = Extended(rules, SuitText, suit);
            rules = Extended(rules, SmallArmorText, alienArmor);
            rules = Extended(rules, AlienText, unit);
            return recruit.Length == 0 ? rules : rules + "\nsoldiers:\n  - type: RECRUIT\n" + recruit;
        });
        var (victim, killer) = soldier ? (arena.Soldier, arena.Alien) : (arena.Alien, arena.Soldier);
        var (attack, _, _) = Shot(arena, killer);
        before?.Invoke(victim);
        victim.Health = 0;
        arena.Battle.CheckForCasualties(RuntimeItemDamageRule.Predefined(damage), attack);
        Assert.Equal(new UnitDied(victim.Id, killer.Id), Assert.Single(arena.Battle.Events.Of<UnitDied>()));
        return Assert.Single(arena.Battle.Events.Of<UnitCollapsed>());
    }

    [Fact]
    public void ADeathSoundsByTheArmorsGenderThenByTheSoldiersOrTheUnitsOwn()
    {
        const string Recruit = "    deathMale: [30]\n    deathFemale: [31]\n";
        Assert.Equal(Heard(30, 10, 10), Death(true, recruit: Recruit, before: static unit => unit.Gender = 0).Sound);
        Assert.Equal(Heard(31, 10, 10), Death(true, recruit: Recruit, before: static unit => unit.Gender = 1).Sound);
        const string Suit = "    deathMale: [40]\n    deathFemale: [41]\n";
        Assert.Equal(40, Death(true, suit: Suit, recruit: Recruit, before: static unit => unit.Gender = 0).Sound!.Value.Index);
        Assert.Equal(41, Death(true, suit: Suit, recruit: Recruit, before: static unit => unit.Gender = 1).Sound!.Value.Index);
        Assert.Null(Death(true).Sound);
        const string Unit = "    deathSound: [35]\n";
        Assert.Equal(Heard(35, 15, 10), Death(false, unit: Unit).Sound);
        Assert.Equal(42, Death(false, unit: Unit, alienArmor: "    deathMale: [42]\n").Sound!.Value.Index);
        Assert.Null(Death(false).Sound);
    }

    /// <summary>getOverKillDamage: what the damage takes beyond the part of the health that the armor's overKill gives.</summary>
    [Fact]
    public void ACollapseTellsHowFarTheDamageThatWasTooMuchBurnsEachFrame()
    {
        IReadOnlyList<int> Burn(int health, int damage = 1)
        {
            var arena = Duel();
            var (attack, _, _) = Shot(arena);
            arena.Alien.Stats = arena.Alien.Stats with { Health = 40 };
            arena.Alien.Health = health;
            arena.Battle.CheckForCasualties(RuntimeItemDamageRule.Predefined(damage), attack);
            return Assert.Single(arena.Battle.Events.Of<UnitCollapsed>()).Burn;
        }

        Assert.Empty(Burn(-20));
        // 16 * 5 * (frame + 1) / 3 / 40, and no more than the whole health counts.
        Assert.Equal([0, 1, 2], Burn(-25));
        Assert.Equal([5, 10, 16], Burn(-60));
        Assert.Equal([5, 10, 16], Burn(-150));
        // The reference's own numbers of a unit of 30.
        Assert.Equal([0, 2, 8, 16, 16, 5], new[] { (0, 2), (15, 0), (15, 2), (30, 2), (90, 2), (90, 0) }.Select(static burn => BattleState.BurnShade(burn.Item1, 30, burn.Item2, 3)));
        // One that a blast took shows no frame.
        Assert.Empty(Burn(-150, RuntimeItemDamageRule.DamageHighExplosive));
    }

    /// <summary>The reference loads an armor without a frame of the collapse, and divides by zero or never ends it.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void AnArmorWithoutFramesOfTheCollapseHasOne(int frames)
    {
        var arena = Duel(more: rules => Extended(rules, SmallArmorText, $"    deathFrames: {frames}\n"));
        arena.Alien.Stats = arena.Alien.Stats with { Health = 40 };
        arena.Alien.Health = 1;
        Hurt(arena, 200, Plain with { IgnoreOverKill = false }, attack: Shot(arena).Attack);
        arena.Battle.CheckForCasualties(RuntimeItemDamageRule.Predefined(1), Shot(arena).Attack);
        var fallen = Assert.Single(arena.Battle.Events.Of<UnitCollapsed>());
        Assert.Equal((1, 1), (fallen.Frames, fallen.Burn.Count));
        Assert.Equal(16, fallen.Burn[0]);
    }

    /// <summary>However a unit is killed, its state tells its collapse once, after its death; and a hit that was too much tells how far it is burnt until then (<c>UnitSprite::draw</c> with a falling phase of 0).</summary>
    [Theory]
    [InlineData("blow", 5)]
    [InlineData("mind", 5)]
    [InlineData("flames", 0)]
    [InlineData("fire", null)]
    [InlineData("wounds", null)]
    public void AKillIsFollowedByOneCollapse(string by, int? burn)
    {
        const string Amp = "- type: GUN\n    battleType: 9\n    weight: 1\n    accuracyMindControl: 30\n    accuracyPanic: 30\n    accuracyUse: 30\n    psiAttackName: STR_PSI_STUFF\n    costUse: {time: 30}\n    power: 200" +
            "\n    damageType: 1\n    damageAlter: {RandomType: 3, IgnoreOverKill: false}";
        var (arena, amp) = by switch
        {
            "blow" => (BattleMeleeTests.Arm(gun: "meleePower: 200\ncostMelee: {time: 20}\naccuracyMelee: 100\nmeleeType: 1\nmeleeAlter: {RandomType: 3, IgnoreOverKill: false}"), null),
            "mind" => BattlePsiTests.Psi(amp: Amp),
            _ => (Duel(), (BattleItem?)null),
        };
        var (battle, alien) = (arena.Battle, arena.Alien);
        alien.Health = 1;
        switch (by)
        {
            case "blow":
                Assert.Null(battle.MeleeAttackAction(BattleResearchGate.Everything, arena.Soldier.Id, Shot(arena).Gun.Id, false));
                break;
            case "mind":
                Assert.Null(BattlePsiTests.Act(arena, amp!, BattleAimKind.Use));
                break;
            default:
                if (by == "flames") (alien.FireMaxHit, battle.Random) = (40, new ScriptedDraws(Enumerable.Repeat(9, 400).ToArray()));
                else if (by == "fire") alien.Fire = 3;
                else alien.FatalWounds[1] = 2;
                battle.Side = by == "flames" ? BattleFaction.Neutral : BattleFaction.Player;
                battle.EndTurn(BattleRestoreCampaign.From(arena.Campaign));
                break;
        }
        Assert.True(alien.Health <= 0);
        var told = battle.Events.Drain().ToList();
        var fallen = Assert.Single(told.OfType<UnitCollapsed>());
        Assert.Equal((alien.Id, 3, false), (fallen.UnitId, fallen.Frames, fallen.Instant));
        Assert.True(told.IndexOf(Assert.Single(told.OfType<UnitDied>())) < told.IndexOf(fallen));
        var hits = told.OfType<UnitHit>().Where(hit => hit.UnitId == alien.Id).ToList();
        if (burn is null) Assert.Empty(hits);
        else Assert.Equal((burn.Value, burn.Value), (Assert.Single(hits).Burn, fallen.Burn is [var first, ..] ? first : 0));
    }

    [Fact]
    public void UnitsThatDieAtOnceEachPickASoundAndLeaveTheStreamAlone()
    {
        var arena = Duel(more: static rules => Replaced(rules, AlienText, AlienText + "    deathSound: [50, 51, 52, 53, 54, 55, 56, 57]\n"));
        for (var id = 970; id < 980; id++)
        {
            var unit = new BattleUnit(id, BattleFaction.Hostile, BattleController.Ai)
            {
                Stats = arena.Alien.Stats,
                ArmorId = arena.Alien.ArmorId,
                ArmorSize = 1,
                UnitType = arena.Alien.UnitType,
                Health = 100,
                MovementType = 0,
            };
            arena.Battle.AddUnit(unit);
            arena.Battle.SetTile(unit, At(id - 960, 20));
            unit.Health = 0;
        }
        var random = new SplitMix64RandomSource(3);
        arena.Battle.Random = random;
        arena.Battle.CheckForCasualties(null, Shot(arena).Attack);
        var sounds = arena.Battle.Events.Of<UnitCollapsed>().Select(static fallen => fallen.Sound!.Value.Index).ToList();
        Assert.Equal(10, sounds.Count);
        Assert.All(sounds, static sound => Assert.InRange(sound, 50, 57));
        Assert.True(sounds.Distinct().Count() > 1);
        // (That is the state the picks came from.)
        Assert.Equal(new SplitMix64RandomSource(3).State, random.State);
    }

    [Fact]
    public void AVictimThatASecondBlastFindsBeforeItFallsCriesOutOnce()
    {
        // The terrain's explosion runs before the end that the first hit queued, and its own check finds the victim again.
        static (Arena Arena, List<BattleSound?> Cries) Hit(string clip)
        {
            var arena = Duel(clip: clip + Flat3, more: static rules => Replaced(rules, AlienText, AlienText + "    deathSound: [35]\n"));
            arena.Alien.Health = 20;
            arena.Map.SetExplosive(arena.Tile(15, 10), 60, 0);
            arena.Battle.PushExplosion(Shot(arena).Attack, Center(15, 10));
            arena.Battle.RunStates();
            Assert.Equal(clip.Contains("blastRadius", StringComparison.Ordinal) ? 1 : 2, arena.Battle.Events.Of<UnitDied>().Count);
            return (arena, [.. arena.Battle.Events.Of<UnitCollapsed>().Select(static fallen => fallen.Sound)]);
        }

        // The second one's state runs first, and the first one's finds no unit on a tile and is skipped (UnitDieBState::init).
        Assert.Equal([Heard(35, 15, 10)], Hit("power: 90\ndamageType: 1").Cries);
        // A stun that waits is silent, so the death that follows it is heard.
        var (stunned, cries) = Hit("power: 90\ndamageType: 6\nblastRadius: 0");
        Assert.Single(stunned.Battle.Events.Of<UnitKnockedOut>());
        Assert.Equal([Heard(35, 15, 10)], cries);
    }

    /// <summary>ExplosionBState::explode: the blast that the first one set off is pushed to the front, before the states of the first one's victims, of which the last found runs first (statePushNext).</summary>
    [Fact]
    public void AChainedBlastIsToldBeforeTheVictimsOfTheFirstGoDownTheLastFoundFirst()
    {
        var arena = Duel(clip: "power: 90\ndamageType: 3" + Flat3, more: static rules => rules + "\nsoldiers:\n  - type: RECRUIT\n    deathMale: [36]\n");
        arena.Stand(arena.Soldier, 14, 10, 2);
        arena.Soldier.Gender = 0;
        (arena.Soldier.Health, arena.Alien.Health) = (5, 5);
        arena.Map.SetExplosive(arena.Tile(18, 10), 20, 0);
        arena.Battle.Events.Drain();
        arena.Battle.PushExplosion(Shot(arena, arena.Alien).Attack, Center(15, 10));
        arena.Battle.RunStates();
        var told = arena.Battle.Events.Drain();
        int[] order = [.. arena.Battle.Units.Where(unit => unit == arena.Soldier || unit == arena.Alien).Select(static unit => unit.Id)];
        Assert.Equal(["blast", $"dies {order[0]}", $"dies {order[1]}", "blast", $"down {order[1]}", $"down {order[0]}"], told.Select(static raised => raised switch
        {
            BattleExploded => "blast",
            UnitDied died => $"dies {died.UnitId}",
            UnitCollapsed { Instant: true, Frames: 0 } fallen => $"down {fallen.UnitId}",
            _ => "",
        }).Where(static line => line.Length != 0));
    }

    [Fact]
    public void ThePowerSourcesOfACrashKillWithoutAScream()
    {
        var arena = Duel(more: static rules => Replaced(rules, AlienText, AlienText + "    deathSound: [35]\n"));
        arena.Alien.Health = 0;
        arena.Battle.CheckForCasualties(null, new BattleAttack(BattleActionType.None), hiddenExplosion: true);
        var fallen = Assert.Single(arena.Battle.Events.Of<UnitCollapsed>());
        Assert.Equal((null, true), (fallen.Sound, fallen.Instant));
    }

    [Fact]
    public void ADeathByADirectHitCollapsesAndAnyOtherFallsAtOnce()
    {
        var shot = Death(false);
        Assert.Equal((3, false), (shot.Frames, shot.Instant));
        // The eighths up to the third, always clockwise, and the calls that it takes who does not see it.
        foreach (var (faces, eighths) in new[] { (0, 3), (3, 0), (4, 7), (7, 4) })
            Assert.Equal(new BattleUnseenTime(6, 100, eighths), Death(false, before: unit => unit.SetDirection(faces)).Time);
        Assert.Equal(5, Death(false, alienArmor: "    deathFrames: 5\n").Frames);
        // (A type with a radius, high explosive here, is no direct one.) A unit that becomes another one runs through its collapse at once.
        var blasted = Death(false, damage: RuntimeItemDamageRule.DamageHighExplosive);
        Assert.Equal((0, true, new BattleUnseenTime(3, 0, 0)), (blasted.Frames, blasted.Instant, blasted.Time));
        var turned = Death(false, before: static unit => (unit.SpawnUnit, unit.Respawn) = ("ALIEN", true));
        Assert.Equal((0, false), (turned.Frames, turned.Instant));
    }

    [Fact]
    public void AnUnconsciousUnitCriesOutOnlyWhenNoDirectHitKillsIt()
    {
        static ICampaignEvent[] Asleep(int damage, bool soldier = true, bool notified = false)
        {
            var arena = Duel(more: static rules => Extended(rules, AlienText, "    deathSound: [35]\n") + "\nsoldiers:\n  - type: RECRUIT\n    deathMale: [36]\n");
            var (victim, killer) = soldier ? (arena.Soldier, arena.Alien) : (arena.Alien, arena.Soldier);
            (victim.Gender, victim.StunLevel) = (0, 150);
            arena.Battle.CheckForCasualties(null, Shot(arena, killer).Attack);
            var down = Assert.Single(arena.Battle.Events.Of<UnitCollapsed>());
            Assert.Equal((3, false, null), (down.Frames, down.Instant, down.Sound));
            Assert.Equal(BattleUnitStatus.Unconscious, victim.Status);
            victim.Health = 0;
            arena.Battle.Events.Drain();
            if (notified) victim.NotificationShown = 2;
            arena.Battle.CheckForCasualties(RuntimeItemDamageRule.Predefined(damage), Shot(arena, killer).Attack);
            Assert.Single(arena.Battle.Events.Of<UnitDied>());
            return [.. arena.Battle.Events.All.Where(static raised => raised is UnitCollapsed or BattleSoundHeard)];
        }

        const int Blast = RuntimeItemDamageRule.DamageHighExplosive;
        Assert.Empty(Asleep(1));
        Assert.Equal([new BattleSoundHeard(Heard(36, 10, 10))], Asleep(Blast));
        // The state of a body whose player was told already is skipped, and so is any other side's.
        Assert.Empty(Asleep(Blast, notified: true));
        Assert.Empty(Asleep(Blast, soldier: false));
    }

    // ---- steps ----

    private static List<BattleStepSounds> Steps(Arena arena, BattlePosition target, BattleMoveType move = BattleMoveType.Normal) =>
        [.. Events(arena.Campaign.Execute(new WalkUnit(arena.Soldier.Id, target, move, false))).OfType<UnitStepped>().Select(static step => step.Sounds!)];

    [Fact]
    public void AStepTellsTheFootstepsOfTheGroundItLeavesAndReaches()
    {
        var arena = BattleWalkTests.Make();
        arena.Put(11, 10, 0, BattleTilePart.Floor, BurnFloor);
        arena.Map.MapData(arena.Tile(10, 10), BattleTilePart.Floor)!.FootstepSound = 2;
        arena.Map.MapData(arena.Tile(11, 10), BattleTilePart.Floor)!.FootstepSound = 4;
        // The object's comes first, unless it stands on a big wall or has none.
        arena.Put(12, 10, 0, BattleTilePart.ObjectPart, Rubble);
        var rubble = arena.Map.MapData(arena.Tile(12, 10), BattleTilePart.ObjectPart)!;
        rubble.FootstepSound = 6;
        var steps = Steps(arena, At(13, 10));
        Assert.Equal(new BattleStepSounds(-1, 2, 4, true, true, false, BattleMoveKind.Normal, 22, 15), steps[0]);
        Assert.Equal([(4, 6), (6, 2)], steps.Skip(1).Select(static step => (step.FromFootstep, step.ToFootstep)));

        foreach (var (wall, sound) in new[] { (1, 6), (2, 2) })
        {
            var walled = BattleWalkTests.Make();
            walled.Map.MapData(walled.Tile(10, 10), BattleTilePart.Floor)!.FootstepSound = 2;
            walled.Put(10, 10, 0, BattleTilePart.ObjectPart, wall == 2 ? DiagWall : Rubble);
            walled.Map.MapData(walled.Tile(10, 10), BattleTilePart.ObjectPart)!.FootstepSound = 6;
            Assert.Equal(sound, Steps(walled, At(9, 10))[0].FromFootstep);
        }
    }

    [Fact]
    public void OverATileThatItsObjectFillsTheObjectsFootstepIsHeard()
    {
        var arena = BattleWalkTests.Make(flying: true);
        foreach (var (x, level) in new[] { (10, -24), (11, -16) })
        {
            arena.Put(x, 10, 0, BattleTilePart.ObjectPart, level == -24 ? Rubble : SolidWall);
            var filling = arena.Map.MapData(arena.Tile(x, 10), BattleTilePart.ObjectPart)!;
            (filling.TerrainLevel, filling.FootstepSound) = (level, 6);
        }
        arena.Battle.SetTile(arena.Soldier, At(10, 10, 1));
        arena.See();
        var step = Steps(arena, At(11, 10, 1))[0];
        Assert.Equal((6, -1), (step.FromFootstep, step.ToFootstep));
    }

    [Fact]
    public void AStepTellsTheUnitsOwnSoundHowItMovesAndTheModsSounds()
    {
        const string Mod = "constants:\n  - walkOffset: 60\n    flyingSound: 61";
        Assert.All(Steps(BattleWalkTests.Make(suitExtra: "    moveSound: 17\n    allowsRunning: true\n", rulesExtra: Mod), At(12, 10), BattleMoveType.Run),
            static step => Assert.Equal((17, BattleMoveKind.Run, 60, 61, false), (step.UnitSound, step.Move, step.WalkOffset, step.FlyingSound, step.Flies)));
        // Up in the air there is no ground to step on.
        var arena = BattleWalkTests.Make(flying: true);
        arena.Battle.SetTile(arena.Soldier, At(10, 10, 2));
        arena.See();
        Assert.All(Steps(arena, At(12, 10, 2)), static step => Assert.Equal((-1, -1, false, false, true), (step.FromFootstep, step.ToFootstep, step.WalksFrom, step.WalksTo, step.Flies)));
    }

    [Fact]
    public void AnAliensStepHasItsArmorsMoveSoundElseItsOwn()
    {
        static int Step(string armor)
        {
            var arena = BattleWalkTests.Make(edit: rules => Extended(Extended(rules, AlienText, "    moveSound: 18\n"), SmallArmorText, armor));
            arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60 };
            (arena.Alien.TimeUnits, arena.Alien.Energy) = (60, 60);
            arena.Battle.AiDecider = new Decider(static action =>
            {
                (action.Type, action.Target) = action.Number == 1 ? (BattleActionType.Walk, At(17, 10)) : (BattleActionType.None, action.Actor.RequiredPosition);
            });
            return Events(arena.Campaign.Execute(new EndTurn(arena.Soldier.Id))).OfType<UnitStepped>().First(step => step.UnitId == arena.Alien.Id).Sounds!.UnitSound;
        }

        Assert.Equal((18, 19), (Step(""), Step("    moveSound: 19\n")));
    }

    private sealed class Decider(Action<BattleAiAction> think) : IBattleAiDecider
    {
        public void Think(BattleState battle, BattleAiAction action) => think(action);
    }

    [Fact]
    public void APhaseOfAStepSoundsAsTheReferencePlaysIt()
    {
        var walk = new BattleStepSounds(-1, 1, 2, true, true, false, BattleMoveKind.Normal, 22, 15);
        // The ground left until the unit is on the next tile, then the one reached; two sounds for each kind of ground.
        Assert.Equal([-1, -1, -1, 24, -1, -1, -1, 25], Enumerable.Range(0, 8).Select(phase => walk.DefaultAt(phase, arrived: false)));
        Assert.Equal([-1, -1, -1, 26, -1, -1, -1, 27], Enumerable.Range(0, 8).Select(phase => walk.DefaultAt(phase, arrived: true)));
        Assert.Equal(-1, (walk with { ToFootstep = -1 }).DefaultAt(3, arrived: true));
        var own = walk with { UnitSound = 9 };
        Assert.Equal([9, -1, -1, -1], Enumerable.Range(0, 4).Select(phase => own.DefaultAt(phase, arrived: false)));
        Assert.Equal(9, own.DefaultAt(0, arrived: true, standing: true));
        // In the air the wings are heard once a tile; a walker that falls through it makes no sound.
        var flight = new BattleStepSounds(-1, -1, 2, false, true, true, BattleMoveKind.Normal, 22, 15);
        Assert.Equal([-1, 15, -1, -1], Enumerable.Range(0, 4).Select(phase => flight.DefaultAt(phase, arrived: false)));
        Assert.Equal((26, -1), (flight.DefaultAt(3, arrived: true), flight.DefaultAt(1, arrived: true)));
        Assert.Equal(-1, (flight with { Flies = false }).DefaultAt(1, arrived: false));
    }

    // ---- doors ----

    [Fact]
    public void ADoorSoundsWhereItsOpenerStandsAndClosingUfoDoorsAreHeardOnceByAll()
    {
        const string Mod = "constants:\n  - doorSound: 70\n    slidingDoorSound: 71\n    slidingDoorClose: 72";
        foreach (var (door, sound) in new[] { (SwingDoorCost, 70), (UfoDoorCost, 71) })
        {
            var arena = BattleWalkTests.Make(rulesExtra: Mod);
            arena.Battle.SetTile(arena.Soldier, At(10, 12));
            arena.Put(11, 12, 0, BattleTilePart.WestWall, door);
            arena.See();
            var events = Events(arena.Campaign.Execute(new WalkUnit(arena.Soldier.Id, At(11, 12), BattleMoveType.Normal, false)));
            Assert.Equal(Heard(sound, 10, 12), Assert.Single(events.OfType<UnitWalkOpenedDoor>()).Sound);
        }

        var closing = BattleWalkTests.Make(rulesExtra: Mod);
        IReadOnlyList<BattleSoundHeard> Closed()
        {
            closing.Battle.Events.Drain();
            closing.Battle.EndTurn(BattleRestoreCampaign.From(closing.Campaign));
            return [.. closing.Battle.Events.Drain().OfType<BattleSoundHeard>()];
        }

        Assert.Empty(Closed());
        foreach (var y in new[] { 4, 20 })
        {
            closing.Put(14, y, 0, BattleTilePart.WestWall, UfoDoorCost);
            closing.Map.SetDoorFrame(closing.Tile(14, y), BattleTilePart.WestWall, true);
        }
        Assert.Equal([new BattleSoundHeard(new BattleSound(72, null))], Closed());
    }

    [Fact]
    public void AnAlienThatTurnsAtADoorIsHeardToOpenIt()
    {
        var arena = BattleWalkTests.Make();
        arena.Put(15, 10, 0, BattleTilePart.WestWall, UfoDoorCost);
        arena.See();
        arena.Battle.AiDecider = new Decider(static action => action.Target = action.Actor.RequiredPosition);
        var events = Events(arena.Campaign.Execute(new EndTurn(arena.Soldier.Id)));
        Assert.Contains(events, raised => raised is UnitTurned { Door: BattleDoorResult.UfoDoorOpened } turned && turned.Sound == Heard(20, 15, 10) || raised is BattleSoundHeard { Sound: var sound } && sound == Heard(20, 15, 10));
    }

    // ---- falls ----

    [Fact]
    public void AFallIsToldAtItsLandingBeforeWhatTheLandingSetsOff()
    {
        var arena = BattleWalkTests.Make(edit: static rules => Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1",
            "- type: GRENADE\n    battleType: 4\n    weight: 1\n    fuseTriggerEvents: {proximityExplode: true}\n    power: 80\n    damageType: 3"));
        arena.Battle.SetTile(arena.Soldier, At(10, 10, 2));
        arena.Battle.ApplyGravity(arena.Soldier.Position);
        var grenade = arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "GRENADE"), At(11, 11));
        (grenade.FuseTimer, grenade.FuseEnabled) = (0, true);
        arena.Battle.Events.Drain();
        arena.Battle.ResolveFalls(raise: true);
        var events = arena.Battle.Events.Drain().ToList();
        var fell = events.FindIndex(static raised => raised is UnitFell);
        Assert.Equal(new UnitFell(arena.Soldier.Id, At(10, 10, 2), At(10, 10)), events[fell]);
        Assert.True(events.FindIndex(static raised => raised is BattleExploded) > fell);
        Assert.Single(events.OfType<UnitFell>());
    }

    [Fact]
    public void AVictimThatTwoRoundsOfAFallFindCriesOutOnce()
    {
        // The casualty check of each round with a unit to move out of the way finds the dying alien, whose death waits until the fall is over.
        var arena = BattleWalkTests.Make(edit: static rules => Extended(rules, AlienText, "    deathSound: [35]\n"));
        foreach (var (id, x, z) in new[] { (970, 4, 0), (971, 4, 1), (972, 22, 0), (973, 22, 2) })
        {
            var unit = new BattleUnit(id, BattleFaction.Hostile, BattleController.Ai)
            {
                Stats = arena.Alien.Stats,
                ArmorId = arena.Alien.ArmorId,
                ArmorSize = 1,
                UnitType = arena.Alien.UnitType,
                Health = 100,
                MovementType = 0,
            };
            arena.Battle.AddUnit(unit);
            arena.Battle.SetTile(unit, At(x, 20, z));
            arena.Battle.ApplyGravity(unit.Position);
        }
        arena.Alien.Health = 0;
        arena.Battle.Events.Drain();
        arena.Battle.ResolveFalls(raise: true);
        var events = arena.Battle.Events.Drain();
        Assert.Equal([Heard(35, 15, 10)], events.OfType<UnitCollapsed>().Where(fallen => fallen.UnitId == arena.Alien.Id).Select(static fallen => fallen.Sound));
        // (Both of the lower units found a way out.)
        Assert.Equal(4, events.OfType<UnitFell>().Count());
        Assert.Equal(BattleUnitStatus.Dead, arena.Alien.Status);
    }

    // ---- the free turns ----

    [Fact]
    public void AnAliensTurnAtTheEndOfItsWalkIsTold()
    {
        var arena = BattleWalkTests.Make();
        arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60 };
        arena.Battle.AiDecider = new Decider(static action =>
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Number == 1) (action.Type, action.Target, action.FinalFacing, action.FinalAction) = (BattleActionType.Walk, At(17, 10), 0, true);
        });
        var events = Events(arena.Campaign.Execute(new EndTurn(arena.Soldier.Id))).ToList();
        Assert.Equal(0, arena.Alien.Direction);
        var last = events.FindLastIndex(raised => raised is UnitStepped step && step.UnitId == arena.Alien.Id);
        Assert.Equal(new UnitTurned(arena.Alien.Id, 0, 2, 0, BattleTurnStop.Arrived) { AtOnce = true }, events.Skip(last).OfType<UnitTurned>().First());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASpraysTurnsBetweenItsShotsAreTold(bool turret)
    {
        var (arena, gun, _) = BattleShootingTests.Load(gun: "costAuto: {time: 40}\naccuracyAuto: 100\nsprayWaypoints: 3", distance: 8);
        if (turret) (arena.Soldier.TurretType, arena.Soldier.DirectionTurret) = (0, arena.Soldier.Direction);
        Assert.Null(arena.Battle.ShootAction(BattleResearchGate.Everything, arena.Soldier.Id, gun.Id, BattleAimKind.AutoShot, default, false, [At(14, 10), At(10, 14)]));
        var events = arena.Battle.Events.Drain().Where(static raised => raised is UnitFired or UnitTurned).ToList();
        // East, south-east and south: the unit turns before each further shot, for free.
        Assert.Equal([typeof(UnitFired), typeof(UnitTurned), typeof(UnitFired), typeof(UnitTurned), typeof(UnitFired)], events.Select(static raised => raised.GetType()));
        Assert.Equal([new UnitTurned(arena.Soldier.Id, 3, 1, 0, BattleTurnStop.Arrived) { Turret = turret, AtOnce = true }, new UnitTurned(arena.Soldier.Id, 4, 1, 0, BattleTurnStop.Arrived) { Turret = turret, AtOnce = true }], events.OfType<UnitTurned>());
    }
}
