using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The map's events (ADR 0055, Phase 8 branch 3 S3): a part, a door, smoke and fire changed, and what a side sees changed. Each battle here is played by commands while
/// <see cref="BattleSideModel"/> follows it by the events alone and is compared with the side's view after every one.
/// </summary>
public sealed class BattleMapEventTests
{
    private sealed record Rule(Action<BattleState> Run) : IBattleCommand;

    private sealed record RefusedRule(Action<BattleState> Run) : IBattleCommand;

    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    /// <summary>Gives the alien to a second player and lets the battle's runtime run a rule as a command.</summary>
    private static Arena Shared(Arena arena)
    {
        arena.Alien.Controller = BattleController.Human(1);
        Runtime(arena).Register<Rule>(command =>
        {
            command.Run(arena.Battle);
            return new CampaignCommandResult([]);
        });
        return arena;
    }

    /// <summary>An arena at night whose soldier carries a light; both sides are played by people.</summary>
    private static Arena Night(int distance = 5)
    {
        var arena = Flat(shade: 12, personalLight: true, distance: distance);
        return Shared(arena);
    }

    private static BattleRuntime Runtime(Arena arena) => ((CampaignBattles)arena.Campaign.GetQuery<IBattleQuery>()!).Runtime!;

    /// <summary>Plays a command, follows it for both sides and returns its events.</summary>
    private static IReadOnlyList<ICampaignEvent> Follow(Arena arena, Func<CampaignCommandResult> play)
    {
        BattleSideModel[] models = [new(arena.Battle, BattleFaction.Player), new(arena.Battle, BattleFaction.Hostile)];
        var events = Events(play());
        foreach (var model in models)
        {
            model.Apply(arena.Campaign, events);
            model.AssertIsTheView();
        }
        return events;
    }

    private static IReadOnlyList<ICampaignEvent> Follow(Arena arena, ICampaignCommand command) => Follow(arena, () => arena.Campaign.Execute(command));

    /// <summary>Runs a rule as a command of the battle's runtime.</summary>
    private static IReadOnlyList<ICampaignEvent> Follow(Arena arena, Action<BattleState> rule) => Follow(arena, () => Runtime(arena).Execute(new Rule(rule)));

    [Fact]
    public void AWalkAtNightTellsWhatAStepShowsAfterItAndBeforeTheNextOne()
    {
        var arena = Night();
        var events = Follow(arena, new WalkUnit(arena.Soldier.Id, At(10, 14)));
        var steps = events.OfType<UnitStepped>().ToArray();
        Assert.Equal(4, steps.Length);
        // The light walks with the soldier: what a step changed is told after it and before the next step.
        for (var index = 1; index < steps.Length; index++)
        {
            var between = events.SkipWhile(raised => !ReferenceEquals(raised, steps[index - 1])).TakeWhile(raised => !ReferenceEquals(raised, steps[index])).OfType<BattleSightChanged>().ToArray();
            Assert.Contains(between, static sight => sight.Side == BattleFaction.Player && sight.Tiles.Count > 0);
        }
        // A tile is told as the view has it at that moment: the one under the soldier's last step is fully lit now.
        var last = events.OfType<BattleSightChanged>().Last(static sight => sight.Side == BattleFaction.Player && sight.Tiles.Any(static tile => tile.Position == new BattlePosition(10, 14, 0)));
        Assert.Equal((0, true), last.Tiles.Where(static tile => tile.Position == new BattlePosition(10, 14, 0)).Select(static tile => (tile.Shade, tile.Visible)).Single());
        Assert.All(events.OfType<BattleSightChanged>(), static sight => Assert.True(sight.Tiles.Count + sight.ShownUnits.Count + sight.HiddenUnitIds.Count > 0));
    }

    [Fact]
    public void AUnitThatComesInSightAndLeavesItIsShownAndHidden()
    {
        var arena = Shared(Flat());
        Assert.True(arena.Alien.IsSpottedBy(BattleFaction.Player));
        // The soldier turns away; the alien stays shown until its own step hides it (UnitWalkBState's setVisible(false)).
        Assert.DoesNotContain(Follow(arena, new TurnUnit(arena.Soldier.Id, At(5, 10))).OfType<BattleSightChanged>(), static sight => sight.HiddenUnitIds.Count > 0);
        var away = Follow(arena, battle => battle.SetSpotted(arena.Alien, BattleFaction.Player, false));
        var hidden = Assert.Single(away.OfType<BattleSightChanged>(), static sight => sight.Side == BattleFaction.Player && sight.HiddenUnitIds.Count > 0);
        Assert.Equal([arena.Alien.Id], hidden.HiddenUnitIds);
        var back = Follow(arena, new TurnUnit(arena.Soldier.Id, At(15, 10)));
        var shown = Assert.Single(back.OfType<BattleSightChanged>(), static sight => sight.Side == BattleFaction.Player && sight.ShownUnits.Count > 0);
        Assert.Equal((arena.Alien.Id, At(15, 10)), (Assert.Single(shown.ShownUnits).Id, shown.ShownUnits[0].Position));
    }

    [Fact]
    public void AnOpenedSwingingDoorIsToldBeforeItsPartsAndAUfoDoorAloneOpensAndCloses()
    {
        var arena = Night();
        arena.Put(11, 10, 0, BattleTilePart.WestWall, SwingDoorCost);
        arena.See();
        var set = arena.Map.DataSets[Set(arena.Battle, "TESTSET")].Name;
        var swing = Follow(arena, new TurnUnit(arena.Soldier.Id, At(15, 10)));
        Assert.Equal<ICampaignEvent>(
        [
            new TileDoorChanged(At(11, 10), BattleTilePart.WestWall, true, true), new TilePartChanged(At(11, 10), BattleTilePart.WestWall, null),
            new TilePartChanged(At(11, 10), BattleTilePart.NorthWall, new BattleTilePartView(BattleTilePart.NorthWall, set, OpenDoorPart)),
        ], swing.Where(static raised => raised is TileDoorChanged or TilePartChanged));

        arena = Night();
        arena.Put(11, 10, 0, BattleTilePart.WestWall, UfoDoorCost);
        arena.Put(11, 11, 0, BattleTilePart.WestWall, UfoDoorCost);
        arena.See();
        var opened = Follow(arena, new TurnUnit(arena.Soldier.Id, At(15, 10)));
        Assert.Equal([new TileDoorChanged(At(11, 10), BattleTilePart.WestWall, true, false), new TileDoorChanged(At(11, 11), BattleTilePart.WestWall, true, false)],
            opened.OfType<TileDoorChanged>());
        Assert.Empty(opened.OfType<TilePartChanged>());
        // What lies behind the door is seen now.
        Assert.Contains(opened.OfType<BattleSightChanged>(), static sight => sight.Side == BattleFaction.Player && sight.Tiles.Any(static tile => tile.Position.X > 11));
        var closed = Follow(arena, static battle => battle.Field.CloseUfoDoors());
        Assert.Equal([new TileDoorChanged(At(11, 10), BattleTilePart.WestWall, false, false), new TileDoorChanged(At(11, 11), BattleTilePart.WestWall, false, false)],
            closed.OfType<TileDoorChanged>());
    }

    [Fact]
    public void ABlastTellsEachPartOnceAndLastOfEachSmokingTileWhatIsLeft()
    {
        var arena = Night();
        for (var x = 10; x < 15; x++)
            for (var y = 15; y < 20; y++) arena.Put(x, y, 0, BattleTilePart.Floor, BurnFloor);
        arena.Put(12, 17, 0, BattleTilePart.ObjectPart, Crate);
        arena.Put(13, 17, 0, BattleTilePart.WestWall, ThinWall);
        arena.See();
        var type = RuntimeItemDamageRule.Predefined(RuntimeItemDamageRule.DamageHighExplosive);
        var events = Follow(arena, battle => battle.Explode(default, new(12 * 16 + 8, 17 * 16 + 8, 12), 400, type, 3, false));
        Assert.Contains(events, static raised => raised is TilePartChanged { Part: BattleTilePart.ObjectPart, Now.ObjectIndex: Rubble });
        Assert.Contains(events, static raised => raised is TilePartChanged { Part: BattleTilePart.WestWall, Now: null });
        var smoke = events.OfType<TileSmokeChanged>().GroupBy(static raised => raised.Position).ToArray();
        Assert.NotEmpty(smoke);
        foreach (var tile in smoke)
        {
            var at = arena.Map.TileIndex(tile.Key);
            Assert.Equal((arena.Map.Smoke(at), arena.Map.Fire(at)), (tile.Last().Smoke, tile.Last().Fire));
        }
        var parts = events.OfType<TilePartChanged>().ToArray();
        Assert.Equal(parts.Length, parts.DistinctBy(static raised => (raised.Position, raised.Part)).Count());
    }

    [Fact]
    public void ASpreadingFireIsToldOncePerTileAndTurnAndWhatIsWrittenBackIsNotTold()
    {
        var arena = Night();
        for (var x = 8; x < 14; x++)
            for (var y = 14; y < 20; y++) arena.Put(x, y, 0, BattleTilePart.Floor, Sturdy);
        foreach (var x in new[] { 10, 11 })
        {
            arena.Map.SetFire(arena.Tile(x, 16), 3);
            arena.Map.SetSmoke(arena.Tile(x, 16), 8);
        }
        arena.See();
        for (var turn = 0; turn < 4; turn++)
        {
            var events = Follow(arena, static battle =>
            {
                for (var tile = 0; tile < battle.Map.TileCount; tile++) battle.Map.SetOverlaps(tile, 0);
                battle.SpreadFireAndSmoke();
                battle.Field.CalculateLighting(BattleLightLayer.Fire, null, 0, true);
                battle.Field.RecalculateFov();
            });
            var told = events.OfType<TileSmokeChanged>().ToArray();
            Assert.NotEmpty(told);
            // (Smoke is taken off, spread and averaged: several writes for one tile.)
            Assert.Equal(told.Length, told.DistinctBy(static raised => raised.Position).Count());
        }
        var back = Follow(arena, battle =>
        {
            var tile = arena.Tile(20, 20);
            battle.Field.SetSmoke(tile, 5);
            battle.Field.SetSmoke(tile, 0);
            // The light of the whole map is worked out again and is the same.
            battle.Field.CalculateLighting(BattleLightLayer.Ambient, null, 0, true);
            battle.Field.RecalculateFov();
        });
        Assert.Empty(back);
    }

    [Fact]
    public void ABareTileThatGetsAPartIsToldWholeAndAScriptsDiscoveryToo()
    {
        var arena = Night();
        // Known, and nothing on it: it is in no view, so its shade is not either.
        var air = arena.Tile(10, 11, 1);
        arena.Map.SetDiscovered(air, BattleTilePart.Floor, true);
        var events = Follow(arena, battle => battle.Field.SetSmoke(air, 4));
        Assert.Equal<ICampaignEvent>([new TileSmokeChanged(At(10, 11, 1), 4, 0)], events.Where(static raised => raised is TileSmokeChanged));
        Assert.Equal(At(10, 11, 1), Assert.Single(events.OfType<BattleSightChanged>().Single(static sight => sight.Side == BattleFaction.Player).Tiles).Position);

        var dark = arena.Tile(0, 25);
        Assert.False(arena.Map.IsDiscovered(dark, BattleTilePart.Floor));
        arena = Night();
        var found = Follow(arena, battle => battle.Field.MakeDiscovered(dark, BattleTilePart.Floor));
        var sight = Assert.IsType<BattleSightChanged>(Assert.Single(found));
        Assert.Equal((At(0, 25), 1), (Assert.Single(sight.Tiles).Position, sight.Tiles[0].Parts.Count));
    }

    /// <summary>A second player's alien that X-COM's soldier can mind control, seen by both sides; with <paramref name="another"/> the player has a second alien.</summary>
    private static (Arena Arena, BattleItem Amp, BattleUnit? Other) Psi(bool another)
    {
        var (arena, amp) = BattlePsiTests.Psi();
        Shared(arena);
        BattleUnit? other = null;
        if (another)
        {
            var type = arena.Alien.UnitType;
            var (unit, armor) = arena.Battle.UnitRule(type);
            other = arena.Battle.TempUnit(arena.Battle.Units.Max(static known => known.Id) + 1, BattleFaction.Hostile, BattleController.Human(1), type, unit, armor, 0, summoned: false);
            other.TimeUnits = 40;
            other.Position = At(25, 25);
            arena.Battle.AddUnit(other);
            arena.Stand(other, 25, 25, 2);
        }
        arena.See();
        return (arena, amp, other);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMindControlledAlienTakesItsSightFromItsPlayerAndBringsItBackAtItsNewTurn(bool another)
    {
        var (arena, amp, other) = Psi(another);
        var alien = arena.Alien;
        var control = Follow(arena, new Attack(arena.Soldier.Id, amp.Id, BattleAimKind.MindControl, Target: At(15, 10)));
        Assert.Equal((BattleFaction.Player, BattleController.Human(1)), (alien.Faction, alien.HomeController));
        // The alien faces west and nobody else of its side does: what it saw is lost to its player, who is told after the conversion.
        var lost = control.SkipWhile(static raised => raised is not UnitMindControlled).OfType<BattleSightChanged>().Where(static sight => sight.Side == BattleFaction.Hostile).ToArray();
        Assert.Contains(lost, static sight => sight.Tiles.Any(static tile => tile.Position == new BattlePosition(12, 10, 0) && !tile.Visible));
        Assert.DoesNotContain(control.TakeWhile(static raised => raised is not UnitMindControlled), static raised => raised is BattleSightChanged);

        // It is X-COM's until X-COM's next turn starts, after the aliens' turn. (A player whose only alien is held has no unit to send that turn's end with, so the rule runs as a command here.)
        Follow(arena, new EndTurn(arena.Soldier.Id));
        Assert.Equal((BattleFaction.Hostile, BattleFaction.Player), (arena.Battle.Side, alien.Faction));
        var end = other is not null ? Follow(arena, new EndTurn(other.Id)) : Follow(arena, battle => battle.RunEndTurn(BattleRestoreCampaign.From(arena.Campaign)));
        Assert.Equal((BattleFaction.Player, BattleFaction.Hostile, BattleController.Human(1)), (arena.Battle.Side, alien.Faction, alien.Controller));
        Assert.Contains(end.OfType<BattleSightChanged>(), static sight => sight.Side == BattleFaction.Hostile && sight.Tiles.Any(static tile => tile.Visible));
    }

    [Fact]
    public void AnAlienConvertedToACivilianTakesItsSightFromItsPlayer()
    {
        var (arena, amp) = BattlePsiTests.Psi(amp: BattlePsiTests.Amp + "\n    convertToCivilian: true");
        Shared(arena);
        arena.See();
        var events = Follow(arena, new Attack(arena.Soldier.Id, amp.Id, BattleAimKind.MindControl, Target: At(15, 10)));
        Assert.Equal(BattleFaction.Neutral, arena.Alien.Faction);
        Assert.Contains(events.OfType<BattleSightChanged>(), static sight => sight.Side == BattleFaction.Hostile && sight.Tiles.Any(static tile => !tile.Visible));
    }

    [Fact]
    public void ARevivedAlienOfASecondPlayerThatJoinsXcomAtTheCloseTakesItsSightWithIt()
    {
        var (arena, _, _) = BattleShootingTests.Load();
        Shared(arena);
        arena.Battle.Options = arena.Battle.Options with { AutoEnd = true };
        arena.Alien.Health = 0;
        arena.Battle.CheckForCasualties(null, default);
        Assert.True(arena.Battle.AllEnemiesNeutralized);
        (arena.Alien.Status, arena.Alien.Health) = (BattleUnitStatus.Standing, 5);
        arena.Stand(arena.Alien, 15, 10, 6);
        arena.See();
        Assert.NotEmpty(arena.Alien.VisibleTiles);
        Follow(arena, new EndTurn(arena.Soldier.Id));
        Assert.Equal((BattleFaction.Player, new BattleOutcome(false, false, 1)), (arena.Alien.Faction, arena.Battle.PendingOutcome));
    }

    /// <summary>The kinds of the events in order, a run of one kind named once.</summary>
    private static string Order(IReadOnlyList<ICampaignEvent> events)
    {
        var names = new List<string>();
        foreach (var raised in events)
            if (names.Count == 0 || names[^1] != raised.GetType().Name) names.Add(raised.GetType().Name);
        return string.Join(' ', names);
    }

    [Fact]
    public void WhatAUnitDoesIsToldBeforeWhatItShowsWhoeverMadeIt()
    {
        // A command's turn, and the same turn before an attack and by the AI; everything is forgotten first, so each of them shows something.
        var arena = Night();
        arena.Forget();
        Assert.Equal("UnitTurned BattleSightChanged", Order(Follow(arena, new TurnUnit(arena.Soldier.Id, At(10, 15)))));

        var (shooting, gun, _) = BattleShootingTests.Load();
        Shared(shooting);
        shooting.Soldier.TimeUnits = shooting.Soldier.TurnCost(shooting.Rules);
        shooting.Forget();
        Assert.Equal("UnitTurned BattleSightChanged UnitAttackStopped", Order(Follow(shooting, new Attack(shooting.Soldier.Id, gun.Id, BattleAimKind.AimedShot, Target: At(10, 5)))));

        // The AI's turn and the kneel at its end: each before its own sight (another unit sees the kneeling one again).
        arena = Night();
        arena.Alien.TimeUnits = 60;
        arena.Forget();
        var turned = Follow(arena, battle => battle.AiTurn(arena.Alien, At(15, 15), BattleActionType.SnapShot, kneel: true));
        Assert.Equal("UnitTurned BattleSightChanged UnitKneeled BattleSightChanged", Order(turned));

        arena = Night();
        arena.Forget();
        Assert.Equal("UnitKneeled BattleSightChanged", Order(Follow(arena, new KneelUnit(arena.Soldier.Id))));
    }

    [Fact]
    public void AWalksKneelTurnAndDoorAreToldBeforeWhatTheyShow()
    {
        var arena = Night();
        arena.Soldier.Kneeled = true;
        for (var x = 6; x < 15; x++) arena.Put(x, 12, 0, BattleTilePart.NorthWall, UfoDoorCost);
        arena.See();
        arena.Forget();
        var events = Follow(arena, new WalkUnit(arena.Soldier.Id, At(10, 12), IgnoreSpottedEnemies: true));
        Assert.Equal("UnitKneeled BattleSightChanged UnitWalkTurned BattleSightChanged UnitWalkTurned BattleSightChanged UnitStepped BattleSightChanged " +
            "UnitWalkOpenedDoor TileDoorChanged BattleSightChanged UnitStepped BattleSightChanged UnitWalkEnded", Order(events));
    }

    [Fact]
    public void AUnitThatChangesSidesTakesItsSightWithIt()
    {
        var arena = Night();
        arena.Battle.Units.Where(static unit => unit.Faction == BattleFaction.Hostile).ToList().ForEach(static unit => unit.Controller = BattleController.Human(1));
        arena.See();
        var events = Follow(arena, battle =>
        {
            battle.ChangeFaction(arena.Alien, BattleFaction.Player);
            battle.Field.RecalculateFov();
        });
        Assert.Contains(events.OfType<BattleSightChanged>(), static sight => sight.Side == BattleFaction.Hostile && sight.Tiles.Any(static tile => !tile.Visible));
    }

    [Fact]
    public void OnlyThePlayersSidesAreToldAndNothingOutsideACommand()
    {
        // The alien is the AI's: nobody would read what its side sees.
        var arena = Flat(shade: 12, personalLight: true);
        arena.Battle.Events.Clear();
        arena.Battle.Field.SetSmoke(arena.Tile(10, 12), 6);
        arena.Battle.Field.RecalculateFov();
        Assert.Equal(0, arena.Battle.Events.Count);
        var events = Events(arena.Campaign.Execute(new WalkUnit(arena.Soldier.Id, At(10, 12))));
        Assert.NotEmpty(events.OfType<BattleSightChanged>());
        Assert.All(events.OfType<BattleSightChanged>(), static sight => Assert.Equal(BattleFaction.Player, sight.Side));
        // The command is over: a rule run by a query or a test tells nothing.
        arena.Battle.Field.DestroyPart(arena.Tile(10, 12), BattleTilePart.Floor, -1);
        Assert.Equal(0, arena.Battle.Events.Count);
    }

    [Fact]
    public void ARefusedCommandReturnsItsReasonAlone()
    {
        var arena = Night();
        var runtime = Runtime(arena);
        runtime.Register<RefusedRule>(command =>
        {
            command.Run(arena.Battle);
            return BattleRuntime.Blocked(BattleHostReasons.UnknownCommand);
        });
        Assert.Equal(BattleHostReasons.UnknownCommand.Code, Refusal(runtime.Execute(new RefusedRule(battle => battle.Field.SetSmoke(arena.Tile(10, 12), 6)))));
        // What it noted is not told by the next command.
        var next = Events(arena.Campaign.Execute(new TurnUnit(arena.Soldier.Id, At(10, 15))));
        Assert.IsType<UnitTurned>(Assert.Single(Actions(next)));
        Assert.Empty(next.OfType<TileSmokeChanged>());
    }

    [Fact]
    public void WhatOneSideSeesReachesItsOwnViewersOnly()
    {
        var arena = Night();
        var host = ((ICampaignQueryProvider)arena.Campaign).GetQuery<IBattleHostQueries>()!;
        var events = Events(arena.Campaign.Execute(new WalkUnit(arena.Soldier.Id, At(10, 13))));
        foreach (var side in new[] { BattleFaction.Player, BattleFaction.Hostile })
            Assert.All(host.FilterEvents(events, () => new BattleViewer(side)).OfType<BattleSightChanged>(), sight => Assert.Equal(side, sight.Side));
        Assert.NotEmpty(host.FilterEvents(events, static () => new BattleViewer(BattleFaction.Player)).OfType<BattleSightChanged>());
        Assert.Empty(host.FilterEvents(events, static () => null).OfType<BattleSightChanged>());
    }
}
