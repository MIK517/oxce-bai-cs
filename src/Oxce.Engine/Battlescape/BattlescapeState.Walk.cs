using System.Text;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>The player's walk with its preview, the buttons of a touch screen and the fatal wounds.</summary>
public sealed partial class BattlescapeState
{
    /// <summary>PARTS_STRING, in the order of UnitBodyPart.</summary>
    private static readonly string[] BodyParts = ["STR_HEAD", "STR_TORSO", "STR_RIGHT_ARM", "STR_LEFT_ARM", "STR_RIGHT_LEG", "STR_LEFT_LEG"];

    /// <summary>The walk that a first click showed, which the same click with the same keys walks (<c>Pathfinding::_pathPreviewed</c>, <c>_ctrlUsed</c>, <c>_altUsed</c>).</summary>
    private readonly record struct WalkPreview(int UnitId, BattlePosition Target, BattleMoveType Move);

    private WalkPreview? _preview;
    private (long Events, int Options) _previewAsked;

    /// <summary>BattlescapeGame::primaryAction on a tile without another unit: the walk, or with battleNewPreviewPath its preview first.</summary>
    private void WalkTo(BattlePosition at, bool ctrl, bool alt, bool shift)
    {
        var move = !Context.Ui.Strafe ? BattleMoveType.Normal
            : ctrl ? alt ? BattleMoveType.Run : BattleMoveType.RunOrStrafe
            : alt ? BattleMoveType.Sneak : BattleMoveType.Normal;
        if (Context.Ui.PreviewsWalks)
        {
            var asked = new WalkPreview(Model.Screen.SelectedUnitId, at, move);
            if (_preview != asked)
            {
                RemovePreview();
                var path = PathOf(asked);
                // A way that begins where the side knows nothing has no step to show: the second click walks there all the same.
                if (path is null or { Steps.Count: 0, GoesOn: null }) return;
                (_preview, _previewAsked) = (asked, PreviewState);
                Map.Path = path;
                return;
            }
        }
        RemovePreview();
        Act(commands => commands.Walk(at.X, at.Y, shift, move));
    }

    private (long Events, int Options) PreviewState => (Model.EventRevision, Context.Ui.Revision);

    private BattlePathView? PathOf(WalkPreview walk) => _queries.QueryPath(walk.UnitId, walk.Target, walk.Move);

    /// <summary>Pathfinding::removePreview.</summary>
    private void RemovePreview()
    {
        if (_preview is null) return;
        _preview = null;
        Map.Path = null;
    }

    /// <summary>The preview's part of cancelCurrentAction.</summary>
    /// <returns>Whether that was all there is to cancel.</returns>
    private bool CancelPreview()
    {
        var previewed = _preview is not null;
        RemovePreview();
        return previewed && Context.Ui.PreviewsWalks;
    }

    /// <summary>What the previewed way costs once the unit kneeled, a reserve was set or anything else happened (<c>Pathfinding::refreshPath</c>). It goes with its unit's selection.</summary>
    private void FollowPreview()
    {
        if (_preview is not { } walk || IsBusy) return;
        if (PlayableUnit?.Id != walk.UnitId) RemovePreview();
        else if (_previewAsked != PreviewState)
        {
            _previewAsked = PreviewState;
            Map.Path = PathOf(walk);
        }
    }

    // ---- the touch buttons ----

    /// <summary>What <c>toggleTouchButtons</c> does: at the end of a turn, at the start of one, or by the player's choice.</summary>
    public enum TouchButtonsChange { Hide, Restore, Toggle }

    private bool _touchButtonsShown, _touchRight, _touchMiddle;

    /// <summary>The keys that the touch buttons hold down.</summary>
    private InputKeyModifiers TouchModifiers { get; set; }

    private void HookTouchButtons()
    {
        Key(CtrlButton, InputKeyModifiers.Control);
        Key(AltButton, InputKeyModifiers.Alt);
        Key(ShiftButton, InputKeyModifiers.Shift);
        Hook(RightButton, () => (_touchRight, _touchMiddle) = (!_touchRight, _touchMiddle && _touchRight));
        Hook(MiddleButton, () => (_touchMiddle, _touchRight) = (!_touchMiddle, _touchRight && _touchMiddle));

        void Key(BattlescapeButton button, InputKeyModifiers key) => Hook(button, () => TouchModifiers ^= key);

        // They lie on the map, which must not get their clicks too.
        void Hook(BattlescapeButton button, Action press) => button.OnMouseClick(action =>
        {
            if (AllowsButtons)
            {
                press();
                ShowTouched();
            }
            action.Consume();
        });
    }

    private void ShowTouched()
    {
        CtrlButton.Toggle((TouchModifiers & InputKeyModifiers.Control) != 0);
        AltButton.Toggle((TouchModifiers & InputKeyModifiers.Alt) != 0);
        ShiftButton.Toggle((TouchModifiers & InputKeyModifiers.Shift) != 0);
        RightButton.Toggle(_touchRight);
        MiddleButton.Toggle(_touchMiddle);
    }

    /// <summary>Game::isLeftClick, isRightClick and isMiddleClick with <c>considerTouchButtons</c>: which button a click of the left one stands for. A key counts as the left button there, as <c>SDL_KeyboardEvent.state</c> lies where the button's number is.</summary>
    private byte TouchedButton(byte button) =>
        button != InteractiveSurface.LeftButton ? button : _touchRight ? InteractiveSurface.RightButton : _touchMiddle ? MiddleMouseButton : button;

    /// <summary>BattlescapeState::toggleTouchButtons. The player's own choice is made in the extended links (Phase 8 branch 4).</summary>
    public void ShowTouchButtons(TouchButtonsChange change)
    {
        (TouchModifiers, _touchRight, _touchMiddle) = (InputKeyModifiers.None, false, false);
        ShowTouched();
        if (change == TouchButtonsChange.Restore) _touchButtonsShown = Context.Ui.TouchButtons;
        else
        {
            var shown = change == TouchButtonsChange.Toggle && !_touchButtonsShown;
            // The option keeps what a turn's end only hides.
            Context.Ui.SetTouchButtons(change == TouchButtonsChange.Toggle ? shown : _touchButtonsShown);
            _touchButtonsShown = shown;
        }
        foreach (var button in new[] { CtrlButton, AltButton, ShiftButton, RightButton, MiddleButton }) button.SetVisible(_touchButtonsShown);
    }

    /// <summary>Ctrl and F: the wounded parts of the selected unit's body.</summary>
    private void ShowFatalWounds()
    {
        if (PlayableUnit?.Values is not { } values) return;
        var text = new StringBuilder(Tr("STR_FATAL_WOUNDS").Text).Append('\n');
        for (var part = 0; part < BodyParts.Length; part++)
            if (values.FatalWounds[part] != 0) text.Append('\n').Append(Tr(BodyParts[part]).Text);
        Push(new InfoboxState(Context, text.ToString(), Model.Depth));
    }
}
