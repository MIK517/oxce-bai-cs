using System.Collections.Immutable;
using Oxce.Core.Diagnostics;
using Oxce.Core.Graphics;
using Oxce.Core.Text;
using Oxce.Engine.Audio;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Widgets;

/// <summary>
/// What every screen of the layer reads (the reference's <c>Game</c> as <c>State</c> uses it): the presentation
/// projection, the language (absent until the app loads one) and the base resolution, which the <see cref="Widgets.Display"/> changes.
/// </summary>
public sealed class ScreenContext(RuntimePresentationContent content, RuntimeLanguage? language = null)
{
    /// <summary>Screen::ORIGINAL_WIDTH and ORIGINAL_HEIGHT: the size a centred state is laid out in.</summary>
    public const int OriginalWidth = 320;
    public const int OriginalHeight = 200;

    /// <summary>The loaded content. <see cref="ScreenApp.SetContent"/> sets it once the start screen's load is done; before, it is empty.</summary>
    public RuntimePresentationContent Content { get; internal set; } = content ?? throw new ArgumentNullException(nameof(content));

    public RuntimeLanguage? Language { get; set; } = language;

    public int BaseWidth { get; set; } = OriginalWidth;

    public int BaseHeight { get; set; } = OriginalHeight;

    /// <summary>
    /// The game cursor's colour (Cursor's <c>_color</c>, 0 at start), which a new state starts from and
    /// <see cref="ScreenState.Init"/> sets; the compositor's <see cref="Cursor"/> takes it.
    /// </summary>
    public int CursorColor { get; set; }

    /// <summary>The game cursor's position (State::getCursorX and getCursorY), which a <see cref="ScreenCompositor"/> sets.</summary>
    public Func<(int X, int Y)>? CursorPosition { get; set; }

    /// <summary>
    /// The action map of the key options (ADR 0051), which the app sets from the options; a screen hooks a key by its
    /// option (<c>Keys["keyOk"]</c>).
    /// </summary>
    public KeyBindings Keys { get; set; } = KeyBindings.Defaults;

    /// <summary>SDL_GetMouseState's buttons, one bit per SDL 1.2 button (<see cref="InterfaceAction.ButtonMask"/>), which the app keeps.</summary>
    public uint HeldButtons { get; set; }

    /// <summary>SDL_GetModState: the modifiers of the last key event, which the app keeps.</summary>
    public Input.InputKeyModifiers Modifiers { get; set; }

    /// <summary>SDL_GetKeyState: the codes of the keys that are down, which the app keeps.</summary>
    public ISet<uint> HeldKeys { get; } = new HashSet<uint>();

    /// <summary>Whether the key of a key option is down now.</summary>
    public bool IsHeld(string option) => Keys[option] is not 0 and var code && HeldKeys.Contains(unchecked((uint)code));

    /// <summary>
    /// The reference's <c>slowTick</c> in milliseconds, which the widgets' timers (a window's popup) read; the system's
    /// tick count unless a test or the app's loop gives its own.
    /// </summary>
    public Func<long> Clock { get; set; } = static () => Environment.TickCount64;

    /// <summary>SDL_GetTicks: milliseconds since start, which no debug speed slows, unlike <see cref="Clock"/>. The app sets it.</summary>
    public Func<uint> Ticks { get; set; } = static () => unchecked((uint)Environment.TickCount64);

    /// <summary>The client's sounds (ADR 0057); absent without <see cref="ScreenApp.UseAudio"/>, and nothing is heard or logged then.</summary>
    public AudioService? Audio { get; set; }

    /// <summary>
    /// Window::popup's sound: one of <c>Window::soundPopup</c>, chosen by <c>RNG::seedless(0, 2)</c>, played when an
    /// unmuted window starts its popup. <see cref="ScreenApp.UseAudio"/> sets it.
    /// </summary>
    public Action? WindowPopupSound { get; set; }

    /// <summary>
    /// TextButton::soundPress (<c>BUTTON_PRESS</c>), played when a button outside a group is pressed;
    /// <see cref="ScreenApp.UseAudio"/> sets it.
    /// </summary>
    public Action? ButtonPressSound { get; set; }

    /// <summary>CrossPlatform::flashWindow: asks for the player's attention when the load is over. The host sets it.</summary>
    public Action? FlashWindow { get; set; }

    /// <summary>SDL_WarpMouse: puts the system's pointer at a place of the window, in the window's pixels. The host sets it.</summary>
    public Action<int, int>? WarpMouse { get; set; }

    /// <summary>LoadGameState::think's emptied event queue: what the player pressed during a long step is dropped. The app sets it.</summary>
    public Action? DiscardInput { get; set; }

    /// <summary>Told of what goes to the log and to no player.</summary>
    public IDiagnosticSink Diagnostics { get; set; } = NullDiagnosticSink.Instance;

    /// <summary>
    /// <c>Options::keyboardMode</c>: <see langword="true"/> for <c>KEYBOARD_ON</c> (the default; a text edit types at its
    /// caret), <see langword="false"/> for <c>KEYBOARD_OFF</c> (the arrow keys pick and add characters). <see cref="ScreenApp"/>
    /// sets it from the options.
    /// </summary>
    public bool KeyboardOn { get; set; } = true;

    /// <summary>
    /// <c>SDL_EnableKeyRepeat</c> as a text edit calls it: <see langword="true"/> when it takes the focus (the default delay
    /// and interval), <see langword="false"/> when it loses it. <see cref="ScreenApp"/> sets it, and drops the repeated presses otherwise.
    /// </summary>
    public Action<bool>? KeyRepeat { get; set; }

    /// <summary>
    /// Screen::setPalette as <c>State::init</c> calls it: the <see cref="ScreenCompositor"/> sets it to its own when it is
    /// created; nothing receives the palette without one.
    /// </summary>
    public Action<IndexedPalette>? ScreenPalette { get; set; }

    /// <summary>
    /// <c>State::init</c>'s cursor: it takes the state's palette and colour and is drawn. The <see cref="ScreenCompositor"/>
    /// sets it; without one there is no cursor.
    /// </summary>
    public Action<IndexedPalette, byte>? InitCursor { get; set; }

    /// <summary>
    /// State::setModPalette: the cursor takes a state's palette and is drawn again whenever the state sets one (its
    /// standard or custom palette, at init or later, top or not). The <see cref="ScreenCompositor"/> sets it.
    /// </summary>
    public Action<IndexedPalette>? ModPalette { get; set; }

    /// <summary>
    /// The live interface options every text reads at draw time (<c>Options::debugUi</c>), handed down
    /// <see cref="Surface.InitText(RuntimeFont, RuntimeFont, RuntimeLanguage, UiOptions)"/>.
    /// </summary>
    public UiOptions Ui { get; } = new();

    /// <summary>
    /// The palettes that a battle's environment changes (<c>BattlescapeState</c>'s palette transformations), by name, for every screen that takes one while the battle lasts. The
    /// reference changes the mod's own palettes and puts them back; here the content stays as it is.
    /// </summary>
    public IReadOnlyDictionary<string, ImmutableArray<Rgba32>> ChangedPalettes { get; set; } = ImmutableDictionary<string, ImmutableArray<Rgba32>>.Empty;

    /// <summary>BattlescapeState::resetPalettes: the battle, or its screen, is gone, and the palettes that its environment changed are the content's again.</summary>
    public void ResetPalettes() => ChangedPalettes = ImmutableDictionary<string, ImmutableArray<Rgba32>>.Empty;

    /// <summary>Mod::getPalette, with the battle's changes.</summary>
    internal ImmutableArray<Rgba32> PaletteColors(string name) => ChangedPalettes.TryGetValue(name, out var changed) ? changed : Content.GetPalette(name).Colors;

    /// <summary>
    /// The reference's <c>Game::getScreen</c> as a state reaches it: the base resolution and the reset a state asks for
    /// (<c>updateScale(..., true)</c>, <c>resetDisplay(false)</c>). A <see cref="Widgets.Display"/> made for this context
    /// sets it, so there is one per context as the reference has one screen per game; absent without one.
    /// </summary>
    public Display? Display { get; set; }

    /// <summary>
    /// The reference's <c>Game</c> as a state pushes and pops through it (<c>_game->popState()</c>): the
    /// <see cref="ScreenCompositor"/> made for this context sets it; absent without one.
    /// </summary>
    public ScreenCompositor? Screens { get; set; }

    /// <summary>Screen::getDX: the horizontal offset of a centred state.</summary>
    public int DX => (BaseWidth - OriginalWidth) / 2;

    /// <summary>Screen::getDY.</summary>
    public int DY => (BaseHeight - OriginalHeight) / 2;
}

/// <summary>
/// The reference's <c>State</c> (State.cpp) for the screens built on the layer: the surfaces in Z order, which the
/// screen adds as <c>State::add</c> does (the state's palette, the text resources, and an interface element's position,
/// size, colours and border), the palette chosen by <c>setInterface</c> and the state palette calls, centring, the
/// battlescape theme, and the actions handed to the surfaces from the top. Drawing the stack is the
/// <see cref="ScreenCompositor"/>'s.
/// </summary>
public abstract class ScreenState
{
    private const string GeoscapePalette = "PAL_GEOSCAPE";
    private const string NullRuleName = "STR_NULL";
    private const int BackgroundPalettePosition = 224;
    private const int BackgroundPaletteColors = 16;

    private readonly List<Surface> _surfaces = [];
    private readonly Rgba32[] _palette = new Rgba32[IndexedPalette.ColorCount];
    private IndexedPalette? _paletteView;

    protected ScreenState(ScreenContext context)
    {
        Context = context ?? throw new ArgumentNullException(nameof(context));
        CursorColor = Context.CursorColor;
    }

    public ScreenContext Context { get; }

    /// <summary>State::isScreen: a full screen hides the states below it; a window's popup toggles it.</summary>
    public bool IsScreen { get; private set; } = true;

    /// <summary>The surfaces in the order they were added, which is the order they are drawn in.</summary>
    public IReadOnlyList<Surface> Surfaces => _surfaces;

    /// <summary>State::hasOnlyOneScrollableTextList: exactly one text list has more physical rows than it shows.</summary>
    public bool HasOnlyOneScrollableTextList() => _surfaces.Count(static s => s is TextList list && list.PhysicalRowCount > list.VisibleRows) == 1;

    /// <summary>The state's interface rule after <see cref="SetInterface"/>, and its parent.</summary>
    public RuntimeInterface? Interface { get; private set; }

    public RuntimeInterface? InterfaceParent { get; private set; }

    /// <summary>State::setModal's surface: while set, only it receives actions.</summary>
    public InteractiveSurface? Modal { get; private set; }

    /// <summary>
    /// The cursor colour the palette choice sets (State::_cursorColor), the cursor's colour when the state was built
    /// until then, as State's constructor takes it.
    /// </summary>
    public int CursorColor { get; private set; }

    /// <summary>State::getPalette: all black until a palette is set.</summary>
    public IndexedPalette Palette => _paletteView ??= new IndexedPalette(_palette);

    public void ToggleScreen() => IsScreen = !IsScreen;

    /// <summary>
    /// State::_customSound: the sound of <c>GEO.CAT</c> that the state opens with in place of its interface's and its windows'; null or <see cref="RuntimeInterfaceSounds.None"/>, a rule's -1, for none of its own. A constructor sets it.
    /// </summary>
    protected int? CustomSound { get; set; }

    // State::_soundPlayed.
    private bool _soundPlayed;

    /// <summary>
    /// State::init: the screen takes the state's palette (<see cref="ScreenContext.ScreenPalette"/>, also when another
    /// state calls this directly), the cursor its palette and colour (<see cref="ScreenContext.InitCursor"/>) and every window
    /// is invalidated. The first time the state's own sound is played (<see cref="CustomSound"/>, else its interface's), and its windows then open
    /// without theirs. Then its interface's music, each time. The fps counter's palette is branch 11's.
    /// </summary>
    public virtual void Init()
    {
        Context.ScreenPalette?.Invoke(Palette);
        Context.CursorColor = CursorColor;
        Context.InitCursor?.Invoke(Palette, unchecked((byte)CursorColor));
        var muteWindows = false;
        if (!_soundPlayed)
        {
            _soundPlayed = true;
            // The reference's callers leave _customSound null for Mod::NO_SOUND.
            if (((CustomSound is RuntimeInterfaceSounds.None ? null : CustomSound) ?? Interface?.Sound) is { } sound && sound != RuntimeInterfaceSounds.None)
            {
                // Also when the sound is missing or the game mute, as the reference has a silent one then.
                muteWindows = true;
                Context.Audio?.Play(AudioService.GeoscapeSet, sound, wanted: IsOnStack);
            }
        }
        foreach (var surface in _surfaces)
        {
            if (surface is not Window window) continue;
            if (muteWindows) window.Mute();
            window.Invalidate();
        }
        if (Interface is { Music.Length: > 0 }) Context.Audio?.PlayMusic(Interface.Music);
    }

    /// <summary>Whether the state is still open, for a sound of its own that has to be loaded first (ADR 0057).</summary>
    protected bool IsOnStack() => Context.Screens is not { } screens || screens.States.Contains(this);

    /// <summary>
    /// State::setWindowBackground: the background <paramref name="category"/>'s interface gives, its researched upgrade
    /// first. <paramref name="isResearched"/> is <see langword="null"/> without a saved game and answers
    /// <see langword="false"/> for a research the rules do not define.
    /// </summary>
    public void SetWindowBackground(Window window, string category, Func<string, bool>? isResearched = null) =>
        SetWindowBackgroundImage(window, Context.Content.GetInterface(category).GetBackgroundImage(isResearched));

    /// <summary>State::setWindowBackgroundImage: the window's background is the named surface (Mod::getSurface).</summary>
    public void SetWindowBackgroundImage(Window window, string image)
    {
        ArgumentNullException.ThrowIfNull(window);
        window.SetBackground(Context.Content.GetSurface(image));
    }

    /// <summary>State::tr: the language's string.</summary>
    public LocalizedText Tr(string id) => RequireLanguage().GetString(id);

    /// <summary>State::tr with a number: the quantity form.</summary>
    public LocalizedText Tr(string id, uint n) => RequireLanguage().GetString(id, n);

    /// <summary>State::tr with a soldier gender: the <c>_FEMALE</c> or <c>_MALE</c> form.</summary>
    public LocalizedText Tr(string id, bool female) => RequireLanguage().GetString(id, female);

    /// <summary>State::trAlt: <paramref name="id"/> with <c>_</c><paramref name="alt"/> for an alternative above 0.</summary>
    public LocalizedText TrAlt(string id, int alt) => RequireLanguage().GetString(alt > 0 ? $"{id}_{alt}" : id);

    /// <summary>
    /// State::getCursorX and getCursorY: the game cursor's position, the compositor's <see cref="Cursor"/>. A context
    /// without a compositor has no cursor: <see cref="NotSupportedException"/>.
    /// </summary>
    public (int X, int Y) CursorPosition() => (Context.CursorPosition
        ?? throw new NotSupportedException("The game cursor is the compositor's; this screen's context has none."))();

    /// <summary>State::setModal.</summary>
    public void SetModal(InteractiveSurface? surface) => Modal = surface;

    /// <summary>
    /// <c>_game->popState()</c>: the top state leaves the context's stack. A state without a compositor, which has no game
    /// to pop from, is refused.
    /// </summary>
    protected void PopState() => (Context.Screens ?? throw new InvalidOperationException(
        "A state pops only from the stack of its context's compositor.")).Pop();

    /// <summary>State::add: the surface takes the state's palette and the text resources, and is drawn above the others.</summary>
    public void Add(Surface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        RefuseLegacy();
        surface.SetPalette(Palette);
        InitText(surface);
        HookWidgets(surface);
        _surfaces.Add(surface);
    }

    /// <summary>
    /// The reference's press sound and slowTick are global and a widget finds its state by itself; here an added widget takes the
    /// screen's, with the buttons and lists inside it, which are never added. The slider's thumb is never handed actions, so
    /// its sound is for parity only.
    /// </summary>
    private void HookWidgets(Surface surface)
    {
        switch (surface)
        {
            case TextButton button:
                button.PressSound = PlayButtonPress;
                break;
            case ArrowButton arrow:
                arrow.Clock = ReadClock;
                break;
            case TextList list:
                HookList(list);
                break;
            case ComboBox comboBox:
                comboBox.Button.PressSound = PlayButtonPress;
                HookList(comboBox.List);
                break;
            case Slider slider:
                slider.Button.PressSound = PlayButtonPress;
                break;
        }

        void HookList(TextList list)
        {
            list.Up.Clock = ReadClock;
            list.Down.Clock = ReadClock;
            list.HasOnlyOneScrollableTextList = HasOnlyOneScrollableTextList;
            list.CursorPosition = CursorPosition;
        }

        void PlayButtonPress() => Context.ButtonPressSound?.Invoke();

        long ReadClock() => Context.Clock();
    }

    /// <summary>
    /// State::add with an interface element: when the category's rule has element <paramref name="id"/>, a surface with
    /// a <paramref name="parent"/> takes its size (both set) and its position relative to the parent's (both set); any
    /// interactive surface takes its TFTD mode, and any surface its set colour, secondary colour and border.
    /// </summary>
    public void Add(Surface surface, string id, string category, Surface? parent = null)
    {
        ArgumentNullException.ThrowIfNull(surface);
        RefuseLegacy();
        surface.SetPalette(Palette);
        surface.InterfaceId = id;
        if (FindInterface(category, error: false)?.TryGetElement(id) is { } element)
        {
            if (parent is not null && element.Width is { } width && element.Height is { } height)
            {
                surface.SetWidth(width);
                surface.SetHeight(height);
            }
            if (parent is not null && element.X is { } x && element.Y is { } y)
            {
                surface.SetX(parent.X + x);
                surface.SetY(parent.Y + y);
            }
            if (surface is InteractiveSurface interactive) interactive.TftdMode = element.TftdMode;
            if (element.Color is { } color) surface.SetColor(unchecked((byte)color));
            if (element.Color2 is { } color2) surface.SetSecondaryColor(unchecked((byte)color2));
            if (element.Border is { } border) surface.SetBorderColor(unchecked((byte)border));
        }
        if (surface is BattlescapeButton button)
        {
            // The reference copies from the parent unchecked.
            button.Copy(parent ?? throw new ArgumentException("A battlescape button is added with the parent it is cut from.", nameof(parent)));
            button.InitSurfaces();
        }
        InitText(surface);
        HookWidgets(surface);
        _surfaces.Add(surface);
    }

    /// <summary>
    /// State::setInterface: the category's rule (and its parent) pick the palette, the parent's when the rule names
    /// none, <c>PAL_GEOSCAPE</c> without either, and the <c>palette</c> element's colour (<c>color2</c> with
    /// <paramref name="alterPalette"/>) the background block; a battle's screen takes the palette of its depth instead.
    /// </summary>
    public void SetInterface(string category, bool alterPalette = false, int? battleDepth = null)
    {
        var backgroundBlock = -1;
        var palette = GeoscapePalette;
        Interface = FindInterface(category, error: true);
        if (Interface is not null)
        {
            InterfaceParent = FindInterface(Interface.Parent, error: true);
            palette = Interface.Palette;
            var element = Interface.TryGetElement("palette");
            if (InterfaceParent is not null)
            {
                element ??= InterfaceParent.TryGetElement("palette");
                if (palette.Length == 0) palette = InterfaceParent.Palette;
            }
            if ((alterPalette ? element?.Color2 : element?.Color) is { } color) backgroundBlock = color;
        }

        if (battleDepth is { } depth)
            SetPaletteByDepth(depth);
        else
            SetStandardPalette(palette.Length == 0 ? GeoscapePalette : palette, backgroundBlock);
    }

    /// <summary>
    /// <c>SavedBattleGame::setPaletteByDepth</c>: <c>PAL_BATTLESCAPE</c> at depth 0, <c>PAL_BATTLESCAPE_&lt;depth&gt;</c> below
    /// the surface.
    /// </summary>
    public void SetPaletteByDepth(int depth) =>
        SetStandardPalette(depth == 0 ? RuntimePalettes.Battlescape : $"{RuntimePalettes.Battlescape}_{depth}");

    /// <summary>State::setStatePalette: replaces <paramref name="colors"/>.Length colours from <paramref name="first"/>.</summary>
    public void SetStatePalette(ReadOnlySpan<Rgba32> colors, int first)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(first);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(colors.Length, IndexedPalette.ColorCount - first);
        colors.CopyTo(_palette.AsSpan(first));
        _paletteView = null;
    }

    /// <summary>
    /// State::setStandardPalette: the named palette, the cursor colour of its kind, and with
    /// <paramref name="backgroundBlock"/> other than -1 that block of <c>BACKPALS.DAT</c> over colours 224 to 239.
    /// The block number is truncated to a byte as <c>Palette::blockOffset</c> takes it; a block past the file's 128
    /// colours, which the reference reads past its array for, is refused.
    /// </summary>
    public void SetStandardPalette(string palette, int backgroundBlock = -1)
    {
        var standard = Context.PaletteColors(palette);
        // Every game palette has 256 colours; the reference reads past a shorter one's array (BACKPALS.DAT's 128).
        if (standard.Length != IndexedPalette.ColorCount)
            throw new InvalidOperationException($"Palette '{palette}' has {standard.Length} colours, not {IndexedPalette.ColorCount}.");
        SetStatePalette(standard.AsSpan(), 0);
        var constants = Context.Content.Constants;
        CursorColor = palette switch
        {
            "PAL_GEOSCAPE" => constants.GeoscapeCursor,
            "PAL_BASESCAPE" => constants.BasescapeCursor,
            "PAL_UFOPAEDIA" => constants.UfopaediaCursor,
            "PAL_GRAPHS" => constants.GraphsCursor,
            _ => constants.BattlescapeCursor,
        };
        if (backgroundBlock != -1) SetBackgroundPalette(backgroundBlock);
        Context.ModPalette?.Invoke(Palette);
    }

    /// <summary>State::setStatePalette with a whole palette: another state's, as a message takes it from the state below.</summary>
    public void SetStatePalette(IndexedPalette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        for (var index = 0; index < IndexedPalette.ColorCount; index++) _palette[index] = palette[(byte)index];
        _paletteView = null;
    }

    /// <summary>A block of <c>BACKPALS.DAT</c> over colours 224 to 239, as <see cref="SetStandardPalette"/> describes it.</summary>
    protected void SetBackgroundPalette(int block)
    {
        var offset = unchecked((byte)(unchecked((byte)block) * 16));
        var colors = Context.PaletteColors(RuntimePalettes.BackgroundPalettes);
        if (offset + BackgroundPaletteColors > colors.Length)
            throw new InvalidOperationException(
                $"Background palette block {block} is outside '{RuntimePalettes.BackgroundPalettes}' of {colors.Length} colours.");
        SetStatePalette(colors.AsSpan(offset, BackgroundPaletteColors), BackgroundPalettePosition);
    }

    /// <summary>State::setCustomPalette: all 256 colours and the cursor colour.</summary>
    public void SetCustomPalette(ReadOnlySpan<Rgba32> colors, int cursorColor)
    {
        if (colors.Length != IndexedPalette.ColorCount)
            throw new ArgumentException($"A custom palette has {IndexedPalette.ColorCount} colours.", nameof(colors));
        SetStatePalette(colors, 0);
        CursorColor = cursorColor;
        Context.ModPalette?.Invoke(Palette);
    }

    /// <summary>State::centerAllSurfaces: moves a 320x200 layout to the middle of the base resolution.</summary>
    public void CenterAllSurfaces()
    {
        foreach (var surface in _surfaces)
        {
            surface.SetX(surface.X + Context.DX);
            surface.SetY(surface.Y + Context.DY);
        }
    }

    /// <summary>State::lowerAllSurfaces: down by half the vertical offset.</summary>
    public void LowerAllSurfaces()
    {
        foreach (var surface in _surfaces) surface.SetY(surface.Y + Context.DY / 2);
    }

    /// <summary>
    /// State::applyBattlescapeTheme: every surface takes <c>mainMenu</c>'s <c>battlescapeTheme</c> colour and high
    /// contrast, and the widget's own part (<see cref="Surface.ApplyBattlescapeTheme"/>) with the category's alternate
    /// background, <c>TAC00.SCR</c> when it names none.
    /// </summary>
    public void ApplyBattlescapeTheme(string category)
    {
        var content = Context.Content;
        var element = content.GetInterface("mainMenu").GetElement("battlescapeTheme");
        var background = content.GetInterface(category).AlternateBackgroundImage;
        if (background.Length == 0) background = "TAC00.SCR";
        foreach (var surface in _surfaces)
        {
            // An unset colour is INT_MAX in the reference, which setColor(Uint8) truncates to 255.
            surface.SetColor(unchecked((byte)(element.Color ?? int.MaxValue)));
            surface.SetHighContrast(true);
            surface.ApplyBattlescapeTheme(element, () => content.GetSurface(background));
        }
    }

    /// <summary>State::think.</summary>
    public virtual void Think()
    {
        foreach (var surface in _surfaces) surface.Think();
    }

    /// <summary>State::handle: the modal surface alone, or every interactive surface from the top.</summary>
    public virtual void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (Modal is not null)
        {
            Modal.Handle(action);
            return;
        }
        for (var index = _surfaces.Count - 1; index >= 0; index--)
        {
            if (_surfaces[index] is InteractiveSurface interactive) interactive.Handle(action);
        }
    }

    /// <summary>The surfaces take the language's fonts again, for a state that stays while the language changes.</summary>
    protected void InitTexts() => _surfaces.ForEach(InitText);

    /// <summary>State::redrawText: the texts, text buttons, text edits and text lists drawn again at once.</summary>
    public void RedrawText()
    {
        foreach (var surface in _surfaces)
        {
            if (surface is Text or TextButton or TextEdit or TextList) surface.Draw();
        }
    }

    /// <summary>State::blit: every surface in the order added.</summary>
    public virtual void Blit(IndexedSurface target)
    {
        foreach (var surface in _surfaces) surface.Blit(target);
    }

    public void HideAll()
    {
        foreach (var surface in _surfaces) surface.Hidden = true;
    }

    public void ShowAll()
    {
        foreach (var surface in _surfaces) surface.Hidden = false;
    }

    /// <summary>State::resetAll: unpresses every interactive surface.</summary>
    public void ResetAll()
    {
        foreach (var surface in _surfaces)
        {
            if (surface is InteractiveSurface interactive) interactive.Unpress();
        }
    }

    /// <summary>State::resize: by default the surfaces move by half the change (State::recenter).</summary>
    public virtual void Resize(ref int deltaX, ref int deltaY) => Recenter(deltaX, deltaY);

    public void Recenter(int deltaX, int deltaY)
    {
        foreach (var surface in _surfaces)
        {
            surface.SetX(surface.X + deltaX / 2);
            surface.SetY(surface.Y + deltaY / 2);
        }
    }

    /// <summary>Mod::getInterface: null for an empty name or <c>STR_NULL</c>; an unknown one throws with <paramref name="error"/>.</summary>
    private RuntimeInterface? FindInterface(string id, bool error)
    {
        if (id.Length == 0 || id == NullRuleName) return null;
        if (Context.Content.Interfaces.TryGetValue(id, out var rule)) return rule;
        return error ? Context.Content.GetInterface(id) : null;
    }

    // ADR 0049: a legacy screen never draws a logical widget.
    private void RefuseLegacy()
    {
        if (this is LegacyScreenState) throw new InvalidOperationException("A legacy screen never takes a logical widget.");
    }

    private RuntimeLanguage RequireLanguage() =>
        Context.Language ?? throw new InvalidOperationException("No language is loaded.");

    private void InitText(Surface surface)
    {
        if (Context.Language is { } language)
            surface.InitText(Context.Content.GetFont("FONT_BIG"), Context.Content.GetFont("FONT_SMALL"), language, Context.Ui);
    }
}
