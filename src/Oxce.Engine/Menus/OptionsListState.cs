using Oxce.Core.Options;
using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary>
/// What <c>OptionsControlsState</c> and <c>OptionsAdvancedState</c> have in common: a list of options in groups by their category, and the
/// buttons that choose whose options it shows: the reference's three, and a fourth for the port's own on a page that lists some.
/// </summary>
public abstract class OptionsListState : OptionsBaseState
{
    private const string BattlescapeCategory = "battlescape";

    private readonly WidgetGroup<TextButton> _owner = new();
    private readonly IReadOnlyList<string> _categories;

    // The option of each text row; null for a group's title and the empty row before it.
    private readonly List<UserOptionInfo?> _rows = [];

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application, whose options are being edited (<see cref="GameOptions.Begin"/>).</param>
    /// <param name="origin">The section of the game the options were opened from.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    /// <param name="category">The page's interface category.</param>
    /// <param name="categories">The options' categories in the order of their groups.</param>
    /// <param name="port">Whether the page has the button of the port's own options.</param>
    private protected OptionsListState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth, string category,
        IReadOnlyList<string> categories, bool port = false)
        : base(context, application, origin, battleDepth)
    {
        _categories = categories;
        ListCategory = origin == OptionsOrigin.Battlescape ? BattlescapeCategory : category;

        // Four take the room of the reference's three.
        var (width, step) = port ? (53, 55) : (70, 74);
        OpenXcom = new TextButton(width, 16, 94, 8);
        Extended = new TextButton(width, 16, 94 + step, 8);
        Other = new TextButton(width, 16, 94 + 2 * step, 8);
        if (port) Port = new TextButton(width, 16, 94 + 3 * step, 8);
        List = new TextList(200, 120, 94, 26);
        _owner.Selected = OpenXcom;

        Add(OpenXcom, "button", category);
        Add(Extended, "button", category);
        Add(Other, "button", category);
        if (Port is not null) Add(Port, "button", category);
        Add(List, "optionLists", ListCategory);

        CenterAllSurfaces();

        SetOwner(OpenXcom, "STR_ENGINE_OXC");
        SetOwner(Extended, "STR_ENGINE_OXCE");
        SetOwner(Other, "STR_ENGINE_BOXCE");
        if (Port is not null) SetOwner(Port, "PORT_ENGINE");

        List.WordWrap = true;
        List.Selectable = true;
        List.SetBackground(Window);
        // Before the battlescape's theme, as in the reference.
        GroupColor = List.SecondaryColor;

        void SetOwner(TextButton button, string text)
        {
            button.SetText(OptionText(text));
            button.SetGroup(_owner);
            button.OnMousePress(_ => UpdateList(), InteractiveSurface.LeftButton);
        }
    }

    public TextButton OpenXcom { get; }

    public TextButton Extended { get; }

    public TextButton Other { get; }

    /// <summary>The port's own options; null on a page that has none.</summary>
    public TextButton? Port { get; }

    public TextList List { get; }

    /// <summary>The category of the list's colours: the battlescape's own over a battle.</summary>
    private protected string ListCategory { get; }

    private protected byte GroupColor { get; }

    public override void Init()
    {
        base.Init();
        UpdateList();
    }

    /// <summary><c>getControl</c> and <c>getSetting</c>: the option of a text row; null for a title, an empty row or none.</summary>
    public UserOptionInfo? OptionAt(int row) => row >= 0 && row < _rows.Count ? _rows[row] : null;

    /// <summary>Whose options are shown.</summary>
    private protected UserOptionOwner Owner => _owner.Selected == OpenXcom ? UserOptionOwner.OpenXcom : _owner.Selected == Extended ? UserOptionOwner.Extended
        : _owner.Selected == Other ? UserOptionOwner.Other : UserOptionOwner.Port;

    /// <summary><c>updateList</c>: the chosen owner's options, from the top.</summary>
    private protected virtual void UpdateList()
    {
        var owner = Owner;
        List.ClearList();
        _rows.Clear();
        foreach (var category in _categories)
        {
            var options = UserOptionCatalog.All
                .Where(info => info.Owner == owner && info.Category == category && info.Description.Length != 0 && IsListed(info)).ToList();
            if (options.Count == 0) continue;
            if (_rows.Count != 0) AddRow(null, "", "");
            AddRow(null, OptionText(category), "");
            List.SetCellColor(List.LastRowIndex, 0, GroupColor);
            foreach (var option in options)
            {
                AddRow(option, OptionText(option.Description), ValueText(option));
                Added(option, List.LastRowIndex);
            }
        }

        void AddRow(UserOptionInfo? option, string name, string value)
        {
            List.AddRow(name, value);
            _rows.Add(option);
        }
    }

    /// <summary>Whether the page is the one of this kind of option.</summary>
    private protected abstract bool IsListed(UserOptionInfo option);

    /// <summary>The draft's value as the list shows it.</summary>
    private protected abstract string ValueText(UserOptionInfo option);

    private protected virtual void Added(UserOptionInfo option, int row)
    {
    }
}
