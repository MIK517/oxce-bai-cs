using Oxce.Core.Options;
using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary>
/// <c>ModListState</c>: the master and the player's list of mods, which the arrows and the wheel reorder and a click switches on or off. OK
/// stores the list with the options and restarts when it changed (<c>Options::reload</c>, <see cref="GameOptions.RestartNeeded"/>); Cancel
/// forgets it.
/// </summary>
public sealed class ModListState : ScreenState
{
    public const string Category = "modsMenu";

    private readonly IGameApplication _application;
    private readonly ModList _mods;

    // Options::mods as this screen edits it.
    private readonly List<UserModEntry> _list;

    // _masters and _mods: the masters of the list and the rows shown, by ID.
    private readonly List<ModEntry> _masters = [];
    private readonly List<string> _shown = [];
    private int _currentMasterIndex;
    private string _currentMasterId = "";

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application, whose mods are listed.</param>
    public ModListState(ScreenContext context, IGameApplication application)
        : base(context)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        _mods = application.GetMods();
        _list = [.. _mods.List];

        Window = new Window(this, 320, 200, 0, 0);
        MasterLabel = new Text(305, 9, 8, 8);
        Masters = new ComboBox(this, 305, 16, 8, 18);
        List = new TextList(288, 104, 8, 40);
        Ok = new TextButton(100, 16, 8, 176);
        OpenFolder = new TextButton(100, 16, 110, 176);
        Cancel = new TextButton(100, 16, 212, 176);
        Tooltip = new Text(305, 25, 8, 148);

        SetInterface(Category);

        Add(Window, "window", Category);
        Add(MasterLabel, "text", Category);
        Add(List, "optionLists", Category);
        Add(Ok, "button2", Category);
        Add(OpenFolder, "button2", Category);
        Add(Cancel, "button2", Category);
        Add(Tooltip, "tooltip", Category);
        Add(Masters, "button1", Category);

        CenterAllSurfaces();

        // How much room YES and NO need.
        var right = Math.Max(Measure("STR_YES"), Measure("STR_NO")) + 2;
        const int arrowColumn = 25;
        var left = List.Width - (right + arrowColumn);

        SetWindowBackground(Window, Category);

        MasterLabel.SetText(Tr("STR_BASE_GAME").Text);

        var names = new List<string>();
        foreach (var entry in _list)
        {
            if (!_mods.Mods.TryGetValue(entry.Id, out var mod) || !mod.IsMaster) continue;
            if (entry.Active) _currentMasterId = entry.Id;
            else if (_currentMasterId.Length == 0) ++_currentMasterIndex;
            _masters.Add(mod);
            names.Add(mod.Name);
        }

        Masters.SetOptions(names, translate: false);
        Masters.SetSelected(_currentMasterIndex);
        Masters.OnChange(_ => ChangeMasterAsked());
        Masters.OnMouseIn(ClearTooltip);
        Masters.OnMouseOut(ClearTooltip);
        Masters.OnMouseOver(_ => ShowMaster());
        Masters.OnListMouseIn(ClearTooltip);
        Masters.OnListMouseOut(ClearTooltip);
        Masters.OnListMouseOver(_ => ShowMaster());

        List.SetArrowColumn(left + 1, ArrowOrientation.Vertical);
        List.SetColumns(left, arrowColumn, right);
        List.SetAlign(TextHorizontalAlign.Right, 1);
        List.Selectable = true;
        List.SetBackground(Window);
        List.WordWrap = true;
        List.OnMouseClick(Click);
        List.OnLeftArrowClick(LeftArrowClick);
        List.OnRightArrowClick(RightArrowClick);
        List.OnMousePress(Wheel);
        List.OnMouseIn(ClearTooltip);
        List.OnMouseOut(ClearTooltip);
        List.OnMouseOver(_ =>
        {
            if (List.SelectedRow != -1) Tooltip.SetText(MakeTooltip(_mods.Mods[_shown[List.SelectedRow]]));
        });
        Refresh(0);

        Ok.SetText(Tr("STR_OK").Text);
        Ok.OnMouseClick(_ => Accept());
        Ok.OnKeyboardPress(_ => Accept(), Context.Keys["keyOk"]);

        OpenFolder.SetText(Tr("STR_OPEN_MODS_FOLDER").Text);
        OpenFolder.OnMouseClick(_ => _application.OpenFolder(Path.Combine(_application.GetFolders().User, "mods")));

        Cancel.SetText(Tr("STR_CANCEL").Text);
        Cancel.OnMouseClick(_ => Leave());
        Cancel.OnKeyboardPress(_ => Leave(), Context.Keys["keyCancel"]);

        Tooltip.SetWordWrap(true);

        int Measure(string id)
        {
            var text = new Text(100, 9, 0, 0);
            text.InitText(Context.Content.GetFont("FONT_BIG"), Context.Content.GetFont("FONT_SMALL"), Context.Language!, Context.Ui);
            text.SetText(Tr(id).Text);
            return text.GetTextWidth();
        }
    }

    public Window Window { get; }

    public Text MasterLabel { get; }

    public ComboBox Masters { get; }

    public TextList List { get; }

    public TextButton Ok { get; }

    public TextButton OpenFolder { get; }

    public TextButton Cancel { get; }

    public Text Tooltip { get; }

    /// <summary>The list as the screen has it: <c>Options::mods</c>.</summary>
    public IReadOnlyList<UserModEntry> Mods => _list;

    /// <summary>The IDs of the rows shown.</summary>
    public IReadOnlyList<string> Shown => _shown;

    private string MakeTooltip(ModEntry mod) => Tr("STR_MODS_TOOLTIP").Arg(mod.VersionDisplay).Arg(mod.Author).Arg(mod.Description).Text;

    // txtTooltipIn and txtTooltipOut: neither the list nor the box has a tooltip of its own.
    private void ClearTooltip(InterfaceAction action) => Tooltip.SetText("");

    // cbxMasterHover.
    private void ShowMaster()
    {
        if ((uint)Masters.HoveredListIndex < (uint)_masters.Count) Tooltip.SetText(MakeTooltip(_masters[Masters.HoveredListIndex]));
    }

    // cbxMasterChange: a master this engine cannot run is asked about first.
    private void ChangeMasterAsked()
    {
        var master = _masters[Masters.Selected];
        if (!master.EngineOk)
        {
            Context.Screens!.Push(new ModConfirmExtendedState(Context, this, master, null, _mods.Engine));
            return;
        }
        ChangeMaster();
    }

    /// <summary><c>changeMasterMod</c>: the chosen master is switched on, the last one off, and the list shows the new master's mods.</summary>
    internal void ChangeMaster()
    {
        var masterId = _masters[Masters.Selected].Id;
        for (var index = 0; index < _list.Count; ++index)
        {
            if (_list[index].Id == masterId) _list[index] = _list[index] with { Active = true };
            else if (_list[index].Id == _currentMasterId) _list[index] = _list[index] with { Active = false };
        }
        Changed();
        _currentMasterIndex = Masters.Selected;
        _currentMasterId = masterId;
        Refresh(0);
    }

    /// <summary><c>revertMasterMod</c>.</summary>
    internal void RevertMaster() => Masters.SetSelected(_currentMasterIndex);

    // lstModsRefresh: the add-ons that work with the current master.
    private void Refresh(int scroll)
    {
        List.ClearList();
        _shown.Clear();
        foreach (var entry in _list)
        {
            if (!_mods.Mods.TryGetValue(entry.Id, out var mod) || mod.IsMaster || !mod.CanActivate(_currentMasterId)) continue;
            List.AddRow(mod.Name, "", Tr(entry.Active ? "STR_YES" : "STR_NO").Text);
            _shown.Add(entry.Id);
        }
        List.ScrollTo(scroll);
    }

    // lstModsClick: a click on the arrows is no toggle; an add-on that does not fit is asked about before it is switched on.
    private void Click(InterfaceAction action)
    {
        if (action.AbsoluteXMouse >= List.ArrowsLeftEdge && action.AbsoluteXMouse <= List.ArrowsRightEdge) return;
        var id = _shown[List.SelectedRow];
        if (!IsActive(id))
        {
            var mod = _mods.Mods[id];
            var master = _masters[Masters.Selected];
            if (!mod.IsMaster && (!mod.EngineOk || !mod.IsParentMasterOk(master.Id)))
            {
                Context.Screens!.Push(new ModConfirmExtendedState(Context, this, mod, master, _mods.Engine));
                return;
            }
        }
        ToggleMod();
    }

    /// <summary><c>toggleMod</c>: the add-on of the row under the pointer is switched on or off.</summary>
    internal void ToggleMod()
    {
        var row = List.SelectedRow;
        var index = _list.FindIndex(entry => entry.Id == _shown[row]);
        if (index >= 0)
        {
            _list[index] = _list[index] with { Active = !_list[index].Active };
            List.SetCellText(row, 2, Tr(_list[index].Active ? "STR_YES" : "STR_NO").Text);
        }
        Changed();
    }

    private bool IsActive(string id) => _list.Find(entry => entry.Id == id).Active;

    private void Changed() => _application.Options.RestartNeeded = true;

    private void LeftArrowClick(InterfaceAction action)
    {
        var row = List.SelectedRow;
        if (row <= 0) return;
        if (action.Button == InteractiveSurface.LeftButton) MoveUp(action, row, toTop: false);
        else if (action.Button == InteractiveSurface.RightButton) MoveUp(action, row, toTop: true);
    }

    private void RightArrowClick(InterfaceAction action)
    {
        var row = List.SelectedRow;
        if (row < 0 || row >= _shown.Count - 1) return;
        if (action.Button == InteractiveSurface.LeftButton) MoveDown(action, row, toBottom: false);
        else if (action.Button == InteractiveSurface.RightButton) MoveDown(action, row, toBottom: true);
    }

    // lstModsMousePress: with changeValueByMouseWheel the wheel over the arrows moves the row.
    private void Wheel(InterfaceAction action)
    {
        if (List.ChangeValueByMouseWheel == 0) return;
        var row = List.SelectedRow;
        var overArrows = action.AbsoluteXMouse >= List.ArrowsLeftEdge && action.AbsoluteXMouse <= List.ArrowsRightEdge;
        if (action.Button == Text.WheelUp && row > 0)
        {
            if (overArrows) MoveUp(action, row, toTop: false);
        }
        else if (action.Button == Text.WheelDown && row >= 0 && row < _shown.Count - 1)
        {
            if (overArrows) MoveDown(action, row, toBottom: false);
        }
    }

    // moveModUp: the pointer follows the row, or the list scrolls to keep it in view.
    private void MoveUp(InterfaceAction action, int row, bool toTop)
    {
        if (toTop)
        {
            MoveAbove(_shown[row], _shown[0]);
        }
        else
        {
            var target = 0;
            for (var index = 0; index < row - 1; ++index) target += List.GetNumTextLines(index);
            if (List.Scroll < target)
            {
                Warp(action, -List.GetTextHeight(row - 1));
            }
            else
            {
                Warp(action, -(List.GetRowY(row) - List.Y));
                List.ScrollTo(target);
            }
            MoveAbove(_shown[row], _shown[row - 1]);
        }
        Refresh(List.Scroll);
        Changed();
    }

    // moveModDown.
    private void MoveDown(InterfaceAction action, int row, bool toBottom)
    {
        if (toBottom)
        {
            MoveBelow(_shown[row], _shown[^1]);
        }
        else
        {
            var target = 0;
            for (var index = 0; index <= row + 1; ++index)
            {
                // The current row is moved down, so it does not count.
                if (index != row) target += List.GetNumTextLines(index);
            }
            if (List.Scroll + List.VisibleRows > target)
            {
                Warp(action, List.GetTextHeight(row + 1));
            }
            else
            {
                Warp(action, List.Y + List.Height - (List.GetRowY(row) + List.GetTextHeight(row)));
                List.ScrollTo(target - List.VisibleRows + 1);
            }
            MoveBelow(_shown[row], _shown[row + 1]);
        }
        Refresh(List.Scroll);
        Changed();
    }

    // SDL_WarpMouse at the pointer moved by a distance of the screen's pixels, scaled to the window's and cut as the reference's Uint16 cut.
    private void Warp(InterfaceAction action, int distance)
    {
        if (Context.WarpMouse is not { } warp || Context.Display is not { } display) return;
        var x = display.CursorLeftBlackBand + (int)(action.AbsoluteXMouse * display.ScaleX);
        var y = display.CursorTopBlackBand + (int)(action.AbsoluteYMouse * display.ScaleY);
        var moved = (int)(Math.Abs(distance) * display.ScaleY);
        warp(x, distance < 0 ? y - moved : y + moved);
    }

    // _moveAbove and _moveBelow.
    private void MoveAbove(string source, string destination)
    {
        var entry = Take(source);
        _list.Insert(_list.FindIndex(item => item.Id == destination), entry);
    }

    private void MoveBelow(string source, string destination)
    {
        var entry = Take(source);
        _list.Insert(_list.FindIndex(item => item.Id == destination) + 1, entry);
    }

    private UserModEntry Take(string id)
    {
        var index = _list.FindIndex(item => item.Id == id);
        var entry = _list[index];
        _list.RemoveAt(index);
        return entry;
    }

    // btnOkClick: Options::save, then StartState after a change.
    private void Accept()
    {
        _application.SaveMods(_list);
        if (_application.Options.RestartNeeded) _application.Restart();
        else PopState();
    }

    // btnCancelClick: Options::reload = false and Options::load.
    private void Leave()
    {
        _application.Options.Reload();
        PopState();
    }
}
