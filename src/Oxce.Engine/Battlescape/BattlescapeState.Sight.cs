using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>The buttons of the units in sight and of those that need help, the night vision and the brightness, and the keys that change only what this player sees.</summary>
public sealed partial class BattlescapeState
{
    // The rest of blinkVisibleUnitButtons: a red that goes up by one and down by two.
    private const int DirectColor = 32, BrightestDirectColor = 44;
    private const byte VisibleUnitBorder = 15;
    private const string WoundedFriend = "STR_CENTER_ON_WOUNDED_FRIEND", DizzyFriend = "STR_CENTER_ON_DIZZY_FRIEND";

    /// <summary>What the buttons stand for, from the first (<c>_visibleUnit</c>).</summary>
    private readonly List<int> _listed = new(VisibleUnitCount);
    private readonly byte _squadSightColor, _woundedColor, _passingOutColor;

    /// <summary><c>_numberOfDirectlyVisibleUnits</c>, <c>_numberOfEnemiesTotal</c> and <c>_numberOfEnemiesTotalPlusWounded</c>.</summary>
    private int _direct, _enemies, _withWounded;
    private int _directColor = DirectColor, _directStep = 1;

    /// <summary>Whether the view has yet to start anew after <see cref="Remake"/>, and what the player chose that the host has not kept.</summary>
    private bool _restartsView;
    private BattleMapVision? _unkept;

    // ---- the buttons ----

    /// <summary>The end of updateSoldierInfo: the enemies that the unit sees, those that others see, the wounded and those about to pass out, as many as there are buttons.</summary>
    private void ShowVisibleUnits(BattleUnitInfo? info)
    {
        _listed.Clear();
        if (info is not null)
        {
            List(info.VisibleUnitIds);
            (_direct, _enemies) = (Math.Min(info.DirectlyVisibleCount, _listed.Count), _listed.Count);
            List(Context.Ui.ShowBurningAsWounded ? info.WoundedOrBurningUnitIds : info.WoundedUnitIds);
            _withWounded = _listed.Count;
            List(info.PassingOutUnitIds);
        }
        for (var index = 0; index < _visibleUnits.Count; index++)
        {
            var (button, number) = _visibleUnits[index];
            var shown = index < _listed.Count;
            button.SetVisible(shown);
            number.SetVisible(shown);
            if (shown) button.Tooltip = index < _enemies ? $"STR_CENTER_ON_ENEMY_{index + 1}" : index < _withWounded ? WoundedFriend : DizzyFriend;
        }

        void List(IReadOnlyList<int> units)
        {
            for (var index = 0; index < units.Count && _listed.Count < VisibleUnitCount; index++) _listed.Add(units[index]);
        }
    }

    /// <summary>BattlescapeState::blinkVisibleUnitButtons.</summary>
    public void BlinkVisibleUnits()
    {
        for (var index = 0; index < _listed.Count; index++)
        {
            var button = _visibleUnits[index].Button;
            button.DrawRect(0, 0, button.Width, button.Height, VisibleUnitBorder);
            button.DrawRect(1, 1, button.Width - 2, button.Height - 2, index < _direct ? (byte)_directColor : index < _enemies ? _squadSightColor : index < _withWounded ? _woundedColor : _passingOutColor);
        }
        if (_directColor == BrightestDirectColor) _directStep = -2;
        if (_directColor == DirectColor) _directStep = 1;
        _directColor += _directStep;
    }

    private void HookVisibleUnits(Action<string, InteractiveSurface, Func<bool>> bind)
    {
        for (var index = 0; index < _visibleUnits.Count; index++)
        {
            var (button, place) = (_visibleUnits[index].Button, index);
            // They lie on the map, which must not get their clicks too.
            foreach (var mouse in new[] { InteractiveSurface.LeftButton, InteractiveSurface.RightButton })
                button.OnMouseClick(action =>
                {
                    PressVisibleUnit(place, TouchedButton(mouse));
                    action.Consume();
                }, mouse);
            bind($"keyBattleCenterEnemy{index + 1}", button, () =>
            {
                PressVisibleUnit(place, TouchedButton(InteractiveSurface.LeftButton));
                return true;
            });
        }
    }

    /// <summary>BattlescapeState::btnVisibleUnitClick: the map goes to the unit, or with the right button to the one of the side that sees it and has the most time units left, which is selected.</summary>
    private void PressVisibleUnit(int index, byte button)
    {
        if (index >= _listed.Count) return;
        var unit = _listed[index];
        if (button != InteractiveSurface.RightButton)
        {
            if (Model.Units.GetValueOrDefault(unit)?.Whereabouts is { } at) CenterOn(at);
            return;
        }
        // Without one that sees it nothing changes, an aim and a preview included.
        if (!AllowsButtons || !Act(commands => commands.SelectSpotter(unit))) return;
        RemovePreview();
        Commands.CancelAim();
        Map.ResetObstacles();
        SetupCursor();
        Center();
    }

    // ---- the vision ----

    /// <summary>What a new BattlescapeState starts with: the vision that the host kept, and in a night darker than the player's threshold the night vision.</summary>
    private void StartVision(BattleMapVision kept)
    {
        _restartsView = false;
        Map.StartVision(kept);
        if (Model.GlobalShade > Context.Ui.AutoNightVisionThreshold && !Model.IgnoresAutoNightVision && kept != new BattleMapVision(true, 0)) Map.EnableNightVision();
    }

    /// <summary>
    /// After the options' OK the reference makes a new BattlescapeState: its vision, levels and palettes start anew. What the options keep of the vision is the host's to say, so while that
    /// thinks through another side's turn this waits for it.
    /// </summary>
    private void RestartView()
    {
        if (_battle is null || !_restartsView) return;
        KeepVision();
        if (_unkept is not null || _queries.Busy || _queries.QueryBattle() is not { } battle) return;
        Map.Camera.ResetLayers();
        LayerNumber.SetValue(1);
        _sprites.ChangePalettes(Context, Model.EnviroEffectsId);
        ShowPalette();
        StartVision(battle.Vision);
    }

    /// <summary>The choice goes to the host as soon as that takes commands: at once, also while what it did is still shown, but not while it thinks through another side's turn.</summary>
    private void KeepVision()
    {
        if (_unkept is not { } vision || Commands.RunOpen || _queries.Busy || _queries.QueryBattle()?.Side != Model.Viewer.Faction) return;
        _unkept = null;
        Commands.KeepVision(vision);
    }

    private void ChooseVision()
    {
        _unkept = Map.Vision;
        KeepVision();
    }

    // ---- the keys with Ctrl ----

    /// <summary>Whether another side plays, also while the host still thinks through its turn.</summary>
    private bool OthersPlay => Model.Side != Model.Viewer.Faction || _battle is { Model.EndTurnOpen: true } || Map.Thinking is not null;

    /// <summary>The keys that change only what this player sees, which work in another side's turn too.</summary>
    private bool PressViewKey(InterfaceAction action)
    {
        if ((action.Modifiers & InputKeyModifiers.Control) == 0) return false;
        switch (action.Key)
        {
            case 'c':
                Map.Camera.ToggleShowSingleLayer();
                Map.Invalidate();
                if (Map.Camera.ShowSingleLayer) WarnRaw(Tr("STR_SINGLE_MAP_LAYER_ACTIVATED").Text, longer: true);
                else Warn("STR_SINGLE_MAP_LAYER_DEACTIVATED");
                return true;
            case TextEdit.KeyHome:
                RestorePalettes();
                return true;
            case TextEdit.KeyEnd:
                Map.ToggleBrightness();
                return true;
            case 's':
                SwitchQuickMode();
                return true;
            case 'x':
                // Nothing tells the player, as in the reference.
                if (Context.Content.HasUnitResponses) Context.Ui.ToggleUnitResponses();
                return true;
            default:
                return false;
        }
    }

    /// <summary>Ctrl and Home: the game's own palettes for this battle, whatever its environment made of them (<c>_paletteResetRequested</c>).</summary>
    private void RestorePalettes()
    {
        ResetPalettes();
        ShowPalette();
        Init();
    }

    private void ShowPalette()
    {
        SetPaletteByDepth(Model.Depth);
        foreach (var surface in Surfaces) surface.SetPalette(Palette);
    }

    /// <summary>Ctrl and S: the units of the side on turn move at the greatest speed, or as the options say again.</summary>
    private void SwitchQuickMode()
    {
        var ui = Context.Ui;
        var quick = OthersPlay ? ui.QuickAliens = !ui.QuickAliens : ui.QuickPlayer = !ui.QuickPlayer;
        // What a press has sped up goes on as the mode says.
        if (!quick) _animator.Hurries = false;
        if (!quick) Warn("STR_QUICK_MODE_DEACTIVATED");
        else if (OthersPlay) Warn("STR_QUICK_MODE_ACTIVATED");
        else WarnRaw(Tr("STR_QUICK_MODE_ACTIVATED").Text, longer: true);
    }
}
