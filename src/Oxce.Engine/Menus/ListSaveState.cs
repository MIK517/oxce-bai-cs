using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary>
/// <c>ListSaveState</c>: the player's saves, one of which a new save replaces, under a row for a new one. A left press on a row,
/// and no other, chooses it and opens the edit for its name; Enter or the button saves. An ironman campaign, which is named here
/// once, has no Cancel.
/// </summary>
public sealed class ListSaveState : ListGamesState
{
    private int _selectedRow = -1;
    private string _selectedText = "";

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application.</param>
    /// <param name="origin">The section of the game that opened it.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    public ListSaveState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth = null)
        : base(context, application, origin, firstValidRow: 1, automatic: false, battleDepth)
    {
        Edit = new TextEdit(this, 168, 9);
        Save = new TextButton(application.Ironman ? 200 : 80, 16, 60, 172);

        Add(Edit);
        Add(Save, "button", Category);

        Title.SetText(Tr("STR_SELECT_SAVE_POSITION").Text);

        if (application.Ironman) Cancel.SetVisible(false);
        else Cancel.SetX(180);

        Save.SetText(Tr("STR_SAVE_GAME").Text);
        Save.OnMouseClick(_ =>
        {
            if (_selectedRow != -1) SaveGame();
        });

        Edit.SetColor(List.SecondaryColor);
        Edit.SetVisible(false);
        Edit.OnKeyboardPress(_ => SaveGame(), TextEdit.KeyReturn);
        Edit.OnKeyboardPress(_ => SaveGame(), TextEdit.KeyKeypadEnter);

        CenterAllSurfaces();
    }

    /// <summary>The name of the save, in the place of the row it replaces.</summary>
    public TextEdit Edit { get; }

    public TextButton Save { get; }

    protected override void UpdateList()
    {
        // The rows are new, so none is chosen (after a save was deleted).
        CloseEdit();
        List.AddRow(Tr("STR_NEW_SAVED_GAME_SLOT").Text);
        if (Origin != OptionsOrigin.Battlescape) List.SetRowColor(0, List.SecondaryColor);
        base.UpdateList();
    }

    protected override void PressRow(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Button == InteractiveSurface.RightButton) Deselect();
        base.PressRow(action);
        if (action.Button != InteractiveSurface.LeftButton || List.SelectedRow < 0) return;

        Deselect();
        _selectedRow = List.SelectedRow;
        _selectedText = List.GetCellText(_selectedRow, 0);
        List.SetCellText(_selectedRow, 0, "");
        Edit.SetText(_selectedRow == 0 ? "" : _selectedText);
        Edit.SetX(List.GetColumnX(0));
        Edit.SetY(List.GetRowY(_selectedRow));
        Edit.SetVisible(true);
        Edit.SetFocus(true, modal: false);
        List.SetScrolling(false);
        DisableSort();
    }

    // A right press ends the choice with the edit, a deliberate difference: only a left press chooses a row in the reference too, but there the row stays chosen after a right press took the edit
    // away, and its Save then renames that save to an empty name. The window for the inventory's layouts (InventorySaveState) keeps to the same rule.
    private void Deselect()
    {
        if (_selectedRow != -1) List.SetCellText(_selectedRow, 0, _selectedText);
        CloseEdit();
    }

    private void CloseEdit()
    {
        _selectedRow = -1;
        Edit.SetText("");
        Edit.SetVisible(false);
        Edit.SetFocus(false, modal: false);
        List.SetScrolling(true);
    }

    private void SaveGame()
    {
        // The replaced save is renamed with the write, so a refused save leaves its file alone.
        var request = new SaveRequest(SaveKind.Named) { Name = Edit.Content, Replaced = SaveAt(_selectedRow)?.FileName };
        Context.Screens!.Push(new SaveGameState(Context, Application, Origin, request, Palette));
    }
}
