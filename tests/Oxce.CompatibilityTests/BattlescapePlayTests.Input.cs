using System.Reflection;
using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>The held keys, the dragging and the other details of <see cref="BattlescapeState"/>'s input, and what it does with the events of others.</summary>
public sealed partial class BattlescapePlayTests
{
    /// <summary>A playing battle whose commands are listed.</summary>
    private (Playing Play, List<ICampaignCommand> Sent) Listed(Arena arena, UserOptions? options = null)
    {
        var sent = new List<ICampaignCommand>();
        var play = new Playing(mods, arena, options, answer: command =>
        {
            sent.Add(command);
            return null;
        });
        sent.Clear();
        return (play, sent);
    }

    /// <summary>Holds keys that are no more than modifiers.</summary>
    private static void Hold(Playing play, InputKeyModifiers keys) => play.Context.Layer.Modifiers = keys;

    [Fact]
    public void TheHeldKeysGoWithTheClicks()
    {
        var (play, sent) = Listed(Armed());
        using var _ = play;
        Hold(play, InputKeyModifiers.Shift);
        play.ClickTile(12, 10);
        play.Finish();
        Assert.Equal([true, true], sent.OfType<WalkUnit>().Select(static walk => walk.IgnoreSpottedEnemies));
        Hold(play, InputKeyModifiers.None);
        play.Pick("STR_SNAP_SHOT");
        Hold(play, InputKeyModifiers.Control);
        play.Tick();
        Assert.True(play.Screen.Map.Model.Screen.Ctrl);
        play.ClickTile(15, 10);
        play.Finish();
        Assert.Equal((true, false), Assert.Single(sent.OfType<Attack>()) is var shot ? (shot.ForceFire, shot.AltPressed) : default);
        Hold(play, InputKeyModifiers.Alt);
        play.ClickTile(15, 10);
        play.Finish();
        Assert.Equal((false, true), sent.OfType<Attack>().Last() is var second ? (second.ForceFire, second.AltPressed) : default);
        Hold(play, InputKeyModifiers.None);
        play.ClickTile(15, 10, Right);
        // The right button on a hand turns its reactions over, with Ctrl off.
        Hold(play, InputKeyModifiers.Control);
        play.Click(play.Screen.RightHand.Picture, Right);
        Assert.Equal((play.Screen, true), (play.Top, Assert.Single(sent.OfType<ToggleHandForReactions>()).Ctrl));
        Hold(play, InputKeyModifiers.None);
        play.Click(play.Screen.RightHand.Picture, Middle);
        Assert.Equal((play.Screen, BattleViewModel.UfopaediaCode), (play.Top, play.Warning));
    }

    [Fact]
    public void ADragOfTheMapIsNoClickOnItAndNoneStartsOnThePanel()
    {
        var (play, sent) = Listed(Armed(), UserOptions.Defaults.With("battleDragScrollButton", "3"));
        using var _ = play;
        var before = play.Screen.Map.Camera.MapOffset;
        Drag(100, 60);
        Assert.Empty(sent);
        Assert.NotEqual(before, play.Screen.Map.Camera.MapOffset);
        var after = play.Screen.Map.Camera.MapOffset;
        Drag(play.Screen.Icons.X + 5, play.Screen.Icons.Y + 30);
        Assert.Equal(after, play.Screen.Map.Camera.MapOffset);

        void Drag(int x, int y)
        {
            play.Down(x, y, Right);
            for (var step = 1; step <= 4; step++)
            {
                play.Now += 200;
                var at = ScreenHarness.LayerPress(play.Context.Layer, x, y);
                play.Context.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, at.X, at.Y, 20, 0, InterfaceAction.ButtonMask(Right)));
            }
            var up = ScreenHarness.LayerPress(play.Context.Layer, x, y);
            play.Context.Screens.HandleInput(up with { Kind = GameInputEventKind.PointerReleased, PointerButton = Right, PointerButtons = 0 });
        }
    }

    [Fact]
    public void ThePanelsNumbersEndAnAimButNotAtTheEdgeThatScrolls()
    {
        using var play = new Playing(mods, Armed(), UserOptions.Defaults.With("battleEdgeScroll", "1"));
        play.Pick("STR_SNAP_SHOT");
        // The numbers reach to the bottom of the screen, whose last five rows scroll.
        play.Click(play.Screen.StatsButton.X + 20, play.Screen.Map.Height - 2);
        Assert.Equal((CursorType.Aim, ""), (play.Screen.Map.CursorType, play.Warning));
        play.Click(play.Screen.StatsButton.X + 20, play.Screen.Map.Height - 12);
        Assert.IsType<UnitInfoState>(play.Top);
        play.Key("keyCancel");
        Assert.Equal((play.Screen, CursorType.Normal), (play.Top, play.Screen.Map.CursorType));
        // Their key does the same, and so does the inventory's button.
        play.Pick("STR_SNAP_SHOT");
        play.Key("keyBattleStats");
        Assert.IsType<UnitInfoState>(play.Top);
        play.Key("keyBattleStats");
        Assert.Equal((play.Screen, CursorType.Normal), (play.Top, play.Screen.Map.CursorType));
        Assert.Null(play.Commands.Aiming);
        play.Pick("STR_SNAP_SHOT");
        play.Click(play.Screen.InventoryButton);
        Assert.IsType<InventoryState>(play.Top);
        Assert.Null(play.Commands.Aiming);
    }

    [Fact]
    public void AUnitWithoutAnInventoryOpensNoneAndAButtonThatIsHiddenHasNoKey()
    {
        using var play = new Playing(mods, Duel(gun: Rifle, soldierExtra: "    allowInv: false\n"));
        play.Click(play.Screen.InventoryButton);
        Assert.Same(play.Screen, play.Top);
        Assert.False(play.Screen.SkillsButton.Visible || play.Screen.SpecialButton.Visible);
        play.Pick("STR_SNAP_SHOT");
        play.Key("keyBattleUseSpecial");
        Assert.Equal((play.Screen, CursorType.Aim), (play.Top, play.Screen.Map.CursorType));
    }

    [Fact]
    public void TheLinksButtonStandsForTheLayersWithItsOptionAndTheirKeyStays()
    {
        using var play = new Playing(mods, Armed(), UserOptions.Defaults.With("oxceLinks", "true").With("keyBattleShowLayers", "108"));
        play.Click(play.Screen.LayersButton);
        Assert.Equal((false, BattlescapeState.ExtendedLinksCode), (play.Screen.Map.Camera.ShowAllLayers, play.Warning));
        play.Key("keyBattleShowLayers");
        Assert.True(play.Screen.Map.Camera.ShowAllLayers);
    }

    /// <summary>btnShowLayersClick and btnShowLayersClickOrig ask no allowButtons.</summary>
    [Fact]
    public void TheLayersAreShownInAnotherSidesTurnToo()
    {
        using var play = new Playing(mods, Armed(), UserOptions.Defaults.With("keyBattleShowLayers", "108"));
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile));
        play.Finish();
        play.Key("keyBattleShowLayers");
        Assert.True(play.Screen.Map.Camera.ShowAllLayers);
        play.Click(play.Screen.LayersButton);
        Assert.False(play.Screen.Map.Camera.ShowAllLayers);
    }

    /// <summary>InteractiveSurface::onKeyboardPress keeps one handler for a key: the Ufopaedia's, which is given to the layers' button after the layers'.</summary>
    [Fact]
    public void OneButtonDoesOneThingForAKey()
    {
        using var play = new Playing(mods, Armed(), UserOptions.Defaults.With("keyBattleShowLayers", "108").With("keyGeoUfopedia", "108"));
        play.Key("keyBattleShowLayers");
        Assert.Equal((false, BattleViewModel.UfopaediaCode), (play.Screen.Map.Camera.ShowAllLayers, play.Warning));
    }

    [Fact]
    public void TheKeysOfLaterBranchesNameThem()
    {
        using var play = new Playing(mods, Armed());
        play.Key("keySelectMusicTrack");
        Assert.Equal(BattlescapeState.MusicTrackCode, play.Warning);
        foreach (var (key, code) in new[] { ('h', BattlescapeState.HitLogCode), ('e', BattlescapeState.ExperienceCode), ('m', BattlescapeState.MeleePreviewCode) })
        {
            play.Key(key, InputKeyModifiers.Control);
            Assert.Equal(code, play.Warning);
        }
    }

    [Fact]
    public void TheReloadTheReadyKeysAndTheClearSendTheirCommands()
    {
        string[] keys = ["keyReadyLightGrenade", "keyReadyHeavyGrenade", "keyReadyProximityGrenade", "keyReadySmokeGrenade", "keyReadyStunGrenade", "keyReadyFlare", "keyReadyScanner", "keyReadyMedikit"];
        // The ready keys are given to the button after the reload, so a shared key readies.
        var options = UserOptions.Defaults.With("keyReadyMedikit", "114");
        var arena = Armed();
        var (play, sent) = Listed(arena, options);
        using var _ = play;
        var unit = arena.Soldier.Id;
        for (var key = 0; key < keys.Length; key++)
        {
            sent.Clear();
            play.Key(keys[key]);
            Assert.Equal(new ReadyItem(unit, (BattleReadyItem)key), Assert.Single(sent));
        }
        Assert.Equal("STR_NO_ITEM", play.Warning);
        sent.Clear();
        play.Key("keyClearLeftHand");
        Assert.Equal(new ClearLeftHand(unit), Assert.Single(sent));
    }

    [Fact]
    public void TheReloadIsHeardAndAStoppedReadyKeyWarns()
    {
        var arena = Armed();
        var (play, sent) = Listed(arena);
        using var _ = play;
        var heard = Heard(play);
        play.Key("keyBattleReload");
        Assert.Equal(new ReloadWeapon(arena.Soldier.Id), Assert.Single(sent));
        // The gun is loaded: nothing is said.
        Assert.Equal("", play.Warning);
        play.Hear(new InventoryAmmoLoaded(arena.Soldier.Id, 1, 2, 0, -1, "", 4) { Sound = new(23, 0) });
        Assert.Equal([23], heard);
        play.Context.Feed!.OnEvents(new SessionEvents(PlayerId.Local, new ReadyItem(arena.Soldier.Id, BattleReadyItem.Flare), [new HandKeyStopped(arena.Soldier.Id, "STR_NOT_ENOUGH_TIME_UNITS")]));
        play.Tick();
        Assert.Equal("STR_NOT_ENOUGH_TIME_UNITS", play.Warning);
    }

    [Fact]
    public void AGrenadePrimedByAReadyKeySaysNothing()
    {
        var (arena, grenade) = BattleThrowingTests.Load();
        grenade.Slot = "STR_LEFT_HAND";
        using var play = new Playing(mods, arena);
        play.Key("keyReadyLightGrenade");
        play.Finish();
        // The same priming from the menu shows STR_GRENADE_IS_ACTIVATED (AGrenadeIsPrimedInItsWindowAndSaysSo).
        Assert.Equal((0, ""), (grenade.FuseTimer, play.Warning));
    }

    [Fact]
    public void TheInventorysScreenOpensAndClosesTheHostsInventory()
    {
        var arena = Armed();
        var (play, sent) = Listed(arena);
        using var _ = play;
        play.Key("keyBattleInventory");
        Assert.Equal(new OpenInventory(arena.Soldier.Id), Assert.Single(sent));
        sent.Clear();
        play.Key(27);
        Assert.Equal(new CloseInventory(arena.Soldier.Id), Assert.Single(sent));
        Assert.Same(play.Screen, play.Top);
    }

    private const string AimSkill = "\nsoldiers:\n  - type: RECRUIT\n    skills: [SKILL_AIM]\nskills:\n" + BattleSkillTests.Aim;

    /// <summary>State::handle goes through its surfaces from the last: btnSkillsClick gets the key that it shares with the special weapon, and keeps it.</summary>
    [Fact]
    public void TheSkillsHaveTheKeyBeforeTheSpecialWeaponAndLeaveTheAim()
    {
        var (arena, _) = BattleModelCombatTests.WithFist(skills: AimSkill);
        using var play = new Playing(mods, arena);
        Assert.True(play.Screen.SpecialButton.Visible && play.Screen.SkillsButton.Visible);
        play.Key("keyBattleUseSpecial");
        Assert.Equal(["SKILL_AIM"], Assert.IsType<ActionMenuState>(play.Top).Items.Select(static item => item.Description.Content));
        play.Key("keyCancel");
        play.Pick("STR_THROW");
        play.Key("keyBattleUseSpecial");
        Assert.IsType<ActionMenuState>(play.Top);
        play.Key("keyCancel");
        Assert.Equal((play.Screen, BattleAimKind.Throw, CursorType.Throw), (play.Top, play.Commands.Aiming!.Value.Kind, play.Screen.Map.CursorType));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSpecialWeaponKeepsItsKeyUnlessItEndsAnAim(bool aimed)
    {
        // The reserve's button is below it and shares the key, 119.
        var (arena, _) = BattleModelCombatTests.WithFist();
        using var play = new Playing(mods, arena, UserOptions.Defaults.With("keyBattleReserveSnap", "119"));
        if (aimed) play.Pick("STR_THROW");
        play.Key("keyBattleUseSpecial");
        Assert.Null(play.Commands.Aiming);
        Assert.Equal((aimed, (int)(aimed ? BattleActionType.SnapShot : BattleActionType.None)), (ReferenceEquals(play.Screen, play.Top), arena.Battle.TimeUnitsReserved));
    }

    /// <summary>btnSpecialClick and btnSkillsClick consume their key also where they do nothing; the layers' key, which works at any time, is below them.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AButtonOfTheUnitKeepsItsKeyWhileTheHostThinks(bool skills)
    {
        var arena = skills ? BattleModelItemUseTests.WithSkill(BattleSkillTests.Aim).Arena : BattleModelCombatTests.WithFist().Arena;
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = new ManualSessionScheduler() };
        using var play = new Playing(mods, arena, UserOptions.Defaults.With("keyBattleShowLayers", "119"), session);
        play.Key("keyBattleEndTurn");
        Assert.True(skills ? play.Screen.SkillsButton.Visible : play.Screen.SpecialButton.Visible);
        play.Key("keyBattleUseSpecial");
        Assert.Equal((play.Screen, false), (play.Top, play.Screen.Map.Camera.ShowAllLayers));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMenuGoesDownWithThePanelWhenTheWindowIsResized(bool skills)
    {
        var (arena, _) = BattleModelItemUseTests.WithSkill(BattleSkillTests.Aim);
        using var play = new Playing(mods, arena, UserOptions.Defaults.With("allowResize", "true").With("battlescapeScale", $"{(int)DisplayScaleType.ScreenDiv2}")
            .With("displayWidth", "640").With("displayHeight", "400"));
        play.Click(skills ? play.Screen.SkillsButton : play.Screen.RightHand.Picture);
        var line = Assert.IsType<ActionMenuState>(play.Top).Items[0];
        var icons = play.Screen.Icons;
        var (before, panel) = ((line.X - icons.X, line.Y - icons.Y), (icons.X, icons.Y));
        play.Context.Layer.Display!.Resize(1366, 1001, play.Context.Layer.Screens!.States);
        Assert.Equal((panel.X + (683 - 320) / 2, panel.Y + 500 - 200), (icons.X, icons.Y));
        Assert.Equal(before, (line.X - icons.X, line.Y - icons.Y));
    }

    /// <summary>PrimeGrenadeState::handle: the action's value is -1 then, and SkillMenuState primes with that value.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFuseWindowThatIsClosedLeavesAPrimingSkillNothingToSet(bool byKey)
    {
        var (arena, grenade) = BattleThrowingTests.Load(more: static rules => rules + "\nsoldiers:\n  - type: RECRUIT\n    skills: [SKILL_PRIME]\nskills:\n  - type: SKILL_PRIME\n    targetMode: 4\n    battleType: 4\n    costUse: {time: 7}\n");
        using var play = new Playing(mods, arena);
        play.Click(play.Screen.RightHand.Picture);
        play.Key("keyBattleActionItem1");
        Assert.IsType<PrimeGrenadeState>(play.Top);
        if (byKey) play.Key("keyCancel");
        else play.Down(5, 5, Right);
        play.Key("keyCancel");
        Assert.Same(play.Screen, play.Top);
        play.Click(play.Screen.SkillsButton);
        play.Key("keyBattleActionItem1");
        play.Finish();
        Assert.Equal((play.Screen, -1), (play.Top, grenade.FuseTimer));
    }

    [Fact]
    public void AUnitOnALiftMovesUpAndDown()
    {
        var arena = Armed();
        arena.Put(10, 10, 0, BattleTilePart.Floor, GravLift);
        arena.Put(10, 10, 1, BattleTilePart.Floor, GravLift);
        using var play = new Playing(mods, arena);
        play.Click(play.Screen.UnitUpButton);
        play.Finish();
        // The map goes to the walker's level.
        Assert.Equal((At(10, 10, 1), 1), (arena.Soldier.Position, play.Screen.Map.Camera.ViewLevel));
        play.Click(play.Screen.UnitDownButton);
        play.Finish();
        Assert.Equal((At(10, 10), 0), (arena.Soldier.Position, play.Screen.Map.Camera.ViewLevel));
        // A click is on the level that the map shows.
        play.Click(play.Screen.MapUpButton);
        play.ClickTile(10, 10);
        play.Finish();
        play.ClickTile(12, 12);
        play.Finish();
        Assert.NotEqual(At(12, 12), arena.Soldier.Position);
    }

    [Fact]
    public void TheFirstUnitIsSelectedWhenNoneIsAtTheStart()
    {
        var arena = Armed();
        arena.Battle.SelectedUnitId = -1;
        using var play = new Playing(mods, arena, select: false);
        Assert.Equal((arena.Soldier.Id, At(10, 10)), (play.Selected, play.Screen.Map.Camera.CenterPosition));
    }

    [Fact]
    public void AMedikitThatCannotBePaidClosesAndSaysSo()
    {
        var (arena, held) = BattleThrowingTests.Load(more: static rules => BattleTestSupport.Replaced(rules, "- type: GRENADE\n    battleType: 4\n",
            "- type: GRENADE\n    battleType: 6\n    costUse: {time: 10}\n    painKiller: 2\n    medikitTargetSelf: true\n"));
        held.PainKillerQuantity = 2;
        using var play = new Playing(mods, arena);
        play.Click(play.Screen.RightHand.Picture);
        play.Key("keyBattleActionItem1");
        Assert.IsType<BattleMedikitScreen>(play.Top);
        arena.Soldier.TimeUnits = 5;
        play.Key('p');
        play.Tick();
        Assert.Equal((play.Screen, "STR_NOT_ENOUGH_TIME_UNITS"), (play.Top, play.Warning));
        // Another player's screens are theirs.
        var view = arena.Campaign.Execute(new Attack(arena.Soldier.Id, held.Id, BattleAimKind.Use)).Events;
        play.Hear([.. view]);
        play.Finish();
        Assert.Same(play.Screen, play.Top);
    }

    [Fact]
    public void AMissionThatEndsAsksWhenAnotherPlayersRunOpensThisPlayersTurn()
    {
        using var play = new Playing(mods, Armed());
        play.Hear(new NextTurnScreenPushed(2, BattleFaction.Player), new EndMissionConfirmationAsked(1));
        play.Key(' ');
        play.Tick(2);
        Assert.IsType<ConfirmEndMissionState>(play.Top);
    }

    [Fact]
    public void TheEndOfTheTurnClearsTheTooltipAndARefusedOneIsSaid()
    {
        var refuse = true;
        using var play = new Playing(mods, Armed(), answer: command => command is EndTurn && refuse
            ? new CampaignCommandResult([new CampaignActionBlocked("no") { Code = "battle.end-turn-unavailable" }]) : null);
        play.Click(play.Screen.EndTurnButton);
        play.Tick(2);
        Assert.Equal((play.Screen, "", "battle.end-turn-unavailable"), (play.Top, play.Screen.Tooltip.Content, play.Warning));
        refuse = false;
        play.Click(play.Screen.EndTurnButton);
        play.Tick(2);
        Assert.IsType<NextTurnState>(play.Top);
    }

    /// <summary>The buttons of the side need no unit: neither with the first of the list dead and none selected, nor with nobody left.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void TheTurnEndsAndTheMissionIsAbortedWhenTheFirstOrTheLastSoldierFell(bool another, bool aborts)
    {
        var arena = Armed();
        if (another) BattleAbortTests.Xcom(arena, 50, 12, 12);
        using var play = new Playing(mods, arena);
        arena.Soldier.Status = BattleUnitStatus.Dead;
        arena.Battle.ClearUnitSelection(arena.Soldier);
        arena.Battle.MarkChanged();
        play.Hear(new UnitDied(arena.Soldier.Id, -1));
        play.Finish();
        play.Click(aborts ? play.Screen.AbortButton : play.Screen.EndTurnButton);
        play.Tick(2);
        if (aborts)
        {
            Assert.IsType<AbortMissionState>(play.Top);
            play.Click(((AbortMissionState)play.Top!).Ok);
            Assert.True(arena.Battle.PendingOutcome?.FinishAbort);
            return;
        }
        Assert.Equal("", play.Warning);
        if (another) Assert.IsType<NextTurnState>(play.Top);
        else Assert.False(arena.Battle.PendingOutcome!.Value.FinishAbort);
    }

    /// <summary>flashMessageVariadicScriptImpl: the script's key in the player's language with its numbers, for 1.2 or 4.8 seconds.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void AMessageThatAScriptFlashesIsOnThePanel(bool longer, bool inAnImpact)
    {
        using var play = new Playing(mods, Armed());
        var flash = new BattleMessageFlashed("STR_TEST_FLASH", [4, -5], longer);
        play.Hear(inAnImpact ? [Blast(Voxel(12, 10)), flash] : [flash]);
        Assert.Equal(inAnImpact, play.Screen.IsPlaying);
        Assert.Equal("ORDER 4 OF -5", play.Warning);
        play.Finish();
        play.Tick(100);
        Assert.Equal(longer ? "ORDER 4 OF -5" : "", play.Warning);
        play.Tick(400);
        Assert.Equal("", play.Warning);
        // A key that the mod has no text for is shown as it is, as Language::getString does, and nothing of it is acted on.
        play.Hear(new BattleMessageFlashed("{1} STR_NONE {0}", [7], false));
        Assert.Equal((play.Screen, "{1} STR_NONE 7"), (play.Top, play.Warning));
    }

    [Fact]
    public void AKeyOfTwoButtonsIsNoMoreThanTheFirstsOnceItsScreenIsOpen()
    {
        using var play = new Playing(mods, Armed(), UserOptions.Defaults.With("keyBattleReserveSnap", "105").With("keyBattleKneel", "97"));
        // The surface that was added last is the first: the reserve before the inventory, whose window opens too.
        play.Key("keyBattleInventory");
        Assert.IsType<InventoryState>(play.Top);
        Assert.Equal((int)BattleActionType.SnapShot, play.Arena.Battle.TimeUnitsReserved);
        play.Key(27);
        Assert.Same(play.Screen, play.Top);
        // The abort before the kneeling, over which its window is then.
        play.Key("keyBattleAbort");
        Assert.IsType<AbortMissionState>(play.Top);
        Assert.False(play.Arena.Soldier.Kneeled);
    }

    [Fact]
    public void TheMiddleButtonEndsAnAimAndAClickOnAUnitIsNoWalk()
    {
        var arena = Armed();
        BattleAbortTests.Xcom(arena, 50, 12, 12);
        var (play, sent) = Listed(arena);
        using var _ = play;
        play.Pick("STR_SNAP_SHOT");
        play.ClickTile(12, 10, Middle);
        Assert.Equal((CursorType.Normal, null), (play.Screen.Map.CursorType, play.Commands.Aiming));
        sent.Clear();
        play.ClickTile(15, 10);
        play.ClickTile(12, 12);
        Assert.IsType<SelectUnit>(Assert.Single(sent));
    }

    [Fact]
    public void ARefusedButtonIsShownAsItWasAndARefusedSelectionKeepsTheCamera()
    {
        var arena = Armed();
        BattleAbortTests.Xcom(arena, 50, 12, 12);
        using var play = new Playing(mods, arena, answer: static command => command is SetTimeUnitReserve or SelectNextUnit
            ? new CampaignCommandResult([new CampaignActionBlocked("no") { Code = "no" }]) : null);
        play.Click(play.Screen.ReserveSnapButton);
        play.Tick();
        Assert.Equal((false, true), (play.Screen.ReserveSnapButton.Inverted, play.Screen.ReserveNoneButton.Inverted));
        play.Screen.Map.Camera.CenterOnPosition(At(20, 20));
        play.Click(play.Screen.NextUnitButton);
        Assert.Equal(At(20, 20), play.Screen.Map.Camera.CenterPosition);
    }

    [Fact]
    public void TheSelectorIsOnTheTileUnderThePointerOnceTheMapIsCentred()
    {
        using var play = new Playing(mods, Armed());
        play.Screen.Map.Camera.CenterOnPosition(At(20, 20));
        play.Move(160, 60);
        var before = play.Screen.Map.SelectorPosition;
        play.Key("keyBattleCenterUnit");
        var after = play.Screen.Map.SelectorPosition;
        // The map moved ten tiles up both ways under a pointer that stood still.
        Assert.Equal((before.X - 10, before.Y - 10), (after.X, after.Y));
    }

    [Fact]
    public void AGrenadeWhoseFuseCannotBeSetIsPrimedAtOnce()
    {
        var (arena, grenade) = BattleThrowingTests.Load("fuseType: 4");
        using var play = new Playing(mods, arena);
        play.Click(play.Screen.RightHand.Picture);
        play.Key("keyBattleActionItem1");
        play.Finish();
        Assert.Equal((play.Screen, 4), (play.Top, grenade.FuseTimer));
    }

    [Fact]
    public void TheMenusHearWhoseTurnItIs()
    {
        using var play = new Playing(mods, Armed());
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile));
        play.Finish();
        play.Key("keyBattleOptions");
        Assert.False(Assert.Single(play.Menus).State.PlayerTurn);
    }

    [Fact]
    public void TheEndOfTheTurnStopsTheScrollingByKey()
    {
        using var play = new Playing(mods, Armed());
        play.Key("keyBattleLeft");
        Assert.True(play.Screen.Map.Camera.IsKeyScrolling);
        play.Key("keyBattleEndTurn");
        Assert.False(play.Screen.Map.Camera.IsKeyScrolling);
    }

    [Fact]
    public void AltGoesWithAMenusHitAndShiftStartsASpray()
    {
        var (arena, _) = BattleModelCombatTests.WithFist();
        var (play, sent) = Listed(arena);
        using (play)
        {
            play.Click(play.Screen.SpecialButton);
            Hold(play, InputKeyModifiers.Alt);
            play.Click(Assert.Single(((ActionMenuState)play.Top!).Items, static item => item.Description.Content == "STR_HIT_MELEE"));
            Assert.True(Assert.Single(sent.OfType<Attack>()).AltPressed);
        }
        (play, sent) = Listed(Armed("sprayWaypoints: 3\n" + Rifle));
        using var _2 = play;
        play.Pick("STR_AUTO_SHOT");
        Hold(play, InputKeyModifiers.Control | InputKeyModifiers.Shift);
        play.ClickTile(15, 10);
        Assert.Equal([At(15, 10)], play.Commands.Waypoints);
        Assert.Empty(sent.OfType<Attack>());
    }

    [Fact]
    public void AnotherPlayersScanAndProbeAreTheirs()
    {
        foreach (var (type, more) in new[] { (7, ""), (8, "") })
        {
            var (arena, held) = BattleThrowingTests.Load(more: rules => BattleTestSupport.Replaced(rules, "- type: GRENADE\n    battleType: 4\n",
                $"- type: GRENADE\n    battleType: {type}\n    costUse: {{time: 10}}\n{more}"));
            using var play = new Playing(mods, arena);
            var events = arena.Campaign.Execute(new Attack(arena.Soldier.Id, held.Id, BattleAimKind.Use, Target: At(15, 10))).Events;
            Assert.Contains(events, static raised => raised is ItemScanned or MindProbed);
            play.Hear([.. events]);
            play.Finish();
            Assert.Same(play.Screen, play.Top);
        }
    }

    [Fact]
    public void ATurnThatOpensForAnotherSideLeavesTheCamera()
    {
        using var play = new Playing(mods, Armed());
        play.Screen.Map.Camera.CenterOnPosition(At(20, 20));
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile), new NextTurnScreenPushed(1, BattleFaction.Hostile));
        play.Key(' ');
        play.Tick(2);
        Assert.Same(play.Screen, play.Top);
        Assert.Equal(At(20, 20), play.Screen.Map.Camera.CenterPosition);
        Assert.Equal(CursorType.Normal, play.Screen.Map.CursorType);
    }

    [Fact]
    public void ABattleThatIsOpenedInAnotherSidesTurnSelectsNoUnit()
    {
        var arena = Armed();
        arena.Battle.SelectedUnitId = -1;
        arena.Battle.Side = BattleFaction.Hostile;
        var (play, sent) = (default(Playing), new List<ICampaignCommand>());
        using (play = new Playing(mods, arena, select: false, answer: command =>
        {
            sent.Add(command);
            return null;
        })) play.Tick();
        Assert.Empty(sent);
    }

    [Fact]
    public void WhatStopsAnAlienInTheTurnThatThisPlayerEndedIsNoWarning()
    {
        using var play = new Playing(mods, Armed());
        play.Context.Feed!.OnEvents(new SessionEvents(PlayerId.Local, null, [new BattleSideChanged(1, BattleFaction.Hostile),
            new UnitWalkEnded(play.Arena.Alien.Id, BattleWalkStop.NotEnoughEnergy, 1, 4, 2, At(15, 10)) { Result = "STR_NOT_ENOUGH_ENERGY" }]));
        play.Tick();
        play.Finish();
        Assert.Equal("", play.Warning);
    }

    [Fact]
    public void ATurnsScreenEndsADrag()
    {
        using var play = new Playing(mods, Armed(), UserOptions.Defaults.With("battleDragScrollButton", "3"));
        play.Down(100, 60, Right);
        Drag();
        play.Hear(new NextTurnScreenPushed(1, BattleFaction.Hostile));
        play.Key(' ');
        Assert.Same(play.Screen, play.Top);
        var before = play.Screen.Map.Camera.MapOffset;
        Drag();
        Assert.Equal(before, play.Screen.Map.Camera.MapOffset);

        void Drag()
        {
            play.Now += 200;
            var at = ScreenHarness.LayerPress(play.Context.Layer, 100, 60);
            play.Context.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, at.X, at.Y, 20, 0, InterfaceAction.ButtonMask(Right)));
        }
    }

    [Fact]
    public void AHitOfASkillThatIsChosenDuringAnAimKeepsTheAimsCursor()
    {
        var (arena, _) = BattleSkillTests.Open(BattleSkillTests.Aim + "  - type: SKILL_HIT\n    targetMode: 10\n    battleType: 1\n    costUse: {time: 7}\n", distance: 1);
        using var play = new Playing(mods, arena);
        play.Click(play.Screen.SkillsButton);
        play.Key("keyBattleActionItem1");
        play.Click(play.Screen.SkillsButton);
        play.Key("keyBattleActionItem2");
        // BattlescapeGame::setupCursor asks for the targeting first.
        Assert.Equal((BattleAimKind.Hit, CursorType.Aim), (play.Commands.Aiming!.Value.Kind, play.Screen.Map.CursorType));
    }

    [Fact]
    public void TheCursorIsAsLargeAsTheUnit()
    {
        using var play = new Playing(mods, Armed());
        var unit = play.Screen.Map.Model.Units[play.Selected];
        play.Hear(new BattleUnitsChanged(BattleFaction.Player, [unit with { Look = unit.Look! with { Size = 2 } }]));
        play.Finish();
        Assert.Equal((2, CursorType.Normal), (play.Screen.Map.CursorSize, play.Screen.Map.CursorType));
        // Only the cursor of a walk is.
        play.Pick("STR_SNAP_SHOT");
        Assert.Equal(1, play.Screen.Map.CursorSize);
    }

    [Fact]
    public void AnOutcomeThatARuleRaisesEndsTheBattle()
    {
        using var play = new Playing(mods, BattleAbortTests.Areas());
        var events = play.Arena.Campaign.Execute(new AbortMission(play.Arena.Soldier.Id)).Events;
        Assert.IsType<BattleOutcomePending>(Assert.Single(events));
        play.Hear([.. events]);
        play.Tick(2);
        Assert.IsType<BattleDebriefingScreen>(play.Top);
    }

    [Fact]
    public void AnAimWaitsWhileTheHostRunsAnothersEndOfTheTurn()
    {
        var arena = Armed();
        var scheduler = new ManualSessionScheduler();
        using var play = new Playing(mods, arena, existing: new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler });
        play.Pick("STR_SNAP_SHOT");
        // Not through the screen, as another client's would come.
        play.Handle.Submit(new EndTurn(arena.Soldier.Id));
        play.Tick();
        play.ClickTile(12, 10, Right);
        Assert.NotNull(play.Commands.Aiming);
        while (scheduler.RunNext()) { }
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(0, false)]
    public void PrimingHasAKeyForAGrenadeAlone(int battleType, bool keyed)
    {
        var (arena, item) = BattleThrowingTests.Load("fuseType: 4", more: rules => battleType == 4 ? rules
            : BattleTestSupport.Replaced(rules, "- type: GRENADE\n    battleType: 4\n", $"- type: GRENADE\n    battleType: {battleType}\n"));
        using var play = new Playing(mods, arena);
        foreach (var (key, line, fuse) in new[] { ("keyBattleActionItem1", "STR_PRIME_GRENADE", 4), ("keyBattleActionItem2", "STR_UNPRIME_GRENADE", -1) })
        {
            play.Click(play.Screen.RightHand.Picture);
            play.Key(key);
            Assert.Equal(keyed, play.Top is not ActionMenuState);
            if (!keyed) play.Click(Assert.Single(((ActionMenuState)play.Top!).Items, item => item.Description.Content == line));
            play.Finish();
            Assert.Equal((play.Screen, fuse), (play.Top, item.FuseTimer));
        }
    }

    [Theory]
    [InlineData("keyBattleActionItem3", BattleAimKind.MindControl)]
    [InlineData("keyBattleActionItem2", BattleAimKind.Panic)]
    public void ThePsiLinesHaveTheirKeys(string key, BattleAimKind kind)
    {
        var (arena, _) = BattleModelItemUseTests.Holding(BattleModelItemUseTests.Amp);
        using var play = new Playing(mods, arena);
        play.Click(play.Screen.RightHand.Picture);
        play.Key(key);
        Assert.Equal((kind, CursorType.Psi), (play.Commands.Aiming!.Value.Kind, play.Screen.Map.CursorType));
    }

    [Fact]
    public void ASixthSkillHasNoLineAndACancelKeyThatIsALinesDoesNotClose()
    {
        var (arena, _) = BattleModelItemUseTests.WithSkill(string.Concat(Enumerable.Range(1, 6).Select(static index => $"  - type: SKILL_{index}\n    costUse: {{time: {index}}}\n")));
        using (var play = new Playing(mods, arena))
        {
            play.Click(play.Screen.SkillsButton);
            Assert.Equal(["SKILL_1", "SKILL_2", "SKILL_3", "SKILL_4", "SKILL_5"], ((ActionMenuState)play.Top!).Items.Select(static item => item.Description.Content));
        }
        // SDL's 52 is the key 4, which is a hit's; the rifle has none.
        using var other = new Playing(mods, Armed(), UserOptions.Defaults.With("keyCancel", "52"));
        other.Click(other.Screen.RightHand.Picture);
        other.Key('4');
        Assert.IsType<ActionMenuState>(other.Top);
    }

    [Fact]
    public void AnotherLanguageReachesTheTextsOfAnOpenBattle()
    {
        using var play = new Playing(mods, Armed());
        var layer = play.Context.Layer;
        var language = typeof(Text).GetField("_language", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Assert.Same(layer.Language, language.GetValue(play.Screen.Tooltip));
        play.Click(play.Screen.RightHand.Picture);
        layer.Language = RuntimeLanguage.Load("en-US", 0, "en-US", static _ => [], static _ => true, new Dictionary<string, IReadOnlyDictionary<string, string>>());
        play.Key("keyCancel");
        Assert.Same(layer.Language, language.GetValue(play.Screen.Tooltip));
    }

    [Fact]
    public void TheBurstsAndTheKneelsReserveHaveTheirWarnings()
    {
        using (var play = new Playing(mods, Armed()))
        {
            // One short of a step of 4 beside the burst's 40.
            play.Click(play.Screen.ReserveAutoButton);
            play.Arena.Soldier.TimeUnits = 43;
            play.ClickTile(13, 10);
            play.Finish();
            Assert.Equal((At(10, 10), "STR_TIME_UNITS_RESERVED_FOR_AUTO_SHOT"), (play.Arena.Soldier.Position, play.Warning));
        }
        // A weapon without a shot leaves the kneel's 4 alone.
        var (arena, _) = BattleThrowingTests.Load();
        using var other = new Playing(mods, arena);
        other.Click(other.Screen.ReserveAimedButton);
        other.Click(other.Screen.ReserveKneelButton);
        arena.Soldier.TimeUnits = 7;
        other.ClickTile(13, 10);
        other.Finish();
        Assert.Equal((At(10, 10), "STR_TIME_UNITS_RESERVED_FOR_KNEELING"), (arena.Soldier.Position, other.Warning));
    }

    [Fact]
    public void ALaunchThatCannotBePaidSaysSoInsteadOfAiming()
    {
        var (arena, _, _) = BattleLaunchTests.Load();
        arena.Soldier.TimeUnits = 1;
        using var play = new Playing(mods, arena);
        play.Pick("STR_LAUNCH_MISSILE");
        Assert.Equal((play.Screen, CursorType.Normal, "STR_NOT_ENOUGH_TIME_UNITS"), (play.Top, play.Screen.Map.CursorType, play.Warning));
    }
}
