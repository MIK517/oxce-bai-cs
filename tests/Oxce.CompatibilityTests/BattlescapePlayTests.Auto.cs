using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleAutoCombatTests;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary><c>autoCombat</c> played on the battlescape (Phase 8 branch 4 S19, ADR 0056): the key, the option, the steps that the client asks for, and the list of the units that the AI may play.</summary>
public sealed partial class BattlescapePlayTests
{
    /// <summary>A soldier and his mate at (8, 12), whom the AI plays as the test says when the switch is on.</summary>
    private static (Arena Arena, Decides Ai, BattleUnit Mate) Auto(bool on = true, Action<BattleState, BattleAiAction>? decide = null, Arena? arena = null)
    {
        arena ??= Armed();
        var mate = BattleAutoCombatTests.Mate(arena, 900, 8);
        var ai = new Decides(decide);
        arena.Battle.AiDecider = ai;
        arena.Battle.Options = arena.Battle.Options with { Pathing = arena.Battle.Options.Pathing with { AutoCombat = on, AutoCombatControlPerUnit = true } };
        return (arena, ai, mate);
    }

    /// <summary>The key of the AI's list is by default the C, which with Ctrl or Alt has another use too: without it only that is seen.</summary>
    private static UserOptions NoAiList() => With(("keyAIList", "0"));

    private static bool HostSwitch(Arena arena) => arena.Battle.AutoCombatView(BattleViewer.LocalPlayer)!.On;

    /// <summary>A tile to the left for X-COM's units, and nothing as their second action, which ends their turn.</summary>
    private static void GoLeft(BattleState battle, BattleAiAction action)
    {
        if (action.Actor.Faction != BattleFaction.Player || action.Number != 1) return;
        action.Type = BattleActionType.Walk;
        action.Target = action.Actor.RequiredPosition with { X = action.Actor.RequiredPosition.X - 1 };
    }

    /// <summary>The commands that the client sent, each of which the host runs.</summary>
    private static Func<ICampaignCommand, CampaignCommandResult?> Sent<T>(List<T> sent) where T : ICampaignCommand => command =>
    {
        if (command is T wanted) sent.Add(wanted);
        return null;
    };

    // ---- the key and the option ----

    [Fact]
    public void TheKeyTurnsTheOptionWithAnInfoboxAndTheAiPlaysOnceThatIsGone()
    {
        var (arena, ai, _) = Auto(on: false);
        using var play = new Playing(mods, arena);
        var written = new List<(string, string)>();
        play.Context.Layer.Ui.OptionWritten = (id, value) => written.Add((id, value));
        play.Key("keyToggleAutoPlay", InputKeyModifiers.Alt);
        Assert.Same(play.Screen, play.Top);
        play.Key("keyToggleAutoPlay", Ctrl);
        Assert.Equal("STR_AUTOPLAY_ENABLED", Assert.IsType<InfoboxState>(play.Top).Text.Content);
        Assert.Equal([("autoCombat", "true")], written);
        // The window holds the AI.
        play.Tick(3);
        Assert.Empty(ai.Thinks);
        play.Click(100, 60);
        play.Tick();
        Assert.True(HostSwitch(arena));
        Assert.Equal((arena.Soldier.Id, 1), Assert.Single(ai.Thinks));

        play.Key("keyToggleAutoPlay", Ctrl);
        Assert.Equal("STR_AUTOPLAY_DISABLED", Assert.IsType<InfoboxState>(play.Top).Text.Content);
        play.Click(100, 60);
        play.Tick(20);
        Assert.False(HostSwitch(arena));
        Assert.Single(ai.Thinks);
        Assert.Equal(("autoCombat", "false"), written[^1]);
        // The battle is the player's again.
        play.ClickTile(8, 14, Right);
        Assert.Equal((900, true), (play.Selected, arena.Battle.UnitById(900)!.Direction != 0));
    }

    [Fact]
    public void TheKeyEndsTheAiWhileItsStepIsShown()
    {
        var (arena, ai, _) = Auto(decide: GoLeft);
        using var play = new Playing(mods, arena);
        play.Tick(2);
        Assert.True(play.Screen.IsPlaying);
        play.Key("keyToggleAutoPlay", Ctrl);
        Assert.IsType<InfoboxState>(play.Top);
        play.Click(100, 60);
        play.Finish();
        play.Tick(20);
        Assert.Equal((At(9, 10), At(9, 10), false), (arena.Soldier.Position, Shown(play, arena.Soldier.Id).Position, HostSwitch(arena)));
        Assert.Single(ai.Thinks);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABattleThatOpensTellsTheOptionHowItsSwitchStands(bool on)
    {
        // As after a load with autoCombatEachCombat off, which tells no event.
        var (arena, ai, _) = Auto(on);
        using var play = new Playing(mods, arena, With(("autoCombat", on ? "false" : "true")));
        Assert.Equal(on, play.Context.Layer.Ui.AutoCombat);
        play.Tick(2);
        Assert.Equal((on, on), (HostSwitch(arena), ai.Thinks.Count != 0));
    }

    [Fact]
    public void AnOptionChangedOverTheBattleIsSentToItOnce()
    {
        var (arena, ai, _) = Auto(on: false);
        var sent = new List<SetAutoCombat>();
        using var play = new Playing(mods, arena, answer: Sent(sent));
        play.Tick(5);
        Assert.Empty(sent);
        play.Context.Layer.Ui.Apply(With(("autoCombat", "true")));
        play.Tick(2);
        Assert.Equal([new SetAutoCombat(arena.Soldier.Id, true)], sent);
        Assert.NotEmpty(ai.Thinks);
    }

    [Fact]
    public void AChoiceThatTheHostRefusesIsNotAskedAgain()
    {
        var (arena, _, _) = Auto(on: false);
        var asked = 0;
        using var play = new Playing(mods, arena, answer: command =>
        {
            if (command is not (SetAutoCombat or PlayAutoCombat)) return null;
            asked++;
            return new CampaignCommandResult([new CampaignActionBlocked("no") { Code = "battle.auto-combat-off" }]);
        });
        play.Context.Layer.Ui.SetAutoCombat(true);
        play.Tick(50);
        Assert.Equal(1, asked);
        Assert.Equal("", play.Warning);
    }

    [Fact]
    public void ANewTurnThatEndsTheAiTurnsTheOptionOffToo()
    {
        var (arena, _, _) = Auto();
        arena.Battle.Options = arena.Battle.Options with { AutoCombatEachTurn = false };
        using var play = new Playing(mods, arena);
        PlayToTheNextTurn(play);
        Assert.False(play.Context.Layer.Ui.AutoCombat);
        play.Tick(20);
        Assert.Equal((2, BattleFaction.Player), (arena.Battle.Turn, arena.Battle.Side));
    }

    [Fact]
    public void AChangeOfTheSwitchHeardBeforeAnEndingIsNotLost()
    {
        var (arena, _, _) = Auto(on: false);
        using var play = new Playing(mods, arena);
        var (ui, feed) = (play.Context.Layer.Ui, play.Context.Feed!);
        ui.SetAutoCombat(true);
        // Only the last batch is shown, of another player's end of the battle.
        feed.OnEvents(new SessionEvents(new PlayerId(1), null, [new AutoCombatChanged(0, false)]));
        feed.OnEvents(new SessionEvents(new PlayerId(1), null, [new CampaignEnded(1)]));
        Assert.Single(Assert.Single(feed.TakeToEnding()).Events.OfType<CampaignEnded>());
        Assert.False(ui.AutoCombat);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThisClientsOwnOrderDoesNotUndoALaterPress(bool shown)
    {
        var (arena, _, _) = Auto(on: false);
        using var play = new Playing(mods, arena);
        var (ui, feed) = (play.Context.Layer.Ui, play.Context.Feed!);
        ui.SetAutoCombat(true);
        feed.OnEvents(new SessionEvents(PlayerId.Local, new SetAutoCombat(arena.Soldier.Id, false), [new AutoCombatChanged(0, false)]));
        if (shown) play.Tick();
        else feed.Take();
        Assert.True(ui.AutoCombat);
        // What another command of its own did to the switch counts.
        feed.OnEvents(new SessionEvents(PlayerId.Local, new EndTurn(arena.Soldier.Id), [new AutoCombatChanged(0, false)]));
        if (shown) play.Tick();
        else feed.Take();
        Assert.False(ui.AutoCombat);
    }

    /// <summary>The key pressed in the step after which the stage is over: the battle that goes on has the player's choice, whoever finished the stage.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void AChoiceThatTheLastStageWasNotToldOfIsTheNextOnes(bool on, bool rulesTurnItOff)
    {
        var (arena, ai, _) = Auto(on: !on);
        using var play = new Playing(mods, arena);
        play.Context.Layer.Ui.SetAutoCombat(on);
        ICampaignEvent[] opening = rulesTurnItOff ? [new AutoCombatChanged(0, false), new BattleStarted("", "")] : [new BattleStarted("", "")];
        if (rulesTurnItOff) arena.Battle.Options = arena.Battle.Options with { Pathing = arena.Battle.Options.Pathing with { AutoCombat = false } };
        play.ReportsNothing = false;
        play.Context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, opening));
        play.Tick();
        // (Here the same battle opens again.)
        Assert.NotSame(play.Screen, play.Top);
        Assert.IsType<BattlescapeState>(play.Top);
        play.Tick(2);
        var stays = on && !rulesTurnItOff;
        Assert.Equal((stays, stays, stays), (play.Context.Layer.Ui.AutoCombat, HostSwitch(arena), ai.Thinks.Count != 0));
    }

    /// <summary>One <c>Hear</c> takes the stage's end and, from a player who was quicker, the next one's opening, which turns the switch off after the choice was made.</summary>
    [Fact]
    public void WhatTheNextStagesOpeningDidToTheSwitchCountsInABatchOfItsOwn()
    {
        var (arena, ai, _) = Auto(on: false);
        using var play = new Playing(mods, arena);
        play.Context.Layer.Ui.SetAutoCombat(true);
        play.ReportsNothing = false;
        play.Context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new BattleStarted("", "")]));
        play.Context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new AutoCombatChanged(0, false)]));
        play.Tick(5);
        Assert.NotSame(play.Screen, play.Top);
        Assert.Equal((false, false, 0), (play.Context.Layer.Ui.AutoCombat, HostSwitch(arena), ai.Thinks.Count));
    }

    /// <summary>The save has the player's new turn, in which the rules have turned the switch off, and says nothing of it: a load would start from the option.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASaveInTheAliensTurnTakesTheEndOfTheOptionWithIt(bool covered)
    {
        var (arena, _, _) = Auto(on: false);
        using var play = new Playing(mods, arena, Slow(), press: OthersPlayPress.None);
        var ui = play.Context.Layer.Ui;
        ui.SetAutoCombat(true);
        ICampaignEvent[] turn = [new BattleSideChanged(1, BattleFaction.Hostile), Go(arena.Alien.Id, At(15, 10), At(14, 10), 6), new AutoCombatChanged(0, false)];
        if (covered)
        {
            // The battlescape under a window has not heard of it yet.
            play.Key("keyToggleAutoPlay", Ctrl);
            ui.SetAutoCombat(true);
            play.ReportsNothing = false;
            play.Context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, turn));
        }
        else play.Hear(turn);
        Assert.True(ui.AutoCombat);
        play.Context.Saved();
        Assert.False(ui.AutoCombat);
        // The turn is still shown to its end, and a press in it ends with it as ever.
        if (covered) play.Click(100, 60);
        play.Tick();
        Assert.True(play.Screen.IsPlaying);
        ui.SetAutoCombat(true);
        play.Finish();
        Assert.Equal((At(14, 10), false), (Shown(play, arena.Alien.Id).Position, ui.AutoCombat));
    }

    /// <summary>What the rules did to the switch in a turn that is not shown any more.</summary>
    [Fact]
    public void AChangeOfTheSwitchThatWasStillToBeShownCountsWhenAnotherEndsTheBattle()
    {
        var (arena, _, _) = Auto(on: false);
        using var play = new Playing(mods, arena, Slow(), press: OthersPlayPress.None);
        var ui = play.Context.Layer.Ui;
        ui.SetAutoCombat(true);
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile), Go(arena.Alien.Id, At(15, 10), At(14, 10), 6), new AutoCombatChanged(0, false));
        Assert.Equal((true, true), (play.Screen.IsPlaying, ui.AutoCombat));
        play.Hear(new CampaignEnded(1));
        Assert.NotSame(play.Screen, play.Top);
        Assert.False(ui.AutoCombat);
    }

    /// <summary><c>BattlescapeGame::endTurn</c> turns the option off as X-COM's new turn begins, after the aliens' turn was seen.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithTheOptionOffAPressInTheAliensTurnEndsWithIt(bool before)
    {
        var (arena, ai, _) = Auto(before);
        arena.Battle.Options = arena.Battle.Options with { AutoCombatEachTurn = false };
        using var play = new Playing(mods, arena);
        var ui = play.Context.Layer.Ui;
        if (!before) play.Click(play.Screen.EndTurnButton);
        for (var guard = 0; guard < 500 && !(play.Screen.Map.Model.Side == BattleFaction.Hostile && ReferenceEquals(play.Top, play.Screen)); guard++)
        {
            if (!ReferenceEquals(play.Top, play.Screen)) play.Click(100, 60);
            else play.Tick();
        }
        // The rules are in the next turn already, and the option is still as it was.
        Assert.Equal((2, BattleFaction.Hostile, before), (arena.Battle.Turn, play.Screen.Map.Model.Side, ui.AutoCombat));
        play.Key("keyToggleAutoPlay", Ctrl);
        Assert.Equal(before ? "STR_AUTOPLAY_DISABLED" : "STR_AUTOPLAY_ENABLED", Assert.IsType<InfoboxState>(play.Top).Text.Content);
        var thinks = ai.Thinks.Count;
        PlayToTheNextTurn(play);
        play.Tick(20);
        Assert.Equal((false, false, thinks), (ui.AutoCombat, HostSwitch(arena), ai.Thinks.Count));
        // A press in the new turn counts.
        play.Key("keyToggleAutoPlay", Ctrl);
        play.Click(100, 60);
        play.Tick(2);
        Assert.True(ai.Thinks.Count > thinks);
    }

    // ---- the steps ----

    /// <summary>Goes on until this player's next turn has opened, through the windows of the turns.</summary>
    private static void PlayToTheNextTurn(Playing play)
    {
        var turn = play.Screen.Map.Model.Turn;
        for (var guard = 0; guard < 3000 && !(play.Screen.Map.Model is { Side: BattleFaction.Player } model && model.Turn > turn && ReferenceEquals(play.Top, play.Screen)); guard++)
        {
            if (!ReferenceEquals(play.Top, play.Screen)) play.Click(100, 60);
            play.Tick();
        }
        Assert.Equal((turn + 1, play.Screen), (play.Screen.Map.Model.Turn, play.Top));
    }

    /// <summary>A step of another player's AI has the host at work when this player closes the turn's screen: what that opens comes after the step (the branch audit's G-M1).</summary>
    [Fact]
    public void ATurnWhoseScreenClosesDuringAnotherPlayersStepOpensAfterIt()
    {
        var (arena, _, _) = Auto(on: false);
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero);
        using var play = new Playing(mods, arena, existing: session);
        play.Click(play.Screen.EndTurnButton);
        for (var guard = 0; guard < 3000 && !(play.Top is NextTurnState && play.Screen.Map.Model is { Side: BattleFaction.Player, Turn: 2 }); guard++)
        {
            if (!ReferenceEquals(play.Top, play.Screen)) play.Click(100, 60);
            play.Tick();
        }
        Assert.IsType<NextTurnState>(play.Top);
        play.Context.Layer.Ui.SetAutoCombat(true);
        play.Screen.Map.Camera.CenterOnPosition(At(20, 20));
        var end = BattleTestSupport.Occupy(session, play.Handle);
        play.Click(100, 60);
        play.Tick(3);
        Assert.Equal((play.Screen, At(20, 20), false), (play.Top, play.Screen.Map.Camera.CenterPosition, play.Commands.AutoCombatOpen));
        end();
        play.Tick();
        Assert.Equal((play.Screen, arena.Soldier.Id, arena.Soldier.RequiredPosition), (play.Top, play.Selected, play.Screen.Map.Camera.CenterPosition));
        // The AI goes on, and the choice made meanwhile has reached the battle.
        Assert.True(play.Commands.AutoCombatOpen);
        Assert.True(HostSwitch(arena));
    }

    [Fact]
    public void EachStepIsAskedForOnceTheLastIsShownAndTheTurnEndsByItself()
    {
        Playing? shown = null;
        var early = 0;
        var (arena, ai, mate) = Auto(decide: (battle, action) =>
        {
            if (action.Actor.Faction != BattleFaction.Player) return;
            if (shown is null || shown.Screen.IsPlaying || !ReferenceEquals(shown.Top, shown.Screen)) early++;
            GoLeft(battle, action);
        });
        using var play = shown = new Playing(mods, arena);
        Assert.Empty(ai.Thinks);
        var selections = new List<(int, BattlePosition)>();
        for (var guard = 0; guard < 2000 && ReferenceEquals(play.Top, play.Screen); guard++)
        {
            play.Tick();
            if (selections.Count == 0 || selections[^1].Item1 != play.Selected) selections.Add((play.Selected, play.Screen.Map.Camera.CenterPosition));
        }
        Assert.Equal(0, early);
        Assert.Equal([(arena.Soldier.Id, 1), (arena.Soldier.Id, 2), (mate.Id, 1), (mate.Id, 2)], ai.Thinks.Take(4));
        Assert.Equal((At(9, 10), At(7, 12)), (Shown(play, arena.Soldier.Id).Position, Shown(play, mate.Id).Position));
        // The camera goes to the next unit, which the panel shows.
        Assert.Equal([(arena.Soldier.Id, At(10, 10)), (mate.Id, At(8, 12))], selections);
        // No confirmation: the turn's screen is over the battle, and nothing goes on behind it.
        Assert.IsType<NextTurnState>(play.Top);
        var thinks = ai.Thinks.Count;
        play.Tick(20);
        Assert.Equal(thinks, ai.Thinks.Count);
        PlayToTheNextTurn(play);
        play.Tick(2);
        Assert.True(ai.Thinks.Count > thinks);
    }

    [Fact]
    public void AUnitThatThePlayerPlaysStopsTheAiUntilHeSelectsAnother()
    {
        var (arena, ai, mate) = Auto();
        mate.AllowAutoCombat = false;
        var third = BattleAutoCombatTests.Mate(arena, 901, 6);
        var sent = new List<PlayAutoCombat>();
        using var play = new Playing(mods, arena, answer: Sent(sent));
        play.Tick(100);
        Assert.Equal((mate.Id, 1), (play.Selected, sent.Count));
        play.ClickTile(8, 14, Right);
        play.Tick(100);
        Assert.Equal((true, 1), (mate.Direction != 0, sent.Count));
        play.Key("keyBattleNextUnit");
        play.Tick(2);
        Assert.Equal((third.Id, 1), ai.Thinks[1]);
        Assert.Equal(1, arena.Battle.Turn);
    }

    [Fact]
    public void AStepThatTheHostRefusesIsAskedAgainOnlyWhenSomethingChanged()
    {
        var (arena, ai, _) = Auto();
        var asked = 0;
        using var play = new Playing(mods, arena, answer: command =>
        {
            if (command is not PlayAutoCombat) return null;
            asked++;
            return new CampaignCommandResult([new CampaignActionBlocked("no") { Code = "battle.unavailable" }]);
        });
        play.Tick(3);
        Assert.Equal("battle.unavailable", play.Warning);
        play.Tick(50);
        Assert.Equal(1, asked);
        play.Hear(new BattleMessageFlashed("STR_TEST_FLASH", [], false));
        play.Tick(50);
        Assert.Equal((2, 0), (asked, ai.Thinks.Count));
        // New options do it too.
        play.Context.Layer.Ui.Apply(With(("autoCombat", "true"), ("battleXcomSpeed", "20")));
        play.Tick(50);
        Assert.Equal(3, asked);
    }

    [Fact]
    public void AStepThatRaisesNothingIsFollowedByTheNext()
    {
        // An armor that may not move stays, and the unit is left for the next one.
        var arena = Flat(soldierExtra: "    allowsMoving: false\n");
        arena.Soldier.TimeUnits = 50;
        var mate = BattleAutoCombatTests.Mate(arena, 900, 8);
        var ai = new Decides(GoLeft);
        arena.Battle.AiDecider = ai;
        arena.Battle.Options = arena.Battle.Options with { Pathing = arena.Battle.Options.Pathing with { AutoCombat = true } };
        using var play = new Playing(mods, arena);
        play.Tick(4);
        Assert.Equal(mate.Id, play.Selected);
    }

    [Fact]
    public void WhoIsDoneBeforeAnotherPlayerWaitsForHim()
    {
        var (arena, ai, _) = Auto();
        BattleAutoCombatTests.Mate(arena, 901, 6, slot: 1);
        var sent = new List<PlayAutoCombat>();
        using var play = new Playing(mods, arena, answer: Sent(sent));
        play.Tick(100);
        Assert.Equal([new PlayAutoCombat(arena.Soldier.Id), new PlayAutoCombat(900)], sent);
        Assert.Equal((1, 2, (int?)null), (arena.Battle.Turn, ai.Thinks.Count, play.Commands.SelectedUnitId));
        // What the other one does gives this player nothing to go on with.
        play.Hear(new BattleMessageFlashed("STR_TEST_FLASH", [], false));
        play.Tick(50);
        Assert.Equal(2, sent.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhoWasDoneGoesOnWithAUnitThatCanActAgainUnlessTheAiIsOff(bool on)
    {
        var (arena, _, mate) = Auto();
        BattleAutoCombatTests.Mate(arena, 901, 6, slot: 1);
        var sent = new List<PlayAutoCombat>();
        using var play = new Playing(mods, arena, answer: Sent(sent));
        play.Tick(100);
        Assert.Null(play.Commands.SelectedUnitId);
        sent.Clear();
        play.Context.Layer.Ui.SetAutoCombat(on);
        play.Tick(2);
        // With no unit selected the battle still hears of it.
        Assert.Equal(on, HostSwitch(arena));
        mate.DontReselect = false;
        arena.Battle.MarkChanged();
        play.Hear(new BattleMessageFlashed("STR_TEST_FLASH", [], false));
        play.Tick(50);
        Assert.Equal(on ? new PlayAutoCombat(arena.Soldier.Id, Selected: false) : null, sent.FirstOrDefault());
    }

    [Fact]
    public void AnOpenActionMenuHoldsTheAi()
    {
        var (arena, ai, _) = Auto(on: false);
        GunFor(arena.Battle, arena.Soldier);
        using var play = new Playing(mods, arena);
        play.Click(play.Screen.RightHand.Picture);
        Assert.IsType<ActionMenuState>(play.Top);
        play.Context.Layer.Ui.SetAutoCombat(true);
        play.Tick(20);
        Assert.Empty(ai.Thinks);
        play.Click(100, 60, Right);
        play.Tick();
        Assert.Equal((arena.Soldier.Id, 1), ai.Thinks[0]);
    }

    /// <summary><c>_currentAction</c> after the AI: an attack that was aimed is aimed still while its unit stays selected, but for a throw of the AI's (<c>popState</c>).</summary>
    [Theory]
    [InlineData("a turn", true)]
    [InlineData("another unit", false)]
    [InlineData("a throw", false)]
    [InlineData("the turn's end", false)]
    public void AnAimStaysWithItsUnitWhileTheAiPlaysIt(string step, bool stays)
    {
        BattleItem? grenade = null;
        var (arena, ai, mate) = Auto(on: false, decide: (battle, action) =>
        {
            if (action.Actor.Faction != BattleFaction.Player || action.Number != 1 || step is not ("a turn" or "a throw")) return;
            action.Type = step == "a turn" ? BattleActionType.Turn : BattleActionType.Throw;
            action.Target = action.Actor.RequiredPosition with { X = action.Actor.RequiredPosition.X - 3 };
            action.Weapon = grenade;
        });
        grenade = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = arena.Soldier.Id, Slot = "STR_LEFT_HAND" };
        arena.Battle.AddItem(grenade);
        // (The soldier alone is left, whom the next turn selects again.)
        if (step == "the turn's end") mate.DontReselect = true;
        using var play = new Playing(mods, arena);
        play.Pick("STR_AIMED_SHOT");
        var aim = play.Commands.Aiming;
        Assert.NotNull(aim);
        play.Context.Layer.Ui.SetAutoCombat(true);
        play.Tick(2);
        Assert.NotEmpty(ai.Thinks);
        if (step == "a turn")
        {
            // The cursor says so meanwhile.
            Assert.Equal((true, CursorType.Aim), (play.Screen.IsPlaying, play.Screen.Map.CursorType));
            play.Context.Layer.Ui.SetAutoCombat(false);
        }
        else if (step == "a throw")
        {
            Assert.Equal((BattleAimKind.Throw, arena.Soldier.Id), (Assert.Single(play.Commands.LastEvents.OfType<UnitFired>()).Kind, play.Selected));
            play.Context.Layer.Ui.SetAutoCombat(false);
        }
        else if (step == "another unit") for (var guard = 0; guard < 50 && play.Selected != mate.Id; guard++) play.Tick();
        else
        {
            for (var guard = 0; guard < 50 && arena.Battle.Turn == 1; guard++) play.Tick();
            play.Context.Layer.Ui.SetAutoCombat(false);
            PlayToTheNextTurn(play);
            Assert.Equal(arena.Soldier.Id, play.Selected);
        }
        play.Finish();
        Assert.Equal(stays ? aim : null, play.Commands.Aiming);
        if (stays) Assert.Equal((CursorType.Aim, arena.Soldier.Id), (play.Screen.Map.CursorType, play.Selected));
    }

    /// <summary>popState clears the waypoints of a launch before cancelCurrentAction, which would else take the last one back alone.</summary>
    [Fact]
    public void ALaunchByTheAiEndsTheAimOfALaunchWithAllItsWaypoints()
    {
        var (arena, gun, _) = BattleLaunchTests.Load();
        Auto(on: false, arena: arena, decide: (battle, action) =>
        {
            if (action.Actor.Id != arena.Soldier.Id || action.Number != 1) return;
            (action.Type, action.Weapon, action.Target) = (BattleActionType.Launch, gun, At(15, 10));
            action.Waypoints.Add(action.Target);
        });
        using var play = new Playing(mods, arena);
        Aim(play, launch: true);
        Assert.Equal(2, play.Commands.Waypoints.Count);
        play.Context.Layer.Ui.SetAutoCombat(true);
        play.Tick(2);
        Assert.Equal((BattleAimKind.Launch, arena.Soldier.Id), (Assert.Single(play.Commands.LastEvents.OfType<UnitFired>()).Kind, play.Selected));
        Assert.Equal((null, 0), (play.Commands.Aiming, play.Commands.Waypoints.Count));
    }

    /// <summary>cancelCurrentAction after a throw takes the mark of a shot to confirm, and leaves the aim then.</summary>
    [Fact]
    public void AThrowByTheAiTakesTheMarkOfAnAimBeforeTheAim()
    {
        BattleItem? grenade = null;
        var (arena, _, _) = Auto(on: false, decide: (battle, action) =>
        {
            if (action.Actor.Faction != BattleFaction.Player || action.Number != 1) return;
            (action.Type, action.Weapon, action.Target) = (BattleActionType.Throw, grenade, action.Actor.RequiredPosition with { X = action.Actor.RequiredPosition.X - 3 });
        });
        grenade = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = arena.Soldier.Id, Slot = "STR_LEFT_HAND" };
        arena.Battle.AddItem(grenade);
        using var play = new Playing(mods, arena, With(("battleConfirmFireMode", "true")));
        play.Pick("STR_AIMED_SHOT");
        play.ClickTile(14, 10);
        var aim = play.Commands.Aiming;
        Assert.Equal((true, 1), (aim is not null, play.Commands.Waypoints.Count));
        play.Context.Layer.Ui.SetAutoCombat(true);
        play.Tick(2);
        Assert.Equal((BattleAimKind.Throw, arena.Soldier.Id), (Assert.Single(play.Commands.LastEvents.OfType<UnitFired>()).Kind, play.Selected));
        Assert.Equal((aim, 0), (play.Commands.Aiming, play.Commands.Waypoints.Count));
    }

    /// <summary>The host lets a skill's aim go at each step (<c>EndSkillAims</c>), and the client with it.</summary>
    [Fact]
    public void ASkillsAimEndsAtAStepOfTheAi()
    {
        var (arena, ai, _) = Auto(on: false, arena: BattleModelItemUseTests.WithSkill(BattleSkillTests.Aim).Arena, decide: static (battle, action) =>
        {
            if (action.Actor.Faction != BattleFaction.Player || action.Number != 1) return;
            (action.Type, action.Target) = (BattleActionType.Turn, action.Actor.RequiredPosition with { X = action.Actor.RequiredPosition.X - 3 });
        });
        using var play = new Playing(mods, arena);
        play.Click(play.Screen.SkillsButton);
        play.Key("keyBattleActionItem1");
        Assert.Equal("SKILL_AIM", play.Commands.AimingSkill);
        play.Context.Layer.Ui.SetAutoCombat(true);
        play.Tick(2);
        Assert.Equal((arena.Soldier.Id, 1), Assert.Single(ai.Thinks));
        Assert.Equal((true, arena.Soldier.Id), (play.Screen.IsPlaying, play.Selected));
        Assert.Equal((null, "", CursorType.Normal), (play.Commands.Aiming, play.Commands.AimingSkill, play.Screen.Map.CursorType));
    }

    [Fact]
    public void AnActionThatStopsWarnsItsOwnPlayerAlone()
    {
        var (arena, _, mate) = Auto(decide: static (battle, action) =>
        {
            if (action.Actor.Faction != BattleFaction.Player) return;
            action.Type = BattleActionType.Turn;
            action.Target = action.Actor.RequiredPosition with { X = action.Actor.RequiredPosition.X - 1 };
        });
        arena.Soldier.TimeUnits = 1;
        using var play = new Playing(mods, arena);
        // Another player's unit, which the whole side hears of.
        play.Context.Layer.Ui.SetAutoCombat(false);
        play.Hear(new AiActionStopped(mate.Id, "STR_NO_AMMUNITION_LOADED"));
        Assert.Equal("", play.Warning);
        play.ReportsNothing = true;
        play.Context.Layer.Ui.SetAutoCombat(true);
        for (var guard = 0; guard < 10 && play.Warning.Length == 0; guard++) play.Tick();
        Assert.Equal("STR_NOT_ENOUGH_TIME_UNITS", play.Warning);
    }

    // ---- what the player sees and may do meanwhile ----

    [Fact]
    public void TheCursorsStayWhileTheAiWalksAndTheMapTakesNoOrder()
    {
        var (arena, _, _) = Auto(decide: GoLeft);
        using var play = new Playing(mods, arena, Slow(), press: OthersPlayPress.None);
        var map = play.Screen.Map;
        play.Tick(3);
        Assert.Equal((true, CursorType.Normal, true), (play.Screen.IsPlaying, map.CursorType, play.Cursor.Visible));
        play.Key('c', Ctrl);
        Assert.True(map.Camera.ShowSingleLayer);
        // The key opens the list too.
        play.Key("keyCancel");
        var (level, at) = (map.Camera.ViewLevel, ScreenHarness.LayerPress(play.Context.Layer, 100, 60));
        play.Context.Screens.HandleInput(GameInputEvent.PointerWheel(0, 1, at.X, at.Y, 0, 1));
        Assert.Equal(level + 1, map.Camera.ViewLevel);
        play.Context.Screens.HandleInput(GameInputEvent.PointerWheel(0, 1, at.X, at.Y, 0, -1));
        // Neither the panel nor the map obeys.
        play.Key("keyBattleKneel");
        play.ClickTile(12, 12, Right);
        Assert.False(arena.Soldier.Kneeled);
        Assert.Equal((true, 6), (play.Screen.IsPlaying, arena.Soldier.Direction));
    }

    [Fact]
    public void AShotTakesTheMapsCursorAndLeavesThePointer()
    {
        var (arena, _, _) = Auto(on: false);
        using var play = new Playing(mods, arena, Paced(("battleFireSpeed", "1")), press: OthersPlayPress.SpeedUp);
        var id = arena.Soldier.Id;
        play.ReportsNothing = false;
        HearAuto(play, new UnitTurned(id, 6, 3, 0, BattleTurnStop.Arrived), Shoots(id));
        var seen = While(play, () => (Flies: play.Screen.Map.Projectile is not null, play.Screen.Map.CursorType, play.Cursor.Visible));
        Assert.Contains(seen, static now => now.Flies);
        Assert.All(seen, static now => Assert.True(now.Visible));
        Assert.All(seen.Where(static now => now.Flies), static now => Assert.Equal(CursorType.None, now.CursorType));
        Assert.Contains(seen, static now => now.CursorType == CursorType.Normal);
        Assert.Equal(CursorType.Normal, play.Screen.Map.CursorType);
        // The next step has it again.
        HearAuto(play, Go(id, At(10, 10), At(9, 10), 6));
        Assert.Equal((true, CursorType.Normal), (play.Screen.IsPlaying, play.Screen.Map.CursorType));
    }

    /// <summary>MeleeAttackBState::init and handlePanickingUnit take it away as the shot does, until all states are done.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABlowAndAPanicTakeTheMapsCursorToo(bool blow)
    {
        var (arena, _, _) = Auto(on: false);
        using var play = new Playing(mods, arena, Slow(), press: OthersPlayPress.None);
        var id = arena.Soldier.Id;
        HearAuto(play, blow ? Strikes(id, arena.Alien.Id, Voxel(11, 10)) : new UnitPanicked(id, false, true) { Position = At(10, 10) }, Go(id, At(10, 10), At(9, 10), 6));
        if (!blow) play.Click(100, 60);
        for (var guard = 0; guard < 100 && play.Screen.Map.MovingUnitId is null; guard++) play.Tick();
        Assert.Equal((true, id, CursorType.None, true), (play.Screen.IsPlaying, play.Screen.Map.MovingUnitId, play.Screen.Map.CursorType, play.Cursor.Visible));
        play.Finish();
        Assert.Equal(CursorType.Normal, play.Screen.Map.CursorType);
    }

    /// <summary>What a step of the AI that plays this player's units raised.</summary>
    private static void HearAuto(Playing play, params ICampaignEvent[] events)
    {
        play.ReportsNothing = false;
        play.Context.Feed!.OnEvents(new SessionEvents(PlayerId.Local, new PlayAutoCombat(play.Arena.Soldier.Id), events));
        play.Tick();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheCameraGoesOnlyToASelectionThatCentres(bool centers)
    {
        var (arena, _, mate) = Auto(on: false);
        using var play = new Playing(mods, arena);
        HearAuto(play, new UnitSelected(mate.Id, true) { Centers = centers });
        Assert.Equal(centers ? At(8, 12) : At(10, 10), play.Screen.Map.Camera.CenterPosition);
    }

    /// <summary>As with <c>battleAutoEnd</c>, which ends the turn in a step that went on to another unit before.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AfterAStepThatEndedTheTurnTheSelectionIsTheHosts(bool ends)
    {
        var (arena, _, mate) = Auto();
        var steps = 0;
        ICampaignEvent[] step = ends ? [new UnitSelected(mate.Id, true), new BattleSideChanged(2, BattleFaction.Player)] : [new UnitSelected(mate.Id, true)];
        using var play = new Playing(mods, arena, answer: command => command is not PlayAutoCombat ? null
            : steps++ == 0 ? new CampaignCommandResult(step) : new CampaignCommandResult([new CampaignActionBlocked("no") { Code = "battle.unavailable" }]));
        play.Tick(3);
        Assert.Equal(ends ? arena.Soldier.Id : mate.Id, play.Commands.SelectedUnitId);
    }

    [Fact]
    public void AStepEndsThePreviewAndTheObstacles()
    {
        var arena = Mover();
        arena.Battle.AiDecider = new Decides();
        using var play = new Playing(mods, arena, With(("battleNewPreviewPath", "2")));
        var map = play.Screen.Map;
        play.ClickTile(12, 10);
        map.MarkObstacles([new(At(11, 10), BattleTilePart.Floor)]);
        map.EnableObstacles();
        play.Tick();
        Assert.Equal((true, true), (map.Path is not null, map.ShowsObstacles));
        play.Context.Layer.Ui.SetAutoCombat(true);
        play.Tick();
        Assert.True(play.Commands.AutoCombatOpen || play.Screen.IsPlaying);
        Assert.Equal((null, false), (map.Path, map.ShowsObstacles));
    }

    // ---- the keys and buttons of the reference while the AI plays ----

    [Fact]
    public void WhileTheAiPlaysWhatAsksNoAllowButtonsWorks()
    {
        var (arena, _, _) = Auto(on: false);
        GunFor(arena.Battle, arena.Soldier);
        Watch(arena, arena.Soldier);
        using var play = new Playing(mods, arena, Slow().With("keyBattleShowLayers", "108"), press: OthersPlayPress.SpeedUp);
        var (screen, camera, id) = (play.Screen, play.Screen.Map.Camera, arena.Soldier.Id);
        play.Context.HitLog.BeginTurn("");
        HearAuto(play, Go(id, At(10, 10), At(9, 10), 6), Go(id, At(9, 10), At(8, 10), 6), Go(id, At(8, 10), At(7, 10), 6));
        var level = camera.ViewLevel;
        play.Key("keyBattleLevelUp");
        Assert.Equal(level + 1, camera.ViewLevel);
        play.Key("keyBattleLevelDown");
        Assert.Equal(level, camera.ViewLevel);
        play.Click(screen.MapUpButton);
        Assert.Equal(level + 1, camera.ViewLevel);
        play.Click(screen.MapDownButton);
        Assert.Equal(level, camera.ViewLevel);
        play.Key("keyBattleShowLayers");
        Assert.True(camera.ShowAllLayers);
        play.Click(screen.LayersButton);
        Assert.False(camera.ShowAllLayers);
        play.Click(screen.VisibleUnits[0].Button);
        Assert.Equal(arena.Alien.Position, camera.CenterPosition);
        camera.CenterOnPosition(At(5, 5));
        play.Key("keyBattleCenterEnemy1");
        Assert.Equal(arena.Alien.Position, camera.CenterPosition);
        play.Click(screen.OptionsButton);
        Assert.Equal(Oxce.Engine.Menus.CampaignMenu.Pause, Assert.Single(play.Menus).Menu);
        Opens<InfoboxState>('f');
        Opens<InfoboxState>('h');
        Opens<TurnDiaryState>('h', InputKeyModifiers.Alt);
        Opens<InfoboxState>('e');
        Opens<NoExperienceState>('e', InputKeyModifiers.Alt);
        Opens<ExperienceOverviewState>('e', InputKeyModifiers.Shift);
        Opens<InfoboxState>('m');
        Opens<BriefingState>('b', close: "keyOk");
        // What changes the battle does nothing, and a button of a group is not left pressed.
        play.Click(screen.KneelButton);
        play.Click(screen.ReserveAutoButton);
        play.Tick();
        Assert.Equal((false, false, BattleReserveKind.None), (arena.Soldier.Kneeled, screen.ReserveAutoButton.Inverted, play.Commands.Selection!.TimeUnitReserve));
        Assert.True(screen.ReserveNoneButton.Inverted);
        // Nothing of this has sped up the walk, which is in its first step still; a press on the map does.
        Assert.Equal((true, At(10, 10)), (screen.IsPlaying, Shown(play, id).Position));
        Assert.True(Ticks() > 2 * SpedUp(), "The walk was sped up.");

        void Opens<T>(uint key, InputKeyModifiers more = InputKeyModifiers.None, string close = "keyCancel")
        {
            play.Key(key, Ctrl | more);
            Assert.IsType<T>(play.Top);
            if (play.Top is InfoboxState) play.Click(100, 60);
            else play.Key(close);
            Assert.Same(screen, play.Top);
        }

        int Ticks()
        {
            var ticks = 0;
            for (; screen.IsPlaying && ticks < 1000; ticks++) play.Tick();
            return ticks;
        }

        int SpedUp()
        {
            HearAuto(play, Go(id, At(7, 10), At(8, 10), 2), Go(id, At(8, 10), At(9, 10), 2), Go(id, At(9, 10), At(10, 10), 2));
            play.Click(100, 60);
            return Ticks();
        }
    }

    /// <summary>The host answers nothing while it thinks, and the next step would follow at once: the window waits for the one and holds the other.</summary>
    [Theory]
    [InlineData('e', typeof(InfoboxState))]
    [InlineData('m', typeof(InfoboxState))]
    [InlineData('b', typeof(BriefingState))]
    public void AWindowThatAsksTheHostOpensAfterTheStepThatItThinksOf(char key, Type window)
    {
        var (arena, ai, _) = Auto();
        GunFor(arena.Battle, arena.Soldier);
        var scheduler = new ManualSessionScheduler();
        using var play = new Playing(mods, arena, existing: new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler }, press: OthersPlayPress.None);
        play.Tick(2);
        Assert.True(play.Commands.AutoCombatOpen);
        play.Key(key, Ctrl);
        Assert.Same(play.Screen, play.Top);
        scheduler.RunNext();
        for (var guard = 0; guard < 20 && ReferenceEquals(play.Top, play.Screen); guard++) play.Tick();
        Assert.IsType(window, play.Top);
        play.Tick(20);
        Assert.Equal((false, 1), (play.Commands.RunOpen, ai.Thinks.Count));
    }

    /// <summary>The same by the extended links, which the layers' button opens over the step.</summary>
    [Theory]
    [InlineData(false, typeof(BriefingState))]
    [InlineData(true, typeof(NoExperienceState))]
    public void ALinkThatAsksTheHostOpensAfterTheStepThatItThinksOf(bool notes, Type window)
    {
        var (arena, ai, _) = Auto();
        var scheduler = new ManualSessionScheduler();
        using var play = new Playing(mods, arena, Linked(("oxceReplaceNotesLink", "true")), new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler }, press: OthersPlayPress.None);
        play.Tick(2);
        Assert.True(play.Commands.AutoCombatOpen);
        var links = OpenLinks(play);
        play.Click(notes ? links.Notes : links.Briefing);
        Assert.Same(play.Screen, play.Top);
        scheduler.RunNext();
        for (var guard = 0; guard < 20 && ReferenceEquals(play.Top, play.Screen); guard++) play.Tick();
        Assert.IsType(window, play.Top);
        play.Tick(20);
        Assert.Equal((false, 1), (play.Commands.RunOpen, ai.Thinks.Count));
    }

    /// <summary>Ctrl, Shift and Del, which the reference takes at any moment: the AI's next step finds no time units. Of a step that has ended the turn it must not take those of the next one.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheTimeUnitsAreClearedBetweenTwoStepsOfTheAi(bool ended)
    {
        var (arena, ai, mate) = Auto(decide: GoLeft);
        var scheduler = new ManualSessionScheduler();
        using var play = new Playing(mods, arena, existing: new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler }, press: OthersPlayPress.None);
        play.Tick(2);
        // Every step is asked for once the one before it is shown; the last one ends the turn.
        for (var guard = 0; ended && guard < 500 && !(ai.Thinks.Count == 3 && play.Commands.AutoCombatOpen); guard++)
        {
            if (ai.Thinks.Count < 3 && play.Commands.AutoCombatOpen) scheduler.RunNext();
            play.Tick();
        }
        Assert.Equal((true, 1), (play.Commands.AutoCombatOpen, arena.Battle.Turn));
        play.Key(TextEdit.KeyDelete, Ctrl | InputKeyModifiers.Shift);
        Assert.NotEqual(0, arena.Soldier.TimeUnits);
        scheduler.RunNext();
        if (ended)
        {
            for (var guard = 0; guard < 20 && arena.Battle.Turn == 1; guard++)
            {
                play.Tick();
                scheduler.RunNext();
            }
            PlayToTheNextTurn(play);
            for (var step = 0; step < 5; step++)
            {
                scheduler.RunNext();
                play.Tick();
            }
            Assert.Equal((2, true), (arena.Battle.Turn, arena.Soldier.TimeUnits != 0));
            return;
        }
        play.Tick(2);
        Assert.Equal((0, 0, At(9, 10)), (arena.Soldier.TimeUnits, mate.TimeUnits, arena.Soldier.Position));
        // The step that was thought of is shown as ever.
        Assert.True(play.Screen.IsPlaying);
    }

    /// <summary>The time units are no window, of which the last one that was asked for counts: they go whatever else is pressed in the step.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheTimeUnitsAreClearedAlsoWhenAWindowIsAskedForInTheSameStep(bool first)
    {
        var (arena, ai, mate) = Auto(decide: GoLeft);
        var scheduler = new ManualSessionScheduler();
        using var play = new Playing(mods, arena, existing: new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler }, press: OthersPlayPress.None);
        play.Tick(2);
        Assert.True(play.Commands.AutoCombatOpen);
        if (!first) play.Key("keyAIList");
        play.Key(TextEdit.KeyDelete, Ctrl | InputKeyModifiers.Shift);
        if (first) play.Key("keyAIList");
        Assert.NotEqual(0, arena.Soldier.TimeUnits);
        scheduler.RunNext();
        for (var guard = 0; guard < 20 && ReferenceEquals(play.Top, play.Screen); guard++) play.Tick();
        Assert.IsType<SoldiersAIState>(play.Top);
        Assert.Equal((0, 0, 1), (arena.Soldier.TimeUnits, mate.TimeUnits, ai.Thinks.Count));
    }

    /// <summary>The reference asks nothing of who plays before <c>saveVoxelView</c>, and the key is no press that skips.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)] // shared with a key that works while the AI plays
    [InlineData(false, false)]
    public void TheVoxelViewsKeyNamesItsBranchWhileTheAiOrOthersPlay(bool auto, bool shared)
    {
        var (arena, _, _) = Auto(on: false);
        var options = Slow();
        using var play = new Playing(mods, arena, shared ? options.With("keyBattleVoxelView", $"{options.GetKey("keyBattleLevelUp")}") : options);
        var level = play.Screen.Map.Camera.ViewLevel;
        if (auto) HearAuto(play, Go(arena.Soldier.Id, At(10, 10), At(9, 10), 6));
        else play.Hear(new BattleSideChanged(1, BattleFaction.Hostile), Go(arena.Alien.Id, At(15, 10), At(14, 10), 6));
        Assert.True(play.Screen.IsPlaying);
        play.Key("keyBattleVoxelView");
        Assert.Equal((BattlescapeState.VoxelViewCode, true), (play.Warning, play.Screen.IsPlaying));
        Assert.Equal(shared ? level + 1 : level, play.Screen.Map.Camera.ViewLevel);
    }

    /// <summary>The press that shows the rest of a step at once leaves the battle to the player before the button is released: that is no click on the map.</summary>
    [Theory]
    [InlineData(OthersPlayPress.Skip, (byte)1)]
    [InlineData(OthersPlayPress.Skip, Right)]
    [InlineData(OthersPlayPress.SpeedUp, (byte)1)]
    [InlineData(OthersPlayPress.None, Right)]
    public void APressThatSkipsAStepOfTheAiIsNoOrder(OthersPlayPress press, byte button)
    {
        var (arena, _, _) = Auto(on: false);
        using var play = new Playing(mods, arena, Slow(), press: press);
        var soldier = arena.Soldier;
        var (across, down) = play.PlaceOf(10, 13);
        HearAuto(play, Go(900, At(8, 12), At(7, 12), 6));
        Assert.True(play.Screen.IsPlaying);
        var before = (soldier.Position, soldier.Direction, soldier.TimeUnits);
        play.Down(across, down, button);
        // (The release comes late where the press ends nothing.)
        if (press == OthersPlayPress.Skip) Assert.False(play.Screen.IsPlaying);
        play.Finish();
        play.Up(across, down, button);
        play.Finish();
        Assert.Equal(before, (soldier.Position, soldier.Direction, soldier.TimeUnits));
        // The next click is one.
        play.Click(across, down, button);
        play.Finish();
        Assert.NotEqual(before, (soldier.Position, soldier.Direction, soldier.TimeUnits));
    }

    [Fact]
    public void WhileTheAiPlaysTheMapIsDraggedAndTheRightButtonEndsAFlight()
    {
        var (arena, _, _) = Auto(on: false);
        using var play = new Playing(mods, arena, Paced(("battleFireSpeed", "1"), ("battleDragScrollButton", "2")), press: OthersPlayPress.Skip);
        var (map, id) = (play.Screen.Map, arena.Soldier.Id);
        HearAuto(play, Shoots(id, Bare with { CameraFollows = false }, count: 300));
        Assert.NotNull(map.Projectile);
        // (The flight that has begun lets go of a map that was dragged before.)
        play.Tick();
        var before = map.Camera.MapOffset;
        play.Down(100, 60, Middle);
        for (var move = 0; move < 2; move++)
        {
            play.Now += 200;
            var at = ScreenHarness.LayerPress(play.Context.Layer, 100, 60);
            play.Context.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, at.X, at.Y, 20, 0, InterfaceAction.ButtonMask(Middle)));
        }
        Assert.NotEqual(before, map.Camera.MapOffset);
        // Neither the drag nor a press on the panel skips it, but the right button ends it there too.
        Assert.NotNull(map.Projectile);
        play.Click(play.Screen.KneelButton);
        Assert.NotNull(map.Projectile);
        play.Click(play.Screen.KneelButton, Right);
        play.Tick();
        Assert.Null(map.Projectile);
    }

    [Fact]
    public void WhileTheHostThinksOnlyTheAliensTurnIsHidden()
    {
        var (arena, _, _) = Auto(on: false);
        arena.Battle.SetTile(arena.Alien, At(18, 18));
        var scheduler = new ManualSessionScheduler();
        using var play = new Playing(mods, arena, existing: new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler });
        var map = play.Screen.Map;
        var thoughts = new List<(BattleFaction, bool)>();
        var quick = new List<(bool Player, bool Aliens)>();
        var ui = play.Context.Layer.Ui;
        arena.Battle.AiDecider = new Decides((battle, action) =>
        {
            play.Tick();
            thoughts.Add((action.Actor.Faction, map.IsHidden));
            Assert.Equal((true, false), (play.Commands.AutoCombatOpen, play.Commands.EndTurnOpen));
            // Ctrl and S are for the side that is thought for.
            play.Key('s', Ctrl);
            quick.Add((ui.QuickPlayer, ui.QuickAliens));
            play.Key('s', Ctrl);
            if (action.Actor.Faction == BattleFaction.Player) Assert.Equal((CursorType.Normal, true), (map.CursorType, play.Cursor.Visible));
        });
        play.Context.Layer.Ui.SetAutoCombat(true);
        for (var guard = 0; guard < 50 && ReferenceEquals(play.Top, play.Screen); guard++)
        {
            play.Tick();
            scheduler.RunNext();
        }
        Assert.Equal([(BattleFaction.Player, false), (BattleFaction.Player, false), (BattleFaction.Hostile, true)], thoughts.Take(3));
        Assert.Equal([(true, false), (true, false), (false, true)], quick.Take(3));
        Assert.Null(map.Thinking);
    }

    [Fact]
    public void AFrameInWhichTheAiWaitsAllocatesNothingOfItsOwn()
    {
        long Frames(bool on)
        {
            var (arena, _, _) = Auto(on);
            arena.Soldier.AllowAutoCombat = false;
            using var play = new Playing(mods, arena);
            play.Tick(200);
            var least = long.MaxValue;
            for (var round = 0; round < 5; round++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var frame = 0; frame < 20; frame++) play.Screen.Think();
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            return least;
        }

        Assert.Equal(Frames(on: false), Frames(on: true));
    }

    // ---- the list ----

    [Fact]
    public void TheListTurnsTheFlagsOfTheUnitsThatTheAiPlays()
    {
        var (arena, ai, mate) = Auto();
        mate.AllowAutoCombat = false;
        using var play = new Playing(mods, arena);
        play.Key("keyAIList");
        var list = Assert.IsType<SoldiersAIState>(play.Top);
        play.Tick(20);
        Assert.Empty(ai.Thinks);
        // A soldier charges unless he is told not to.
        Assert.Equal(("True", "True", "False", "False"), (list.Units.GetCellText(0, 2), list.Units.GetCellText(0, 3), list.Units.GetCellText(1, 2), list.Units.GetCellText(1, 3)));
        Row(1);
        Row(0, Right);
        Row(0);
        Assert.Equal(("False", "False", "True", "False"), (list.Units.GetCellText(0, 2), list.Units.GetCellText(0, 3), list.Units.GetCellText(1, 2), list.Units.GetCellText(1, 3)));
        Assert.Equal((false, (bool?)false, true), (arena.Soldier.AllowAutoCombat, arena.Soldier.LeeroyJenkins, mate.AllowAutoCombat));
        // Another button does nothing, and neither does a unit that is no longer there.
        Row(0, Middle);
        mate.Status = BattleUnitStatus.Unconscious;
        Row(1);
        Assert.Equal(("False", "True"), (list.Units.GetCellText(0, 2), list.Units.GetCellText(1, 2)));
        mate.Status = BattleUnitStatus.Standing;
        // Another click turns a flag back, by how it is now.
        Row(1);
        Row(0, Right);
        Assert.Equal(("True", "False"), (list.Units.GetCellText(0, 3), list.Units.GetCellText(1, 2)));
        Assert.Equal((true, false), (arena.Soldier.LeeroyJenkins, mate.AllowAutoCombat));
        play.Key("keyCancel");
        Assert.Same(play.Screen, play.Top);
        play.Tick(20);
        // The soldier that is selected is the player's now.
        Assert.Equal((0, arena.Soldier.Id), (ai.Thinks.Count, play.Selected));

        void Row(int row, byte button = 1) => play.Click(list.Units.X + 20, list.Units.GetRowY(row) + 2, button);
    }

    [Theory]
    [InlineData(Ctrl)]
    [InlineData(InputKeyModifiers.Alt)]
    public void TheListsKeyWorksWithEveryModifierAndInAnotherSidesTurn(InputKeyModifiers held)
    {
        var (arena, _, _) = Auto(on: false);
        using var play = new Playing(mods, arena, press: OthersPlayPress.None);
        play.Key("keyAIList", held);
        Assert.IsType<SoldiersAIState>(play.Top);
        // The original's own keys share it.
        Assert.Equal(held == Ctrl, play.Screen.Map.Camera.ShowSingleLayer);
        play.Key("keyCancel");
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile), Go(arena.Alien.Id, At(15, 10), At(14, 10), 6));
        Assert.True(play.Screen.IsPlaying);
        play.Key("keyAIList", held);
        Assert.IsType<SoldiersAIState>(play.Top);
        Assert.False(play.Screen.Map.Camera.ShowSingleLayer);
    }

    /// <summary>A surface that keeps its key (<c>SDL_NOEVENT</c>), and one that opened a window.</summary>
    [Theory]
    [InlineData("49", false)] // keyBattleCenterEnemy1
    [InlineData("115", true)] // keyBattleStats
    [InlineData("108", null)] // keyBattlePersonalLighting, which goes on
    public void AKeyThatASurfaceKeepsDoesNotOpenTheList(string shared, bool? opens)
    {
        var (arena, _, _) = Auto(on: false);
        Watch(arena, arena.Soldier);
        using var play = new Playing(mods, arena, With(("keyAIList", shared)));
        play.Key("keyAIList");
        if (opens is null) Assert.IsType<SoldiersAIState>(play.Top);
        else if (opens == true) Assert.IsType<UnitInfoState>(play.Top);
        else Assert.Same(play.Screen, play.Top);
    }

    /// <summary>Nor does one whose window with Ctrl is open.</summary>
    [Fact]
    public void AKeyWhoseWindowOpenedDoesNotOpenTheListOverIt()
    {
        var (arena, _, _) = Auto(on: false);
        using var play = new Playing(mods, arena, With(("keyAIList", "101")));
        play.Key("keyAIList", Ctrl);
        Assert.IsType<InfoboxState>(play.Top);
        // Nor once that is closed.
        play.Click(100, 60);
        play.Tick(2);
        Assert.Same(play.Screen, play.Top);
    }

    [Fact]
    public void TheListThatOpensAfterAStepOfTheAiHoldsTheNextOne()
    {
        var (arena, ai, _) = Auto();
        var scheduler = new ManualSessionScheduler();
        using var play = new Playing(mods, arena, existing: new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler }, press: OthersPlayPress.None);
        play.Tick(2);
        Assert.True(play.Commands.AutoCombatOpen);
        play.Key("keyAIList");
        Assert.Same(play.Screen, play.Top);
        scheduler.RunNext();
        for (var guard = 0; guard < 20 && play.Top is not SoldiersAIState; guard++) play.Tick();
        Assert.IsType<SoldiersAIState>(play.Top);
        Assert.False(play.Commands.RunOpen);
        Assert.Single(ai.Thinks);
        play.Key("keyCancel");
        play.Tick(2);
        Assert.True(play.Commands.AutoCombatOpen);
    }

    [Fact]
    public void TheListOpensAfterTheCommandThatTheHostRuns()
    {
        var (arena, _, _) = Auto(on: false);
        var scheduler = new ManualSessionScheduler();
        using var play = new Playing(mods, arena, existing: new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler });
        play.Click(play.Screen.EndTurnButton);
        play.Key("keyAIList");
        play.Tick();
        Assert.Same(play.Screen, play.Top);
        scheduler.RunNext();
        for (var guard = 0; guard < 3000 && play.Top is not SoldiersAIState; guard++)
        {
            if (!ReferenceEquals(play.Top, play.Screen)) play.Click(100, 60);
            play.Tick();
        }
        Assert.IsType<SoldiersAIState>(play.Top);
        play.Key("keyCancel");
        play.Tick(5);
        Assert.IsNotType<SoldiersAIState>(play.Top);
    }
}
