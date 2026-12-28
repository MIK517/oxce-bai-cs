using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary><c>autoCombat</c>'s rules (Phase 8 branch 4 S18, ADR 0056): the player's switch, the units' flags, and one think of the AI for each command.</summary>
public sealed class BattleAutoCombatTests
{
    /// <summary>Decides as the test says and records whom it was asked for.</summary>
    internal sealed class Decides(Action<BattleState, BattleAiAction>? decide = null) : IBattleAiDecider
    {
        public List<(int Unit, int Number)> Thinks { get; } = [];

        public void Think(BattleState battle, BattleAiAction action)
        {
            Thinks.Add((action.Actor.Id, action.Number));
            action.Type = BattleActionType.None;
            action.Target = action.Actor.RequiredPosition;
            decide?.Invoke(battle, action);
        }
    }

    internal static BattleUnit Mate(Arena arena, int id, int x, int slot = 0)
    {
        var unit = new BattleUnit(id, BattleFaction.Player, BattleController.Human(slot))
        {
            Stats = arena.Soldier.Stats,
            ArmorId = arena.Soldier.ArmorId,
            ArmorSize = 1,
            UnitType = arena.Alien.UnitType,
            Health = 100,
            TimeUnits = 50,
            Energy = 50,
            Morale = 100,
        };
        arena.Battle.AddUnit(unit);
        arena.Battle.SetTile(unit, new BattlePosition(x, 12, 0));
        return unit;
    }

    private static (Arena Arena, Decides Ai) On(Action<BattleState, BattleAiAction>? decide = null, bool perUnit = true)
    {
        var arena = Flat();
        var ai = new Decides(decide);
        arena.Battle.AiDecider = ai;
        arena.Soldier.TimeUnits = 50;
        arena.Battle.Options = arena.Battle.Options with { Pathing = arena.Battle.Options.Pathing with { AutoCombat = true, AutoCombatControlPerUnit = perUnit } };
        return (arena, ai);
    }

    private static IReadOnlyList<ICampaignEvent> Step(Arena arena, BattleUnit unit, bool selected = true)
    {
        var events = arena.Campaign.Execute(new PlayAutoCombat(unit.Id, selected)).Events;
        Assert.Null(((CampaignBattles)arena.Campaign.GetQuery<IBattleQuery>()!).Runtime!.Fault);
        Assert.DoesNotContain(events, static raised => raised is CampaignActionBlocked);
        return events;
    }

    private static string Refusal(Arena arena, ICampaignCommand command)
    {
        var (revision, random) = (arena.Battle.Revision, arena.Campaign.Random.State);
        var code = Assert.IsType<CampaignActionBlocked>(Assert.Single(arena.Campaign.Execute(command).Events)).Code;
        Assert.Equal((revision, random), (arena.Battle.Revision, arena.Campaign.Random.State));
        return code!;
    }

    private static int Selected(IReadOnlyList<ICampaignEvent> events) => Assert.Single(events.OfType<UnitSelected>()).UnitId;

    /// <summary>What a viewer gets of an event that the battle raised.</summary>
    private static IReadOnlyList<ICampaignEvent> Shown(Arena arena, ICampaignEvent raised, BattleViewer viewer) =>
        ((ICampaignQueryProvider)arena.Campaign).GetQuery<IBattleHostQueries>()!.FilterEvents([raised], () => viewer);

    [Fact]
    public void AStepIsOneThinkOfTheSelectedUnitAndThenTheSelectionGoesOnUntilNoneIsLeftAndTheTurnEnds()
    {
        var (arena, ai) = On();
        var mate = Mate(arena, 900, 8);
        // With no unit selected the first is, and no camera goes there.
        var first = Step(arena, mate, selected: false);
        Assert.Equal((arena.Soldier.Id, true, false), Assert.Single(first.OfType<UnitSelected>()) is var raised ? (raised.UnitId, raised.Saved, raised.Centers) : default);
        Assert.Empty(ai.Thinks);
        Assert.Equal(arena.Soldier.Id, arena.Battle.SelectedUnitId);
        // An idle unit gives its turn away, and the camera goes to the next.
        var next = Assert.Single(Step(arena, arena.Soldier).OfType<UnitSelected>());
        Assert.Equal((mate.Id, true), (next.UnitId, next.Centers));
        Assert.Equal([(arena.Soldier.Id, 1)], ai.Thinks);
        Assert.Equal(BattleFaction.Player, arena.Battle.Side);
        Assert.Equal(1, arena.Battle.Turn);
        // The last one: no confirmation is asked for, the turn ends inside the step.
        ai.Thinks.Clear();
        Step(arena, mate);
        Assert.Equal((mate.Id, 1), ai.Thinks[0]);
        Assert.Contains(ai.Thinks, thought => thought.Unit == arena.Alien.Id);
        Assert.Equal((BattleFaction.Player, 2, false), (arena.Battle.Side, arena.Battle.Turn, arena.Battle.EndTurnRequested));
    }

    [Fact]
    public void AUnitThatThePlayerPlaysIsSelectedAndRefusedAndNotSkipped()
    {
        var (arena, ai) = On();
        var mate = Mate(arena, 900, 8);
        mate.AllowAutoCombat = false;
        Assert.Equal(mate.Id, Selected(Step(arena, arena.Soldier)));
        Assert.Equal("battle.auto-combat-unit-played", Refusal(arena, new PlayAutoCombat(mate.Id)));
        Assert.Single(ai.Thinks);
        // Without the control of each unit its flag does not count.
        arena.Battle.Options = arena.Battle.Options with { Pathing = arena.Battle.Options.Pathing with { AutoCombatControlPerUnit = false } };
        Step(arena, mate);
        Assert.Equal((mate.Id, 1), ai.Thinks[1]);
    }

    [Fact]
    public void AStepIsRefusedWithTheSwitchOffForAnothersUnitAndForOneThatIsOut()
    {
        var (arena, _) = On();
        arena.Campaign.Execute(new SetAutoCombat(arena.Soldier.Id, false));
        Assert.Equal("battle.auto-combat-off", Refusal(arena, new PlayAutoCombat(arena.Soldier.Id)));
        Assert.Equal("battle.auto-combat-off", Refusal(arena, new PlayAutoCombat(arena.Soldier.Id, false)));
        arena.Campaign.Execute(new SetAutoCombat(arena.Soldier.Id, true));
        Assert.NotEqual("battle.auto-combat-off", Refusal(arena, new PlayAutoCombat(arena.Alien.Id)));
        arena.Soldier.Status = BattleUnitStatus.Unconscious;
        Refusal(arena, new PlayAutoCombat(arena.Soldier.Id));
    }

    [Fact]
    public void AStepIsRefusedBeforeItChangesAnythingWhenTheEndOfTheTurnWouldBe()
    {
        var (arena, ai) = On();
        arena.Battle.Field.VoxelData = new(new ushort[16]);
        Assert.Equal(BattleFlowReasons.LineOfFireDataInvalid.Code, Refusal(arena, new PlayAutoCombat(arena.Soldier.Id)));
        Assert.Empty(ai.Thinks);
    }

    [Fact]
    public void AUnitActsTwiceAndIsThenLeftForTheNextWithItsCounterKeptBetweenTheSteps()
    {
        // Two actions that each turn the unit: the counter is the slot's, so a step of another slot between them leaves it.
        var (arena, ai) = On((battle, action) =>
        {
            if (action.Actor.Faction != BattleFaction.Player) return;
            action.Type = BattleActionType.Turn;
            action.Target = action.Actor.RequiredPosition with { X = action.Actor.RequiredPosition.X + (action.Number == 1 ? -1 : 1) };
        });
        var mate = Mate(arena, 900, 8);
        var other = Mate(arena, 901, 6, slot: 1);
        Assert.Empty(Step(arena, arena.Soldier).OfType<UnitSelected>());
        Assert.Equal(6, arena.Soldier.Direction);
        Step(arena, other);
        Assert.Empty(Step(arena, arena.Soldier).OfType<UnitSelected>());
        Assert.Equal([(arena.Soldier.Id, 1), (other.Id, 1), (arena.Soldier.Id, 2)], ai.Thinks);
        Assert.Equal(mate.Id, Selected(Step(arena, arena.Soldier)));
        Assert.Equal(3, ai.Thinks.Count);
        Assert.False(arena.Soldier.DontReselect);
        // The new unit starts at one.
        Step(arena, mate);
        Assert.Equal((mate.Id, 1), ai.Thinks[3]);
    }

    [Fact]
    public void AUnitThatWaitsIsPassedOverAndMayBeSelectedAgain()
    {
        var (arena, _) = On(static (battle, action) => action.Type = BattleActionType.Wait);
        var mate = Mate(arena, 900, 8);
        Assert.Equal(mate.Id, Selected(Step(arena, arena.Soldier)));
        Assert.Equal(arena.Soldier.Id, Selected(Step(arena, mate)));
    }

    [Fact]
    public void APanickingUnitPanicsInItsStepAndTheAiThinksOfNothing()
    {
        var (arena, ai) = On();
        Mate(arena, 900, 8);
        arena.Soldier.Status = BattleUnitStatus.Panicking;
        Step(arena, arena.Soldier);
        Assert.Empty(ai.Thinks);
        Assert.NotEqual(BattleUnitStatus.Panicking, arena.Soldier.Status);
        Assert.Equal(1, arena.Battle.Turn);
    }

    [Fact]
    public void ThePlayersOfASideHaveTheirOwnSwitchesAndSelectionsAndTheTurnWaitsForTheOther()
    {
        var (arena, ai) = On();
        var other = Mate(arena, 901, 6, slot: 1);
        arena.Battle.SelectedUnitId = arena.Soldier.Id;
        Assert.Equal([new AutoCombatChanged(1, false)], arena.Campaign.Execute(new SetAutoCombat(other.Id, false)).Events);
        Assert.Equal("battle.auto-combat-off", Refusal(arena, new PlayAutoCombat(other.Id)));
        // The first player's last unit is done, but the second still has one.
        var done = Step(arena, arena.Soldier);
        Assert.Empty(done.OfType<UnitSelected>());
        Assert.Equal(new AutoCombatFinished(0), Assert.Single(done.OfType<AutoCombatFinished>()));
        Assert.Equal((1, false), (arena.Battle.Turn, arena.Battle.EndTurnRequested));
        arena.Campaign.Execute(new SetAutoCombat(other.Id, true));
        arena.Battle.SelectedUnitId = arena.Soldier.Id;
        // His selection is not the saved one.
        var selected = Assert.Single(Step(arena, other, selected: false).OfType<UnitSelected>());
        Assert.Equal((other.Id, false, arena.Soldier.Id), (selected.UnitId, selected.Saved, arena.Battle.SelectedUnitId));
        Step(arena, other);
        Assert.Equal(2, arena.Battle.Turn);
        Assert.Equal([arena.Soldier.Id, other.Id], ai.Thinks.Take(2).Select(static thought => thought.Unit));
    }

    [Fact]
    public void ASwitchThatIsAsAskedChangesNothingAndOneThatIsNotIsToldToItsPlayerAlone()
    {
        var (arena, _) = On();
        var revision = arena.Battle.Revision;
        Assert.Empty(arena.Campaign.Execute(new SetAutoCombat(arena.Soldier.Id, true)).Events);
        Assert.Equal(revision, arena.Battle.Revision);
        var told = Assert.Single(arena.Campaign.Execute(new SetAutoCombat(arena.Soldier.Id, false)).Events);
        Assert.Equal(new AutoCombatChanged(0, false), told);
        Assert.Equal(revision + 1, arena.Battle.Revision);
        // A dead unit names its player too.
        arena.Soldier.Status = BattleUnitStatus.Dead;
        Assert.Equal([new AutoCombatChanged(0, true)], arena.Campaign.Execute(new SetAutoCombat(arena.Soldier.Id, true)).Events);
        Assert.IsType<CampaignActionBlocked>(Assert.Single(arena.Campaign.Execute(new SetAutoCombat(arena.Alien.Id, true)).Events));

        Assert.Single(Shown(arena, told, BattleViewer.LocalPlayer));
        Assert.Empty(Shown(arena, told, new BattleViewer(BattleFaction.Player, 1)));
        Assert.Empty(Shown(arena, told, new BattleViewer(BattleFaction.Hostile, 0)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ANewTurnTurnsTheSwitchesOffByTheOption(bool eachTurn)
    {
        var (arena, _) = On();
        var other = Mate(arena, 901, 6, slot: 1);
        arena.Campaign.Execute(new SetAutoCombat(other.Id, false));
        arena.Battle.Options = arena.Battle.Options with { AutoCombatEachTurn = eachTurn };
        var events = arena.Campaign.Execute(new EndTurn(arena.Soldier.Id)).Events;
        Assert.Equal(2, arena.Battle.Turn);
        Assert.Equal(eachTurn, arena.Battle.AutoCombatView(BattleViewer.LocalPlayer)!.On);
        // He whose switch was off is told too, as his client may have an "on" that it has not sent.
        Assert.Equal(eachTurn ? [] : [new AutoCombatChanged(0, false), new AutoCombatChanged(1, false)], events.OfType<AutoCombatChanged>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABattleOpensWithTheOptionsSwitchUnlessTheOptionTurnsItOff(bool eachCombat)
    {
        var (campaign, _) = Requested(SightRules(0), "UFO_SUITED");
        campaign.UserOptions = UserOptions.Defaults.With("autoCombat", "true").With("autoCombatEachCombat", eachCombat ? "true" : "false");
        Started(campaign);
        campaign.Execute(new BeginBriefing("T", "C"));
        var battle = Battle(campaign);
        var soldier = battle.Units.First(static unit => unit.Faction == BattleFaction.Player);
        // The battlescape is not open yet.
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new SetAutoCombat(soldier.Id, false)).Events));
        Assert.True(battle.AutoCombatView(BattleViewer.LocalPlayer)!.On);
        var events = campaign.Execute(new ConfirmBriefing()).Events;
        Assert.IsType<BriefingConfirmed>(events[0]);
        Assert.Equal(eachCombat ? [] : [new AutoCombatChanged(0, false)], events.Skip(1));
        Assert.Equal(eachCombat, Battle(campaign).AutoCombatView(BattleViewer.LocalPlayer)!.On);
    }

    [Fact]
    public void TheHostsOptionsAndTheNextStageKeepThePlayersSwitches()
    {
        var before = new BattleOptions { Pathing = new() { AutoCombat = true, AutoCombatSwitches = new Dictionary<int, bool> { [1] = false } } };
        var kept = new BattleOptions { Strafe = true, Pathing = new() { BrutalAi = false } }.KeepingAutoCombat(before);
        Assert.Equal((true, false, true, false), (kept.Strafe, kept.Pathing.BrutalAi, kept.Pathing.AutoCombatOf(BattleController.Human(0)), kept.Pathing.AutoCombatOf(BattleController.Human(1))));
    }

    [Fact]
    public void TheDefaultsOfUnitsThatAreNoSoldiersFollowTheirOptions()
    {
        foreach (var (key, own, others) in new[] { ("autoCombatDefaultHWP", false, true), ("autoCombatDefaultMindControl", true, false) })
        {
            var (campaign, _) = Requested(SightRules(0), "UFO_SUITED");
            campaign.UserOptions = UserOptions.Defaults.With(key, "false");
            Started(campaign);
            var battle = Battle(campaign);
            Assert.All(battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile), unit => Assert.Equal(others, unit.AllowAutoCombat));
            Assert.All(battle.Units.Where(static unit => unit.SoldierId is not null), static unit => Assert.True(unit.AllowAutoCombat));
            var vehicle = new BattleUnit(900, BattleFaction.Player, BattleController.Human(0)) { Stats = battle.Units[0].Stats, ArmorId = battle.Units[0].ArmorId, ArmorSize = 1, Health = 1 };
            battle.AddUnit(vehicle);
            battle.DeriveAutoCombatDefaults();
            Assert.Equal(own, vehicle.AllowAutoCombat);
        }
    }

    /// <summary>The soldiers that a campaign starts with have the option's value, and keep it.</summary>
    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void TheSoldiersOfANewCampaignFollowTheirOption(string option, bool allows)
    {
        var (requested, _) = Requested(SightRules(0) + "\nstartingBase:\n  randomSoldiers: 2\n", "UFO_SUITED");
        var campaign = CampaignFactory.Create(requested.Content, new NewCampaignRequest(TestFixtures.DefaultCampaignId, "New", TestFixtures.LogisticsModId, [TestFixtures.LogisticsModId], CampaignDifficulty.Beginner)
        {
            Options = CampaignOptions.FromUserOptions(UserOptions.Defaults.With("autoCombatDefaultSoldier", option)),
        }, new SplitMix64RandomSource(1), TestFixtures.FixedClock.Instance);
        var soldiers = campaign.Capture().Bases[0].Soldiers;
        Assert.Equal(2, soldiers.Count);
        Assert.All(soldiers, soldier => Assert.Equal(allows, soldier.Personal!.AllowAutoCombat));
    }

    [Fact]
    public void AUnitsFlagsAreItsOwnAndLeaveTheSoldiers()
    {
        var (arena, _) = On();
        var id = arena.Soldier.Id;
        var soldier = arena.Battle.CampaignLink!.SoldierOf(arena.Soldier.SoldierId!.Value)!;
        var (allows, leeroy) = (soldier.Personal.AllowAutoCombat, soldier.Personal.IsLeeroyJenkins);
        var told = Assert.Single(arena.Campaign.Execute(new SetUnitAutoCombat(id, Allowed: false)).Events);
        Assert.Equal(new UnitAutoCombatChanged(id, false, leeroy), told);
        AssertShownToItsSide(arena, told);
        Assert.Equal([new UnitAutoCombatChanged(id, false, !leeroy)], arena.Campaign.Execute(new SetUnitAutoCombat(id, LeeroyJenkins: !leeroy)).Events);
        soldier = arena.Battle.CampaignLink!.SoldierOf(arena.Soldier.SoldierId!.Value)!;
        Assert.Equal((allows, leeroy), (soldier.Personal.AllowAutoCombat, soldier.Personal.IsLeeroyJenkins));
        Assert.IsType<CampaignActionBlocked>(Assert.Single(arena.Campaign.Execute(new SetUnitAutoCombat(arena.Alien.Id, true)).Events));

        var view = arena.Battle.AutoCombatView(BattleViewer.LocalPlayer)!;
        Assert.Equal((true, true), (view.On, view.PerUnit));
        Assert.Equal([new BattleAutoCombatUnit(id, false, !leeroy, false, new BattleUnitNameView(soldier.Personal.Name, ""), arena.Battle.CampaignLink.DescribeSoldier(arena.Soldier.SoldierId.Value)!.Rank)], view.Units);
        Assert.Empty(arena.Battle.AutoCombatView(new BattleViewer(BattleFaction.Player, 1))!.Units);
        Assert.Null(arena.Battle.AutoCombatView(new BattleViewer(BattleFaction.Hostile, 0)));
        // The save has the unit's flag, and no Leeroy.
        var restored = CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), arena.Campaign.BattleTerrainFiles, arena.Campaign.UserOptions);
        var loaded = Battle(restored).UnitById(id)!;
        Assert.Equal((false, null), (loaded.AllowAutoCombat, loaded.LeeroyJenkins));
    }

    /// <summary>SoldiersAIState's getName(true, 19) and getRankString.</summary>
    [Theory]
    [InlineData("Anna Bohr of Copenhagen", "Anna Bohr of Copen/k")]
    [InlineData("Anna", "Anna/k")]
    public void TheViewHasTheNameWithItsStatStringInNineteenLettersAndTheRank(string name, string shown)
    {
        var arena = Duel(global: "statStrings:\n  - {string: k, throwing: [0, ~]}\n", unitExtra: "    rank: STR_LIVE_SOLDIER\n");
        // A callsign is not shown here.
        Assert.True(arena.Campaign.ChangeSoldier(arena.Soldier.SoldierId!.Value, soldier => soldier with { Name = name, Callsign = "Comet" }));
        var mate = Mate(arena, 900, 8);
        var units = arena.Battle.AutoCombatView(BattleViewer.LocalPlayer)!.Units;
        Assert.Equal([(arena.Soldier.Id, new BattleUnitNameView(shown, "")), (mate.Id, new BattleUnitNameView("", mate.UnitRule!.Race))], units.Select(static unit => (unit.UnitId, unit.Name)));
        Assert.Equal([arena.Battle.CampaignLink!.DescribeSoldier(arena.Soldier.SoldierId.Value)!.Rank, "STR_LIVE_SOLDIER"], units.Select(static unit => unit.Rank));
        Assert.NotEqual("", units[0].Rank);
    }

    [Fact]
    public void AnActionThatDoesNothingTellsItsPlayerWhy()
    {
        var (arena, _) = On(static (battle, action) =>
        {
            action.Type = BattleActionType.Turn;
            action.Target = action.Actor.RequiredPosition with { X = action.Actor.RequiredPosition.X - 1 };
        });
        Mate(arena, 900, 8);
        // One time unit is enough for a brutal unit, which X-COM's are, to think, and too few to turn around.
        arena.Soldier.TimeUnits = 1;
        var events = Step(arena, arena.Soldier);
        var stopped = Assert.Single(events.OfType<AiActionStopped>());
        Assert.Equal(new AiActionStopped(arena.Soldier.Id, "STR_NOT_ENOUGH_TIME_UNITS"), stopped);
        AssertShownToItsSide(arena, stopped);
    }

    /// <summary>What a unit did or may do is its side's to know, as with a player's own command that stops (<see cref="UnitAttackStopped"/>); a client warns of its own units.</summary>
    private static void AssertShownToItsSide(Arena arena, ICampaignEvent raised)
    {
        Assert.Single(Shown(arena, raised, BattleViewer.LocalPlayer));
        Assert.Single(Shown(arena, raised, new BattleViewer(BattleFaction.Player, 1)));
        Assert.Empty(Shown(arena, raised, new BattleViewer(BattleFaction.Hostile, 0)));
    }

    [Theory]
    [InlineData(BattleActionType.Walk)]
    [InlineData(BattleActionType.MindControl)]
    [InlineData(BattleActionType.Hit)]
    [InlineData(BattleActionType.SnapShot)]
    public void AWalkAndEveryAttackThatCannotBePaidTellWhy(object kind)
    {
        // popState warns of each state's result. The target is in front of the unit, so no turn stops first.
        var type = (BattleActionType)kind;
        var arena = Duel(gun: "tuSnap: 40\naccuracySnap: 100\ntuMelee: 40\naccuracyMelee: 100",
            more: static rules => Replaced(rules, "  - type: AMP\n    battleType: 9\n", "  - type: AMP\n    battleType: 9\n    costMindControl: {time: 40}\n    flatMindControl: {time: true}\n    psiAttackName: STR_PSI\n"));
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToList()) arena.Battle.RemoveItem(item);
        var weapon = GunFor(arena.Battle, arena.Soldier);
        if (type == BattleActionType.MindControl) arena.Battle.AddItem(weapon = new BattleItem(arena.Battle.TakeItemId(), "AMP") { OwnerUnitId = arena.Soldier.Id, Slot = "STR_LEFT_HAND" });
        arena.Battle.AiDecider = new Decides((battle, action) =>
        {
            action.Type = type;
            action.Weapon = weapon;
            action.Target = type == BattleActionType.Walk ? action.Actor.RequiredPosition with { X = action.Actor.RequiredPosition.X + 1 } : arena.Alien.RequiredPosition;
        });
        arena.Campaign.Execute(new SetAutoCombat(arena.Soldier.Id, true));
        Mate(arena, 900, 8);
        arena.Soldier.TimeUnits = 1;
        Assert.Equal(new AiActionStopped(arena.Soldier.Id, "STR_NOT_ENOUGH_TIME_UNITS"), Assert.Single(Step(arena, arena.Soldier).OfType<AiActionStopped>()));
        Assert.Equal((1, true), (arena.Soldier.TimeUnits, arena.Soldier.Ai!.WantToEndTurn));
    }

    [Fact]
    public void ANewTurnStartsTheCounterOfEverySlotOver()
    {
        var (arena, ai) = On(static (battle, action) =>
        {
            if (action.Actor.Faction != BattleFaction.Player) return;
            action.Type = BattleActionType.Turn;
            action.Target = action.Actor.RequiredPosition with { X = action.Actor.RequiredPosition.X + (action.Actor.Direction == 2 ? -1 : 1) };
        });
        var other = Mate(arena, 901, 6, slot: 1);
        Step(arena, arena.Soldier);
        Step(arena, other);
        arena.Campaign.Execute(new EndTurn(arena.Soldier.Id));
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
        Step(arena, arena.Soldier);
        Step(arena, other);
        foreach (var unit in new[] { arena.Soldier, other }) Assert.Equal([(unit.Id, 1), (unit.Id, 1)], ai.Thinks.Where(thought => thought.Unit == unit.Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AReactionToAUnitThatIsNoLongerSelectedIsCancelled(bool idles)
    {
        // An idle unit turns and kneels once the selection has gone on, and the reaction asks for the selected unit. In an action of its own it still is the one.
        var arena = Duel(gun: "accuracySnap: 200\ntuSnap: 10", clip: "power: 1\ndamageType: 1");
        arena.Battle.AiDecider = new Decides((battle, action) =>
        {
            action.Type = idles ? BattleActionType.None : BattleActionType.Turn;
            action.Kneel = true;
            action.Target = action.Actor.RequiredPosition with { X = action.Actor.RequiredPosition.X - 1 };
        });
        arena.Campaign.Execute(new SetAutoCombat(arena.Soldier.Id, true));
        GunFor(arena.Battle, arena.Alien);
        arena.Alien.Stats = arena.Alien.Stats with { Reactions = 200, Firing = 200, TimeUnits = 100 };
        arena.Soldier.Stats = arena.Soldier.Stats with { Reactions = 1 };
        (arena.Alien.TimeUnits, arena.Soldier.TimeUnits) = (100, 50);
        var mate = Mate(arena, 900, 8);
        var events = Step(arena, arena.Soldier);
        Assert.True(arena.Soldier.Kneeled);
        Assert.Equal(idles ? mate.Id : arena.Soldier.Id, arena.Battle.SelectedUnitId);
        Assert.Contains(events, raised => raised is ReactionFireBegan began && began.UnitId == arena.Alien.Id);
        Assert.Equal(!idles, events.OfType<UnitFired>().Any(fired => fired.UnitId == arena.Alien.Id));
    }

    [Fact]
    public void AStepEndsTheAimsOfItsPlayerAloneAndForgetsWhoWasHit()
    {
        var (arena, _) = On();
        var mate = Mate(arena, 900, 8);
        var other = Mate(arena, 901, 6, slot: 1);
        var aim = new BattleSkillAim("S", BattleAimKind.SnapShot, -1, false, false);
        (mate.SkillAim, other.SkillAim) = (aim, aim);
        (mate.HitState, other.HitState, arena.Alien.HitState) = (true, true, true);
        Step(arena, arena.Soldier);
        Assert.Equal((null, aim), (mate.SkillAim, other.SkillAim));
        Assert.Equal((false, false, false), (mate.HitState, other.HitState, arena.Alien.HitState));
    }

    [Fact]
    public void ThatThePlayersUnitsAreDoneIsToldToHimAlone()
    {
        var (arena, _) = On();
        Mate(arena, 901, 6, slot: 1);
        var finished = Assert.Single(Step(arena, arena.Soldier).OfType<AutoCombatFinished>());
        Assert.Single(Shown(arena, finished, BattleViewer.LocalPlayer));
        Assert.Empty(Shown(arena, finished, new BattleViewer(BattleFaction.Player, 1)));
        Assert.Empty(Shown(arena, finished, new BattleViewer(BattleFaction.Hostile, 0)));
    }

    [Fact]
    public void AUnitThatIsMadeInTheBattleTakesTheDefaultOfItsSide()
    {
        foreach (var (own, others) in new[] { (false, true), (true, false) })
        {
            var (arena, _) = On();
            arena.Battle.Options = arena.Battle.Options with { AutoCombatDefaultHwp = own, AutoCombatDefaultMindControl = others };
            foreach (var (id, faction, allows) in new[] { (900, BattleFaction.Player, own), (910, BattleFaction.Hostile, others), (920, BattleFaction.Neutral, others) })
            {
                var host = Mate(arena, id, id / 10 - 86);
                (host.SpawnUnit, host.SpawnUnitFaction) = ("ALIEN", (int)faction);
                var made = arena.Battle.ConvertUnit(host)!;
                Assert.Equal((faction, allows), (made.OriginalFaction, made.AllowAutoCombat));
            }
        }
    }

    [Fact]
    public void TheSwitchAndTheFlagsCanBeSetWhileTheAutomaticEndOfTheTurnWouldBeRefused()
    {
        var (arena, _) = On();
        arena.Battle.Options = arena.Battle.Options with { AutoEnd = true };
        arena.Battle.Field.VoxelData = new(new ushort[16]);
        Assert.Equal(BattleFlowReasons.LineOfFireDataInvalid.Code, Refusal(arena, new PlayAutoCombat(arena.Soldier.Id)));
        Assert.IsType<UnitAutoCombatChanged>(Assert.Single(arena.Campaign.Execute(new SetUnitAutoCombat(arena.Soldier.Id, Allowed: false)).Events));
        Assert.Equal([new AutoCombatChanged(0, false)], arena.Campaign.Execute(new SetAutoCombat(arena.Soldier.Id, false)).Events);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AUnitWhoseSaveTellsNoFlagTakesTheOptionsDefault(bool allows)
    {
        var (arena, _) = On();
        var snapshot = arena.Campaign.Capture();
        snapshot = snapshot with { Battle = snapshot.Battle! with { Units = [.. snapshot.Battle.Units.Select(static unit => unit with { AllowAutoCombat = null })] } };
        var restored = CampaignState.Restore(snapshot, arena.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), arena.Campaign.BattleTerrainFiles,
            UserOptions.Defaults.With("autoCombatDefaultMindControl", allows ? "true" : "false"));
        Assert.Equal(allows, Battle(restored).UnitById(arena.Alien.Id)!.AllowAutoCombat);
    }

    [Fact]
    public void AnArmorThatMayNotMoveStaysWhereTheAiWouldWalk()
    {
        // UnitWalkBState::think pops at once for it, without a warning: a turret of Rosigma plans a way down a lift.
        var arena = Flat(soldierExtra: "    allowsMoving: false\n");
        arena.Battle.AiDecider = new Decides(static (battle, action) =>
        {
            action.Type = BattleActionType.Walk;
            action.Target = action.Actor.RequiredPosition with { X = action.Actor.RequiredPosition.X - 1 };
        });
        arena.Soldier.TimeUnits = 50;
        arena.Campaign.Execute(new SetAutoCombat(arena.Soldier.Id, true));
        Mate(arena, 900, 8);
        Assert.Empty(Step(arena, arena.Soldier));
        Assert.Equal((new BattlePosition(10, 10, 0), 50, true), (arena.Soldier.RequiredPosition, arena.Soldier.TimeUnits, arena.Soldier.Ai!.WantToEndTurn));
    }

    [Fact]
    public void AUnitThatFallsInItsStepLeavesTheSelectionToTheNextStep()
    {
        // The alien's reaction to the soldier's walk kills him: nobody is selected, and the turn goes on with the next.
        var arena = Duel(gun: "accuracySnap: 200\ntuSnap: 10", clip: "power: 200\ndamageType: 1");
        arena.Battle.AiDecider = new Decides(static (battle, action) =>
        {
            action.Type = BattleActionType.Walk;
            action.Target = action.Actor.RequiredPosition with { X = action.Actor.RequiredPosition.X - 1 };
        });
        arena.Campaign.Execute(new SetAutoCombat(arena.Soldier.Id, true));
        GunFor(arena.Battle, arena.Alien);
        arena.Alien.Stats = arena.Alien.Stats with { Reactions = 200, Firing = 200, TimeUnits = 100 };
        arena.Soldier.Stats = arena.Soldier.Stats with { Reactions = 1 };
        (arena.Alien.TimeUnits, arena.Soldier.TimeUnits, arena.Soldier.Health) = (100, 50, 1);
        var mate = Mate(arena, 900, 8);
        for (var step = 0; step < 2 && !arena.Soldier.IsOut; step++) Step(arena, arena.Soldier);
        Assert.True(arena.Soldier.IsOut);
        Assert.Null(arena.Battle.SelectedUnitId);
        Assert.Equal((BattleFaction.Player, 1), (arena.Battle.Side, arena.Battle.Turn));
        Assert.Equal(mate.Id, Selected(Step(arena, mate, selected: false)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheRealAiPlaysXcomsWholeTurns(bool brutal)
    {
        // The port's own decisions for the player's side, over the units' own turns: each step answers, and the turns go by.
        var arena = Duel();
        arena.Battle.Options = arena.Battle.Options with { Pathing = arena.Battle.Options.Pathing with { AutoCombat = true, BrutalAi = brutal } };
        GunFor(arena.Battle, arena.Soldier);
        arena.Soldier.TimeUnits = 50;
        int? selected = arena.Soldier.Id;
        var acted = false;
        for (var step = 0; step < 200 && arena.Battle.Turn < 4 && arena.Battle.PendingOutcome is null && !arena.Soldier.IsOut; step++)
        {
            var events = Step(arena, arena.Soldier, selected is not null);
            acted |= events.Any(static raised => raised is not UnitSelected);
            selected = arena.Battle.SelectedUnitId;
        }
        Assert.True(acted);
        Assert.True(arena.Battle.Turn >= 4 || arena.Battle.PendingOutcome is not null || arena.Soldier.IsOut);
        Assert.Empty(arena.Battle.FallingUnits);
    }
}
