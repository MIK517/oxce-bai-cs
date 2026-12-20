using Oxce.Core.Options;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary>
/// <c>OptionsControlsState</c>: the keys. A left click on a row waits for a key, which becomes the option's; a right click unbinds it.
/// The key waited for is not taken from the frame or the application, as in the reference (ADR 0054): with the page's own keys it is bound
/// and acts.
/// </summary>
public sealed class OptionsControlsState : OptionsListState
{
    // SDLK_RSHIFT to SDLK_LALT in SDL 1.2: the modifiers, which end the choice and are not bound.
    private const int FirstModifier = 303;
    private const int LastModifier = 308;

    private readonly byte _normalColor;
    private readonly byte _selectedColor;
    private int _selected = -1;

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application, whose options are being edited (<see cref="GameOptions.Begin"/>).</param>
    /// <param name="origin">The section of the game the options were opened from.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    public OptionsControlsState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth = null)
        : base(context, application, origin, battleDepth, "controlsMenu", ["STR_GENERAL", "STR_GEOSCAPE", "STR_BASESCAPE", "STR_BATTLESCAPE"])
    {
        SetCategory(Controls);
        List.SetColumns(152, 48);
        List.OnMouseClick(Choose, 0);
        List.OnKeyboardPress(Bind);
        List.SetFocus(true);
        AddTooltip(List, "STR_CONTROLS_DESC");
        (_normalColor, _selectedColor) = (List.Color, unchecked((byte)List.ScrollbarColor));
    }

    private protected override bool IsListed(UserOptionInfo option) => option.Type == UserOptionType.KeyBinding;

    private protected override string ValueText(UserOptionInfo option)
    {
        var key = Application.Options.Draft.GetKey(option.Id);
        return key == 0 ? "" : UpperWords(LegacyKeyCodes.GetName(key));
    }

    // The reference keeps the choice, whose row is then another option's or none.
    private protected override void UpdateList()
    {
        _selected = -1;
        base.UpdateList();
    }

    // lstControlsClick.
    private void Choose(InterfaceAction action)
    {
        if (action.Button is not (InteractiveSurface.LeftButton or InteractiveSurface.RightButton)) return;
        var row = List.SelectedRow;
        if (_selected != -1)
        {
            var selected = _selected;
            EndChoice();
            if (selected == row) return;
        }
        if (OptionAt(row) is not { } option) return;
        if (action.Button == InteractiveSurface.LeftButton)
        {
            _selected = row;
            List.SetCellColor(row, 0, _selectedColor);
            List.SetCellColor(row, 1, _selectedColor);
        }
        else
        {
            Set(option.Id, 0);
            List.SetCellText(row, 1, "");
        }
    }

    // lstControlsKeyPress. A key SDL 1.2 did not know ends the choice, as its SDLK_UNKNOWN does.
    private void Bind(InterfaceAction action)
    {
        if (_selected == -1) return;
        if (OptionAt(_selected) is { } option && LegacyKeyCodes.ToLegacy(action.Key) is { } key and not 0 and not (>= FirstModifier and <= LastModifier))
        {
            Set(option.Id, key);
            List.SetCellText(_selected, 1, ValueText(option));
        }
        EndChoice();
    }

    private void EndChoice()
    {
        List.SetCellColor(_selected, 0, _normalColor);
        List.SetCellColor(_selected, 1, _normalColor);
        _selected = -1;
    }

    // ucWords, with the C locale's toupper.
    private static string UpperWords(string text) =>
        string.Concat(text.Select((character, index) => (index == 0 || text[index - 1] == ' ') && char.IsAsciiLetterLower(character) ? char.ToUpperInvariant(character) : character));
}
