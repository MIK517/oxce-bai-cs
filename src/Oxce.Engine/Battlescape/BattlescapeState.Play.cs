using Oxce.Engine.Geoscape;
using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>What the player does: the clicks on the map, the panel's buttons and the keys, each a command of <see cref="BattleViewModel"/> or a change of what the screen shows.</summary>
public sealed partial class BattlescapeState
{
    /// <summary>What needs something that the battle has not.</summary>
    public const string OptionsCode = "battle.options-unsupported (a developer command, which has no menus)";
    public const string AbortUnavailableCode = "battle.abort-unavailable (the abort window opens on X-COM's turn with no outcome recorded)";

    /// <summary>What a key or a link asks for that another branch of Phase 8 brings; the notes are <see cref="InventoryState.NotesCode"/>.</summary>
    public const string MusicTrackCode = "battle.music-track-unsupported (Phase 8 branch 5, SelectMusicTrackState)";
    public const string VoxelViewCode = "battle.voxel-view-unsupported (Phase 8 branch 11, saveVoxelView)";
    public const string DebugModeCode = "battle.debug-mode-unsupported (Phase 8 branch 11, the debug mode of ExtendedBattlescapeLinksState)";

    private const byte MiddleMouseButton = 2;

    // SDL 1.2's numbers of the thumb buttons, which the application gives the actions.
    private const byte FirstThumbButton = 6, SecondThumbButton = 7;

    private readonly BattleUiContext? _battle;
    private readonly MapDragScroll? _drag;
    /// <summary>The keys of the surfaces (<c>onKeyboardPress</c>), in the reference's order; a press says whether it keeps the key from the surfaces below (<c>SDL_NOEVENT</c>).</summary>
    private readonly List<(string Option, InteractiveSurface Surface, Func<bool> Press)> _keys = [];

    /// <summary>The battlescape that the player plays the battle on.</summary>
    internal BattlescapeState(BattleUiContext battle)
        : this(battle.Layer, ContentOf(battle).Sprites, ContentOf(battle).Scripts, ModelOf(battle), battle.Queries, ContentOf(battle).Tftd)
    {
        _battle = battle;
        _drag = new MapDragScroll(Map, SetupCursor);
        HookMap(_drag);
        HookButtons();
        if (Map.Vision != Model.Vision) _unkept = Map.Vision;
        Map.VisionChosen = ChooseVision;
        Map.MessageBackground = () => battle.HiddenMovementBackground;
        Commands.WeaponChosen = item => battle.HitLog.ChooseWeapon(Model.Items.GetValueOrDefault(item) is { } weapon ? Tr(weapon.ItemType).Text : "");
    }

    private static BattleScreenContent ContentOf(BattleUiContext battle) => battle.Content ?? throw new InvalidOperationException("The battlescape needs the content it is drawn with.");

    private static BattlePresentationModel ModelOf(BattleUiContext battle)
    {
        // What the feed heard before this screen existed is in what the host answers now.
        (battle.Feed ?? throw new InvalidOperationException("The battlescape follows the session's events.")).Take();
        battle.Model.Refresh();
        battle.AutoCombat.Compare();
        return BattlePresentationModel.From(battle.Queries) ?? throw new InvalidOperationException("The battlescape opens on a battle that the host answers for.");
    }

    private BattleUiContext Battle => _battle ?? throw new InvalidOperationException("Only the battlescape of a session is played on.");

    private BattleViewModel Commands => Battle.Model;

    private bool IsTop => ReferenceEquals(Context.Screens?.Top, this);

    /// <summary>BattlescapeState::playableUnitSelected.</summary>
    private bool UnitPlayable => PlayableUnit is not null && AllowsButtons;

    /// <summary>Game::isCtrlPressed and the others with <c>considerTouchButtons</c>.</summary>
    private bool Held(InputKeyModifiers key) => ((Context.Modifiers | TouchModifiers) & key) != 0;

    /// <summary>The buttons whose last press did something to what others or the AI play (<see cref="InterfaceAction.ButtonMask"/>): their release is no click on the map, whose order the battle may take by then.</summary>
    private uint _spentPresses;

    private void HookMap(MapDragScroll drag)
    {
        Map.OnMouseOver(drag.Over);
        Map.OnMousePress(action =>
        {
            _spentPresses &= ~InterfaceAction.ButtonMask(action.Button);
            if (!Map.MouseOverIcons) drag.Press(action);
        });
        Map.OnMouseClick(action =>
        {
            var spent = (_spentPresses & InterfaceAction.ButtonMask(action.Button)) != 0;
            if (!drag.Click(action) && !spent) MapClick(action.Button);
        }, 0);
        Map.OnMouseIn(_ => drag.In());
    }

    /// <summary>The keys that ready an item, given to the statistics' button after its others, so that they win a key they share with one of them.</summary>
    private static readonly (string Option, BattleReadyItem Item)[] ReadyKeys =
    [
        ("keyReadyLightGrenade", BattleReadyItem.LightGrenade), ("keyReadyHeavyGrenade", BattleReadyItem.HeavyGrenade), ("keyReadyProximityGrenade", BattleReadyItem.ProximityGrenade),
        ("keyReadySmokeGrenade", BattleReadyItem.SmokeGrenade), ("keyReadyStunGrenade", BattleReadyItem.StunGrenade), ("keyReadyFlare", BattleReadyItem.Flare),
        ("keyReadyScanner", BattleReadyItem.Scanner), ("keyReadyMedikit", BattleReadyItem.Medikit),
    ];

    private void HookButtons()
    {
        On(UnitUpButton, () => MoveUpDown(up: true), "keyBattleUnitUp");
        On(UnitDownButton, () => MoveUpDown(up: false), "keyBattleUnitDown");
        On(MapUpButton, () => ChangeLevel(up: true), "keyBattleLevelUp");
        On(MapDownButton, () => ChangeLevel(up: false), "keyBattleLevelDown");
        On(MinimapButton, () =>
        {
            if (!AllowsButtons) return;
            Battle.Screens.OpenInfoScreen();
            Battle.Screens.Push(new MiniMapState(Battle, Map.Camera, Model, () => Held(InputKeyModifiers.Alt)));
        }, "keyBattleMap");
        On(KneelButton, () =>
        {
            if (UnitPlayable) Act(static commands => commands.Kneel());
        }, "keyBattleKneel");
        On(InventoryButton, OpenInventory, "keyBattleInventory");
        On(CenterButton, () =>
        {
            if (UnitPlayable) Center();
        }, "keyBattleCenterUnit");
        On(NextUnitButton, SelectNextOrTouched, "keyBattleNextUnit");
        On(NextUnitButton, () => SelectNext(backwards: true), "keyBattlePrevUnit", InteractiveSurface.RightButton);
        // btnNextStopClick, btnReselectSoldierClick and btnPrevStopClick, whose places oxceSwapDontReselectActions changes.
        NextStopButton.OnMouseClick(_ => Skip(byDistance: Context.Ui.SwapSkipActions));
        NextStopButton.OnMouseClick(_ => Skip(byDistance: !Context.Ui.SwapSkipActions), MiddleMouseButton);
        NextStopButton.OnMouseClick(_ => Reselect(), InteractiveSurface.RightButton);
        OnKey("keyBattleDeselectUnit", NextStopButton, () => Skip(byDistance: Context.Ui.SwapSkipActions));
        // btnShowLayersClick and, for the key, btnShowLayersClickOrig: neither asks allowButtons.
        On(LayersButton, () =>
        {
            if (Context.Ui.ExtendedLinks) Push(new ExtendedBattlescapeLinksState(Context, Links(), Model.Depth));
            else ToggleLayers();
        }, null);
        OnKey("keyBattleShowLayers", LayersButton, ToggleLayers);
        OnKey("keyGeoUfopedia", LayersButton, () =>
        {
            if (AllowsButtons) WarnRaw(BattleViewModel.UfopaediaCode);
        });
        On(OptionsButton, () => OpenMenu(CampaignMenu.Pause), null);
        On(EndTurnButton, EndTurn, "keyBattleEndTurn");
        On(AbortButton, Abort, "keyBattleAbort");
        On(StatsButton, () =>
        {
            if (!ReleasedOnBorder()) ShowStats();
        }, null);
        OnKey("keyBattleStats", StatsButton, ShowStats);
        OnKey("keyBattleReload", StatsButton, () =>
        {
            if (UnitPlayable) Act(static commands => commands.Reload());
        });
        OnKey("keySelectMusicTrack", StatsButton, SelectMusicTrack);
        OnKey("keyBattlePersonalLighting", StatsButton, TogglePersonalLighting);
        OnKey("keyNightVisionToggle", StatsButton, ToggleNightVision);
        StatsButton.OnMouseClick(_ =>
        {
            if (UnitPlayable) Act(static commands => commands.ToggleNames());
        }, InteractiveSurface.RightButton);
        foreach (var (key, item) in ReadyKeys)
            OnKey(key, StatsButton, () =>
            {
                if (UnitPlayable) Act(commands => commands.Ready(item));
            });
        OnKey("keyClearLeftHand", StatsButton, () =>
        {
            if (UnitPlayable) Act(static commands => commands.ClearLeftHand());
        });
        Reserve(ReserveNoneButton, BattleReserveKind.None, "keyBattleReserveNone");
        Reserve(ReserveSnapButton, BattleReserveKind.SnapShot, "keyBattleReserveSnap");
        Reserve(ReserveAimedButton, BattleReserveKind.AimedShot, "keyBattleReserveAimed");
        Reserve(ReserveAutoButton, BattleReserveKind.AutoShot, "keyBattleReserveAuto");
        On(ReserveKneelButton, () => Pressed(ReserveKneelButton, static commands => commands.ToggleKneelReserve()), "keyBattleReserveKneel");
        On(ZeroTimeUnitsButton, () => Pressed(ZeroTimeUnitsButton, static commands => commands.ClearTimeUnits()), "keyBattleZeroTUs", InteractiveSurface.RightButton);
        Hand(LeftHand, "keyBattleUseLeftHand", right: false);
        Hand(RightHand, "keyBattleUseRightHand", right: true);
        OverMap(LaunchButton, () =>
        {
            if (AllowsButtons && Commands.Waypoints.Count != 0) Act(static commands => commands.Launch());
        });
        OverMap(PsiButton, () =>
        {
            if (AllowsButtons) Act(static commands => commands.PsiButton());
        });
        OverMap(SpecialButton, () => UseSpecial(TouchedButton(InteractiveSurface.LeftButton) == MiddleMouseButton));
        OverMap(SpecialButton, () => UseSpecial(middle: true), MiddleMouseButton);
        OverMap(SkillsButton, UseSkills);
        HookTouchButtons();
        HookVisibleUnits(Bind);
        // Both consume their key, but for the special weapon's when it ends an aim (btnSpecialClick, btnSkillsClick).
        Bind("keyBattleUseSpecial", SpecialButton, () =>
        {
            var aimed = UnitPlayable && Commands.Aiming is not null;
            UseSpecial(TouchedButton(InteractiveSurface.LeftButton) == MiddleMouseButton);
            return !aimed;
        });
        Bind("keyBattleUseSpecial", SkillsButton, () =>
        {
            UseSkills();
            return true;
        });

        void ShowStats()
        {
            if (!UnitPlayable || Commands.SelectedUnitId is not { } unit || Battle.Queries.QueryUnitStats(unit) is not { } stats) return;
            RemovePreview();
            Commands.CancelAim();
            SetupCursor();
            Battle.Screens.OpenInfoScreen();
            Battle.Screens.Push(new UnitInfoState(Battle, stats, backwards =>
            {
                // What the host tells of it waits until this screen is on top again, as over the inventory.
                if (!Commands.Next(backwards, includeStopped: true)) return null;
                FollowScreenAbove();
                return Commands.SelectedUnitId;
            }, overInventory: false));
        }

        void UseSkills()
        {
            if (UnitPlayable && Commands.OpenSkills()) OpenActionMenu();
        }

        // The buttons beside the panel lie on the map, which must not get their clicks too.
        void OverMap(BattlescapeButton button, Action press, byte mouse = InteractiveSurface.LeftButton)
        {
            button.OnMouseClick(action =>
            {
                press();
                action.Consume();
            }, mouse);
        }

        void On(InteractiveSurface surface, Action press, string? key, byte button = InteractiveSurface.LeftButton)
        {
            surface.OnMouseClick(_ => press(), button);
            if (key is not null) OnKey(key, surface, press);
        }

        void Bind(string option, InteractiveSurface surface, Func<bool> press) => _keys.Add((option, surface, press));

        void OnKey(string option, InteractiveSurface surface, Action press) => Bind(option, surface, () =>
        {
            press();
            return false;
        });

        void Reserve(BattlescapeButton button, BattleReserveKind kind, string key) => On(button, () => Pressed(button, commands => commands.Reserve(kind)), key);

        void Hand(HandPanel hand, string key, bool right)
        {
            On(hand.Picture, () => UseHand(right, TouchedButton(InteractiveSurface.LeftButton)), key);
            foreach (var button in new[] { MiddleMouseButton, InteractiveSurface.RightButton }) hand.Picture.OnMouseClick(_ => UseHand(right, button), button);
        }
    }

    /// <summary>SDL's codes of Ctrl, Shift, Alt and the system's key, left and right.</summary>
    private const uint FirstModifierKey = 0x400000E0, LastModifierKey = 0x400000E7;

    /// <summary>BattlescapeState::handle.</summary>
    public override void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (_battle is null)
        {
            base.Handle(action);
            return;
        }
        var pressed = action.Kind is InterfaceActionKind.MouseButtonDown or InterfaceActionKind.KeyDown;
        // The menus' keys work at any time, as the options' button.
        if (action.Kind == InterfaceActionKind.KeyDown && GeoscapeClient.MenuFor(Context, unchecked((uint)action.Key), action.Modifiers, "keyBattleOptions") is { } menu)
        {
            OpenMenu(menu);
            return;
        }
        if (pressed && IsPlaying)
        {
            // A keyboard sends Ctrl, Alt and Shift as presses of their own.
            if (action.Kind == InterfaceActionKind.KeyDown && unchecked((uint)action.Key) is >= FirstModifierKey and <= LastModifierKey) return;
            // A notch of the wheel is no press either: it changes the level where the cursor stays, and is nothing where an action of the player's hides it.
            if (action is { Kind: InterfaceActionKind.MouseButtonDown, Button: Text.WheelUp or Text.WheelDown })
            {
                if (!OthersPlay && !PlaysAuto) return;
                base.Handle(action);
                _drag?.Handled();
                return;
            }
            if (PlaysAuto && PressWhileAiPlays(action)) return;
            // The mouse's cursor, and with it these keys, stays in another side's turn and while the AI plays; the night vision's key is only held.
            if (action.Kind == InterfaceActionKind.KeyDown)
            {
                var viewed = (OthersPlay || PlaysAuto) && PressViewKey(action);
                if (!PlaysOwn && (PressAutoCombatKey(action) | PressVoxelViewKey(action)) || viewed || Context.Keys.Is(action, "keyNightVisionHold")) return;
            }
            if (action is { Kind: InterfaceActionKind.MouseButtonDown, Button: InteractiveSurface.RightButton } && _walk is not null)
            {
                CancelWalk();
                return;
            }
            // While an action of the player's own is shown the right button brings a projectile in the air to its end (ProjectileFlyBState::cancel), and no other press does anything.
            if (PlaysOwn)
            {
                if (action is { Kind: InterfaceActionKind.MouseButtonDown, Button: InteractiveSurface.RightButton }) _animator.Cancel();
                return;
            }
            PressWhileOthersPlay(action);
            return;
        }
        // The host may think between two things that it shows.
        if (_outcome is null && OthersPlay && action is { Kind: InterfaceActionKind.MouseButtonDown, Button: InteractiveSurface.LeftButton } && Context.Ui.OthersPlayPress == OthersPlayPress.SpeedUp)
            SpeedOthersUp();
        if (pressed && _outcome is not null) _finishRefused = false;
        base.Handle(action);
        _drag?.Handled();
        if (!pressed || !IsTop) return;
        if (action.Kind == InterfaceActionKind.KeyDown)
        {
            if (!HandleKey(action) && IsTop) PressAutoCombatKey(action);
            PressVoxelViewKey(action);
        }
        else if (Context.Ui.ThumbButtons && action.Button is FirstThumbButton or SecondThumbButton) SelectNext(backwards: action.Button == SecondThumbButton);
    }

    /// <summary><c>keyBattleVoxelView</c>, which the reference takes whenever the mouse's cursor is there, whatever else the key does. A window that the same key has opened would hide the warning, so nothing is said under one.</summary>
    private bool PressVoxelViewKey(InterfaceAction action)
    {
        if (!IsTop || !Context.Keys.Is(action, "keyBattleVoxelView")) return false;
        WarnRaw(VoxelViewCode);
        return true;
    }

    /// <returns>Whether a surface kept the key from the rest.</returns>
    private bool HandleKey(InterfaceAction action)
    {
        const InputKeyModifiers blocking = InputKeyModifiers.Control | InputKeyModifiers.Alt | InputKeyModifiers.Shift;
        if ((action.Modifiers & blocking) == 0)
        {
            // The bindings are read at each press, so that new options count at once. A hidden widget has no keys, and neither has a screen under another. As in State::handle the surface that
            // was added last is the first to get the key, and a surface has one handler for a key, the last that it was given.
            for (var index = Surfaces.Count - 1; index >= 0; index--)
            {
                if (Surfaces[index] is not InteractiveSurface { Visible: true } surface) continue;
                var bound = _keys.FindLastIndex(key => key.Surface == surface && Context.Keys.Is(action, key.Option));
                if (bound >= 0 && (_keys[bound].Press() || !IsTop)) return true;
            }
            return false;
        }
        if ((action.Modifiers & InputKeyModifiers.Shift) != 0)
        {
            // Selects without centring.
            if (Context.Keys.Is(action, "keyBattleNextUnit")) SelectNextOrTouched();
            else if (Context.Keys.Is(action, "keyBattlePrevUnit")) SelectNext(backwards: true);
        }
        if ((action.Modifiers & InputKeyModifiers.Control) == 0)
        {
            if (action.Key == 'c' && (action.Modifiers & InputKeyModifiers.Alt) != 0 && !IsBusy) Act(commands => commands.MarkUnit(Map.SelectorPosition));
            return false;
        }
        if (PressViewKey(action)) return false;
        if (action.Key == TextEdit.KeyDelete)
        {
            if ((action.Modifiers & InputKeyModifiers.Shift) == 0) return false;
            if (PlaysAuto)
            {
                _clearsIn = Model.Turn;
                ShowAsked();
            }
            else if (AllowsButtons) Act(static commands => commands.ClearAllTimeUnits());
        }
        else if (action.Key == 'b') ShowFromHost(() => ShowBriefing(ofCraft: true));
        else if (action.Key == 'f') ShowFatalWounds();
        else if (action.Key == 'h')
        {
            if (!OthersPlay) ShowHitLog(diary: (action.Modifiers & InputKeyModifiers.Alt) != 0);
        }
        else if (action.Key == 'e') ShowFromHost(() => ShowExperience(list: (action.Modifiers & InputKeyModifiers.Alt) != 0, overview: (action.Modifiers & InputKeyModifiers.Shift) != 0));
        else if (action.Key == 'm') ShowFromHost(ShowMeleePreview);
        return false;
    }

    /// <summary>BattlescapeState::mapClick, once the click is no end of a drag.</summary>
    private void MapClick(byte button)
    {
        var right = button == InteractiveSurface.RightButton;
        if (right && !IsBusy && (CancelPreview() || Commands.CancelLast()))
        {
            SetupCursor();
            return;
        }
        if (Map.MouseOverIcons || Map.CursorType == CursorType.None || IsBusy) return;
        var at = Map.SelectorPosition;
        if (at.X < 0 || at.Y < 0 || at.X >= Model.Width || at.Y >= Model.Length) return;
        button = TouchedButton(button);
        if (button == InteractiveSurface.RightButton)
        {
            var turret = Context.Ui.Strafe && Held(InputKeyModifiers.Control);
            if (UnitPlayable) Act(commands => commands.Turn(at.X, at.Y, turret));
        }
        else if (button == InteractiveSurface.LeftButton) PrimaryAction(at);
        else if (button == MiddleMouseButton)
        {
            if (!CancelPreview()) Commands.CancelLast();
            SetupCursor();
            if (Model.Tile(at)?.UnitId is not { } unit || Battle.Queries.QueryAlienInventory(unit) is not { } view) return;
            Battle.Screens.OpenInfoScreen();
            Battle.Screens.Push(new AlienInventoryState(Battle, Model, view));
        }
    }

    /// <summary>BattlescapeGame::primaryAction: the aimed action's click, the selection of a unit, or a walk.</summary>
    private void PrimaryAction(BattlePosition at)
    {
        var (ctrl, alt, shift) = (Held(InputKeyModifiers.Control), Held(InputKeyModifiers.Alt), Held(InputKeyModifiers.Shift));
        Map.ResetObstacles();
        if (Commands.CursorAim is { } aim)
        {
            // An attack that is refused has raised no event with what stands in its way.
            if (!Act(commands => commands.Target(at.X, at.Y, ctrl, alt, shift, Context.Ui.ConfirmFire)) && aim.Kind is not BattleAimKind.Hit
                && Battle.Queries.QueryAim(aim.UnitId, aim.ItemId, aim.Kind, at, ctrl, aim.Skill) is { } stopped) ShowObstacles(stopped.Obstacles);
            return;
        }
        if (Model.Tile(at)?.UnitId is { } id && Model.Units.TryGetValue(id, out var unit))
        {
            if (id != Model.Screen.SelectedUnitId)
            {
                if (unit.Faction != Model.Side) return;
                RemovePreview();
                if (Act(commands => commands.Select(id))) Battle.Respond(id, BattleUnitResponse.SelectUnit);
                return;
            }
            Battle.Respond(id, BattleUnitResponse.Annoyed);
        }
        if (UnitPlayable) WalkTo(at, ctrl, alt, shift);
    }

    /// <summary>Sends what a click or key asks for at the level the map shows, and shows what came of it.</summary>
    /// <returns>Whether the host did it.</returns>
    private bool Act(Func<BattleViewModel, bool> command)
    {
        Commands.ViewLevel = Map.Camera.ViewLevel;
        var done = command(Commands);
        // The panel shows a refused button as it was before the press.
        _shown = null;
        ShowRefusal();
        Follow();
        return done;
    }

    /// <summary>The reference's own result, or what the port cannot do yet. Any other refusal is one of which the reference says nothing.</summary>
    private void ShowRefusal() => ShowRefusal(Commands.Message, Commands.MessageKey);

    private void ShowRefusal(string code, string textKey)
    {
        if (textKey.Length != 0) Warn(textKey);
        else if (code.Contains("unsupported", StringComparison.Ordinal) || code.Contains("unavailable", StringComparison.Ordinal)) WarnRaw(code);
    }

    private void MoveUpDown(bool up)
    {
        if (!UnitPlayable) return;
        // cancelAllActions once validateUpDown passed, also when the walk itself then cannot be paid.
        if (Commands.CanMoveUpDown(up)) RemovePreview();
        Act(commands => commands.MoveUpDown(up));
    }

    private void ChangeLevel(bool up)
    {
        if (Model.Side != Model.Viewer.Faction) return;
        if (up) Map.Camera.Up();
        else Map.Camera.Down();
    }

    private void ToggleLayers() => LayerNumber.SetValue(unchecked((uint)Map.Camera.ToggleShowAllLayers()));

    /// <summary>selectNextPlayerUnit and selectPreviousPlayerUnit: with Shift the camera stays.</summary>
    private void SelectNext(bool backwards)
    {
        if (AllowsButtons) SelectAndCenter(commands => commands.Next(backwards));
    }

    /// <summary>btnNextSoldierClick by the left button or a key, which goes back while the right button is touched.</summary>
    private void SelectNextOrTouched() => SelectNext(backwards: TouchedButton(InteractiveSurface.LeftButton) == InteractiveSurface.RightButton);

    private void Skip(bool byDistance)
    {
        if (AllowsButtons) SelectAndCenter(commands => commands.Skip(byDistance));
    }

    private void Reselect()
    {
        // btnNextStopRClick does nothing without a unit to go back to. (The click reaches the map below, too, which ends what a right click there does.)
        if (AllowsButtons && Commands.CanReselect) SelectAndCenter(static commands => commands.ReselectSkipped());
    }

    private void SelectAndCenter(Func<BattleViewModel, bool> command)
    {
        RemovePreview();
        if (Act(command) && !Held(InputKeyModifiers.Shift)) Center();
    }

    /// <summary>The selected unit in the middle of the map, and the selector on the tile that is under the pointer then.</summary>
    private void Center()
    {
        if (PlayableUnit?.Position is { } position) CenterOn(position);
    }

    private void CenterOn(BattlePosition position)
    {
        Map.Camera.CenterOnPosition(position);
        Map.RefreshSelectorPosition();
    }

    /// <summary>The open inventory or unit's page went to another unit, by selectNextPlayerUnit and selectPreviousPlayerUnit as the panel's buttons do.</summary>
    internal void FollowScreenAbove()
    {
        ShowSelection();
        if (!Held(InputKeyModifiers.Shift)) Center();
    }

    private void OpenInventory()
    {
        // hasInventory, which the host answers with the other things the unit may do.
        if (!UnitPlayable || Commands.SelectedUnitId is not { } unit || Battle.Queries.QueryLegalActions(unit)?.Actions.Contains(BattleActionKind.OpenInventory) != true) return;
        RemovePreview();
        Commands.CancelAim();
        SetupCursor();
        Battle.Screens.OpenInfoScreen();
        Battle.Screens.Push(new InventoryState(Battle, this));
    }

    /// <summary>A button that is shown pressed by its key too (<c>mousePress</c> of the sender).</summary>
    private void Pressed(BattlescapeButton button, Func<BattleViewModel, bool> command)
    {
        if (!AllowsButtons) return;
        button.MousePress(InterfaceAction.MouseButton(true, InteractiveSurface.LeftButton, 0, 0));
        Act(command);
    }

    private void UseHand(bool right, byte button)
    {
        // cancelCurrentAction ends the preview first, and an aim only without one.
        if (!UnitPlayable || CancelPreview() && Commands.Aiming is not null) return;
        var ctrl = Held(InputKeyModifiers.Control);
        Act(commands => commands.OpenMenu(right, button, ctrl));
        OpenActionMenu();
    }

    private void UseSpecial(bool middle)
    {
        if (!UnitPlayable || CancelPreview() && Commands.Aiming is not null) return;
        Act(commands => commands.OpenSpecialMenu(middle));
        OpenActionMenu();
    }

    /// <summary>A left release at the map's edge that scrolls while the button is held: no click on what is there.</summary>
    private bool ReleasedOnBorder()
    {
        if (Context.Ui.BattleEdgeScroll != (int)BattleEdgeScroll.Trigger) return false;
        var (x, y) = CursorPosition();
        return x is > 0 and < Camera.ScrollBorder || x > Map.Width - Camera.ScrollBorder || y is > 0 and < Camera.ScrollBorder || y > Map.Height - Camera.ScrollBorder;
    }

    /// <summary>handleItemClick's and btnSkillsClick's popup, for the menu that the last button opened.</summary>
    private void OpenActionMenu()
    {
        if (!IsTop) return;
        if (Commands.Menu is { } menu)
        {
            var thrownPrimed = Model.Items.GetValueOrDefault(menu.ItemId) is { } item && ContentOf(Battle).Look.IsThrownPrimed(item.ItemType);
            Show(ActionMenuState.LinesOf(this, menu, thrownPrimed), (state, line) => Choose(state, menu, menu.Items[line]), Commands.CancelAim);
            if (menu.IsFirearm) Battle.Respond(menu.UnitId, BattleUnitResponse.SelectWeapon);
        }
        else if (Commands.SkillMenu is { } skills)
        {
            Show(ActionMenuState.LinesOf(this, skills), (state, line) =>
            {
                state.Close();
                RemovePreview();
                Act(commands => commands.ChooseSkill(skills.Items[line].SkillId));
            }, Commands.CloseSkillMenu);
        }

        void Show(IReadOnlyList<BattleMenuLine> lines, Action<ActionMenuState, int> chosen, Action dismissed) =>
            Context.Screens!.Push(new ActionMenuState(Context, lines, Icons.X, Icons.Y + 16, Model.Depth, chosen, () =>
            {
                dismissed();
                SetupCursor();
            }));
    }

    /// <summary>ActionMenuState::handleAction.</summary>
    private void Choose(ActionMenuState state, BattleAimMenuView menu, BattleAimMenuItem item)
    {
        var kind = item.Kind;
        if (!item.Usable)
        {
            state.Close();
            Commands.CancelAim();
            SetupCursor();
            if (item.Reason.Length != 0) Warn(item.Reason);
            return;
        }
        if (kind == BattleAimKind.Prime && menu.FuseSettable)
        {
            Context.Screens!.Push(new PrimeGrenadeState(Context, Model.Depth, turns =>
            {
                Commands.PrimeTurns = turns;
                Send();
            }, () => Commands.PrimeTurns = -1));
            return;
        }
        Send();

        void Send()
        {
            state.Close();
            var alt = Held(InputKeyModifiers.Alt);
            Act(commands => commands.Choose(kind, alt));
        }
    }

    /// <summary>btnHelpClick and the keys of the saves, also while the battle is busy.</summary>
    private void OpenMenu(CampaignMenu menu)
    {
        if (Battle.Menu is not { } open)
        {
            WarnRaw(OptionsCode);
            return;
        }
        ShowGameCursor(true);
        open(menu, new BattleMenuState(Model.Depth, Model.Side == BattleFaction.Player, IsBusy));
    }

    /// <summary>btnEndTurnClick and requestEndTurn.</summary>
    private void EndTurn()
    {
        if (!AllowsButtons) return;
        ShowTouchButtons(TouchButtonsChange.Hide);
        Tooltip.SetText("");
        SendEndTurn();
    }

    private void SendEndTurn()
    {
        Map.Camera.StopKeyScrolling();
        RemovePreview();
        Commands.BeginEndTurn();
        SetupCursor();
        Follow();
    }

    private void Abort()
    {
        if (!AllowsButtons) return;
        // The reference asks for no unit; the command names one of this player's.
        var unit = Commands.SelectedUnitId ?? Commands.SlotUnit();
        if (Battle.Queries.QueryAbort() is not { } view || unit < 0)
        {
            WarnRaw(AbortUnavailableCode);
            return;
        }
        Context.Screens!.Push(new AbortMissionState(Context, view, Battle.Commands, unit, outcome => _outcome = outcome, Model.Depth, refused: code => WarnRaw(code)));
    }
}
