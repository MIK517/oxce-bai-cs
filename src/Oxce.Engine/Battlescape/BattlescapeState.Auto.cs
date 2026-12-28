using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>The AI that plays the player's units (<c>autoCombat</c>, ADR 0056): its key, the list of the units that it may play, and the steps that this client asks the host for.</summary>
public sealed partial class BattlescapeState
{
    /// <summary>A window that a key asked for while the host answered nothing.</summary>
    private Action? _asked;

    /// <summary>The turn in which Ctrl, Shift and Del was pressed while the host answered nothing. It is no window, so that one asked for in the same step does not take its place.</summary>
    private int? _clearsIn;

    /// <summary>None of the player's units is left to select in this turn, which waits for another player.</summary>
    private bool _autoFinished;

    /// <summary>What the last step was asked with. Where the AI cannot go on, it is asked again only once something of it changed.</summary>
    private (long Events, int Selected, int Options)? _autoAsked;

    /// <summary>An attack or a panic of the AI's step is shown, for which the reference takes the map's cursor away until its states are done.</summary>
    private bool _autoAttacks;

    /// <summary>Whether the AI is at one of this player's units on its side's turn, in the host or on the screen.</summary>
    private bool PlaysAuto => !OthersPlay && _battle is not null && (Commands.AutoCombatOpen || (_animator.IsPlaying ? _played.Auto : _events.TryPeek(out var next) && next.Auto));

    /// <summary>The keys that work in any side's turn, but while an action of the player's own takes the mouse's cursor away: <c>keyToggleAutoPlay</c> with Ctrl, and <c>keyAIList</c> with whatever is held, so that Ctrl and C, a key
    /// of the map, opens the list too unless one of the two is given another key.</summary>
    private bool PressAutoCombatKey(InterfaceAction action)
    {
        if ((action.Modifiers & InputKeyModifiers.Control) != 0 && Context.Keys.Is(action, "keyToggleAutoPlay"))
        {
            var on = !Battle.AutoCombat.On;
            // The battle is told by the next step that the host is free in.
            Context.Ui.SetAutoCombat(on);
            Push(new InfoboxState(Context, Tr(on ? "STR_AUTOPLAY_ENABLED" : "STR_AUTOPLAY_DISABLED").Text, Model.Depth));
            return true;
        }
        if (!Context.Keys.Is(action, "keyAIList")) return false;
        Ask(ShowAiList);
        return true;
    }

    /// <summary>Opens a window that the host's answer is shown in: at once, or after the command that the host runs now.</summary>
    private void Ask(Action show)
    {
        _asked = show;
        ShowAsked();
    }

    /// <summary>Opens a window of a key or of the extended links that the host's answer is shown in. The AI's next step begins as soon as the last one is shown, so that the player would have to press between the two; the steps of another player's AI are as close.
    /// Once a command has ended the turn in which the press was made nothing opens, also while what came before that end is still to be shown: the host's answer would be of the time after it.</summary>
    private void ShowFromHost(Action window)
    {
        var others = OthersPlay;
        if (Commands.AutoCombatOpen || _queries.Busy && !others) Ask(Open);
        else Open();

        void Open()
        {
            if (OthersPlay == others && !_events.Any(static heard => heard.Event is BattleSideChanged)) window();
        }
    }

    /// <summary>Ctrl, Shift and Del between two steps of the AI's, whose next one finds the units without time units. A step that ended the turn leaves nothing to clear: the host's units have those of the next turn.</summary>
    private void ClearAllTimeUnits(int turn)
    {
        _clearsIn = null;
        Commands.Refresh();
        if (Commands.Overview is { Side: var side, Turn: var now } && (now, side) == (turn, Model.Viewer.Faction)) Act(static commands => commands.ClearAllTimeUnits());
    }

    private void ShowAsked()
    {
        if (!IsTop || _queries.Busy) return;
        if (_clearsIn is { } turn) ClearAllTimeUnits(turn);
        if (_asked is not { } show || !IsTop || _queries.Busy) return;
        _asked = null;
        show();
    }

    /// <summary>What the reference takes also while a unit of X-COM's acts, as it does not ask <c>allowButtons</c>: the keys of the surfaces, and with Ctrl those of the windows.</summary>
    private static readonly string[] KeysMeanwhile = ["keyBattleLevelUp", "keyBattleLevelDown", "keyBattleShowLayers", .. Enumerable.Range(1, VisibleUnitCount).Select(static index => $"keyBattleCenterEnemy{index}")];

    private bool WorksMeanwhile(InterfaceAction action) =>
        (action.Modifiers & (InputKeyModifiers.Control | InputKeyModifiers.Alt | InputKeyModifiers.Shift)) == 0
            ? KeysMeanwhile.Any(key => Context.Keys.Is(action, key))
            : (action.Modifiers & InputKeyModifiers.Control) != 0 && (action.Key is 'b' or 'e' or 'f' or 'h' or 'm' || action.Key == TextEdit.KeyDelete && (action.Modifiers & InputKeyModifiers.Shift) != 0);

    /// <summary>
    /// A press while the AI plays the player's units, whose side's turn it is: the pointer is there, so every button and key does what it does in the player's own turn while a unit acts. What changes the battle does
    /// nothing then (<see cref="AllowsButtons"/>).
    /// </summary>
    /// <returns>Whether the press was for the panel, a button or such a key; any other is one while others play (ADR 0055).</returns>
    private bool PressWhileAiPlays(InterfaceAction action)
    {
        if (action.Kind == InterfaceActionKind.KeyDown)
        {
            if (!WorksMeanwhile(action)) return false;
            if (!HandleKey(action) && IsTop) PressAutoCombatKey(action);
            PressVoxelViewKey(action);
            return true;
        }
        base.Handle(action);
        _drag?.Handled();
        // A button of a group is shown pressed, although nothing came of it.
        _shown = null;
        if (Surfaces.Any(surface => surface is InteractiveSurface { Visible: true, IsHovered: true } and not Battlescape.Map))
        {
            // mapClick gets the right button over the panel too.
            if (action.Button == InteractiveSurface.RightButton) _animator.Cancel();
            return true;
        }
        // The map is dragged as ever, by the right button too, which else ends what flies.
        return action.Button == Context.Ui.BattleDragScrollButton && action.Button != InteractiveSurface.RightButton;
    }

    /// <summary><c>btnAIClick</c>.</summary>
    private void ShowAiList()
    {
        if (_queries.QueryAutoCombat() is not { } view) return;
        var units = view.Units;
        Push(new SoldiersAIState(Context, [.. units.Select(unit => new SoldiersAIRow(unit.Name.NameId.Length == 0 ? unit.Name.Name : Tr(unit.Name.NameId).Text, unit.Rank, unit.Allowed, unit.LeeroyJenkins))], (row, leeroy) =>
        {
            // As it is by now: another player's command may have changed the battle since the list opened.
            if (_queries.QueryAutoCombat()?.Units.FirstOrDefault(now => now.UnitId == units[row].UnitId) is not { } unit) return null;
            var command = leeroy ? new SetUnitAutoCombat(unit.UnitId, LeeroyJenkins: !unit.LeeroyJenkins) : new SetUnitAutoCombat(unit.UnitId, Allowed: !unit.Allowed);
            return Battle.Commands.Execute(command).Events.OfType<UnitAutoCombatChanged>().FirstOrDefault() is { } changed ? (changed.Allowed, changed.LeeroyJenkins) : null;
        }));
    }

    /// <summary>
    /// <c>BattlescapeGame::think</c> on X-COM's turn: once all that happened is shown and nothing is over the map, the next step of the AI. It is asked for once, and where the AI does not go on, because the player plays
    /// the selected unit himself, the host refused or nobody is left, only again after an event, another selection or new options.
    /// </summary>
    private void PlayAuto()
    {
        if (_battle is null) return;
        ShowAsked();
        if (!IsTop || IsBusy || _opensTurn || _endTurnConfirmed || _endConfirmation is not null) return;
        Battle.AutoCombat.Send();
        if (!Battle.AutoCombat.On || Model.Side != BattleFaction.Player || Model.Viewer.Faction != BattleFaction.Player) return;
        var asked = (Model.EventRevision, Commands.SelectedUnitId ?? NoUnit, Context.Ui.Revision);
        if (_autoAsked == asked) return;
        _autoAsked = asked;
        if (Commands.SelectedUnitId is { } selected)
        {
            if (_queries.QueryAutoCombat()?.Units.FirstOrDefault(unit => unit.UnitId == selected) is not { AiPlays: true }) return;
        }
        else if (Commands.SlotUnit() < 0 || _autoFinished && Commands.Selection is not { SelectableUnitIds.Count: > 0 }) return;
        RemovePreview();
        Map.ResetObstacles();
        Commands.BeginAutoCombat();
        SetupCursor();
    }

    /// <summary>The host has answered a step of the AI's.</summary>
    private void AutoPlayed(bool ran)
    {
        if (!ran) return;
        _autoFinished = Commands.LastEvents.Any(static raised => raised is AutoCombatFinished);
        // A step that raised nothing may still have changed what the next one does.
        if (!_autoFinished) _autoAsked = null;
    }
}
