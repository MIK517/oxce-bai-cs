using System.Globalization;
using Oxce.Core.Options;
using Oxce.Engine.Input;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Engine.Widgets;

/// <summary>What the host does after <see cref="ScreenApp.HandleInput"/>.</summary>
public enum ScreenHostRequest
{
    None,

    /// <summary>The window mode changed (Alt+Enter): the host applies <see cref="ScreenApp.WindowMode"/>.</summary>
    WindowModeChanged,
}

/// <summary>
/// The window the host opens or changes to (Screen::makeVideoFlags): fullscreen, borderless, resizable by
/// <c>allowResize</c>, the display's size, and the position: the saved <c>windowedModePositionX</c> and
/// <c>windowedModePositionY</c> in a window with <c>rootWindowedMode</c>, else centred when borderless, else the system's.
/// </summary>
public readonly record struct ScreenWindowMode(
    bool Fullscreen,
    bool Borderless,
    bool Resizable,
    int Width,
    int Height,
    (int X, int Y)? Position,
    bool Centered);

/// <summary>
/// The app's composition of the presentation, Game.cpp's constructor and run loop without SDL: the screen context with
/// its clock (Timer.cpp's <c>slowTick</c> on the host's ticks), the live interface options and the language, the
/// <see cref="Display"/> from the user options and the <see cref="ScreenCompositor"/>. The host polls its events into
/// <see cref="HandleInput"/> between the compositor's <c>BeginCycle</c> and <c>Think</c>, draws the compositor's frame at
/// <see cref="Placement"/> and maps the mouse by <see cref="ToLogical"/>.
/// </summary>
public sealed class ScreenApp
{
    /// <summary>SDLK_RETURN, the same in SDL 1.2 and SDL3.</summary>
    public const uint ReturnKey = 0x0000000d;

    private readonly Func<UserOptions, RuntimeLanguage> _loadLanguage;

    // The windowed size (displayWidth and displayHeight), kept while the window is fullscreen: ADR 0051's desktop
    // fullscreen takes the desktop's size for the display without writing it into the options.
    private int _windowedWidth;
    private int _windowedHeight;
    private uint _timeOfLastFrame;

    /// <summary>
    /// The app's composition with the language read from the content's files for the system's locale
    /// (CrossPlatform::getLocale; an empty name, the invariant culture's, falls back to <c>en-US</c> as an unknown one does).
    /// </summary>
    public ScreenApp(RuntimePresentationContent content, UserOptions options, Func<uint> ticks)
        : this(content, options, ticks, o => content.LoadLanguage(o, CultureInfo.CurrentCulture.Name))
    {
    }

    /// <param name="ticks">SDL_GetTicks: milliseconds since start.</param>
    /// <param name="loadLanguage">Game::loadLanguages for the given options.</param>
    public ScreenApp(RuntimePresentationContent content, UserOptions options, Func<uint> ticks, Func<UserOptions, RuntimeLanguage> loadLanguage)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(options);
        _loadLanguage = loadLanguage ?? throw new ArgumentNullException(nameof(loadLanguage));
        Clock = new SlowTickClock(ticks);
        Context = new ScreenContext(content);
        Context.Clock = () => Clock.Now();
        Options = options;
        Context.Ui.OptionWritten = (id, text) => Options = Options.With(id, text);
        Display = new Display(Context, DisplaySettings.FromOptions(options));
        Compositor = new ScreenCompositor(Context);
        (_windowedWidth, _windowedHeight) = (Display.Settings.DisplayWidth, Display.Settings.DisplayHeight);
        ApplyOptions(options);
    }

    /// <summary>The options the app saves, with the changes made from inside the game written back.</summary>
    public UserOptions Options { get; private set; }

    public ScreenContext Context { get; }

    /// <summary>Timer.cpp's slow tick that <see cref="ScreenContext.Clock"/> reads.</summary>
    public SlowTickClock Clock { get; }

    public Display Display { get; }

    public ScreenCompositor Compositor { get; }

    /// <summary>
    /// The options taken at start and after an options change (OptionsBaseState's OK): the interface options, and the
    /// language loaded again with its id written back to the <c>language</c> option, as Game::loadLanguages does.
    /// </summary>
    public void ApplyOptions(UserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Options = options;
        Context.Ui.Apply(options);
        var language = _loadLanguage(options);
        Context.Language = language;
        Options = Options.With("language", language.Id);
    }

    /// <summary>The window the host opens, or changes to after <see cref="ScreenHostRequest.WindowModeChanged"/>.</summary>
    public ScreenWindowMode WindowMode
    {
        get
        {
            var settings = Display.Settings;
            var root = !settings.Fullscreen && Options.GetBool("rootWindowedMode");
            return new ScreenWindowMode(
                settings.Fullscreen,
                settings.Borderless,
                settings.AllowResize,
                _windowedWidth,
                _windowedHeight,
                root ? (Options.GetInt("windowedModePositionX"), Options.GetInt("windowedModePositionY")) : null,
                !root && settings.Borderless);
        }
    }

    /// <summary>
    /// Where the host draws the last frame and how it scales it: the base frame between the display's bands, or
    /// ADR 0049's 640x400 legacy frame by the same <c>keepAspectRatio</c> rule with the bands of its own 16:10 aspect.
    /// </summary>
    public DisplayFit Placement => Compositor.LegacyFrame
        ? Display.Fit(Display.Settings, LegacyScreenState.FrameWidth, LegacyScreenState.FrameHeight)
        : Display.Fit(Display.Settings, Display.FrameWidth, Display.FrameHeight);

    /// <summary>
    /// A window position in the logical coordinates of the screens (Action's mouse position): through the display's
    /// cursor band and scale, or for a legacy frame through its bands and scale, less <see cref="ScreenCompositor.LegacyOffset"/>,
    /// halved.
    /// </summary>
    public (double X, double Y) ToLogical(int windowX, int windowY)
    {
        if (!Compositor.LegacyFrame) return Display.ToLogical(windowX, windowY);
        var (x, y) = Placement.ToFrame(windowX, windowY);
        var (offsetX, offsetY) = Compositor.LegacyOffset;
        return ((x - offsetX) / 2, (y - offsetY) / 2);
    }

    /// <summary>The last pointer position in logical coordinates, which S14 turns into actions.</summary>
    public (double X, double Y) PointerPosition { get; private set; }

    /// <summary>Whether the window has the input focus (SDL_APPINPUTFOCUS), which picks <c>FPS</c> or <c>FPSInactive</c>.</summary>
    public bool Focused { get; private set; } = true;

    /// <summary>
    /// Game::run's frame limit: with <c>FPS</c> above 0 a frame is drawn once 1000 / fps milliseconds (<c>FPSInactive</c>
    /// without the focus) have passed since the last one, else on every pass; a drawn frame notes its time.
    /// </summary>
    public bool FrameDue(uint now)
    {
        var fps = Options.GetInt(Focused ? "FPS" : "FPSInactive");
        if (fps > 0 && 1000.0f / fps - unchecked(now - _timeOfLastFrame) > 0) return false;
        _timeOfLastFrame = now;
        return true;
    }

    /// <summary>
    /// The window's actual size, which the host reads after opening the window and after each mode change, becomes the
    /// display's (resetDisplay's <c>Options::displayWidth = getWidth()</c>); the states are not resized. A windowed size
    /// is written back to <c>displayWidth</c>/<c>displayHeight</c>; a fullscreen one is not (ADR 0051's desktop fullscreen).
    /// </summary>
    public void WindowSized(int width, int height)
    {
        Display.Settings = Display.Settings with { DisplayWidth = width, DisplayHeight = height };
        Display.ResetDisplay();
        if (!Display.Settings.Fullscreen) KeepWindowedSize();
    }

    /// <summary>
    /// Game::run's window events and Screen::handle's Alt+Enter. A resize of a fullscreen window becomes the display's
    /// size (<see cref="WindowSized"/>); in a window it is ignored without <c>allowResize</c>, as the reference does, and
    /// with it (unless it is the display's size already: SDL3 sends no startup resize, so no first event is skipped)
    /// resizes the display and the states and is written back. Alt+Enter, not repeated (SDL 1.2 repeats no key outside a
    /// focused text edit), toggles <c>fullscreen</c>, written back, the windowed size coming back with the window, and
    /// resets the display. Focus events keep <see cref="Focused"/>; pointer events their logical position in
    /// <see cref="PointerPosition"/>.
    /// </summary>
    public ScreenHostRequest HandleInput(in GameInputEvent input)
    {
        switch (input.Kind)
        {
            case GameInputEventKind.WindowResized:
                if (Display.Settings.Fullscreen) WindowSized(input.Width, input.Height);
                else if (Display.Settings.AllowResize &&
                         (input.Width, input.Height) != (Display.Settings.DisplayWidth, Display.Settings.DisplayHeight))
                {
                    Display.Resize(input.Width, input.Height, Compositor.States);
                    KeepWindowedSize();
                }
                return ScreenHostRequest.None;
            case GameInputEventKind.KeyPressed when input.KeyCode == ReturnKey && !input.IsRepeat && (input.Modifiers & InputKeyModifiers.Alt) != 0:
                var fullscreen = !Display.Settings.Fullscreen;
                Display.Settings = fullscreen
                    ? Display.Settings with { Fullscreen = true }
                    : Display.Settings with { Fullscreen = false, DisplayWidth = _windowedWidth, DisplayHeight = _windowedHeight };
                Options = Options.With("fullscreen", fullscreen ? "true" : "false");
                Display.ResetDisplay();
                return ScreenHostRequest.WindowModeChanged;
            case GameInputEventKind.FocusGained or GameInputEventKind.FocusLost:
                Focused = input.Kind == GameInputEventKind.FocusGained;
                return ScreenHostRequest.None;
            case GameInputEventKind.PointerMoved or GameInputEventKind.PointerPressed or GameInputEventKind.PointerReleased:
                PointerPosition = ToLogical((int)input.X, (int)input.Y);
                return ScreenHostRequest.None;
            default:
                return ScreenHostRequest.None;
        }
    }

    private void KeepWindowedSize()
    {
        (_windowedWidth, _windowedHeight) = (Display.Settings.DisplayWidth, Display.Settings.DisplayHeight);
        Options = Options
            .With("displayWidth", _windowedWidth.ToString(CultureInfo.InvariantCulture))
            .With("displayHeight", _windowedHeight.ToString(CultureInfo.InvariantCulture));
    }
}
