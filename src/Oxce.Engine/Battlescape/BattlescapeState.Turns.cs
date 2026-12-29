using Oxce.Core.Diagnostics;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// What the battle does: the events of the session, which <see cref="BattleAnimator"/> plays or the model takes one beat a step of the application, the windows they open (the turns' screens, the infoboxes, a medikit's), and the
/// battle's end. The rules have finished a command before the first of its events is shown (ADR 0037).
/// </summary>
public sealed partial class BattlescapeState
{
    /// <summary>The diagnostic code of a model that was not as the host's view (<see cref="CompareModel"/>).</summary>
    public const string ModelDiffersCode = "OXCE-UI-0002";

    /// <summary>An event to show. <paramref name="Ends"/>: it may ask whether to end the mission, as one of this player's commands or of the run that opens this player's turn does.
    /// <paramref name="Ordered"/>: it is of an order of this player to a unit, and not of the turns that follow when the player ends one.
    /// <paramref name="Used"/>: it is of a use in the medikit's or the inventory's screen, which has played its sound and shown its message. <paramref name="Auto"/>: it is of a step of the AI that plays this player's units.</summary>
    private readonly record struct Heard(ICampaignEvent Event, bool Own, bool Ordered, bool Ends, bool Used, bool Auto);

    private readonly Queue<Heard> _events = new();
    private BattleOutcomePending? _outcome;
    private bool _finishRefused, _autosaveAsked, _opensTurn, _endTurnConfirmed;
    private EndMissionConfirmationAsked? _endConfirmation;
    private MedikitState? _medikit;
    private long _refreshed = -1;

    /// <summary>The player's turn has opened, and the model has not been compared with the view since.</summary>
    private bool _comparesModel;

    /// <summary>The unit that the AI is at has come into sight, for which the camera waits until what plays is over.</summary>
    private bool _aiUnitCame;

    /// <summary>Whether events of the last commands are still to be shown.</summary>
    public bool IsPlaying => IsBehind || _rest is not null;

    /// <summary>Whether the rules are further than what is shown.</summary>
    private bool IsBehind => _events.Count != 0 || _animator.IsPlaying;

    /// <summary>The event that is played.</summary>
    private Heard _played;

    /// <summary>BattlescapeGame::isBusy, with what the host still thinks through and the battle's end.</summary>
    private bool IsBusy => _battle is not null && (_battle.Model.RunOpen || IsPlaying || _outcome is not null) || _queries.Busy;

    /// <summary>The first turn, a turn that opens, and what closed over the battlescape.</summary>
    private void Revealed()
    {
        // MedikitState: a use that could not be paid closed it, and the battlescape says why.
        if (_medikit is { IsClosed: true } closed)
        {
            _medikit = null;
            if (closed.ClosedWith is { } refused) ShowRefusal(refused.Code, refused.TextKey ?? "");
        }
        OpenTurn();
        if (_endTurnConfirmed)
        {
            _endTurnConfirmed = false;
            SendEndTurn();
            return;
        }
        SetupCursor();
    }

    /// <summary>NextTurnState::close (btnCenterClick), and the first opening; after the command that the host runs for another player, if it does.</summary>
    private void OpenTurn()
    {
        if (!_opensTurn || !IsTop || _queries.Busy) return;
        _opensTurn = false;
        Commands.Refresh();
        if (Model.Side != Model.Viewer.Faction) return;
        ShowTouchButtons(TouchButtonsChange.Restore);
        if (Commands.SelectedUnitId is null && Commands.Selection?.SelectableUnitIds is [var first, ..]) Commands.Select(first);
        ShowSelection();
        Center();
    }

    /// <summary>One step of the application: the end of a turn that the host finished, what the session told, and the next beat of it.</summary>
    private void Play()
    {
        if (_battle is null) return;
        var modifiers = Context.Modifiers | TouchModifiers;
        var screen = Model.Screen with
        {
            Ctrl = (modifiers & Input.InputKeyModifiers.Control) != 0,
            Alt = (modifiers & Input.InputKeyModifiers.Alt) != 0,
            Shift = (modifiers & Input.InputKeyModifiers.Shift) != 0,
        };
        if (screen != Model.Screen) Model.Screen = screen;
        OpenTurn();
        // (Between the turns of two sides the host tells nothing for a moment.) A step of the AI's for the player's units has progress to tell only once it has ended the turn and another side thinks.
        if (!Commands.RunOpen) Map.Thinking = null;
        else if (Commands.RunProgress is { } progress) Map.Thinking = progress;
        var plays = _animator.IsPlaying;
        _animator.Think(_tick);
        Follow(showsNext: !plays);
        PlayAuto();
    }

    /// <summary>BattlescapeState::handleState: the next step of what is played, and once it is over what follows it.</summary>
    private void Tick()
    {
        // ProjectileFlyBState::think: a map that is dragged is let go.
        if (Map.Projectile is not null) _drag?.Clear();
        var ended = _animator.Tick();
        if (_animator.TakesEffects() && !ended) ShowEffects();
        if (!ended) return;
        // MeleeAttackBState::think, after its strike.
        if (_played.Event is UnitMeleeAttacked) _drag?.Clear();
        Played();
        ShowBeat();
        _animator.EndThink();
    }

    /// <summary>What an event does when it has been played.</summary>
    private void Played()
    {
        var played = _played;
        // The animations of these two have moved the unit.
        if (played.Event is not (UnitStepped or UnitFell)) Model.Apply(played.Event);
        if (played.Event is UnitTurned turned) Warned(played, turned.UnitId, turned.Result);
    }

    /// <summary>Takes what the session told since and shows the next beat; with nothing left to show, the battle is the player's again.</summary>
    private void Follow(bool showsNext = true)
    {
        var playing = IsPlaying;
        if (Commands.RunOpen)
        {
            var endsTurn = Commands.EndTurnOpen;
            if (!Commands.TryFinishRun(out var ran)) return;
            Map.Thinking = null;
            if (!ran) ShowRefusal();
            if (!endsTurn) AutoPlayed(ran);
            else if (!ran) ShowTouchButtons(TouchButtonsChange.Restore);
            playing = true;
        }
        // Before a turn's screen asks for the autosave, which has what the player chose in the other side's turn.
        KeepVision();
        RestartView();
        if (!Hear()) return;
        playing |= IsPlaying;
        if (showsNext && !_animator.IsPlaying) ShowBeat();
        if (!IsTop || _queries.Busy) return;
        if (IsPlaying)
        {
            SetupCursor();
            return;
        }
        if (!OthersPlay) _animator.Hurries = false;
        if (_comparesModel) CompareModel();
        if (playing || _refreshed != Model.EventRevision)
        {
            _refreshed = Model.EventRevision;
            Commands.Refresh();
        }
        ShowSelection();
        SetupCursor();
        if (_endConfirmation is { } asked && _outcome is null)
        {
            _endConfirmation = null;
            Push(new ConfirmEndMissionState(Context, asked.Soldiers, () => _endTurnConfirmed = true, Model.Depth));
        }
        else FinishIfOver();
    }

    /// <summary>
    /// Once all of the turns before this player's is shown, the model is what the host's view is, unless an event is missing (ADR 0055, "The client model"): then the log tells what was not, and
    /// the screen goes on from the view.
    /// </summary>
    private void CompareModel()
    {
        if (BattlePresentationModel.From(_queries) is not { } next) return;
        _comparesModel = false;
        var differences = Model.Take(next);
        if (differences.IsEmpty) return;
        Map.Invalidate();
        Context.Diagnostics.Report(new DiagnosticEvent(ModelDiffersCode, DiagnosticSeverity.Warning,
            $"The battle on the screen was not the host's in turn {Model.Turn}: {Named("tiles", [.. differences.Tiles.Select(static tile => $"({tile.X}, {tile.Y}, {tile.Z})")])}, "
            + $"{Named("units", differences.Units)}, {Named("items", differences.Items)}{(differences.Battle ? ", the battle's own values" : "")}. An event is missing."));

        // The first of them are enough to look for the event.
        static string Named<T>(string what, IReadOnlyList<T> all) => all.Count == 0 ? $"no {what}" : $"{all.Count} {what} ({string.Join(", ", all.Take(10))}{(all.Count > 10 ? ", ..." : "")})";
    }

    /// <summary>Queues what the session told. While it runs a command the feed keeps it, as the screen that follows a battle's end asks the host (<see cref="BattleEnding.Next"/>).</summary>
    /// <returns>False when another player finished the battle, and what follows took this screen's place.</returns>
    private bool Hear()
    {
        if (_queries.Busy) return true;
        var batches = Battle.Feed!.TakeToEnding();
        for (var index = 0; index < batches.Count; index++)
        {
            var batch = batches[index];
            var own = Battle.Feed.IsOwn(batch);
            if (!own && BattleEnding.IsOver(batch.Events))
            {
                // What the rules did to the switch counts also where it is not shown any more, and before the next stage is compared with it.
                TellAutoCombat();
                // The batches after it are over with this screen, and one of them may be the next stage's opening.
                foreach (var dropped in batches.Skip(index)) Battle.Feed.TellAutoCombat(dropped);
            }
            if (!own && BattleEnding.Next(Battle, batch.Events) is { } next)
            {
                ShowGameCursor(true);
                Battle.Screens.Replace(next);
                return false;
            }
            var ends = own || batch.Events.OfType<NextTurnScreenPushed>().Any(pushed => pushed.Side == Model.Viewer.Faction);
            // Only the player who ended the turn asks the host to save.
            _autosaveAsked |= own && batch.Events.OfType<CampaignSaveRequested>().Any();
            if (Battle.Feed.IsOwnSwitch(batch)) continue;
            foreach (var raised in batch.Events) _events.Enqueue(new(raised, own, own && batch.Command is not (Gameplay.Contracts.EndTurn or PlayAutoCombat), ends, own && batch.Command is UseMedikit or UseInventoryFeature, own && batch.Command is PlayAutoCombat));
        }
        return true;
    }

    /// <summary>Takes what the rules did to the player's <c>autoCombat</c> switch before it is shown, as it is not shown any more or as a save has it already.</summary>
    internal void TellAutoCombat()
    {
        foreach (var left in _events)
            if (left.Event is AutoCombatChanged changed) Battle.AutoCombat.Heard(changed.On);
    }

    /// <summary>Applies the events up to the next beat, which is played or which the model then shows, or up to one that opens a window. When a step of the player's walk has been shown the next one is sent.</summary>
    private bool ShowBeat()
    {
        while (IsTop)
        {
            if (_aiUnitCame)
            {
                _aiUnitCame = false;
                if (Model.AiUnitId is { } come && Model.Units.TryGetValue(come, out var unit)) _animator.ShowAiUnit(unit);
            }
            if (_events.TryDequeue(out var heard))
            {
                if (Show(heard)) return true;
            }
            else if (_rest is not null && !_queries.Busy)
            {
                // What others did in the meantime comes first, as it may have ended the turn.
                if (!Hear()) return false;
                if (_events.Count != 0) continue;
                // (What the last step and the door cost shows meanwhile, as nothing is behind.)
                if (WaitsForDoor(_rest)) return false;
                WalkOn(_rest);
                if (!Hear()) return false;
            }
            else
            {
                _animator.Rest();
                return false;
            }
        }
        return false;
    }

    /// <summary>Whether what is shown is an action of this player's own on its side's turn; a soldier that panics as the turn opens acts on its own.</summary>
    private bool PlaysOwn => !OthersPlay && (_walk is not null || _rest is not null || (_animator.IsPlaying ? _played.Ordered : _events.TryPeek(out var next) && next.Ordered));

    /// <summary>A press while something is shown that another did, or a unit on its own (ADR 0055).</summary>
    private void PressWhileOthersPlay(InterfaceAction action)
    {
        if (action.Kind == InterfaceActionKind.MouseButtonDown && (Context.Ui.OthersPlayPress != OthersPlayPress.None || action.Button == InteractiveSurface.RightButton)) _spentPresses |= InterfaceAction.ButtonMask(action.Button);
        if (Context.Ui.OthersPlayPress == OthersPlayPress.Skip)
        {
            FinishPlaying();
            return;
        }
        // ProjectileFlyBState::cancel, in any side's turn.
        if (action is { Kind: InterfaceActionKind.MouseButtonDown, Button: InteractiveSurface.RightButton }) _animator.Cancel();
        if (Context.Ui.OthersPlayPress == OthersPlayPress.SpeedUp) SpeedOthersUp();
    }

    /// <summary>In another side's turn the quick mode of Ctrl and S, which ends with it; in the player's own only what is being shown goes faster.</summary>
    private void SpeedOthersUp()
    {
        if (OthersPlay && !Context.Ui.QuickAliens) SwitchQuickMode();
        _animator.Hurries = true;
    }

    /// <summary>A press while something is shown that another did: all of it is done at once, but a window still opens and the rest waits for it.</summary>
    private void FinishPlaying()
    {
        while (IsTop && IsPlaying)
        {
            if (_animator.IsPlaying)
            {
                _animator.Finish();
                Played();
            }
            else if (!ShowBeat()) break;
        }
        if (IsTop) Follow();
    }

    private void Apply(ICampaignEvent raised)
    {
        Model.Apply(raised);
        if (raised is BattleSightChanged { AiUnitId: not null }) _aiUnitCame = true;
    }

    /// <returns>Whether the event is a beat of its own.</returns>
    private bool Show(Heard heard)
    {
        var raised = heard.Event;
        Battle.HitLog.Hear(raised, Model);
        if (raised is UnitFired or UnitMeleeAttacked or UnitPanicked) _autoAttacks |= heard.Auto;
        if (_animator.Begin(raised))
        {
            _played = heard;
            if (_animator.TakesEffects()) ShowEffects();
            return true;
        }
        if (raised is AiUnitSelected selected) return ShowAiUnit(selected);
        Apply(raised);
        switch (raised)
        {
            case BattleSideChanged:
                // A walk ends in the turn that it began in.
                (_walk, _rest) = (null, null);
                _autoFinished = false;
                break;
            // As late as the reference turns the option off: a press of the key in the turn before it still counts for that turn alone.
            case AutoCombatChanged changed:
                Battle.AutoCombat.Heard(changed.On);
                return false;
            // handleAI and popState: the AI goes on with another of the player's units, which the panel and the map show from here on.
            case UnitSelected chosen when heard.Auto:
                if (Model.Screen.SelectedUnitId != chosen.UnitId) Model.Screen = Model.Screen with { SelectedUnitId = chosen.UnitId };
                if (chosen.Centers && Model.Units.GetValueOrDefault(chosen.UnitId)?.Position is { } place) CenterOn(place);
                return false;
            // The whole side hears it; only the player whose unit it is gets the warning.
            case AiActionStopped idle:
                Warned(heard, idle.UnitId, idle.Reason);
                return false;
            case NextTurnScreenPushed pushed:
                ShowNextTurn(pushed);
                return true;
            case UnitWalkEnded ended:
                Warned(heard, ended.UnitId, ended.Result);
                if (heard.Own) WalkEnded(ended);
                return false;
            // handlePanickingUnit: the sound, and then the infobox, or nothing of an unseen one.
            case UnitPanicked { Sound: >= 0 and var scream }:
                Play(new BattleSound(scream, null));
                break;
            case UnitTurned turned:
                Warned(heard, turned.UnitId, turned.Result);
                if (turned.Sound is { } sound) Play(sound);
                return false;
            case BattleSoundHeard sounded:
                if (sounded.Sound is { } heardOnly) Play(heardOnly);
                return false;
            case UnitCried cried:
                Play(cried.Sound);
                return false;
            // A flight without its look or its time is only heard.
            case UnitFired fired:
                if (fired.FireSound is { } shot) Play(shot);
                if (fired.LandingSound is { } landing) Play(landing);
                Map.EndFlight(BattleAnimator.EndsShot(fired));
                return false;
            case UnitStepped or UnitWalkTurned or UnitWalkOpenedDoor or UnitKneeled or UnitFell or UnitsSpotted:
                return false;
            case UnitAttackStopped stopped:
                Warned(heard, stopped.UnitId, stopped.Reason);
                if (heard.Own) ShowObstacles(stopped.Obstacles);
                break;
            case MedikitUsed { Sound: { } use } when !heard.Used:
                Play(use);
                return false;
            case InventoryAmmoLoaded { Sound: { } reload }:
                Play(reload);
                return false;
            case HandKeyStopped stopped:
                Warned(heard, stopped.UnitId, stopped.Reason);
                break;
            case ItemUnprimed when heard.Used:
                return false;
            case ItemPrimed primed:
                if (primed.Sound is { } priming) Play(priming);
                if (primed.ByReadyKey) return false;
                Warned(heard, primed.UnitId, MessageOf(primed.ItemId, primed: true));
                break;
            case ItemUnprimed unprimed:
                if (unprimed.Sound is { } unpriming) Play(unpriming);
                Warned(heard, unprimed.UnitId, MessageOf(unprimed.ItemId, primed: false));
                break;
            case BugHuntModeActive:
                Debug.SetText(Tr("STR_BUG_HUNT_ACTIVATED").Text);
                break;
            case BattleOutcomePending outcome:
                _outcome = outcome;
                break;
            case EndMissionConfirmationAsked asked when heard.Ends:
                _endConfirmation = asked;
                break;
            case MedikitOpened { Screen: { } view } opened when heard.Own:
                ShowGameCursor(true);
                Battle.Screens.OpenInfoScreen();
                Battle.Screens.Push(_medikit = new MedikitState(Battle, Model.Depth, opened.UnitId, opened.ItemId, view));
                return true;
            case ItemScanned scan when heard.Own:
                ShowGameCursor(true);
                Battle.Screens.OpenInfoScreen();
                Battle.Screens.Push(new ScannerState(Battle, Model, scan));
                return true;
            case MindProbed probed:
                if (probed.Sound is { } probing) Play(probing);
                if (!heard.Own) return false;
                ShowGameCursor(true);
                Battle.Screens.OpenInfoScreen();
                Battle.Screens.Push(new UnitInfoState(Battle, probed.Probe));
                return true;
        }
        return ShowInfobox(raised);
    }

    /// <summary>The AI goes on with a unit (<c>handleAI</c>), a frame of the application where that shows: the camera goes to one that is seen, and else the message tells how far the AI is.</summary>
    /// <returns>Whether something of it shows; the first of a turn stands behind the turn's own screen.</returns>
    private bool ShowAiUnit(AiUnitSelected selected)
    {
        var (first, hidden, progress) = (Model.AiUnitId is null, Map.IsHidden, Model.AiPercent);
        Model.Apply(selected);
        Map.Invalidate();
        if (selected.Centers && Model.Units.TryGetValue(selected.UnitId, out var unit) && unit.Position is { } at)
        {
            Map.Camera.CenterOnPosition(at);
            return true;
        }
        return !first && (hidden != Map.IsHidden || hidden && progress != selected.Progress);
    }

    /// <summary>What an impact did is there when its animation begins, with the pellets that hit together with it and the infobox of a psi attack; and a unit's body when it has collapsed.</summary>
    private void ShowEffects()
    {
        while (_events.TryPeek(out var next) && (BattleAnimator.IsEffect(next.Event) || next.Event is PsiAttackNoticed or BattleOutcomePending || BecomesAnother(next.Event)))
        {
            _events.Dequeue();
            Battle.HitLog.Hear(next.Event, Model);
            Apply(next.Event);
            // (A mind control that decides the battle says so before its infobox.)
            if (next.Event is BattleOutcomePending outcome) _outcome = outcome;
            if (next.Event is UnitPelletLanded pellet) _animator.Join(pellet);
            ShowInfobox(next.Event);
        }
    }

    /// <summary>
    /// What tells that a unit that has collapsed becomes another (<c>convertUnit</c>), which <c>UnitDieBState</c> does two calls before its end. A unit that a weapon spawns comes at the end of the
    /// impact (<c>spawnNewUnit</c> in <c>ExplosionBState::explode</c>) and holds back what follows it.
    /// </summary>
    private bool BecomesAnother(ICampaignEvent raised) => _played.Event is UnitCollapsed && raised is UnitSpawned or UnitConverted;

    /// <summary>The infobox of an event that has one; and a script's message (<c>flashMessageVariadicScriptImpl</c>), a line of the panel that nothing waits for.</summary>
    private bool ShowInfobox(ICampaignEvent raised)
    {
        if (raised is BattleMessageFlashed flashed)
        {
            WarnRaw(flashed.Arguments.Aggregate(Tr(flashed.Message), static (text, argument) => text.Arg(argument)).Text, flashed.LongMessage);
            return false;
        }
        if (BattleInfobox.Of(raised, Battle.LayerText ?? Battle.Localize, Battle.HideUnseenPanics) is not { } box) return false;
        // handlePanickingUnit centres on the unit before its infobox.
        if (box.CenterOn is { } at) Map.Camera.CenterOnPosition(at);
        Push(box.NeedsOk ? new InfoboxOKState(Context, box.Text, Model.Depth) : new InfoboxState(Context, box.Text, Model.Depth));
        return true;
    }

    /// <summary>BattlescapeGame::popState: what stopped an action of the player's unit on its own turn.</summary>
    private void Warned(Heard heard, int unitId, string key)
    {
        if (heard.Own && key.Length != 0 && Model.Side == Model.Viewer.Faction && Model.Units.TryGetValue(unitId, out var unit) && unit.Faction == Model.Side) Warn(key);
    }

    /// <summary>What stops a shot or a throw pulses on the map.</summary>
    private void ShowObstacles(IReadOnlyList<BattleObstacleView> obstacles)
    {
        if (obstacles.Count == 0) return;
        Map.MarkObstacles(obstacles);
        Map.EnableObstacles();
    }

    private string MessageOf(int itemId, bool primed)
    {
        if (Model.Items.GetValueOrDefault(itemId) is not { } item) return "";
        var look = ContentOf(Battle).Look.Item(item.ItemType);
        return primed ? look.PrimedMessage : look.UnprimedMessage;
    }

    /// <summary>A sound is heard from its tile's place on the screen, one without a place from the middle.</summary>
    private void Play(BattleSound sound) => _battle?.PlaySound?.Invoke(new BattleSoundCue(sound.Index, sound.Across is { } across ? Map.SoundAngle(across) : Map.MiddleAngle));

    /// <summary>NextTurnState over the battlescape, with what the rules raised for the turn after it, and before X-COM's the autosave, which the application makes when the screen has closed.</summary>
    private void ShowNextTurn(NextTurnScreenPushed pushed)
    {
        var turn = _events.Select(static heard => heard.Event).TakeWhile(static raised => raised is not NextTurnScreenPushed).ToArray();
        _drag?.Clear();
        _opensTurn = _comparesModel = pushed.Side == Model.Viewer.Faction;
        // NextTurnState's constructor.
        if (pushed.Side == BattleFaction.Player) Context.Ui.QuickAliens = _animator.Hurries = false;
        if (_autosaveAsked && pushed.Side == BattleFaction.Player)
        {
            _autosaveAsked = false;
            Battle.AutosaveRequested?.Invoke();
        }
        ShowGameCursor(true);
        Battle.ShowNextTurn(BattleTurnNotice.From(pushed.Turn, pushed.Side, turn));
    }

    /// <summary>BattlescapeState::finishBattle, once the outcome is recorded and nothing is left to show. What the rules refuse is said, and the next press tries again.</summary>
    private void FinishIfOver()
    {
        if (_outcome is null || _finishRefused || IsPlaying || !IsTop) return;
        ShowGameCursor(true);
        if (BattleEnding.Finish(Battle, out var refusal)) return;
        _finishRefused = true;
        WarnRaw(refusal);
    }

    private void Push(ScreenState window)
    {
        ShowGameCursor(true);
        Context.Screens!.Push(window);
    }

    private void ShowGameCursor(bool visible) => Context.Screens?.Cursor.SetVisible(visible);

    /// <summary>The unit that this client has selected is the one that the map and the panel show.</summary>
    private void ShowSelection()
    {
        var selected = Commands.SelectedUnitId ?? NoUnit;
        if (Model.Screen.SelectedUnitId != selected) Model.Screen = Model.Screen with { SelectedUnitId = selected };
    }

    /// <summary>BattlescapeGame::setupCursor: the map's cursor by what is aimed, with its waypoints and the launch button; none while the battle is busy.</summary>
    private void SetupCursor()
    {
        if (_battle is null) return;
        FollowPreview();
        var aim = Commands.CursorAim;
        if (Map.Aim != aim) Map.Aim = aim;
        if (!Map.Waypoints.SequenceEqual(Commands.Waypoints))
        {
            Map.Waypoints.Clear();
            foreach (var waypoint in Commands.Waypoints) Map.Waypoints.Add(waypoint);
            Map.Invalidate();
        }
        LaunchButton.SetVisible(Commands.Aiming is { Kind: BattleAimKind.Launch } && Commands.Waypoints.Count != 0);
        if (!IsPlaying) _autoAttacks = false;
        var auto = PlaysAuto;
        // While the AI plays an aim stays on the map, as popState sets the cursor by it.
        var type = IsBusy && (!auto || _autoAttacks) ? CursorType.None : aim?.Kind switch
        {
            null => CursorType.Normal,
            BattleAimKind.Throw => CursorType.Throw,
            BattleAimKind.MindControl or BattleAimKind.Panic or BattleAimKind.Use => CursorType.Psi,
            BattleAimKind.Launch => CursorType.Waypoint,
            _ => CursorType.Aim,
        };
        var size = type == CursorType.Normal && Model.Units.TryGetValue(Model.Screen.SelectedUnitId, out var unit) ? unit.Look?.Size ?? 1 : 1;
        if ((type, size) != (Map.CursorType, Map.CursorSize))
        {
            Map.SetCursorType(type, size);
            Map.Invalidate();
        }
        if (IsTop) ShowGameCursor(auto || type != CursorType.None);
    }
}
