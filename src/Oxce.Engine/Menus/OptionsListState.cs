using Oxce.Core.Options;
using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary>
/// What <c>OptionsControlsState</c> and <c>OptionsAdvancedState</c> have in common: a list of options in groups by their category, and the
/// three buttons that choose whose options it shows.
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
    private protected OptionsListState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth, string category,
        IReadOnlyList<string> categories)
        : base(context, application, origin, battleDepth)
    {
        _categories = categories;
        ListCategory = origin == OptionsOrigin.Battlescape ? BattlescapeCategory : category;

        OpenXcom = new TextButton(70, 16, 94, 8);
        Extended = new TextButton(70, 16, 168, 8);
        Other = new TextButton(70, 16, 242, 8);
        List = new TextList(200, 120, 94, 26);
        _owner.Selected = OpenXcom;

        Add(OpenXcom, "button", category);
        Add(Extended, "button", category);
        Add(Other, "button", category);
        Add(List, "optionLists", ListCategory);

        CenterAllSurfaces();

        SetOwner(OpenXcom, "STR_ENGINE_OXC");
        SetOwner(Extended, "STR_ENGINE_OXCE");
        SetOwner(Other, "STR_ENGINE_BOXCE");

        List.WordWrap = true;
        List.Selectable = true;
        List.SetBackground(Window);
        // Before the battlescape's theme, as in the reference.
        GroupColor = List.SecondaryColor;

        void SetOwner(TextButton button, string text)
        {
            button.SetText(Tr(text).Text);
            button.SetGroup(_owner);
            button.OnMousePress(_ => UpdateList(), InteractiveSurface.LeftButton);
        }
    }

    public TextButton OpenXcom { get; }

    public TextButton Extended { get; }

    public TextButton Other { get; }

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

    /// <summary><c>updateList</c>: the chosen owner's options, from the top.</summary>
    private protected virtual void UpdateList()
    {
        var owner = _owner.Selected == OpenXcom ? UserOptionOwner.OpenXcom : _owner.Selected == Extended ? UserOptionOwner.Extended : UserOptionOwner.Other;
        List.ClearList();
        _rows.Clear();
        foreach (var category in _categories)
        {
            var options = UserOptionCatalog.All
                .Where(info => info.Owner == owner && info.Category == category && info.Description.Length != 0 && IsListed(info)).ToList();
            if (options.Count == 0) continue;
            if (_rows.Count != 0) AddRow(null, "", "");
            AddRow(null, Tr(category).Text, "");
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

    /// <summary>A text of an option, where the port's own options have the port's own texts.</summary>
    private protected string OptionText(string id) => PortStrings.Get(text => Tr(text).Text, id);

    /// <summary>Whether the page is the one of this kind of option.</summary>
    private protected abstract bool IsListed(UserOptionInfo option);

    /// <summary>The draft's value as the list shows it.</summary>
    private protected abstract string ValueText(UserOptionInfo option);

    private protected virtual void Added(UserOptionInfo option, int row)
    {
    }
}
