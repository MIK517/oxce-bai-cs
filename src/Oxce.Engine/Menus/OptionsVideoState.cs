using System.Globalization;
using Oxce.Core.Options;
using Oxce.Core.Text;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary><c>OptionsVideoState</c>: the display's size and mode, the language, the filter, the two scales and the mouse capture.</summary>
public sealed class OptionsVideoState : OptionsBaseState
{
    private const string VideoCategory = "videoMenu";
    private const string ShaderFolder = "Shaders/";
    private const string ShaderExtension = "OpenGL.shader";

    /// <summary>The scales as the lists show them, with the option's value of each.</summary>
    private static readonly (string Name, DisplayScaleType Value)[] Scales =
    [
        ("1x", DisplayScaleType.Screen), ("2x", DisplayScaleType.ScreenDiv2), ("3x", DisplayScaleType.ScreenDiv3),
        ("4x", DisplayScaleType.ScreenDiv4), ("5x", DisplayScaleType.ScreenDiv5), ("6x", DisplayScaleType.ScreenDiv6),
        ("320x200", DisplayScaleType.Original), ("480x300", DisplayScaleType.Scale15X), ("640x400", DisplayScaleType.Scale2X),
        ("8x", DisplayScaleType.ScreenDiv8), ("10x", DisplayScaleType.ScreenDiv10),
    ];

    private static readonly string[] BuiltInFilters = ["useScaleFilter", "useHQXFilter", "useXBRZFilter"];

    private readonly IReadOnlyList<(int Width, int Height)> _modes;
    private readonly IReadOnlyList<(string Id, string Name)> _languages;

    // The shaders' paths, which the list has after "disabled" and the built-in filters.
    private readonly List<string> _shaders = [];

    // _resCurrent: the mode the arrows go on from; -1 when the size is below every mode.
    private int _mode;

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application, whose options are being edited (<see cref="GameOptions.Begin"/>).</param>
    /// <param name="origin">The section of the game the options were opened from.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    public OptionsVideoState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth = null)
        : base(context, application, origin, battleDepth)
    {
        SetCategory(Video);

        var displaySurface = new InteractiveSurface(110, 32, 94, 18);
        var resolutionTitle = new Text(114, 9, 94, 8);
        DisplayWidth = new TextEdit(this, 40, 17, 94, 26);
        var by = new Text(16, 17, 132, 26);
        DisplayHeight = new TextEdit(this, 40, 17, 144, 26);
        ResolutionUp = new ArrowButton(ArrowShape.BigUp, 14, 14, 186, 18);
        ResolutionDown = new ArrowButton(ArrowShape.BigDown, 14, 14, 186, 36);

        var languageTitle = new Text(114, 9, 94, 52);
        Language = new ComboBox(this, 104, 16, 94, 62);

        var filterTitle = new Text(114, 9, 206, 52);
        Filter = new ComboBox(this, 104, 16, 206, 62);

        var modeTitle = new Text(114, 9, 206, 22);
        DisplayMode = new ComboBox(this, 104, 16, 206, 32);

        var geoscapeTitle = new Text(114, 9, 94, 82);
        GeoscapeScale = new ComboBox(this, 104, 16, 94, 92);

        var battlescapeTitle = new Text(114, 9, 94, 112);
        BattlescapeScale = new ComboBox(this, 104, 16, 94, 122);

        var optionsTitle = new Text(114, 9, 206, 82);
        Letterbox = new ToggleTextButton(104, 16, 206, 92);
        LockMouse = new ToggleTextButton(104, 16, 206, 110);
        RootWindowedMode = new ToggleTextButton(104, 16, 206, 128);

        var draft = Application.Options.Draft;
        _modes = Application.GetDisplayModes();
        FindMode(draft);
        if (_modes.Count == 0)
        {
            ResolutionDown.SetVisible(false);
            ResolutionUp.SetVisible(false);
        }

        Add(displaySurface);
        Add(resolutionTitle, "text", VideoCategory);
        Add(DisplayWidth, "resolution", VideoCategory);
        Add(by, "resolution", VideoCategory);
        Add(DisplayHeight, "resolution", VideoCategory);
        Add(ResolutionUp, "button", VideoCategory);
        Add(ResolutionDown, "button", VideoCategory);

        Add(languageTitle, "text", VideoCategory);
        Add(filterTitle, "text", VideoCategory);

        Add(modeTitle, "text", VideoCategory);

        Add(optionsTitle, "text", VideoCategory);
        Add(Letterbox, "button", VideoCategory);
        Add(LockMouse, "button", VideoCategory);
        Add(RootWindowedMode, "button", VideoCategory);

        Add(Filter, "button", VideoCategory);
        Add(DisplayMode, "button", VideoCategory);

        Add(battlescapeTitle, "text", VideoCategory);
        Add(BattlescapeScale, "button", VideoCategory);

        Add(geoscapeTitle, "text", VideoCategory);
        Add(GeoscapeScale, "button", VideoCategory);

        Add(Language, "button", VideoCategory);
        CenterAllSurfaces();

        resolutionTitle.SetText(Tr("STR_DISPLAY_RESOLUTION").Text);
        AddTooltip(displaySurface, "STR_DISPLAY_RESOLUTION_DESC");

        SetSizeEdit(DisplayWidth, "displayWidth");
        by.SetAlign(TextHorizontalAlign.Center);
        by.SetBig();
        by.SetText("x");
        SetSizeEdit(DisplayHeight, "displayHeight");
        ShowSize(draft);

        ResolutionUp.OnMouseClick(_ => StepMode(_mode <= 0 ? _modes.Count - 1 : _mode - 1));
        ResolutionDown.OnMouseClick(_ => StepMode(_mode >= _modes.Count - 1 ? 0 : _mode + 1));

        modeTitle.SetText(Tr("STR_DISPLAY_MODE").Text);

        optionsTitle.SetText(Tr("STR_DISPLAY_OPTIONS").Text);

        SetToggle(Letterbox, "STR_LETTERBOXED", draft.GetBool("keepAspectRatio"));
        Letterbox.OnMouseClick(_ => Set("keepAspectRatio", Letterbox.IsPressed));
        SetToggle(LockMouse, "STR_LOCK_MOUSE", draft.GetBool("captureMouse"));
        LockMouse.OnMouseClick(_ => Set("captureMouse", LockMouse.IsPressed));
        SetToggle(RootWindowedMode, "STR_FIXED_WINDOW_POSITION", draft.GetBool("rootWindowedMode"));
        RootWindowedMode.OnMouseClick(_ =>
        {
            if (RootWindowedMode.IsPressed) Context.Screens!.Push(new SetWindowedRootState(Context, Application, Origin, this, BattleDepth));
            else Set("rootWindowedMode", false);
        });

        languageTitle.SetText(Tr("STR_DISPLAY_LANGUAGE").Text);
        _languages = Context.Content.ListLanguages();
        SetList(Language, [.. _languages.Select(static language => language.Name)],
            _languages.Select(static language => language.Id).ToList().IndexOf(draft.GetString("language")),
            selected => Application.Options.Set("language", _languages[selected].Id), "STR_DISPLAY_LANGUAGE_DESC");

        filterTitle.SetText(Tr("STR_DISPLAY_FILTER").Text);
        var filters = new List<string> { Tr("STR_DISABLED").Text, "Scale", "HQx", "xBRZ" };
        foreach (var file in Context.Content.ListFiles(ShaderFolder)
                     .Where(static file => file.Length > ShaderExtension.Length + 1 && file.EndsWith(ShaderExtension, StringComparison.OrdinalIgnoreCase))
                     .Order(NaturalOrder.Instance))
        {
            filters.Add(CapitalizeWords(file[..^(ShaderExtension.Length + 1)] + "*"));
            _shaders.Add(ShaderFolder + file);
        }
        SetList(Filter, filters, SelectedFilter(draft), ChooseFilter, "STR_DISPLAY_FILTER_DESC");

        SetList(DisplayMode, [Tr("STR_WINDOWED").Text, Tr("STR_FULLSCREEN").Text, Tr("STR_BORDERLESS").Text, Tr("STR_RESIZABLE").Text],
            draft.GetBool("fullscreen") ? 1 : draft.GetBool("borderless") ? 2 : draft.GetBool("allowResize") ? 3 : 0, selected =>
            {
                Set("fullscreen", selected == 1);
                Set("borderless", selected == 2);
                Set("allowResize", selected == 3);
            }, "STR_DISPLAY_MODE_DESC");

        geoscapeTitle.SetText(Tr("STR_GEOSCAPE_SCALE").Text);
        SetScales(GeoscapeScale, "geoscapeScale", "STR_GEOSCAPESCALE_SCALE_DESC");

        battlescapeTitle.SetText(Tr("STR_BATTLESCAPE_SCALE").Text);
        SetScales(BattlescapeScale, "battlescapeScale", "STR_BATTLESCAPE_SCALE_DESC");

        void SetSizeEdit(TextEdit edit, string id)
        {
            edit.SetAlign(TextHorizontalAlign.Center);
            edit.SetBig();
            edit.Constraint = TextEditConstraint.NumericPositive;
            edit.OnChange(_ =>
            {
                Set(id, ModUserOptions.ReadInteger(edit.Content));
                FindMode(Application.Options.Draft);
            });
        }

        void SetToggle(ToggleTextButton button, string text, bool pressed)
        {
            button.SetText(Tr(text).Text);
            button.SetPressed(pressed);
            AddTooltip(button, text + "_DESC");
        }

        void SetList(ComboBox list, IReadOnlyList<string> options, int selected, Action<int> choose, string tooltip)
        {
            list.SetOptions(options, translate: false);
            if (selected >= 0) list.SetSelected(selected);
            list.OnChange(_ => choose(list.Selected));
            AddTooltip(list, tooltip);
        }

        void SetScales(ComboBox list, string id, string tooltip)
        {
            // A value the reference does not know is shown as 320x200.
            var selected = Array.FindIndex(Scales, scale => (int)scale.Value == draft.GetInt(id));
            SetList(list, [.. Scales.Select(static scale => scale.Name)],
                selected >= 0 ? selected : Array.FindIndex(Scales, static scale => scale.Value == DisplayScaleType.Original),
                index => Set(id, (int)Scales[index].Value), tooltip);
        }
    }

    public TextEdit DisplayWidth { get; }

    public TextEdit DisplayHeight { get; }

    public ArrowButton ResolutionUp { get; }

    public ArrowButton ResolutionDown { get; }

    public ComboBox Language { get; }

    public ComboBox Filter { get; }

    public ComboBox DisplayMode { get; }

    public ComboBox GeoscapeScale { get; }

    public ComboBox BattlescapeScale { get; }

    public ToggleTextButton Letterbox { get; }

    public ToggleTextButton LockMouse { get; }

    public ToggleTextButton RootWindowedMode { get; }

    /// <summary>The window's new size is shown.</summary>
    public override void Resize(ref int deltaX, ref int deltaY)
    {
        base.Resize(ref deltaX, ref deltaY);
        ShowSize(Application.Options.Draft);
    }

    /// <summary>Ctrl+G, which the application has handled, changes the mouse capture's button too.</summary>
    public override void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.Handle(action);
        if (action is { Kind: InterfaceActionKind.KeyDown, Key: 'g' } && (Context.Modifiers & InputKeyModifiers.Control) != 0 && Context.Screens!.Top == this)
            LockMouse.SetPressed(Application.Options.Draft.GetBool("captureMouse"));
    }

    /// <summary><c>ucWords</c>: the first letter of each word in upper case, the hyphens and underscores as spaces.</summary>
    private static string CapitalizeWords(string text) => string.Create(text.Length, text, static (span, source) =>
    {
        var start = true;
        for (var index = 0; index < span.Length; index++)
        {
            var separator = index > 0 && (source[index] is ' ' or '-' or '_');
            span[index] = separator ? ' ' : start && char.IsAsciiLetterLower(source[index]) ? (char)(source[index] - 32) : source[index];
            start = separator;
        }
    });

    private void Set(string id, bool value) => Application.Options.Set(id, value ? "true" : "false");

    private void Set(string id, int value) => Application.Options.Set(id, value.ToString(CultureInfo.InvariantCulture));

    // The first mode, from the largest, that is not larger than the size chosen.
    private void FindMode(UserOptions options)
    {
        var (width, height) = (options.GetInt("displayWidth"), options.GetInt("displayHeight"));
        _mode = -1;
        for (var index = 0; index < _modes.Count && _mode < 0; index++)
        {
            if (_modes[index].Width < width || (_modes[index].Width == width && _modes[index].Height <= height)) _mode = index;
        }
    }

    private void StepMode(int mode)
    {
        _mode = mode;
        Set("displayWidth", _modes[mode].Width);
        Set("displayHeight", _modes[mode].Height);
        ShowSize(Application.Options.Draft);
    }

    private void ShowSize(UserOptions options)
    {
        DisplayWidth.SetText(options.GetInt("displayWidth").ToString(CultureInfo.InvariantCulture));
        DisplayHeight.SetText(options.GetInt("displayHeight").ToString(CultureInfo.InvariantCulture));
    }

    private int SelectedFilter(UserOptions options)
    {
        if (options.GetBool("useOpenGL"))
        {
            // The paths are the files' in lower case, so the option's default names none of them, as in the reference.
            var shader = _shaders.IndexOf(options.GetString("useOpenGLShader"));
            return shader < 0 ? 0 : BuiltInFilters.Length + 1 + shader;
        }
        return Array.FindIndex(BuiltInFilters, options.GetBool) + 1;
    }

    private void ChooseFilter(int selected)
    {
        var shader = selected - BuiltInFilters.Length - 1;
        Set("useOpenGL", shader >= 0);
        for (var index = 0; index < BuiltInFilters.Length; index++) Set(BuiltInFilters[index], index == selected - 1);
        if (shader >= 0) Application.Options.Set("useOpenGLShader", _shaders[shader]);
    }
}
