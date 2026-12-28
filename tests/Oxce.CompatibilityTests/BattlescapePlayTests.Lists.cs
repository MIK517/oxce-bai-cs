using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>Phase 8 branch 4 S14: the hit log (<c>src/Savegame/HitLog.cpp</c>, by the rules of ADR 0056) and the keys of <c>BattlescapeState::handle</c> that tell of the battle so far.</summary>
public sealed partial class BattlescapePlayTests
{
    private const InputKeyModifiers CtrlAlt = Ctrl | InputKeyModifiers.Alt, CtrlShift = Ctrl | InputKeyModifiers.Shift;

    private static readonly Dictionary<string, string> LogStrings = new()
    {
        ["STR_HIT_LOG_NEW_TURN"] = "New Turn",
        ["STR_HIT_LOG_REACTION_FIRE"] = "Reaction",
        ["STR_HIT_LOG_NEW_BULLET"] = "=> ",
        ["STR_HIT_LOG_NO_DAMAGE"] = "0 ",
        ["STR_HIT_LOG_SMALL_DAMAGE"] = "hit ",
        ["STR_HIT_LOG_BIG_DAMAGE"] = "HIT ",
    };

    private static UnitHit Struck(int unit, int attacker, BattleHitSize? size) => new(unit, attacker, -1, -1) { Size = size };

    private static (HitLog Log, Action<ICampaignEvent[]> Hear) LogOver(Playing play)
    {
        var log = new HitLog(static key => LogStrings.GetValueOrDefault(key, key));
        return (log, events =>
        {
            foreach (var raised in events) log.Hear(raised, play.Screen.Map.Model);
        }
        );
    }

    /// <summary>The duel with a unit of another X-COM player's at (8, 12), and the soldier's gun.</summary>
    private static (Arena Arena, int Mate) WithAnotherPlayer()
    {
        var arena = Armed();
        var mate = BattleAutoCombatTests.Mate(arena, 900, 8);
        mate.Controller = BattleController.Human(1);
        return (arena, mate.Id);
    }

    private static int GunOf(Playing play) => play.Screen.Map.Model.Items.Values.First(static item => item.ItemType == "GUN").ItemId;

    /// <summary>This client does not hear of the choice that another X-COM player makes, whose attacks stand in a line of their own weapon; after it this player's own have the event's too, whoever chose it.</summary>
    [Fact]
    public void AnotherPlayersAttacksHaveALineOfTheirWeapon()
    {
        var (arena, mate) = WithAnotherPlayer();
        using var play = new Playing(mods, arena);
        var (log, hear) = LogOver(play);
        var (soldier, alien, gun) = (arena.Soldier.Id, arena.Alien.Id, GunOf(play));
        log.BeginTurn("");
        log.ChooseWeapon("Rifle");
        // What was only chosen leaves no line in the diary here either.
        hear([Shoots(mate) with { ItemId = gun }, Struck(alien, mate, BattleHitSize.Small), Shoots(mate) with { ItemId = gun }]);
        Assert.Equal(("GUN\n\n=> hit => ", 1), (log.Text, log.Diary.Count));
        // The AI or a panic fires what nobody chose, maybe turns after the last choice.
        hear([Shoots(soldier) with { ItemId = gun }, Shoots(soldier) with { ItemId = gun }]);
        Assert.Equal(("GUN\n\n=> => ", 2), (log.Text, log.Diary.Count));
        // A strike too, and again after the aliens' reaction to it; an alien's shot in the other's turn of play has no weapon.
        hear([Strikes(mate, alien, Voxel(12, 10)) with { ItemId = gun }, new ReactionFireBegan(alien, mate), Shoots(alien), Shoots(mate) with { ItemId = gun }]);
        Assert.Equal(("GUN\n\n=> ", 5), (log.Text, log.Diary.Count));
        Assert.Equal(["GUN  => hit => ", "GUN  => => ", "GUN  => ", "Reaction  => "], log.Diary.Skip(1));
        // After another side's line it is the weapon chosen last, as in the reference.
        hear([new ReactionFireBegan(alien, soldier), Shoots(soldier) with { ItemId = gun }]);
        Assert.Equal("Rifle\n\n=> ", log.Text);
    }

    /// <summary>Another player's end of the turn may bring a soldier of this player's to shoot (a panic as the turn opens), which stays in the turn's line as after an end of his own.</summary>
    [Fact]
    public void TheLogGoesByWhoseUnitAttacksAndNotByWhoseCommandItWas()
    {
        var (arena, mate) = WithAnotherPlayer();
        using var play = new Playing(mods, arena);
        var log = play.Context.HitLog;
        log.BeginTurn("");
        play.Hear(Shoots(arena.Soldier.Id) with { ItemId = GunOf(play) });
        play.Finish();
        Assert.StartsWith("STR_HIT_LOG_NEW_TURNSTR_HIT_LOG_NEW_BULLET", log.Text, StringComparison.Ordinal);
        play.Hear(Shoots(mate) with { ItemId = GunOf(play) });
        play.Finish();
        Assert.StartsWith("GUN\n\n", log.Text, StringComparison.Ordinal);
    }

    private static string TextOf(object? window) => Assert.IsType<InfoboxState>(window).Text.Content;

    // ---- the log ----

    [Fact]
    public void TheLogWritesTheShotsAndTheSizesOfTheHits()
    {
        using var play = new Playing(mods, Armed());
        var (log, hear) = LogOver(play);
        var (soldier, alien) = (play.Arena.Soldier.Id, play.Arena.Alien.Id);
        Assert.Equal(("", "", 0), (log.Text, log.Row, log.Diary.Count));
        log.BeginTurn("");
        Assert.Equal("New Turn", log.Text);
        log.ChooseWeapon("Rifle");
        Assert.Equal(("Rifle\n\n", "Rifle  "), (log.Text, log.Row));
        Assert.Equal(["New Turn"], log.Diary);
        // A hit without an attacker has no line, and a strike at the terrain or a shot of which nothing is seen has none either.
        hear([Shoots(soldier), Struck(alien, soldier, BattleHitSize.None), Shoots(soldier), Struck(alien, soldier, BattleHitSize.Small), Struck(alien, -1, null),
            Strikes(soldier, alien, Voxel(12, 10)), Struck(-1, soldier, BattleHitSize.Big), Strikes(soldier, -1, Voxel(12, 10)) with { TerrainPart = 2 }, new UnitFired(-1, -1, -1, BattleAimKind.SnapShot, [], 5)]);
        Assert.Equal("Rifle\n\n=> 0 => hit => HIT ", log.Text);
        // The next turn forgets it all, with what the environment did in the place of its name.
        log.BeginTurn("It burns");
        Assert.Equal(("It burns", 0), (log.Text, log.Diary.Count));
    }

    [Fact]
    public void AWeaponThatWasOnlyChosenLeavesNoLineInTheDiary()
    {
        using var play = new Playing(mods, Armed());
        var (log, hear) = LogOver(play);
        log.BeginTurn("");
        log.ChooseWeapon("Rifle");
        log.ChooseWeapon("Pistol");
        Assert.Equal(("Pistol\n\n", 1), (log.Text, log.Diary.Count));
        hear([Shoots(play.Arena.Soldier.Id)]);
        log.ChooseWeapon("Rifle");
        Assert.Equal(["New Turn", "Pistol  => "], log.Diary);
    }

    [Fact]
    public void AReactionBeginsALineAndSoDoesThePlayersNextShotAfterIt()
    {
        using var play = new Playing(mods, Armed());
        var (log, hear) = LogOver(play);
        var (soldier, alien) = (play.Arena.Soldier.Id, play.Arena.Alien.Id);
        log.ChooseWeapon("Rifle");
        hear([Shoots(soldier), new ReactionFireBegan(alien, soldier), new ReactionFireBegan(-1, soldier)]);
        // Two that begin one after the other have one line.
        Assert.Equal("Reaction\n\n", log.Text);
        Assert.Equal(["", "Rifle  => "], log.Diary);
        hear([Shoots(-1), Struck(soldier, -1, BattleHitSize.Small)]);
        Assert.Equal("Reaction\n\n=> hit ", log.Text);
        hear([Shoots(soldier)]);
        Assert.Equal("Rifle\n\n=> ", log.Text);
        hear([Shoots(soldier)]);
        Assert.Equal(("Rifle\n\n=> => ", 3), (log.Text, log.Diary.Count));
        // A reaction after another's shot is a line of its own.
        hear([new ReactionFireBegan(alien, soldier), Shoots(alien), new ReactionFireBegan(alien, soldier)]);
        Assert.Equal(["Rifle  => => ", "Reaction  => "], log.Diary.Skip(3));
        // A hit by another is enough, and a unit that X-COM controls is X-COM's.
        log.ChooseWeapon("Pistol");
        hear([Struck(soldier, alien, BattleHitSize.None), Shoots(soldier)]);
        Assert.Equal("Pistol\n\n=> ", log.Text);
        // So is a reaction of which no shot came.
        hear([new ReactionFireBegan(alien, soldier), Shoots(soldier)]);
        Assert.Equal(("Pistol\n\n=> ", "Reaction  "), (log.Text, log.Diary[^1]));
    }

    [Fact]
    public void NothingIsWrittenInAnotherSidesTurn()
    {
        using var play = new Playing(mods, Armed());
        var (log, hear) = LogOver(play);
        log.BeginTurn("");
        play.Screen.Map.Model.Apply(new BattleSideChanged(1, BattleFaction.Hostile));
        hear([new ReactionFireBegan(play.Arena.Soldier.Id, play.Arena.Alien.Id), Shoots(play.Arena.Alien.Id), Struck(play.Arena.Soldier.Id, play.Arena.Alien.Id, BattleHitSize.Big)]);
        Assert.Equal(("New Turn", 0), (log.Text, log.Diary.Count));
    }

    // ---- its place in the battle ----

    [Fact]
    public void TheBattleWritesWhatItShowsAndTheKeysShowIt()
    {
        var arena = Duel(gun: Rifle, clip: "damageType: 1\npower: 10");
        arena.Soldier.Stats = arena.Soldier.Stats with { TimeUnits = 100, Firing = 1000 };
        arena.Soldier.TimeUnits = 100;
        arena.Alien.Health = 200;
        using var play = new Playing(mods, arena);
        var log = play.Context.HitLog;
        // A battle that is loaded has no log yet, and the key shows nothing.
        play.Key('h', Ctrl);
        Assert.Equal((play.Screen, ""), (play.Top, log.Text));
        play.Pick("STR_SNAP_SHOT");
        Assert.Equal("GUN\n\n", log.Text);
        play.ClickTile(15, 10);
        // It is written as it is shown: the shot flies, and what it does is not told yet.
        Assert.Equal((true, "GUN\n\nSTR_HIT_LOG_NEW_BULLET"), (play.Screen.IsPlaying, log.Text));
        play.Finish();
        Assert.StartsWith("GUN\n\nSTR_HIT_LOG_NEW_BULLETSTR_HIT_LOG_", log.Text, StringComparison.Ordinal);
        Assert.EndsWith("_DAMAGE", log.Text, StringComparison.Ordinal);
        play.Key('h', Ctrl);
        Assert.Equal(log.Text, TextOf(play.Top));
        play.Key("keyCancel");
        play.Key('h', CtrlAlt);
        Assert.Equal([log.Row, ""], RowsOf(Assert.IsType<TurnDiaryState>(play.Top).List));
        play.Key("keyCancel");
        Assert.Same(play.Screen, play.Top);
    }

    [Fact]
    public void ATurnsScreenBeginsTheLogForXcomAlone()
    {
        using var play = new Playing(mods, Armed());
        play.Context.ShowNextTurn(new BattleTurnNotice(2, BattleFaction.Player, [], false));
        Assert.Equal("STR_HIT_LOG_NEW_TURN", play.Context.HitLog.Text);
        play.Context.HitLog.ChooseWeapon("GUN");
        play.Context.ShowNextTurn(new BattleTurnNotice(2, BattleFaction.Hostile, [new(BattleFaction.Hostile, "STR_FIRE", 1)], false));
        Assert.Equal("GUN\n\n", play.Context.HitLog.Text);
        play.Context.ShowNextTurn(new BattleTurnNotice(3, BattleFaction.Player, [new(BattleFaction.Player, "STR_COLD", 1)], false));
        Assert.Equal(("STR_COLD", 0), (play.Context.HitLog.Text, play.Context.HitLog.Diary.Count));
    }

    /// <summary>ActionMenuState::handleAction: a strike at a unit begins a line, one at the terrain, a priming and a line that cannot be used none.</summary>
    [Fact]
    public void AStrikeAtAUnitBeginsALineAndAPrimingNone()
    {
        var (arena, fist) = BattleModelCombatTests.WithFist();
        fist.SetAmmoSlot(0, fist.Id);
        fist.AmmoQuantity = 1;
        arena.Stand(arena.Soldier, 14, 10, 2);
        arena.Alien.Health = 90;
        using (var play = new Playing(mods, arena))
        {
            play.Key("keyBattleUseSpecial");
            play.Click(Assert.Single(Assert.IsType<ActionMenuState>(play.Top).Items, static item => item.Description.Content == "STR_HIT_MELEE"));
            Assert.Equal("", play.Warning);
            play.Finish();
            Assert.StartsWith("FIST\n\nSTR_HIT_LOG_NEW_BULLET", play.Context.HitLog.Text, StringComparison.Ordinal);
        }
        var told = new List<int>();
        var terrain = new BattleViewModel(new Answering(new UnitMeleeAttacked(arena.Soldier.Id, 9, -1, null, 2, true)), BattlePlayerQueries.ForViewer(arena.Campaign.GetQuery<IBattleHostQueries>()!, BattleViewer.LocalPlayer))
        {
            WeaponChosen = told.Add,
        };
        terrain.Refresh();
        terrain.OpenSpecialMenu();
        Assert.True(terrain.Choose(BattleAimKind.Hit));
        Assert.Empty(told);
        // Of the refusals only the one for the ammunition comes after the line.
        foreach (var code in new[] { "battle.attack-refused", Attack.StrikeWithoutAmmunitionCode })
        {
            var refused = new BattleViewModel(new Answering(new CampaignActionBlocked("") { Code = code }), BattlePlayerQueries.ForViewer(arena.Campaign.GetQuery<IBattleHostQueries>()!, BattleViewer.LocalPlayer))
            {
                WeaponChosen = told.Add,
            };
            refused.Refresh();
            refused.OpenSpecialMenu();
            Assert.False(refused.Choose(BattleAimKind.Hit));
        }
        Assert.Equal([fist.Id], told);

        var (thrown, _) = BattleThrowingTests.Load();
        using var priming = new Playing(mods, thrown);
        priming.Click(priming.Screen.RightHand.Picture);
        priming.Key("keyBattleActionItem1");
        Assert.IsType<PrimeGrenadeState>(priming.Top);
        priming.Key("keyCancel");
        Assert.Equal("", priming.Context.HitLog.Text);
    }

    /// <summary>MeleeAttackBState::init stops on the ammunition after the menu has written the weapon's line.</summary>
    [Fact]
    public void AStrikeWithoutAmmunitionStillBeginsALine()
    {
        var (arena, _) = BattleModelCombatTests.WithFist();
        arena.Stand(arena.Soldier, 14, 10, 2);
        using var play = new Playing(mods, arena);
        play.Context.HitLog.BeginTurn("");
        play.Key("keyBattleUseSpecial");
        play.Click(Assert.Single(Assert.IsType<ActionMenuState>(play.Top).Items, static item => item.Description.Content == "STR_HIT_MELEE"));
        Assert.Equal(("STR_NO_AMMUNITION_LOADED", "FIST\n\n"), (play.Warning, play.Context.HitLog.Text));
        Assert.Equal(["STR_HIT_LOG_NEW_TURN"], play.Context.HitLog.Diary);
    }

    /// <summary>The strings of the 640x400 screens have no line breaks; the log's are the language's.</summary>
    [Fact]
    public void TheLogIsWrittenWithTheLanguagesOwnStrings()
    {
        using var play = new Playing(mods, Armed());
        var context = new BattleUiContext(play.Context.Commands, play.Context.Queries, play.Context.Layer, localize: static _ => "flat") { Content = play.Context.Content };
        context.ShowNextTurn(new BattleTurnNotice(2, BattleFaction.Player, [], false));
        Assert.Equal("STR_HIT_LOG_NEW_TURN", context.HitLog.Text);
        context.ShowNextTurn(new BattleTurnNotice(3, BattleFaction.Player, [new(BattleFaction.Player, "STR_TEST_COLD", 1)], false));
        Assert.Equal("It is cold\nand dark", context.HitLog.Text);
    }

    private sealed class Answering(ICampaignEvent raised) : ICampaignCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command) => new([raised]);
    }

    [Theory]
    [InlineData(BattleAimKind.SnapShot, "", false, true)]
    [InlineData(BattleAimKind.SnapShot, "STR_NOT_ENOUGH_TIME_UNITS", true, true)]
    [InlineData(BattleAimKind.SnapShot, "STR_UNABLE_TO_USE_ALIEN_ARTIFACT_UNTIL_RESEARCHED", false, false)]
    [InlineData(BattleAimKind.Launch, "STR_NOT_ENOUGH_TIME_UNITS", false, false)]
    [InlineData(BattleAimKind.Launch, "", false, true)]
    [InlineData(BattleAimKind.Hit, "STR_NOT_ENOUGH_TIME_UNITS", true, false)]
    [InlineData(BattleAimKind.Hit, "", true, true)]
    [InlineData(BattleAimKind.Hit, "", true, false, true)]
    [InlineData(BattleAimKind.Prime, "", true, false)]
    [InlineData(BattleAimKind.Unprime, "", true, false)]
    [InlineData(BattleAimKind.Use, "", true, false)]
    [InlineData(BattleAimKind.Use, "", false, true)]
    public void ASkillBeginsALineWhereItsChoiceGetsToTheAim(BattleAimKind kind, string message, bool turnOnly, bool line, bool atTerrain = false)
    {
        var (arena, gun) = BattleModelItemUseTests.WithSkill(BattleSkillTests.Aim);
        var told = new List<int>();
        var queries = BattlePlayerQueries.ForViewer(arena.Campaign.GetQuery<IBattleHostQueries>()!, BattleViewer.LocalPlayer);
        var model = new BattleViewModel(new Answering(new SkillUsed(arena.Soldier.Id, "SKILL_AIM", kind, gun.Id, false, message, TurnOnly: turnOnly, AtTerrain: atTerrain)), queries) { WeaponChosen = told.Add };
        model.Refresh();
        if (turnOnly)
        {
            // The rules answer so only during an aim.
            model.OpenMenu(true);
            Assert.True(model.Choose(BattleAimKind.SnapShot));
            told.Clear();
        }
        Assert.True(model.OpenSkills());
        Assert.True(model.ChooseSkill("SKILL_AIM"));
        Assert.Equal(line ? [gun.Id] : [], told);
    }

    // ---- the keys ----

    [Fact]
    public void TheOptionTurnsBothKeysOfTheLogOff()
    {
        using var play = new Playing(mods, Armed(), UserOptions.Defaults.With("oxceDisableHitLog", "true"));
        foreach (var keys in new[] { Ctrl, CtrlAlt })
        {
            play.Key('h', keys);
            Assert.Equal("STR_THIS_FEATURE_IS_DISABLED_4", TextOf(play.Top));
            play.Key("keyCancel");
        }
    }

    [Fact]
    public void TheKeysAreSilentWhileTheHostThinks()
    {
        var arena = Armed();
        var scheduler = new ManualSessionScheduler();
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler };
        using var play = new Playing(mods, arena, existing: session);
        play.Context.HitLog.BeginTurn("");
        play.Key("keyBattleEndTurn");
        foreach (var key in "hme")
        {
            play.Key(key, Ctrl);
            play.Key(key, CtrlAlt);
            Assert.Equal((play.Screen, ""), (play.Top, play.Warning));
        }
        // Nor do they open a window once the turn has been thought.
        while (scheduler.RunNext()) { }
        for (var ticks = 0; ticks < 400; ticks++)
        {
            play.Tick();
            Assert.IsNotType<InfoboxState>(play.Top);
            Assert.IsNotType<NoExperienceState>(play.Top);
            if (play.Top is NextTurnState) play.Key("keyCancel");
        }
        Assert.Equal((play.Screen, BattleFaction.Player, 2), (play.Top, play.Screen.Map.Model.Side, play.Screen.Map.Model.Turn));
    }

    /// <summary>A step of another player's AI is a command that the host runs in the background: the window opens after it.</summary>
    [Fact]
    public void AWindowsKeyWaitsForAnotherPlayersCommand()
    {
        var arena = Armed();
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero);
        using var play = new Playing(mods, arena, existing: session);
        foreach (var (key, keys) in new[] { ('e', CtrlShift), ('m', Ctrl), ('b', Ctrl) })
        {
            var end = BattleTestSupport.Occupy(session, play.Handle);
            play.Key(key, keys);
            play.Tick(3);
            Assert.Same(play.Screen, play.Top);
            end();
            play.Tick();
            Assert.NotSame(play.Screen, play.Top);
            play.Key("keyCancel");
            play.Tick();
            Assert.Same(play.Screen, play.Top);
        }
    }

    /// <summary>Where the command was the other player's end of the turn, the window would tell of the time after the aliens' turn, before any of it is shown: it does not open, as in that turn.</summary>
    [Theory]
    [InlineData('e', false)]
    [InlineData('e', true)]
    [InlineData('b', false)]
    [InlineData('b', true)]
    public void AWindowsKeyDoesNothingWhenAnotherPlayersCommandEndedTheTurn(char key, bool queued)
    {
        var arena = Armed();
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero);
        using var play = new Playing(mods, arena, Slow(), session, press: OthersPlayPress.None);
        play.ReportsNothing = false;
        var end = BattleTestSupport.Occupy(session, play.Handle);
        play.Key(key, Ctrl);
        // The side changes at once, or after something of X-COM's own turn that is still to be shown.
        ICampaignEvent[] turn = [new BattleSideChanged(1, BattleFaction.Hostile), Go(arena.Alien.Id, At(15, 10), At(14, 10), 6)];
        play.Context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, queued ? [Go(arena.Alien.Id, At(15, 10), At(14, 10), 6), turn[0]] : turn));
        end();
        for (var ticks = 0; ticks < 200; ticks++)
        {
            play.Tick();
            Assert.Same(play.Screen, play.Top);
        }
        Assert.Equal((BattleFaction.Hostile, false, At(14, 10)), (play.Screen.Map.Model.Side, play.Screen.IsPlaying, Shown(play, arena.Alien.Id).Position));
    }

    /// <summary>The last step of the player's own AI ends the turn too: a key pressed once the host is done, while what came before the turn's end is still shown, opens nothing either.</summary>
    [Theory]
    [InlineData('e', true)]
    [InlineData('b', true)]
    [InlineData('m', true)]
    [InlineData('e', false)]
    [InlineData('b', false)]
    [InlineData('m', false)]
    public void AWindowsKeyDoesNothingAfterTheStepOfTheAiThatEndedTheTurn(char key, bool ended)
    {
        var arena = Armed();
        using var play = new Playing(mods, arena, Slow(), press: OthersPlayPress.None);
        var walk = Go(arena.Alien.Id, At(15, 10), At(14, 10), 6);
        HearAuto(play, ended ? [walk, new BattleSideChanged(1, BattleFaction.Hostile)] : [walk]);
        Assert.Equal((true, false, BattleFaction.Player), (play.Screen.IsPlaying, play.Commands.AutoCombatOpen, play.Screen.Map.Model.Side));
        play.Key(key, Ctrl);
        Assert.Equal(ended, ReferenceEquals(play.Screen, play.Top));
        if (!ended) return;
        for (var ticks = 0; ticks < 200; ticks++)
        {
            play.Tick();
            Assert.Same(play.Screen, play.Top);
        }
        Assert.Equal((BattleFaction.Hostile, false), (play.Screen.Map.Model.Side, play.Screen.IsPlaying));
    }

    [Fact]
    public void TheExperienceKeysTellWhoHasNoneAndWhatTheOthersHave()
    {
        var arena = Armed();
        _ = BattleAbortTests.Xcom(arena, 50, 12, 12, soldierId: arena.Soldier.SoldierId);
        using var play = new Playing(mods, arena);
        var name = play.Context.Queries.QueryExperience()!.Soldiers[0].Name;
        Assert.NotEqual("", name);
        play.Key('e', Ctrl);
        // The selected one has the other colour.
        Assert.Equal($"STR_NO_EXPERIENCE_YET\n\n\u0001{name}\u0001, {name}", TextOf(play.Top));
        play.Key("keyCancel");
        arena.Soldier.Experience = arena.Soldier.Experience with { Firing = 3 };
        play.Key('e', Ctrl);
        Assert.Equal($"STR_NO_EXPERIENCE_YET\n\n{name}", TextOf(play.Top));
        play.Key("keyCancel");
        play.Key('e', CtrlAlt | InputKeyModifiers.Shift);
        Assert.Equal([name], RowsOf(Assert.IsType<NoExperienceState>(play.Top).List));
        play.Key("keyCancel");
        play.Key('e', CtrlShift);
        Assert.Equal(2, Assert.IsType<ExperienceOverviewState>(play.Top).List.TextRowCount);
    }

    [Fact]
    public void AClickInTheOverviewGoesToTheSoldier()
    {
        var arena = Armed();
        var friend = BattleAbortTests.Xcom(arena, 50, 14, 12, soldierId: arena.Soldier.SoldierId);
        using var play = new Playing(mods, arena, With(("battleNewPreviewPath", "2")));
        play.Pick("STR_SNAP_SHOT");
        Choose(1);
        play.Finish();
        Assert.Equal((play.Screen, friend.Id, At(14, 12), CursorType.Normal, true), (play.Top, play.Selected, play.Screen.Map.Camera.CenterPosition, play.Screen.Map.CursorType, play.Commands.Aiming is null));
        // The one that is selected already is shown, and its aim or path is left.
        var map = play.Screen.Map;
        map.Camera.CenterOnPosition(At(20, 20));
        Choose(1);
        Assert.Equal((friend.Id, At(14, 12)), (play.Selected, map.Camera.CenterPosition));
        play.ClickTile(15, 12);
        map.MarkObstacles([new(At(11, 10), BattleTilePart.Floor)]);
        map.EnableObstacles();
        Assert.NotNull(map.Path);
        Choose(1);
        Assert.Equal((null, false), (map.Path, map.ShowsObstacles));
        // One that cannot be selected is shown too, and leaves the aim; for a body that is carried the camera stays.
        play.Key("keyBattleNextUnit");
        play.Pick("STR_SNAP_SHOT");
        arena.Battle.Field.Leave(friend);
        (friend.SavedPosition, friend.Position, friend.Status) = (At(14, 12), null, BattleUnitStatus.Unconscious);
        Choose(1);
        Assert.Equal((arena.Soldier.Id, At(14, 12), true), (play.Selected, play.Screen.Map.Camera.CenterPosition, play.Commands.Aiming is not null));

        // The one on turn, aiming, is shown without its aim.
        Choose(0);
        Assert.Equal((play.Screen, true, CursorType.Normal), (play.Top, play.Commands.Aiming is null, map.CursorType));
        // While another side plays the window stays.
        play.Key('e', CtrlShift);
        map.Model.Apply(new BattleSideChanged(1, BattleFaction.Hostile));
        ClickRow(0);
        Assert.IsType<ExperienceOverviewState>(play.Top);

        void Choose(int row)
        {
            play.Key('e', CtrlShift);
            ClickRow(row);
        }

        void ClickRow(int row)
        {
            var list = Assert.IsType<ExperienceOverviewState>(play.Top).List;
            play.Click(list.X + 20, list.GetRowY(row) + 2);
        }
    }

    /// <summary>ExperienceOverviewState::lstSoldiersClick asks the unit itself, which another player may have changed since the window opened.</summary>
    [Fact]
    public void AClickInTheOverviewGoesToWhereTheSoldierIsNow()
    {
        var arena = Armed();
        var friend = BattleAbortTests.Xcom(arena, 50, 14, 12, soldierId: arena.Soldier.SoldierId);
        using var play = new Playing(mods, arena);
        var camera = play.Screen.Map.Camera;
        play.Key('e', CtrlShift);
        arena.Stand(friend, 18, 12, 2);
        Click();
        play.Finish();
        Assert.Equal((friend.Id, At(18, 12)), (play.Selected, camera.CenterPosition));
        play.Key("keyBattleNextUnit");
        Assert.Equal(arena.Soldier.Id, play.Selected);
        // One that is out by now is shown and not selected, and so is one that is dead, where it went after the window opened. The aim stays.
        play.Pick("STR_SNAP_SHOT");
        foreach (var (status, x) in new[] { (BattleUnitStatus.Unconscious, 17), (BattleUnitStatus.Dead, 16) })
        {
            friend.Status = BattleUnitStatus.Standing;
            play.Key('e', CtrlShift);
            camera.CenterOnPosition(At(20, 20));
            arena.Stand(friend, x, 12, 2);
            friend.Status = status;
            Click();
            play.Finish();
            Assert.Equal((play.Screen, arena.Soldier.Id, At(x, 12), "", true), (play.Top, play.Selected, camera.CenterPosition, play.Warning, play.Commands.Aiming is not null));
        }
        // The camera stays for a dead one whose body somebody took.
        friend.Status = BattleUnitStatus.Standing;
        play.Key('e', CtrlShift);
        camera.CenterOnPosition(At(20, 20));
        arena.Battle.Field.Leave(friend);
        (friend.SavedPosition, friend.Position, friend.Status) = (new(-1, -1, -1), null, BattleUnitStatus.Dead);
        Click();
        Assert.Equal((play.Screen, At(20, 20)), (play.Top, camera.CenterPosition));

        void Click()
        {
            var list = Assert.IsType<ExperienceOverviewState>(play.Top).List;
            play.Click(list.X + 20, list.GetRowY(1) + 2);
        }
    }

    [Fact]
    public void TheLogIsForXcomsTurnAlone()
    {
        using var play = new Playing(mods, Armed());
        play.Context.HitLog.BeginTurn("");
        play.Screen.Map.Model.Apply(new BattleSideChanged(1, BattleFaction.Hostile));
        play.Key('h', Ctrl);
        Assert.Same(play.Screen, play.Top);
    }

    [Fact]
    public void AStrikeOfTwoDiceHasAStar()
    {
        var (arena, _, _) = BattleShootingTests.Load(more: static rules => BattleTestSupport.Replaced(rules, "- type: GUN\n    battleType: 1", "- type: GUN\n    meleePower: 20\n    meleeAlter: {RandomType: 6}\n    battleType: 1"));
        typeof(CampaignState).GetProperty(nameof(CampaignState.MonthsPassed))!.SetValue(arena.Campaign, -1);
        using var play = new Playing(mods, arena);
        play.Key('m', Ctrl);
        Assert.Equal("GUN\n0-40*", TextOf(play.Top));
    }

    [Fact]
    public void TheStrikesOfTheSelectedUnitsWeaponsAreShown()
    {
        var (arena, _) = BattleModelCombatTests.WithFist();
        using var play = new Playing(mods, arena);
        // The gun's butt has no power; a campaign's player knows a weapon by its article alone, and there is none.
        play.Key('m', Ctrl);
        Assert.Equal("GUN\n?-?\n\nFIST\n?-?", TextOf(play.Top));
        play.Key("keyCancel");
        typeof(CampaignState).GetProperty(nameof(CampaignState.MonthsPassed))!.SetValue(arena.Campaign, -1);
        play.Key('m', Ctrl);
        Assert.Equal("GUN\n0-0\n\nFIST\n0-10", TextOf(play.Top));
    }

    private static string[] RowsOf(Oxce.Engine.Widgets.TextList list) => [.. Enumerable.Range(0, list.TextRowCount).Select(row => list.GetCellText(row, 0))];
}
