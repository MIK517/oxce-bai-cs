using System.Globalization;
using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary>
/// <c>OptionsBaseState</c>: the frame of every options page, with the pages' buttons, the tooltip, OK, Cancel and the defaults. A page
/// that is not ported yet is refused by name over the open one.
/// </summary>
public abstract class OptionsBaseState : ScreenState
{
    public const string ControlsCode = "menu.options-controls-unsupported (Phase 8 branch 2 S12, OptionsControlsState)";
    public const string AdvancedCode = "menu.options-advanced-unsupported (Phase 8 branch 2 S12, OptionsAdvancedState)";

    internal const string Category = "optionsMenu";

    private readonly WidgetGroup<TextButton> _group = new();
    private TextButton? _page;
    private string _tooltip = "";

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application, whose options are being edited (<see cref="GameOptions.Begin"/>).</param>
    /// <param name="origin">The section of the game the options were opened from.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    protected OptionsBaseState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth = null)
        : base(context)
    {
        Application = application ?? throw new ArgumentNullException(nameof(application));
        (Origin, BattleDepth) = (origin, battleDepth);

        Window = new Window(this, 320, 200, 0, 0);
        Video = new TextButton(80, 16, 8, 8);
        Audio = new TextButton(80, 16, 8, 28);
        Controls = new TextButton(80, 16, 8, 48);
        Geoscape = new TextButton(80, 16, 8, 68);
        Battlescape = new TextButton(80, 16, 8, 88);
        Advanced = new TextButton(80, 16, 8, 108);
        Folders = new TextButton(80, 16, 8, 128);
        Ok = new TextButton(100, 16, 8, 176);
        Cancel = new TextButton(100, 16, 110, 176);
        Defaults = new TextButton(100, 16, 212, 176);
        Tooltip = new Text(305, 25, 8, 148);

        SetInterface(Category, battleDepth: battleDepth);

        Add(Window, "window", Category);
        foreach (var button in Pages) Add(button, "button", Category);
        Add(Ok, "button", Category);
        Add(Cancel, "button", Category);
        Add(Defaults, "button", Category);
        Add(Tooltip, "tooltip", Category);

        SetWindowBackground(Window, Category);

        SetPage(Video, "STR_VIDEO", () => new OptionsVideoState(Context, Application, Origin, BattleDepth));
        SetPage(Audio, "STR_AUDIO", () => Application.Mute
            ? new OptionsNoAudioState(Context, Application, Origin, BattleDepth)
            : new OptionsAudioState(Context, Application, Origin, BattleDepth));
        SetPage(Controls, "STR_CONTROLS", ControlsCode);
        SetPage(Geoscape, "STR_GEOSCAPE_UC", () => new OptionsGeoscapeState(Context, Application, Origin, BattleDepth));
        SetPage(Battlescape, "STR_BATTLESCAPE_UC", () => new OptionsBattlescapeState(Context, Application, Origin, BattleDepth));
        SetPage(Advanced, "STR_ADVANCED", AdvancedCode);
        SetPage(Folders, "STR_FOLDERS", () => new OptionsFoldersState(Context, Application, Origin, BattleDepth));

        Ok.SetText(Tr("STR_OK").Text);
        Ok.OnMouseClick(_ => Apply());
        Ok.OnKeyboardPress(_ => Apply(), Context.Keys["keyOk"]);

        Cancel.SetText(Tr("STR_CANCEL").Text);
        Cancel.OnMouseClick(_ => Leave());
        Cancel.OnKeyboardPress(_ => Leave(), Context.Keys["keyCancel"]);

        Defaults.SetText(Tr("STR_RESTORE_DEFAULTS").Text);
        Defaults.OnMouseClick(_ => Context.Screens!.Push(new OptionsDefaultsState(Context, this)));

        Tooltip.SetWordWrap(true);
    }

    public Window Window { get; }

    public TextButton Video { get; }

    public TextButton Audio { get; }

    public TextButton Controls { get; }

    public TextButton Geoscape { get; }

    public TextButton Battlescape { get; }

    public TextButton Advanced { get; }

    public TextButton Folders { get; }

    public TextButton Ok { get; }

    public TextButton Cancel { get; }

    public TextButton Defaults { get; }

    public Text Tooltip { get; }

    internal IGameApplication Application { get; }

    public OptionsOrigin Origin { get; }

    internal int? BattleDepth { get; }

    private TextButton[] Pages => [Video, Audio, Controls, Geoscape, Battlescape, Advanced, Folders];

    public override void Init()
    {
        base.Init();
        // Here and not in the constructor, as the page adds its own surfaces after it.
        if (Origin == OptionsOrigin.Battlescape) ApplyBattlescapeTheme(Category);
    }

    /// <summary>The player's new window size is the one the options have now.</summary>
    public override void Resize(ref int deltaX, ref int deltaY)
    {
        var settings = RequireDisplay().Settings;
        Application.Options.FollowWindow(settings.DisplayWidth, settings.DisplayHeight);
        base.Resize(ref deltaX, ref deltaY);
    }

    /// <summary><c>OptionsBaseState::restart</c>: the section the options were opened from, opened again with them.</summary>
    internal static void Reopen(ScreenContext context, IGameApplication application, OptionsOrigin origin)
    {
        if (origin == OptionsOrigin.Menu) context.Screens!.SetState(new MainMenuState(context, application));
        else application.ShowCampaign();
    }

    /// <summary><c>btnOkClick</c>.</summary>
    internal void Apply()
    {
        var display = RequireDisplay();
        var (width, height) = (display.BaseWidth, display.BaseHeight);
        var outcome = Application.Options.Apply(Origin);
        if (outcome == OptionsOutcome.Refused)
        {
            var refused = Application.Options.Refused;
            Context.Screens!.Push(ErrorMessageState.ForMenu(Context, PortStrings.Get(key => Tr(key).Text,
                refused.Count == 1 ? "PORT_CAMPAIGN_OPTION" : "PORT_CAMPAIGN_OPTIONS", GameOptions.CampaignCode, refused[0], refused.Count - 1), Palette, Origin));
            return;
        }
        Recenter(display.BaseWidth - width, display.BaseHeight - height);
        switch (outcome)
        {
            case OptionsOutcome.Restart:
                Application.Restart();
                break;
            case OptionsOutcome.ConfirmDisplay:
                Context.Screens!.Push(new OptionsConfirmState(Context, Application, Origin, BattleDepth));
                break;
            default:
                Reopen(Context, Application, Origin);
                break;
        }
    }

    /// <summary><c>setCategory</c>: the open page's button stays pressed.</summary>
    protected void SetCategory(TextButton page)
    {
        _group.Selected = _page = page;
        foreach (var button in Pages) button.SetGroup(_group);
    }

    /// <summary><c>setTooltip</c> with <c>txtTooltipIn</c> and <c>txtTooltipOut</c>: the text is shown while the pointer is over the surface.</summary>
    protected void AddTooltip(InteractiveSurface surface, string tooltip)
    {
        ArgumentNullException.ThrowIfNull(surface);
        surface.Tooltip = tooltip;
        surface.OnMouseIn(_ =>
        {
            _tooltip = surface.Tooltip;
            Tooltip.SetText(Tr(_tooltip).Text);
        });
        surface.OnMouseOut(_ =>
        {
            if (_tooltip == surface.Tooltip) Tooltip.SetText("");
        });
    }

    protected void Set(string id, bool value) => Application.Options.Set(id, value ? "true" : "false");

    protected void Set(string id, int value) => Application.Options.Set(id, value.ToString(CultureInfo.InvariantCulture));

    /// <summary>A button that stays pressed, with the tooltip of its text's key.</summary>
    protected void SetToggle(ToggleTextButton button, string text, bool pressed)
    {
        ArgumentNullException.ThrowIfNull(button);
        button.SetText(Tr(text).Text);
        button.SetPressed(pressed);
        AddTooltip(button, text + "_DESC");
    }

    /// <summary>The button of a flag.</summary>
    protected void SetToggle(ToggleTextButton button, string text, string id)
    {
        SetToggle(button, text, Application.Options.Draft.GetBool(id));
        button.OnMouseClick(_ => Set(id, button.IsPressed));
    }

    /// <summary>A list of texts with one selected; -1 selects none.</summary>
    protected void SetList(ComboBox list, IReadOnlyList<string> options, int selected, Action<int> choose, string tooltip)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(choose);
        list.SetOptions(options, translate: false);
        if (selected >= 0) list.SetSelected(selected);
        list.OnChange(_ => choose(list.Selected));
        AddTooltip(list, tooltip);
    }

    /// <summary>The list of the mouse button that drags a map, or none.</summary>
    protected void SetDragScroll(ComboBox list, string id) =>
        SetList(list, [Tr("STR_DISABLED").Text, Tr("STR_LEFT_MOUSE_BUTTON").Text, Tr("STR_MIDDLE_MOUSE_BUTTON").Text, Tr("STR_RIGHT_MOUSE_BUTTON").Text],
            Application.Options.Draft.GetInt(id), selected => Set(id, selected), "STR_DRAG_SCROLL_DESC");

    /// <summary>The slider of a number, whose ends may be either way round; every step of a drag counts.</summary>
    protected void SetSlider(Slider slider, string id, int minimum, int maximum, string tooltip)
    {
        ArgumentNullException.ThrowIfNull(slider);
        slider.SetRange(minimum, maximum);
        slider.SetValue(Application.Options.Draft.GetInt(id));
        slider.OnChange(_ => Set(id, slider.Value));
        AddTooltip(slider, tooltip);
    }

    // btnGroupPress: the page opens in this one's place, also the one that is open.
    private void SetPage(TextButton button, string text, Func<OptionsBaseState> open)
    {
        button.SetText(Tr(text).Text);
        button.OnMousePress(_ =>
        {
            PopState();
            Context.Screens!.Push(open());
        }, 1);
    }

    // A page whose slice is still to come.
    private void SetPage(TextButton button, string text, string code)
    {
        button.SetText(Tr(text).Text);
        button.OnMousePress(_ =>
        {
            _group.Selected = _page;
            button.Draw();
            _page?.Draw();
            Context.Screens!.Push(ErrorMessageState.ForUnsupported(this, code, Origin));
        }, 1);
    }

    private void Leave()
    {
        Application.Options.Cancel(Origin);
        PopState();
    }

    private Display RequireDisplay() => Context.Display ?? throw new InvalidOperationException("The options need the application's display.");
}
