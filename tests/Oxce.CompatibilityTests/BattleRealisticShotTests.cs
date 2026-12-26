using System.Globalization;
using System.Text;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S19b4: the shot's readers of the realistic accuracy: <c>Projectile::applyAccuracyRealistic</c> (the chance to hit rolled, the exposed, covered and missing voxels, the
/// sniper bonus, the cases that keep the classic accuracy), <c>shotNeedsProtection</c>, <c>calculateMissingTrajectoryRA</c> and <c>ProjectileFlyBState::init</c>'s choice of the target voxel and
/// origin (the exposure under <c>battleRealisticAccuracy</c>, the left and right origins under <c>oxceEnableOffCentreShooting</c>), on the flat arena of the line of fire tests (the soldier at
/// (10, 10) facing east, the alien five tiles east). Every draw is scripted: <see cref="ScriptedDraws"/> clamps a draw into its range, so a script of 0 gives 0 inside a range that holds it.
/// </summary>
public sealed class BattleRealisticShotTests
{
    private const string Gun = "accuracyAimed: 100\ntuAimed: 30";

    private static (Arena Arena, BattleItem Gun) Realistic(string gun = Gun, string global = "", bool offCentre = false, int cover = 3, bool improvedAimed = true, int dispersion = 1,
        Func<string, string>? more = null, string clip = "", int distance = 5)
    {
        var (arena, weapon, _) = BattleLineOfFireTests.Armed(distance: distance, gun: gun, global: global, more: more, clip: clip);
        arena.Battle.Options = arena.Battle.Options with
        {
            RealisticAccuracy = true,
            OffCentreShooting = offCentre,
            RealisticCoverEfficiency = cover,
            RealisticImprovedAimed = improvedAimed,
            RealisticShotDispersion = dispersion,
        };
        arena.See();
        return (arena, weapon);
    }

    private sealed record Setup(Arena Arena, BattleAimAction Action, BattlePosition Origin, BattlePosition Voxel, BattleProjectile Projectile, ScriptedDraws Draws);

    private static Setup Shot(Arena arena, BattleItem gun, int[] draws, BattleActionType type = BattleActionType.AimedShot, int x = 15, int y = 10)
    {
        var action = new BattleAimAction(arena.Soldier, type, gun, new BattlePosition(x, y, 0)) { AutoShotCounter = 1 };
        var voxel = arena.Battle.ChooseTargetVoxel(action, arena.Soldier.RequiredPosition).Voxel ?? new BattlePosition(x * 16 + 8, y * 16 + 8, 11);
        var origin = arena.Battle.Sight().OriginVoxel(action);
        var scripted = new ScriptedDraws(draws);
        arena.Battle.Random = scripted;
        return new Setup(arena, action, origin, voxel, new BattleProjectile(arena.Battle, arena.Rules, action, arena.Soldier.RequiredPosition, voxel), scripted);
    }

    private static BattlePosition Apply(Setup shot, double accuracy, bool extend = false, BattlePosition? at = null)
    {
        var target = at ?? shot.Voxel;
        shot.Projectile.ApplyAccuracyRealistic(shot.Origin, ref target, accuracy, false, extend);
        return target;
    }

    private static (double Exposure, List<BattlePosition> Exposed, List<BattlePosition> Covered) Exposure(Setup shot, int x = 15, int y = 10)
    {
        var exposed = new List<BattlePosition>();
        var covered = new List<BattlePosition>();
        var exposure = shot.Arena.Battle.Sight().CheckVoxelExposure(shot.Origin, shot.Arena.Tile(x, y), shot.Arena.Soldier, exposed, false, covered);
        return (exposure, exposed, covered);
    }

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    [Fact]
    public void AHitAimsAtARandomExposedVoxelOfTheVisibleTarget()
    {
        var (arena, gun) = Realistic();
        var shot = Shot(arena, gun, [1, 2]);
        var (exposure, exposed, _) = Exposure(shot);
        Assert.Equal(1.0, exposure);
        Assert.True(exposed.Count > 3);
        Assert.Equal(exposed[2], Apply(shot, 1.0));
        // The draws: the roll of 1 to 100, then the index into the exposed voxels.
        Assert.Equal([(1, 100), (0, exposed.Count - 1)], shot.Draws.Calls.Select(call => (call.Minimum, call.Maximum)).ToArray());
    }

    [Fact]
    public void TheCoverLowersTheChanceAndAMissThatTheRawChanceStillCoversHitsTheCover()
    {
        // A post across the way hides part of the alien: with the cover efficiency 3 (70%) the covered chance is the accuracy scaled by the exposure, the raw chance is the accuracy.
        var (arena, gun) = Realistic();
        arena.Put(13, 10, 0, BattleTilePart.ObjectPart, Post);
        var probe = Shot(arena, gun, [1]);
        var (exposure, exposed, covered) = Exposure(probe);
        Assert.InRange(exposure, 0.1, 0.9);
        Assert.NotEmpty(covered);
        var accuracy = 0.9;
        var coveredChance = Round(100 * (accuracy * 0.7 * exposure + accuracy * 0.3));
        var rawChance = Round(100 * accuracy);
        Assert.InRange(coveredChance, 1, rawChance - 2);

        // A roll just above the covered chance and within the raw one hits the cover: a random one of the covered voxels (the target is nearer than the suicide protection distance, so no voxel is removed).
        var inCover = Shot(arena, gun, [coveredChance + 1, 1]);
        Assert.Equal(covered[1], Apply(inCover, accuracy));
        Assert.Equal([(1, 100), (0, covered.Count - 1)], inCover.Draws.Calls.Select(call => (call.Minimum, call.Maximum)).ToArray());
        // A roll within the covered chance hits the exposed part.
        var hit = Shot(arena, gun, [coveredChance, 0]);
        Assert.Equal(exposed[0], Apply(hit, accuracy));
        // Without the cover efficiency (index 0) the covered chance is the raw one: the same roll that hit the cover now hits the exposed part.
        var (plain, plainGun) = Realistic(cover: 0);
        plain.Put(13, 10, 0, BattleTilePart.ObjectPart, Post);
        var uncovered = Shot(plain, plainGun, [coveredChance + 1, 0]);
        Assert.Equal(Exposure(uncovered).Exposed[0], Apply(uncovered, accuracy));
    }

    [Fact]
    public void ARollAboveTheRawChanceMissesAndSendsTheShotRoundTheVisiblePart()
    {
        var (arena, gun) = Realistic();
        var shot = Shot(arena, gun, [100, 0, 999, 0, 0, 0, 0, 0]);
        var (_, exposed, _) = Exposure(shot);
        var centre = new BattlePosition(Round(exposed.Average(v => v.X)), Round(exposed.Average(v => v.Y)), Round(exposed.Average(v => v.Z)));
        var target = Apply(shot, 0.5);
        // The deviation of this shot: (13 + one hand 3 + aimed 1 + (50 - 100) / 10 * 2) times the distance to the box in tens of tiles, times 1.6 (the "normal" slot).
        var calls = shot.Draws.Calls;
        Assert.Equal((1, 100), (calls[0].Minimum, calls[0].Maximum));
        var horizontal = calls[1].Maximum;
        Assert.True(horizontal > 0);
        Assert.Equal(-horizontal, calls[1].Minimum);
        // A point behind the centre or beside it (inside the circle), whose line does not end in the unit's box: the first try's x draw was 0 and the y draw was the largest.
        Assert.Equal(centre with { Y = centre.Y + horizontal }, target);
        Assert.Equal(1 + 3, calls.Count);
        var trajectory = new List<BattlePosition>();
        var test = arena.Battle.Sight().CalculateLineVoxel(shot.Origin, target, false, trajectory, arena.Soldier);
        Assert.True(test != BattleVoxelType.Unit || trajectory[0].Y > arena.Alien.RequiredPosition.Y * 16 + 8 + arena.Alien.RadiusVoxels(arena.Rules) + 1);
    }

    [Fact]
    public void AMissThatCannotFindAMissingLineShootsTheFloorUnderTheTarget()
    {
        // Every draw of 0 deviates nothing: the point is the centre itself, whose line hits the unit, 50 times (5 deviations of 10 tries); then the floor under the target voxel.
        var (arena, gun) = Realistic();
        var shot = Shot(arena, gun, [100]);
        var target = Apply(shot, 0.5);
        Assert.True(shot.Voxel.Z > 0);
        Assert.Equal(shot.Voxel with { Z = shot.Voxel.Z - shot.Voxel.Z % 24 }, target);
        Assert.Equal(1 + 3 * 50, shot.Draws.Calls.Count);
        // Each round of ten tries widens the deviation by one, sideways and up.
        var calls = shot.Draws.Calls;
        var (horizontal, vertical) = (calls[1].Maximum, calls[3].Maximum);
        Assert.True(horizontal > 0 && vertical > 0);
        for (var round = 0; round < 5; round++)
            Assert.Equal((horizontal + round, vertical + round), (calls[1 + 30 * round].Maximum, calls[3 + 30 * round].Maximum));
    }

    [Fact]
    public void AnExplosiveShotAimsALowerPointOfTheVisiblePartThanADirectOne()
    {
        // The missing point is the centre of the exposed voxels, lowered by a third of the unit's height for an explosive ammunition (damage type 2); the first try deviates only sideways (y by the largest).
        BattlePosition Miss(string clip)
        {
            var (arena, gun) = Realistic(clip: clip);
            var shot = Shot(arena, gun, [100, 0, 999, 0]);
            return Apply(shot, 0.5);
        }
        var direct = Miss("");
        var explosive = Miss("damageType: 2\npower: 10");
        var (arena, _) = Realistic();
        Assert.Equal(direct.Z - arena.Alien.HeightOf(arena.Rules) / 3, explosive.Z);
        Assert.Equal((direct.X, direct.Y), (explosive.X, explosive.Y));
    }

    [Fact]
    public void ASniperShotAddsHalfOfTheExcessToTheChanceWithItsOption()
    {
        // A table where every row is 10: the raw chance is 10, with an accuracy of 150 the bonus is 25 and a roll of 30 hits only with the option.
        var tables = new StringBuilder("\nhitChancesTable:\n  - unitSize: 1\n    distances:\n");
        for (var row = 1; row <= 40; row++) tables.Append(CultureInfo.InvariantCulture, $"      {row}: [{string.Join(", ", Enumerable.Repeat(10, 61))}]\n");
        BattlePosition Roll(bool improved)
        {
            var (arena, gun) = Realistic(global: tables.ToString(), improvedAimed: improved);
            var shot = Shot(arena, gun, [30, 0, 0, 0, 0, 0]);
            return Apply(shot, 1.5);
        }
        var (hitArena, hitGun) = Realistic(global: tables.ToString());
        var exposedFirst = Exposure(Shot(hitArena, hitGun, [1])).Exposed[0];
        Assert.Equal(exposedFirst, Roll(true));
        Assert.NotEqual(exposedFirst, Roll(false));
    }

    [Fact]
    public void ADistanceBeyondTheRangeLosesAccuracyByTheDropoffInTilesToTheBox()
    {
        // The accuracy is 100 with a dropoff of 20 a tile past a range of 1: the box is about 4.4 tiles away (the voxels from the origin to the unit's box less the shooter's radius).
        var (arena, gun) = Realistic("accuracyAimed: 100\ntuAimed: 30\ndropoff: 20\naimRange: 1");
        var shot = Shot(arena, gun, [100]);
        var distance = (arena.Battle.Sight().DistanceToPositionPrecise(arena.Alien, shot.Origin) - arena.Soldier.RadiusVoxels(arena.Rules)) / 16.0;
        var chance = Math.Max(0, Round(100 - 20 * (distance - 1)));
        Assert.InRange(chance, 1, 98);
        // A roll at the chance hits an exposed voxel (the draw of the index follows), one above it misses.
        var hit = Shot(arena, gun, [chance, 3]);
        Assert.Equal(Exposure(hit).Exposed[3], Apply(hit, 1.0));
        var miss = Shot(arena, gun, [chance + 1, 3]);
        Assert.NotEqual(Exposure(miss).Exposed[3], Apply(miss, 1.0));
    }

    [Fact]
    public void AHitOnAnEmptyTileDeviatesAFewVoxelsSidewaysAndOneOnATileWithAnObjectLeavesTheAimAsItIs()
    {
        var (arena, gun) = Realistic();
        var empty = Shot(arena, gun, [1, 999, -999], x: 14, y: 12);
        Assert.Equal(empty.Voxel with { X = empty.Voxel.X + 3, Y = empty.Voxel.Y - 3 }, Apply(empty, 1.0));
        Assert.Equal(3, empty.Draws.Calls.Count);
        var (walled, walledGun) = Realistic();
        walled.Put(14, 12, 0, BattleTilePart.ObjectPart, Wall);
        var object1 = Shot(walled, walledGun, [1, 999, -999], x: 14, y: 12);
        Assert.Equal(object1.Voxel, Apply(object1, 1.0));
        Assert.Single(object1.Draws.Calls);
    }

    [Fact]
    public void AShotAtTheShootersOwnTileAimsAtTheFloorUnderTheWeapon()
    {
        var (arena, gun) = Realistic();
        var shot = Shot(arena, gun, [-1, 999], x: 10, y: 10);
        var target = shot.Voxel;
        shot.Projectile.ApplyAccuracyRealistic(shot.Origin, ref target, 1.0, false, true);
        Assert.Equal(new BattlePosition(shot.Origin.X - 1, shot.Origin.Y + 1, arena.Soldier.RequiredPosition.Z * 24), target);
        Assert.Equal(2, shot.Draws.Calls.Count);
    }

    [Theory]
    [InlineData("throw")]
    [InlineData("launch")]
    [InlineData("spray")]
    [InlineData("shotgun")]
    public void AThrowALaunchASprayAndAShotgunKeepTheClassicAccuracy(string kind)
    {
        var clip = kind == "shotgun" ? "shotgunPellets: 3\ndamageType: 1\npower: 10" : "";
        var (arena, gun) = Realistic(clip: clip);
        BattleActionType type = kind switch { "throw" => BattleActionType.Throw, "launch" => BattleActionType.Launch, _ => BattleActionType.AimedShot };
        var draws = new[] { 37, 11, 23, 5, 61, 17, 3 };
        (BattlePosition Target, int Draws) Run(bool realistic)
        {
            var shot = Shot(arena, gun, draws, type);
            shot.Action.SprayTargeting = kind == "spray";
            var target = shot.Voxel;
            if (realistic) shot.Projectile.ApplyAccuracyRealistic(shot.Origin, ref target, 0.8, false, true);
            else shot.Projectile.ApplyAccuracy(shot.Origin, ref target, 0.8, false, true);
            return (target, shot.Draws.Calls.Count);
        }
        Assert.Equal(Run(false), Run(true));
    }

    [Fact]
    public void ACalculatedTrajectoryUnderTheRealisticAccuracyAimsByTheRealisticAccuracy()
    {
        // The trajectory of an aimed shot at the open alien: the roll of 1 hits its exposed voxel, and the shot ends in the unit; the classic accuracy would draw its deviation first.
        var (arena, gun) = Realistic();
        var shot = Shot(arena, gun, [1, 5]);
        var (_, exposed, _) = Exposure(shot);
        Assert.Equal(BattleVoxelType.Unit, shot.Projectile.CalculateTrajectory(1.0));
        // The line is extended far past the target (a thousand tiles), along the direction of the exposed voxel.
        var aimed = shot.Projectile.TargetVoxel;
        Assert.True(aimed.X > 10_000);
        var expected = exposed[5];
        Assert.InRange(Math.Abs((double)(aimed.Y - shot.Origin.Y) * (expected.X - shot.Origin.X) - (double)(expected.Y - shot.Origin.Y) * (aimed.X - shot.Origin.X)) / aimed.X, 0, 2);
        Assert.InRange(Math.Abs((double)(aimed.Z - shot.Origin.Z) * (expected.X - shot.Origin.X) - (double)(expected.Z - shot.Origin.Z) * (aimed.X - shot.Origin.X)) / aimed.X, 0, 2);
    }

    // ---- the display of the roll ----

    [Fact]
    public void TheRollIsKeptOnlyWhileItsOptionShowsIt()
    {
        var (arena, gun) = Realistic();
        BattleAccuracyRoll? Rolled(int draw, double accuracy = 0.5)
        {
            var shot = Shot(arena, gun, [draw]);
            Apply(shot, accuracy);
            return shot.Projectile.Roll;
        }

        Assert.Null(Rolled(1));
        arena.Battle.Options = arena.Battle.Options with { RealisticDisplayOthersRolls = true };
        Assert.Null(Rolled(1));
        arena.Battle.Options = arena.Battle.Options with { RealisticDisplayRolls = true, RealisticDisplayOthersRolls = false };
        Assert.Equal(new BattleAccuracyRoll(100, 50, 50, 0, 1, BattleAccuracyOutcome.Hit), Rolled(1));
        Assert.Equal(new BattleAccuracyRoll(100, 50, 50, 0, 51, BattleAccuracyOutcome.Miss), Rolled(51));
        // Half of the excess over 100 is the sniper bonus, in the chances too (140 and 20), only with the option.
        Assert.Equal(new BattleAccuracyRoll(100, 160, 160, 20, 1, BattleAccuracyOutcome.Hit), Rolled(1, 1.4));
        arena.Battle.Options = arena.Battle.Options with { RealisticImprovedAimed = false };
        Assert.Equal(new BattleAccuracyRoll(100, 140, 140, 0, 1, BattleAccuracyOutcome.Hit), Rolled(1, 1.4));
        var fixedRolls = BattleOptions.Default.WithFixedUserOptions(new Dictionary<string, string> { ["battleRealisticDisplayRolls"] = "true" });
        var fixedOthers = BattleOptions.Default.WithFixedUserOptions(new Dictionary<string, string> { ["battleRealisticDisplayOthersRolls"] = "true" });
        Assert.Equal((true, false, false, true), (fixedRolls.RealisticDisplayRolls, fixedRolls.RealisticDisplayOthersRolls, fixedOthers.RealisticDisplayRolls, fixedOthers.RealisticDisplayOthersRolls));
        // The other sides' rolls have an option of their own.
        arena.Soldier.Faction = BattleFaction.Hostile;
        Assert.Null(Rolled(1));
        arena.Battle.Options = arena.Battle.Options with { RealisticDisplayOthersRolls = true };
        Assert.NotNull(Rolled(1));
    }

    [Fact]
    public void ARollInTheCoverIsCoverOrProtectAndAnUnseenTargetHasNoExposure()
    {
        var (arena, gun) = Realistic(global: "constants:\n  suicideProtectionDistance: 0");
        arena.Battle.Options = arena.Battle.Options with { RealisticDisplayRolls = true };
        arena.Put(13, 10, 0, BattleTilePart.ObjectPart, Post);
        var probe = Shot(arena, gun, [1]);
        var exposure = Exposure(probe).Exposure;
        var chance = Round(100 * (0.9 * 0.7 * exposure + 0.9 * 0.3));
        var shot = Shot(arena, gun, [chance + 1]);
        Apply(shot, 0.9);
        Assert.Equal(new BattleAccuracyRoll(Round(exposure * 100), chance, 90, 0, chance + 1, BattleAccuracyOutcome.Cover), shot.Projectile.Roll);
        // A splash weapon is not sent at cover near the shooter: the same roll misses instead.
        var (near, splash) = Realistic(clip: "damageType: 3");
        near.Battle.Options = near.Battle.Options with { RealisticDisplayRolls = true };
        near.Put(13, 10, 0, BattleTilePart.ObjectPart, Post);
        var part = Exposure(Shot(near, splash, [1])).Exposure;
        var over = Round(100 * (0.9 * 0.7 * part + 0.9 * 0.3)) + 1;
        Assert.InRange(over, 2, 90);
        var guarded = Shot(near, splash, [over]);
        Apply(guarded, 0.9);
        Assert.Equal((BattleAccuracyOutcome.Protect, over), (guarded.Projectile.Roll!.Outcome, guarded.Projectile.Roll.Roll));
        arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, false);
        var unseen = Shot(arena, gun, [1]);
        Apply(unseen, 0.9);
        Assert.Null(unseen.Projectile.Roll!.Exposure);
    }

    [Fact]
    public void AShotTheRealisticAccuracyDoesNotRollSaysSoForXcomsUnitsOnly()
    {
        var (arena, gun) = Realistic();
        arena.Battle.Options = arena.Battle.Options with { RealisticDisplayRolls = true, RealisticDisplayOthersRolls = true };
        var classic = new BattleAccuracyRoll(null, 0, 0, 0, 0, BattleAccuracyOutcome.Classic);
        BattleAccuracyRoll? Rolled()
        {
            var shot = Shot(arena, gun, [0]);
            shot.Action.SprayTargeting = true;
            Apply(shot, 1.0);
            return shot.Projectile.Roll;
        }

        Assert.Equal(classic, Rolled());
        arena.Soldier.Faction = BattleFaction.Hostile;
        Assert.Null(Rolled());
        arena.Soldier.Faction = BattleFaction.Player;
        arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = false };
        Assert.Null(Rolled());
    }

    // ---- protection ----

    private static Setup Protected(string clip = "")
    {
        var (arena, gun) = Realistic(clip: clip);
        return Shot(arena, gun, [0]);
    }

    [Fact]
    public void OnlyThePlayersShotsAreProtectedAndOnlyFromNearCoverOfAFriendOrBySplashDamage()
    {
        var shot = Protected();
        var arena = shot.Arena;
        var near = new BattlePosition(shot.Origin.X + 20, shot.Origin.Y, shot.Origin.Z);
        var far = new BattlePosition(shot.Origin.X + 120, shot.Origin.Y, shot.Origin.Z);
        List<BattlePosition> Covered(params BattlePosition[] voxels) => [.. voxels];
        // (the 50 voxel default protection distance; a target 80 voxels away is not close)
        Assert.False(shot.Projectile.ShotNeedsProtection(shot.Origin, Covered(near), BattleFaction.Hostile, 80));
        Assert.True(shot.Projectile.ShotNeedsProtection(shot.Origin, [], BattleFaction.Player, 80));
        Assert.False(shot.Projectile.ShotNeedsProtection(shot.Origin, Covered(near), BattleFaction.Player, 49)); // a close target
        // A near voxel of an empty tile, or of an enemy, stays unprotected: not all voxels are removed.
        var list = Covered(near, far);
        Assert.False(shot.Projectile.ShotNeedsProtection(shot.Origin, list, BattleFaction.Player, 80));
        Assert.Equal([near, far], list);
        // A near voxel inside a friend is protected (removed): with none else left the shot needs protection; a far one is never removed.
        arena.Alien.Faction = BattleFaction.Player; // the alien is the shooter's friend, one tile east
        arena.Stand(arena.Alien, 11, 10, 6);
        Assert.Equal(BattleFaction.Player, arena.Alien.Faction);
        var inFriend = new BattlePosition(11 * 16 + 8, 10 * 16 + 8, 6);
        Assert.True(shot.Projectile.ShotNeedsProtection(shot.Origin, Covered(inFriend), BattleFaction.Player, 80));
        var kept = Covered(inFriend, far);
        Assert.False(shot.Projectile.ShotNeedsProtection(shot.Origin, kept, BattleFaction.Player, 80));
        Assert.Equal([far], kept);
        // A forced shot is not protected: Ctrl as the reference reads it (isCtrlPressed(true)), whether or not forceFire lets it force the fire.
        shot.Action.ForceFire = true;
        Assert.True(shot.Projectile.ShotNeedsProtection(shot.Origin, Covered(inFriend), BattleFaction.Player, 80));
        shot.Action.ForceFire = false;
        shot.Action.CtrlPressed = true;
        Assert.False(shot.Projectile.ShotNeedsProtection(shot.Origin, Covered(inFriend), BattleFaction.Player, 80));
    }

    [Fact]
    public void ASplashShotProtectsAgainstEveryNearCoveredVoxel()
    {
        var shot = Protected("damageType: 2\npower: 10");
        var near = new BattlePosition(shot.Origin.X + 20, shot.Origin.Y, shot.Origin.Z);
        var far = new BattlePosition(shot.Origin.X + 120, shot.Origin.Y, shot.Origin.Z);
        var list = new List<BattlePosition> { near, far };
        Assert.False(shot.Projectile.ShotNeedsProtection(shot.Origin, list, BattleFaction.Player, 80));
        Assert.Equal([far], list);
        var onlyNear = new List<BattlePosition> { near };
        Assert.True(shot.Projectile.ShotNeedsProtection(shot.Origin, onlyNear, BattleFaction.Player, 80));
    }

    [Fact]
    public void TheSuicideProtectionDistanceAndTheSpreadCoefficientsAreTheModsAndThePlayersDispersionChoosesTheSlot()
    {
        // The mod's file overrides the "normal" slot (the dispersion option 1); the realistic one (0) keeps the reference's own values.
        var (arena, _) = Realistic(global: "realisticAccuracy:\n  suicideProtectionDistance: 70\n  distanceDeviation: 20\n  horizontalSpreadCoeff: 2.5\n  verticalSpreadCoeff: 1.5");
        var combat = arena.Rules.Campaign.Combat;
        Assert.Equal(70, combat.SuicideProtectionDistance);
        Assert.Equal((20, 2.5f, 1.5f), (combat.SpreadNormal.Distance, combat.SpreadNormal.Horizontal, combat.SpreadNormal.Vertical));
        Assert.Equal(new Oxce.Mods.Rulesets.CampaignStart.RealisticSpread(20, 3, -2, 1, 4, 7, 2.5f, 1.5f), combat.SpreadNormal);
        Assert.Equal(new Oxce.Mods.Rulesets.CampaignStart.RealisticSpread(13, 3, -2, 1, 4, 7, 1.2f, 0.65f), combat.SpreadRealistic);
        // Every key of the slot is read by its own name.
        var (keyed, _) = Realistic(global: "realisticAccuracy:\n  distanceDeviation: 21\n  oneHandWeaponDeviation: 5\n  kneelDeviation: -4\n  aimedDeviation: 2\n  snapDeviation: 6\n  autoDeviation: 9");
        Assert.Equal(new Oxce.Mods.Rulesets.CampaignStart.RealisticSpread(21, 5, -4, 2, 6, 9, 1.6f, 0.65f), keyed.Rules.Campaign.Combat.SpreadNormal);

        int Horizontal(int dispersion)
        {
            var (shotArena, gun) = Realistic(dispersion: dispersion);
            var shot = Shot(shotArena, gun, [100]);
            Apply(shot, 0.5);
            return shot.Draws.Calls[1].Maximum;
        }
        // 1.2 against 1.6 of the same deviation.
        Assert.True(Horizontal(1) > Horizontal(0));
    }

    // ---- the target voxel and origin ----

    [Fact]
    public void TheRealisticTargetVoxelIsTheFirstExposedVoxelOfTheBestOrigin()
    {
        var (arena, gun) = Realistic();
        var action = new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, gun, new BattlePosition(15, 10, 0));
        var choice = arena.Battle.ChooseTargetVoxel(action, arena.Soldier.RequiredPosition);
        var origin = arena.Battle.Sight().OriginVoxel(action);
        var exposed = new List<BattlePosition>();
        arena.Battle.Sight().CheckVoxelExposure(origin, arena.Tile(15, 10), arena.Soldier, exposed, false);
        Assert.Equal(exposed[0], choice.Voxel);
        Assert.Equal(origin, choice.OriginVoxel);
        // The player's exposure is the full scan; another side's is the simple one, whose first voxel is another.
        var simple = new List<BattlePosition>();
        arena.Battle.Sight().CheckVoxelExposure(origin, arena.Tile(15, 10), arena.Soldier, simple, true);
        Assert.NotEqual(exposed.Count, simple.Count);
    }

    [Fact]
    public void TheSideOriginThatExposesMostIsKeptOnTheActionOnlyWithOffCentreShooting()
    {
        // A slab along the north half of tile 13 hides the centre line and the left origin; the right origin sees part of the alien.
        (BattlePosition? Voxel, BattleActionOrigin Origin) Choose(bool offCentre)
        {
            var (arena, gun) = Realistic(offCentre: offCentre);
            arena.Put(13, 10, 0, BattleTilePart.ObjectPart, SlabNorth);
            var action = new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, gun, new BattlePosition(15, 10, 0));
            var choice = arena.Battle.ChooseTargetVoxel(action, arena.Soldier.RequiredPosition);
            return (choice.Voxel, action.RelativeOrigin);
        }
        var without = Choose(false);
        Assert.Null(without.Voxel);
        Assert.Equal(BattleActionOrigin.Centre, without.Origin);
        var with = Choose(true);
        Assert.NotNull(with.Voxel);
        Assert.Equal(BattleActionOrigin.Right, with.Origin);
    }

    [Fact]
    public void ASideOriginThatExposesMoreThanACentreThatAlreadyFoundSomeReplacesItAndTheRightDoesNotReplaceABiggerLeft()
    {
        // The soldier at (15, 10) faces west at the alien at (10, 10), posts in tiles 12 and 13: the centre origin exposes 22 voxels, the left 44 and the right 33 (counted below).
        var (arena, gun) = Realistic(offCentre: true);
        arena.Stand(arena.Soldier, 15, 10, 6);
        arena.Stand(arena.Alien, 10, 10, 2);
        arena.Put(12, 10, 0, BattleTilePart.ObjectPart, Post);
        arena.Put(13, 10, 0, BattleTilePart.ObjectPart, Post);
        arena.See();
        var action = new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, gun, new BattlePosition(10, 10, 0));
        var counts = new Dictionary<BattleActionOrigin, List<BattlePosition>>();
        foreach (var side in new[] { BattleActionOrigin.Centre, BattleActionOrigin.Left, BattleActionOrigin.Right })
        {
            action.RelativeOrigin = side;
            counts[side] = [];
            arena.Battle.Sight().CheckVoxelExposure(arena.Battle.Sight().OriginVoxel(action), arena.Tile(10, 10), arena.Soldier, counts[side], false);
        }
        Assert.Equal((22, 44, 33), (counts[BattleActionOrigin.Centre].Count, counts[BattleActionOrigin.Left].Count, counts[BattleActionOrigin.Right].Count));
        action.RelativeOrigin = BattleActionOrigin.Centre;
        var choice = arena.Battle.ChooseTargetVoxel(action, arena.Soldier.RequiredPosition);
        Assert.Equal(BattleActionOrigin.Left, action.RelativeOrigin);
        Assert.Equal(counts[BattleActionOrigin.Left][0], choice.Voxel);
        Assert.Equal(arena.Battle.Sight().OriginVoxel(action), choice.OriginVoxel);
        Assert.True(choice.HasLineOfFire);
    }

    [Fact]
    public void ASideOriginThatExposesAsMuchAsTheCentreDoesNotReplaceIt()
    {
        var (arena, gun) = Realistic(offCentre: true);
        var action = new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, gun, new BattlePosition(15, 10, 0));
        var choice = arena.Battle.ChooseTargetVoxel(action, arena.Soldier.RequiredPosition);
        Assert.Equal(BattleActionOrigin.Centre, action.RelativeOrigin);
        Assert.NotNull(choice.Voxel);
    }

    [Fact]
    public void TheClassicAccuracyTriesTheSidesWhenTheCentreFindsNothingOnlyWithOffCentreShooting()
    {
        (BattlePosition? Voxel, BattleActionOrigin Origin) Choose(bool offCentre)
        {
            var (arena, gun, _) = BattleLineOfFireTests.Armed(gun: Gun);
            arena.Battle.Options = arena.Battle.Options with { OffCentreShooting = offCentre };
            arena.See(); // (the alien is seen: the walls put later do not stop sight)
            arena.Put(13, 10, 0, BattleTilePart.ObjectPart, SlabNorth);
            var action = new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, gun, new BattlePosition(15, 10, 0));
            var choice = arena.Battle.ChooseTargetVoxel(action, arena.Soldier.RequiredPosition);
            return (choice.Voxel, action.RelativeOrigin);
        }
        var without = Choose(false);
        Assert.Null(without.Voxel);
        Assert.Equal(BattleActionOrigin.Centre, without.Origin);
        var with = Choose(true);
        Assert.NotNull(with.Voxel);
        Assert.NotEqual(BattleActionOrigin.Centre, with.Origin);
    }

    [Fact]
    public void ASideOriginTheChoiceKeepsIsTheOneTheProjectileStartsFrom()
    {
        var (arena, gun) = Realistic(offCentre: true);
        arena.Put(13, 10, 0, BattleTilePart.ObjectPart, SlabNorth);
        var action = new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, gun, new BattlePosition(15, 10, 0)) { AutoShotCounter = 1 };
        var choice = arena.Battle.ChooseTargetVoxel(action, arena.Soldier.RequiredPosition);
        Assert.NotEqual(BattleActionOrigin.Centre, action.RelativeOrigin);
        arena.Battle.Random = new ScriptedDraws(1, 0);
        var projectile = new BattleProjectile(arena.Battle, arena.Rules, action, arena.Soldier.RequiredPosition, choice.Voxel!.Value);
        Assert.Equal(BattleVoxelType.Unit, projectile.CalculateTrajectory(1.0));
        Assert.Equal(choice.OriginVoxel, arena.Battle.Sight().OriginVoxel(action));
    }

    // ---- the rolls' remaining branches ----

    private static double Tiles(int voxels) => voxels / 16.0;

    private static int DistanceSquared(BattlePosition a, BattlePosition b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z);

    private static int TableChance(Arena arena, double distance, double accuracy) =>
        BattleState.HitChance(Math.Max(Round(distance), 1), Round(100 * accuracy), arena.Rules.Campaign.Combat.HitChances(1));

    /// <summary>The distance in tiles the shot measures to a voxel it has no unit to measure to: from the shooter's origin, less its radius, truncated in voxels.</summary>
    private static double DistanceToVoxel(Setup shot, BattlePosition voxel)
    {
        var from = shot.Arena.Battle.Sight().OriginVoxel(shot.Action, shot.Arena.Soldier.RequiredPosition);
        return Tiles((int)((float)Math.Sqrt(DistanceSquared(from, voxel)) - shot.Arena.Soldier.RadiusVoxels(shot.Arena.Rules)));
    }

    [Fact]
    public void AShotAtAHiddenUnitMeasuresTheDistanceToTheTargetVoxelAndHitsTheMiddleOfItsTile()
    {
        // The distance is the one from the shooter's origin to the voxel aimed at, less the shooter's radius, not the one to the unit's box; a "hit" is the middle of the tile.
        var (arena, gun) = Realistic("accuracyAimed: 100\ntuAimed: 30\ndropoff: 20\naimRange: 1");
        arena.Forget();
        Assert.False(arena.Alien.IsVisibleToPlayer(arena.Rules));
        var voxel = new BattlePosition(15 * 16 + 3, 10 * 16 + 5, 7);
        var distance = DistanceToVoxel(Shot(arena, gun, [100]), voxel);
        var chance = TableChance(arena, distance, 1 - 0.2 * (distance - 1));
        Assert.InRange(chance, 1, 98);
        var middle = new BattlePosition(15 * 16 + 8, 10 * 16 + 8, 12);
        var hit = Shot(arena, gun, [chance]);
        Assert.Equal(middle, Apply(hit, 1.0, at: voxel));
        Assert.Single(hit.Draws.Calls);
        var miss = Shot(arena, gun, [chance + 1]);
        Assert.NotEqual(middle, Apply(miss, 1.0, at: voxel));
        Assert.True(miss.Draws.Calls.Count > 1);
    }

    [Fact]
    public void ADistanceBelowTheMinimumRangeLosesAccuracyByTheDropoffToo()
    {
        var (arena, gun) = Realistic("accuracyAimed: 100\ntuAimed: 30\ndropoff: 20\nminRange: 8");
        var shot = Shot(arena, gun, [100]);
        var distance = Tiles(arena.Battle.Sight().DistanceToPositionPrecise(arena.Alien, shot.Origin) - arena.Soldier.RadiusVoxels(arena.Rules));
        Assert.InRange(Round(distance), 1, 7);
        var chance = TableChance(arena, distance, 1 - 0.2 * (8 - distance));
        Assert.InRange(chance, 1, 98);
        var hit = Shot(arena, gun, [chance, 3]);
        Assert.Equal(Exposure(hit).Exposed[3], Apply(hit, 1.0));
        var miss = Shot(arena, gun, [chance + 1, 3]);
        Assert.NotEqual(Exposure(miss).Exposed[3], Apply(miss, 1.0));
    }

    [Fact]
    public void ATileWithoutLineOfSightLosesTheWeaponsNoSightPenaltyOfTheAccuracy()
    {
        // An empty tile behind a wall that stops sight: with a penalty of 50 the accuracy is halved, so the roll that hits in the open misses.
        int Draws(bool walled, string gunText)
        {
            var (arena, gun) = Realistic(gunText);
            if (walled)
            {
                for (var y = 8; y <= 14; y++) arena.Put(12, y, 0, BattleTilePart.ObjectPart, Wall);
                arena.See();
            }
            var voxel = new BattlePosition(14 * 16 + 8, 12 * 16 + 8, 11);
            var distance = DistanceToVoxel(Shot(arena, gun, [100], x: 14, y: 12), voxel);
            var open = TableChance(arena, distance, 1.0);
            var halved = TableChance(arena, distance, 0.5);
            Assert.True(halved < open);
            var roll = Shot(arena, gun, [halved + 1, 0, 0], x: 14, y: 12);
            Apply(roll, 1.0, at: voxel);
            return roll.Draws.Calls.Count;
        }
        // In the open the roll hits an empty tile (two sideways draws); behind the wall it misses (a missing trajectory draws many more).
        Assert.Equal(3, Draws(false, "accuracyAimed: 100\ntuAimed: 30\nnoLOSAccuracyPenalty: 50"));
        Assert.True(Draws(true, "accuracyAimed: 100\ntuAimed: 30\nnoLOSAccuracyPenalty: 50") > 3);
        // With no penalty (-1, the default) the wall changes nothing.
        Assert.Equal(3, Draws(true, "accuracyAimed: 100\ntuAimed: 30"));
    }

    [Fact]
    public void ACoverHitThatNeedsProtectionGoesToTheMissAndOneThatDoesNotHitsTheCover()
    {
        // The post three tiles from the shooter is within the suicide protection distance: an explosive shot is protected from every covered voxel and misses round the target instead.
        (BattlePosition Target, int Draws, List<BattlePosition> Covered) Run(string clip)
        {
            var (arena, gun) = Realistic(clip: clip);
            arena.Put(13, 10, 0, BattleTilePart.ObjectPart, Post);
            var (exposure, _, covered) = Exposure(Shot(arena, gun, [1]));
            var accuracy = 0.9;
            var coveredChance = Round(100 * (accuracy * 0.7 * exposure + accuracy * 0.3));
            var shot = Shot(arena, gun, [coveredChance + 1, 1]);
            var target = Apply(shot, accuracy);
            return (target, shot.Draws.Calls.Count, covered);
        }
        var direct = Run("");
        Assert.Equal(2, direct.Draws);
        Assert.Contains(direct.Target, direct.Covered);
        var explosive = Run("damageType: 2\npower: 10");
        Assert.True(explosive.Draws > 2);
        Assert.DoesNotContain(explosive.Target, explosive.Covered);
    }

    // ---- the missing trajectory ----

    private static int DistanceOf(Setup shot) => shot.Arena.Battle.Sight().DistanceToPositionPrecise(shot.Arena.Alien, shot.Origin) - shot.Arena.Soldier.RadiusVoxels(shot.Arena.Rules);

    [Theory]
    [InlineData("AimedShot", false, false, 3)]
    [InlineData("SnapShot", false, false, 8)]
    [InlineData("AutoShot", false, false, 15)]
    [InlineData("AimedShot", true, false, 3)]
    [InlineData("AimedShot", false, true, 3)]
    public void TheMissDeviationAddsTheShotTypeTheOneHandAndTheKneelTerms(string shotType, bool kneel, bool twoHanded, int typeTerm)
    {
        var global = "realisticAccuracy:\n  distanceDeviation: 40\n  oneHandWeaponDeviation: 10\n  kneelDeviation: -6\n  aimedDeviation: 3\n  snapDeviation: 8\n  autoDeviation: 15";
        var text = "accuracyAimed: 100\ntuAimed: 30\naccuracySnap: 100\ntuSnap: 20\naccuracyAuto: 100\ntuAuto: 15" + (twoHanded ? "\ntwoHanded: true" : "");
        var (arena, gun) = Realistic(text, global, distance: 12);
        arena.Soldier.Kneeled = kneel;
        var shot = Shot(arena, gun, [100], Enum.Parse<BattleActionType>(shotType), x: 22);
        Apply(shot, 0.0);
        var deviation = (int)((40 + (twoHanded ? 0 : 10) + (kneel ? -6 : 0) + typeTerm + (50 - arena.Soldier.Stats.Firing) / 10 * 2) * (double)DistanceOf(shot) / 160);
        var horizontal = (int)MathF.Round(deviation * 1.6f, MidpointRounding.AwayFromZero);
        Assert.True(horizontal > 0);
        Assert.Equal((-horizontal, horizontal), (shot.Draws.Calls[1].Minimum, shot.Draws.Calls[1].Maximum));
    }

    [Fact]
    public void ABigTargetsMissIsAimedAThirdOfItsHeightLowerUnlessCtrlIsHeld()
    {
        // The deviation is large enough that the first try leaves the unit: the point is the centre (the target voxel, no voxel being exposed) shifted sideways by it.
        (BattlePosition Voxel, BattlePosition Aimed, int Draws, int Height, int Size) Run(bool ctrl)
        {
            var (arena, gun) = Realistic(global: "realisticAccuracy:\n  distanceDeviation: 100", more: BigAlien);
            var shot = Shot(arena, gun, [0, 999, 0]);
            shot.Action.CtrlPressed = ctrl;
            var aimed = shot.Projectile.CalculateMissingTrajectory(shot.Origin, shot.Voxel, arena.Soldier, arena.Alien, DistanceOf(shot), []);
            return (shot.Voxel, aimed, shot.Draws.Calls.Count, arena.Alien.HeightOf(arena.Rules), arena.Alien.ArmorSize);
        }
        var lowered = Run(false);
        Assert.Equal(2, lowered.Size);
        Assert.Equal(3, lowered.Draws);
        Assert.Equal(lowered.Voxel.Z - lowered.Height / 3, lowered.Aimed.Z);
        Assert.Equal(lowered.Voxel.Z, Run(true).Aimed.Z);
    }

    private static string BigAlien(string rules) => BattleTestSupport.Replaced(rules, "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n", "  - type: ALIEN\n    armor: VEHICLE_ARMOR\n");

    [Fact]
    public void AMissingLineThatEndsNearTheShooterIsSkippedForAPlayersShotUnlessCtrlIsHeld()
    {
        // A wall in the next tile (and the one beside it) stops every line a voxel from the origin: "no suicides please" (50 tries, then the floor); with Ctrl pressed (and forceFire off) the first line is taken.
        (BattlePosition Result, int Draws, BattlePosition Floor) Run(bool ctrl, bool forceFire)
        {
            var (arena, gun) = Realistic(global: "realisticAccuracy:\n  distanceDeviation: 100");
            arena.Battle.Options = arena.Battle.Options with { ForceFire = forceFire };
            arena.Put(11, 10, 0, BattleTilePart.ObjectPart, Wall);
            arena.Put(11, 11, 0, BattleTilePart.ObjectPart, Wall);
            var shot = Shot(arena, gun, [0, 999, 0]);
            shot.Action.CtrlPressed = ctrl;
            var result = shot.Projectile.CalculateMissingTrajectory(shot.Origin, shot.Voxel, arena.Soldier, arena.Alien, DistanceOf(shot), []);
            return (result, shot.Draws.Calls.Count, shot.Voxel with { Z = shot.Voxel.Z - shot.Voxel.Z % 24 });
        }
        var skipped = Run(false, true);
        Assert.Equal(skipped.Floor, skipped.Result);
        Assert.Equal(150, skipped.Draws);
        var held = Run(true, false);
        Assert.NotEqual(held.Floor, held.Result);
        Assert.Equal(3, held.Draws);
    }

    [Fact]
    public void AMissAtNoUnitAvoidsTheVirtualBoxRoundTheTargetAndAnyLineThatEndsOnAUnitIsAMiss()
    {
        // The box of an empty tile is the radius 4 plus one each way. A deviation of 0 (widening to 4 over the rounds) stays inside it: the floor under the target; a deviation of 10 does not.
        (BattlePosition Result, int Draws, BattlePosition Target) Run(int distanceDeviation, int x, int y)
        {
            var (arena, gun) = Realistic(global: $"realisticAccuracy:\n  distanceDeviation: {distanceDeviation}\n  oneHandWeaponDeviation: 0\n  aimedDeviation: 0\n  kneelDeviation: 0");
            arena.Soldier.Stats = arena.Soldier.Stats with { Firing = 50 };
            var shot = Shot(arena, gun, [0, 999, 0]);
            var target = new BattlePosition(x * 16 + 8, y * 16 + 8, 12);
            var result = shot.Projectile.CalculateMissingTrajectory(shot.Origin, target, arena.Soldier, null, 160, []);
            return (result, shot.Draws.Calls.Count, target);
        }
        var inside = Run(0, 14, 12);
        Assert.Equal(inside.Target with { Z = 0 }, inside.Result);
        Assert.Equal(150, inside.Draws);
        var outside = Run(10, 14, 12);
        Assert.Equal(outside.Target with { Y = outside.Target.Y + 16 }, outside.Result);
        Assert.Equal(3, outside.Draws);
        // A line that ends on a unit is a miss of a target that is no unit, even inside the box: the alien's own tile.
        var onUnit = Run(0, 15, 10);
        Assert.Equal(onUnit.Target, onUnit.Result);
        Assert.Equal(3, onUnit.Draws);
    }

    [Fact]
    public void ADeviationThatTurnsNegativeDrawsTheWholeRangeOfAnIntAndWastesTheTriesThatLeaveTheMap()
    {
        // A firing of 200: (50 - 200) / 10 * 2 = -30, so the deviation is negative; the reference's modulus of the negative range is a huge unsigned one, and the point it adds to a Sint16 is far from
        // the map (ADR 0047). Every try of the rounds whose deviation is still negative is wasted after its three draws.
        var (arena, gun) = Realistic();
        arena.Soldier.Stats = arena.Soldier.Stats with { Firing = 200 };
        var shot = Shot(arena, gun, [100, 0, 0, 1000]); // the first try aims 1000 voxels up, off the map (Ctrl is held, so no near line is skipped as a suicide)
        shot.Action.CtrlPressed = true;
        var target = Apply(shot, 0.5);
        var calls = shot.Draws.Calls;
        Assert.Equal((1, 100), (calls[0].Minimum, calls[0].Maximum));
        Assert.Equal((int.MinValue, int.MaxValue), (calls[1].Minimum, calls[1].Maximum));
        Assert.Equal((int.MinValue, int.MaxValue), (calls[3].Minimum, calls[3].Maximum));
        Assert.Equal(1 + 3 * 50, calls.Count);
        Assert.Equal(shot.Voxel with { Z = shot.Voxel.Z - shot.Voxel.Z % 24 }, target);
    }

    [Fact]
    public void ADeviatedPointIsStoredAsAShortIntegerSoADrawOfAMultipleOf65536WrapsBackOntoTheMap()
    {
        // The wild draws of a negative deviation land on the map when their low 16 bits do: 65536 adds nothing to x and 65536 + 7 adds 7 to y (a point beside the unit that the line passes).
        var (arena, gun) = Realistic();
        arena.Soldier.Stats = arena.Soldier.Stats with { Firing = 255 };
        var shot = Shot(arena, gun, [100, 65536, 65536 + 7, 0]);
        var target = Apply(shot, 0.5);
        var (_, exposed, _) = Exposure(shot);
        var centre = new BattlePosition(Round(exposed.Average(v => v.X)), Round(exposed.Average(v => v.Y)), Round(exposed.Average(v => v.Z)));
        Assert.Equal(4, shot.Draws.Calls.Count);
        Assert.Equal(centre with { Y = centre.Y + 7 }, target);
    }

    [Fact]
    public void ARealisticShotChoosesTheTargetVoxelOfASideThatIsNotThePlayersBySimpleExposure()
    {
        // The simple mode (the scan of the units under the AI) is the one a battle side other than the player's uses, whoever acts.
        var (arena, gun) = Realistic();
        var action = new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, gun, new BattlePosition(15, 10, 0));
        var origin = arena.Battle.Sight().OriginVoxel(action);
        var full = new List<BattlePosition>();
        var simple = new List<BattlePosition>();
        arena.Battle.Sight().CheckVoxelExposure(origin, arena.Tile(15, 10), arena.Soldier, full, false);
        arena.Battle.Sight().CheckVoxelExposure(origin, arena.Tile(15, 10), arena.Soldier, simple, true);
        Assert.NotEqual(full[0], simple[0]);
        arena.Battle.Side = BattleFaction.Hostile;
        Assert.Equal(simple[0], arena.Battle.ChooseTargetVoxel(action, arena.Soldier.RequiredPosition).Voxel);

        // The same for the side origins: a slab hides the centre, the right origin is found, and its first voxel is the simple scan's.
        var (sided, sidedGun) = Realistic(offCentre: true);
        sided.Put(13, 10, 0, BattleTilePart.ObjectPart, SlabNorth);
        sided.Battle.Side = BattleFaction.Hostile;
        var sideAction = new BattleAimAction(sided.Soldier, BattleActionType.AimedShot, sidedGun, new BattlePosition(15, 10, 0));
        var choice = sided.Battle.ChooseTargetVoxel(sideAction, sided.Soldier.RequiredPosition);
        Assert.Equal(BattleActionOrigin.Right, sideAction.RelativeOrigin);
        var sideSimple = new List<BattlePosition>();
        sided.Battle.Sight().CheckVoxelExposure(sided.Battle.Sight().OriginVoxel(sideAction), sided.Tile(15, 10), sided.Soldier, sideSimple, true);
        Assert.Equal(sideSimple[0], choice.Voxel);
        var sideFull = new List<BattlePosition>();
        sided.Battle.Sight().CheckVoxelExposure(sided.Battle.Sight().OriginVoxel(sideAction), sided.Tile(15, 10), sided.Soldier, sideFull, false);
        Assert.NotEqual(sideFull[0], sideSimple[0]);
    }
}
