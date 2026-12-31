using System.Globalization;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Engine.Audio;
using Oxce.Engine.Input;
using Oxce.Engine.Timing;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Engine.Widgets;

/// <summary>What the host does after a step of the <see cref="ScreenApp"/>'s cycle.</summary>
[Flags]
public enum ScreenHostRequest
{
    None = 0,

    /// <summary>The window mode changed (Alt+Enter, the options): the host applies <see cref="ScreenApp.WindowMode"/>.</summary>
    WindowModeChanged = 1,

    /// <summary>Ctrl+G or the options changed <c>captureMouse</c>: the host grabs the mouse by <see cref="ScreenApp.MouseCaptured"/>.</summary>
    MouseCaptureChanged = 2,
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

/// <summary>The volumes of <c>Game::setVolume</c>, from 0 to 128, and the port's own of a battle's ambience, in percent of what the sound's gives it.</summary>
public readonly record struct GameVolumes(int Sound, int Music, int Interface, int Ambience = 100);

/// <summary>
/// The app's composition of the presentation, Game.cpp's constructor and run loop without SDL: the screen context with
/// its clock (Timer.cpp's <c>slowTick</c> on the host's ticks), the live interface options and the language, the
/// <see cref="Display"/> from the user options and the <see cref="ScreenCompositor"/>. The host polls its events into
/// <see cref="HandleInput"/> (and <see cref="FlushInput"/> after the poll) between the app's <see cref="BeginCycle"/> and
/// <see cref="Think"/>, which it skips while <see cref="RunningState"/> is paused, draws the compositor's frame
/// at <see cref="Placement"/> and maps the mouse by <see cref="ToLogical"/>.
/// </summary>
public sealed partial class ScreenApp
{
    /// <summary>The step the host session and the 640x400 clients advance by.</summary>
    public static readonly TimeSpan FixedStep = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);

    /// <summary>SDLK_RETURN, the same in SDL 1.2 and SDL3.</summary>
    public const uint ReturnKey = 0x0000000d;

    // Absent until the content is loaded.
    private Func<UserOptions, RuntimeLanguage>? _loadLanguage;
    private readonly IDiagnosticSink _diagnostics;

    // The windowed size (displayWidth and displayHeight), kept while the window is fullscreen: ADR 0051's desktop
    // fullscreen takes the desktop's size for the display without writing it into the options.
    private int _windowedWidth;
    private int _windowedHeight;

    // How long a window may take to get the size asked for, in milliseconds.
    private const uint SizeWait = 2000;

    // When the host asked for a size the window did not have yet, and the size it had then: the events that bring the new one are not
    // the player's.
    private uint? _sizeAsked;
    private (int Width, int Height) _sizeFound;

    // The wait ended without the size asked for in a window the player cannot resize: a resize can only be that size, later still.
    private bool _sizeOverdue;
    private uint _timeOfLastFrame;
    private readonly FixedStepScheduler _scheduler = new(FixedStep, maximumCatchUpSteps: 8);
    private uint? _timeOfLastThink;

    /// <summary>
    /// The app's composition with the language read from the content's files for the system's locale
    /// (CrossPlatform::getLocale; an empty name, the invariant culture's, falls back to <c>en-US</c> as an unknown one does).
    /// The game gives its own loader, which also logs the strings a language does not have.
    /// </summary>
    /// <param name="content">The presentation content.</param>
    /// <param name="options">The user options.</param>
    /// <param name="ticks">SDL_GetTicks: milliseconds since start.</param>
    /// <param name="diagnostics">Told of each key option without an SDL3 key once, and of a language file that is not UTF-8.</param>
    public ScreenApp(RuntimePresentationContent content, UserOptions options, Func<uint> ticks, IDiagnosticSink? diagnostics = null)
        : this(content, options, ticks, o => content.LoadLanguage(o, CultureInfo.CurrentCulture.Name, diagnostics), diagnostics)
    {
    }

    /// <param name="ticks">SDL_GetTicks: milliseconds since start.</param>
    /// <param name="loadLanguage">Game::loadLanguages for the given options.</param>
    /// <param name="diagnostics">Told of each key option without an SDL3 key once.</param>
    public ScreenApp(RuntimePresentationContent content, UserOptions options, Func<uint> ticks, Func<UserOptions, RuntimeLanguage> loadLanguage, IDiagnosticSink? diagnostics = null)
        : this(options, ticks, diagnostics, content, loadLanguage ?? throw new ArgumentNullException(nameof(loadLanguage)))
    {
    }

    /// <summary>The application before its content is loaded (ADR 0054): without rules and without a language, until <see cref="SetContent"/>.</summary>
    /// <param name="options">The user options.</param>
    /// <param name="ticks">SDL_GetTicks: milliseconds since start.</param>
    /// <param name="diagnostics">Told of each key option without an SDL3 key once.</param>
    public ScreenApp(UserOptions options, Func<uint> ticks, IDiagnosticSink? diagnostics = null)
        : this(options, ticks, diagnostics, RuntimePresentationContent.Empty, loadLanguage: null)
    {
    }

    private ScreenApp(UserOptions options, Func<uint> ticks, IDiagnosticSink? diagnostics, RuntimePresentationContent content, Func<UserOptions, RuntimeLanguage>? loadLanguage)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(options);
        _loadLanguage = loadLanguage;
        _diagnostics = diagnostics ?? NullDiagnosticSink.Instance;
        _ticks = ticks ?? throw new ArgumentNullException(nameof(ticks));
        Clock = new SlowTickClock(ticks);
        Context = new ScreenContext(content) { Diagnostics = _diagnostics };
        Context.Clock = () => Clock.Now();
        Context.Ticks = ticks;
        Options = options;
        Context.Ui.OptionWritten = (id, text) => Options = Options.With(id, text);
        Display = new Display(Context, DisplaySettings.FromOptions(options));
        Compositor = new ScreenCompositor(Context);
        Context.KeyRepeat = on => _keyRepeat = on;
        Context.DiscardInput = () => _discardInput = true;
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
    /// The options taken at start and after an options change (OptionsBaseState's OK): the interface options, the action
    /// map of the key options (a code the table lacks noted once in <see cref="KeyWarnings"/>), the keyboard mode, and the
    /// language loaded again with its id written back to the <c>language</c> option, as Game::loadLanguages does.
    /// <c>keyboardMode</c>'s <c>KEYBOARD_VIRTUAL</c> (2, the reference's on-screen keyboard) is refused
    /// (<see cref="NotSupportedException"/>), as is a <c>pauseMode</c> past the reference's tables' 3.
    /// </summary>
    public void ApplyOptions(UserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Options = options;
        Context.Ui.Apply(options);
        ApplyInputOptions(options);
        SetVolumes(options);
        if (Context.Audio is { } audio) TakeOptions(audio);
        Context.Language = _loadLanguage?.Invoke(options);
        if (Context.Language is { } language) Options = Options.With("language", language.Id);
    }

    /// <summary>The volumes in force: the options', or while the options are edited the draft's, which a slider of the audio page or a click in the advanced options previews.</summary>
    public GameVolumes Volumes { get; private set; }

    /// <summary><c>Game::setVolume</c>, called with the <see cref="Volumes"/> in force when it is set, then with every change. <see cref="UseAudio"/> sets it.</summary>
    public Action<GameVolumes>? VolumesChanged
    {
        get;
        set
        {
            field = value;
            value?.Invoke(Volumes);
        }
    }

    /// <summary>
    /// The sounds of the application's screens, its volumes and its mute in the background are <paramref name="audio"/>'s, whose waiting sounds start in <see cref="Think"/>. Who made it closes it.
    /// </summary>
    public void UseAudio(AudioService audio)
    {
        Context.Audio = audio ?? throw new ArgumentNullException(nameof(audio));
        TakeOptions(audio);
        VolumesChanged = volumes => audio.SetVolumes(volumes.Sound, volumes.Music, volumes.Interface, volumes.Ambience);
        BackgroundMute = audio.SetBackground;
        Context.ButtonPressSound = audio.PlayButtonPress;
        // Only the top's windows open, and each only once.
        Context.WindowPopupSound = () =>
        {
            var top = Compositor.Top;
            audio.PlayWindowPopup(() => top is null || Compositor.States.Contains(top));
        };
    }

    private void TakeOptions(AudioService audio) =>
        (audio.Stereo, audio.MusicAlwaysLoops, audio.OriginalSpeed) = (Options.GetBool("StereoSound"), Options.GetBool("musicAlwaysLoop"), Options.GetBool(UserOptionCatalog.OriginalSampleSpeedId));

    /// <summary>Takes the volumes of the options, which need not be the application's yet.</summary>
    public void SetVolumes(UserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var volumes = new GameVolumes(options.GetInt("soundVolume"), options.GetInt("musicVolume"), options.GetInt("uiVolume"), options.GetInt(UserOptionCatalog.AmbienceVolumeId));
        if (volumes == Volumes) return;
        Volumes = volumes;
        VolumesChanged?.Invoke(volumes);
    }

    /// <summary>
    /// The options screens' OK (<c>OptionsBaseState::btnOkClick</c>): <see cref="ApplyOptions"/>, then the display's settings, the base
    /// resolution by the scale of the section the player is in and the display reset. The host changes the window when its mode is
    /// another and takes the mouse capture again.
    /// </summary>
    /// <param name="options">The new options.</param>
    /// <param name="battle">Whether the base resolution is the battlescape's.</param>
    public void ChangeOptions(UserOptions options, bool battle)
    {
        var mode = WindowMode;
        var (width, height) = (Display.Settings.DisplayWidth, Display.Settings.DisplayHeight);
        ApplyOptions(options);
        var settings = DisplaySettings.FromOptions(options);
        (_windowedWidth, _windowedHeight) = (settings.DisplayWidth, settings.DisplayHeight);
        // A fullscreen window has the desktop's size, so the scales that divide the screen divide that one at once (ADR 0054).
        (int Width, int Height)? desktop = Display.Settings.Fullscreen ? (Display.Settings.DisplayWidth, Display.Settings.DisplayHeight) : DesktopSize?.Invoke();
        if (settings.Fullscreen && desktop is { } size) settings = settings with { DisplayWidth = size.Width, DisplayHeight = size.Height };
        Display.Settings = settings;
        Display.UpdateBattlescapeScale(change: battle);
        Display.UpdateGeoscapeScale(change: !battle);
        Display.ResetDisplay();
        // The window still does not have the size asked for before: the frame goes on fitting the one it has.
        if (_sizeAsked is not null && !settings.Fullscreen) TakeSize(width, height);
        if (WindowMode != mode) _request |= ScreenHostRequest.WindowModeChanged;
        _request |= ScreenHostRequest.MouseCaptureChanged;
    }

    /// <summary><c>Options::captureMouse</c> changed outside an OK: kept in the options, and the host takes it.</summary>
    public void CaptureMouse(bool captured)
    {
        Options = Options.With("captureMouse", captured ? "true" : "false");
        _request |= ScreenHostRequest.MouseCaptureChanged;
    }

    /// <summary>The loaded content, its options and its language become the application's, on the loop's thread (ADR 0054); <see cref="ApplyOptions"/> has the refusals.</summary>
    public void SetContent(RuntimePresentationContent content, UserOptions options, Func<UserOptions, RuntimeLanguage> loadLanguage)
    {
        Context.Content = content ?? throw new ArgumentNullException(nameof(content));
        _loadLanguage = loadLanguage ?? throw new ArgumentNullException(nameof(loadLanguage));
        ApplyOptions(options);
    }

    /// <summary>Before a restart: the rules and the language are gone until the next <see cref="SetContent"/>.</summary>
    public void DropContent()
    {
        Context.Content = RuntimePresentationContent.Empty;
        Context.Audio?.DropContent();
        Context.Language = null;
        _loadLanguage = null;
    }

    /// <summary>
    /// The application's fixed step (ADR 0054): the open campaign's host session is pumped here, whatever state is on top,
    /// before the legacy client ticks, so a client sees each step before the next one runs. Absent without a campaign.
    /// </summary>
    public Action<TimeSpan>? HostStep { get; set; }

    /// <summary>The fixed steps run so far.</summary>
    public int Steps { get; private set; }

    /// <summary>
    /// Game::run's logic step, on every pass of the loop. First the fixed steps the passed time gives, at most eight, the rest
    /// dropped (the first pass starts the count): each runs <see cref="HostStep"/> and then ticks the top when it is an initialised
    /// <see cref="LegacyLoopState"/>; <c>Timer::gameSlowSpeed</c> slows them as it does the reference's timers. Then the top
    /// state thinks.
    /// </summary>
    public ScreenHostRequest Think()
    {
        var now = _ticks();
        var passed = unchecked(now - (_timeOfLastThink ?? now));
        _timeOfLastThink = now;
        _scheduler.AdvanceBy(TimeSpan.FromTicks(passed * TimeSpan.TicksPerMillisecond / Clock.GameSlowSpeed), interval =>
        {
            Steps++;
            HostStep?.Invoke(interval);
            // A state that an earlier step of this pass pushed or revealed is initialised at the next cycle, before it ticks.
            if (Compositor.Initialized) (Compositor.Top as LegacyLoopState)?.Tick(interval);
        });
        Compositor.Think();
        Context.Audio?.Update();
        return TakeRequest(ScreenHostRequest.None);
    }

    /// <summary>The window's size now, which the host sets: a resize event of another size is late (<see cref="HandleInput"/>).</summary>
    public Func<(int Width, int Height)>? WindowSize { get; set; }

    /// <summary>The size a fullscreen window gets on the display the window is on, which the host sets; null when the system does not tell.</summary>
    public Func<(int Width, int Height)?>? DesktopSize { get; set; }

    /// <summary>The sizes of the fullscreen modes of the display the window is on, the largest first, which the host sets.</summary>
    public Func<IReadOnlyList<(int Width, int Height)>>? DisplayModes { get; set; }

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
    /// Where the host draws the frame and how it scales it: the base frame between the display's bands, or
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

    /// <summary>The last pointer position in logical coordinates, the actions' and the cursor's.</summary>
    public (double X, double Y) PointerPosition { get; private set; }

    /// <summary>Whether the window has the input focus (SDL_APPINPUTFOCUS), which picks <c>FPS</c> or <c>FPSInactive</c>.</summary>
    public bool Focused { get; private set; } = true;

    /// <summary>
    /// Game::run's frame limit: with <c>FPS</c> above 0, whatever the focus, a frame is drawn once 1000 / fps milliseconds
    /// (<c>FPSInactive</c> without the focus) have passed since the last one, the rest truncated to a whole millisecond (16 ms
    /// at 60); else on every pass. A drawn frame notes its time. <c>FPSInactive</c> at 0, by which the reference divides, is
    /// no limit (ADR 0049).
    /// </summary>
    public bool FrameDue(uint now)
    {
        if (Options.GetInt("FPS") > 0)
        {
            var fps = Options.GetInt(Focused ? "FPS" : "FPSInactive");
            // _timeUntilNextFrame is an int: less than a millisecond left is none.
            if (fps > 0 && 1000.0f / fps - unchecked(now - _timeOfLastFrame) >= 1) return false;
        }
        _timeOfLastFrame = now;
        return true;
    }

    /// <summary>
    /// The window's actual size, which the host reads after opening the window and after each mode change, becomes the
    /// display's (resetDisplay's <c>Options::displayWidth = getWidth()</c>); the states are not resized. A windowed size
    /// is written back to <c>displayWidth</c>/<c>displayHeight</c>; a fullscreen one is not (ADR 0051's desktop fullscreen).
    /// </summary>
    /// <param name="width">The window's width.</param>
    /// <param name="height">The window's height.</param>
    /// <param name="settled">
    /// Whether the system has finished the change the host asked for. If not, the window's size may still be the old one: the frame is drawn
    /// by it, but the size asked for stays in the options, and the resize events that follow are the change's and not the player's. After two
    /// seconds the window's size counts, whatever it is (<see cref="FlushInput"/>).
    /// </param>
    public void WindowSized(int width, int height, bool settled = true)
    {
        TakeSize(width, height);
        (_sizeAsked, _sizeOverdue) = (null, false);
        if (Display.Settings.Fullscreen) return;
        if (settled || (width, height) == (_windowedWidth, _windowedHeight)) KeepWindowedSize();
        else (_sizeAsked, _sizeFound) = (_ticks(), (width, height));
    }

    private void TakeSize(int width, int height)
    {
        Display.Settings = Display.Settings with { DisplayWidth = width, DisplayHeight = height };
        Display.ResetDisplay();
    }

    // A resize event while the size the host asked for is still to come, or overdue. The wait ends with that size or with EndSizeWait.
    private bool TakeAskedSize(int width, int height)
    {
        if (_sizeAsked is null && !_sizeOverdue) return false;
        TakeSize(width, height);
        if (_sizeOverdue) KeepWindowedSize();
        else if ((width, height) == (_windowedWidth, _windowedHeight)) _sizeAsked = null;
        return true;
    }

    // After the poll, so that an event which was already waiting counts first. The system may refuse a size or give another one, without an
    // event: then the window's size is kept, as resetDisplay does. One that changed during the wait to a size nobody asked for is the
    // player's, where the player can resize the window.
    private void EndSizeWait()
    {
        if (_sizeAsked is not { } asked || unchecked(_ticks() - asked) <= SizeWait) return;
        var size = WindowSize?.Invoke() ?? (Display.Settings.DisplayWidth, Display.Settings.DisplayHeight);
        var wanted = (_windowedWidth, _windowedHeight);
        if (Display.Settings.AllowResize && size != wanted && size != _sizeFound)
        {
            _sizeAsked = null;
            Display.Resize(size.Width, size.Height, Compositor.States);
            KeepWindowedSize();
            return;
        }
        WindowSized(size.Width, size.Height);
        _sizeOverdue = !Display.Settings.AllowResize && size != wanted;
    }

    private void KeepWindowedSize()
    {
        (_windowedWidth, _windowedHeight) = (Display.Settings.DisplayWidth, Display.Settings.DisplayHeight);
        Options = Options
            .With("displayWidth", _windowedWidth.ToString(CultureInfo.InvariantCulture))
            .With("displayHeight", _windowedHeight.ToString(CultureInfo.InvariantCulture));
    }
}
