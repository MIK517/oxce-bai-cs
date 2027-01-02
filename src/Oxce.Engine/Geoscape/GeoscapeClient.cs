using System.Globalization;
using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Geoscape;

/// <summary>What a geoscape client needs: the session port (<see cref="CampaignUiSession.Port"/>), which the app composes, and persistence.</summary>
public sealed record GeoscapeClientSetup(
    CampaignUiSession Session,
    RuntimeRuleCatalog Rules,
    GeoscapeAssets Assets,
    IndexedSpriteFont Font,
    Func<string, string> Localize)
{
    /// <summary>The quick save of a host without <see cref="Menu"/> (a developer command).</summary>
    public Action? Save { get; init; }
    /// <summary>Makes a save the campaign requested: an ironman save, or an autosave (SaveGameState). The second argument tells a battle's, whose messages are over the battle.</summary>
    public Action<CampaignSaveRequested, bool>? SaveRequested { get; init; }
    /// <summary>The quick load of a host without <see cref="Menu"/>.</summary>
    public Func<CampaignUiSession>? Load { get; init; }
    /// <summary>The keys of the pause menu, the saves and the quick load, which the application's menus answer, with the battle they were pressed in; without it the options key asks to exit.</summary>
    public Action<CampaignMenu, BattleMenuState?>? Menu { get; init; }
    public GlobeRenderOptions Options { get; init; } = new();
    /// <summary>Options::oxceShowETAMode: 0 (default) no ETA, 1 not for moving targets, 2 always.</summary>
    public int ShowEtaMode { get; init; }
    /// <summary>Options::globeAllRadarsOnBaseBuild (default on): base placement previews every radar on each base.</summary>
    public bool AllRadarsOnBaseBuild { get; init; } = true;
    /// <summary>Opens the base screens; defaults to the indexed logistics client.</summary>
    public Func<CampaignUiSession, IIndexedLoopClient>? OpenBases { get; init; }
    /// <summary>The application's screen context, on whose stack the battle's screens open; <see cref="GeoscapeClient.ShowOn"/> gives it to a client that was made before it was shown.</summary>
    public ScreenContext? Layer { get; init; }
    /// <summary>Called when a battle is over and its debriefing or ending follows: what the application loaded for it can go.</summary>
    public Action? BattleEnded { get; init; }

    /// <summary>What the battle's screen draws with; null for a client without it, which can open no battle past its inventory.</summary>
    public Battlescape.BattleScreenContent? BattleContent { get; init; }
    /// <summary>Options::skipNextTurnScreen.</summary>
    public bool SkipNextTurnScreen { get; init; }
    /// <summary>Options::noAlienPanicMessages.</summary>
    public bool HideUnseenPanics { get; init; }
    /// <summary>Options::oxceHiddenMovementBackgroundChangeFrequency.</summary>
    public int HiddenMovementBackgroundChangeFrequency { get; init; } = 1;
    /// <summary>The active master's version (ModInfo::getVersionDisplay), which the battle's next turn screen shows.</summary>
    public string VersionDisplay { get; init; } = "";
    /// <summary>The rules' <c>extendedCurrencySymbol</c> (PresentationConstants), which Unicode::formatFunding writes the money with.</summary>
    public string CurrencySymbol { get; init; } = "$";
}

/// <summary>
/// The geoscape: the globe on the left of a 640x400 frame (the reference 320x200 layout at 2x)
/// and the clock and speed controls on the right. It owns the GeoscapeState behaviour that
/// matters for play: time runs only while no popup, confirmation or base screen is open; popups
/// queue and show one at a time; speed selection, timer resets, and the keys of the pause menu and
/// the quick saves. Base management opens the existing base screens on top.
/// </summary>
public sealed partial class GeoscapeClient : IIndexedLoopClient, IRevealedScreen
{
    public const int Width = 640;
    public const int Height = 400;
    public const int GlobeWidth = 512;
    public const int PixelScale = 2;
    private const int SidebarLeft = GlobeWidth + 6;
    private const int SpeedTop = 64;
    private const int SpeedHeight = 18;
    private const byte TextColor = 138;
    private const byte ButtonColor = 133;
    private const byte HighlightColor = 239;
    private static readonly TimeSpan BlinkInterval = TimeSpan.FromMilliseconds(100);
    private static readonly string[] SpeedLabels =
        ["STR_5_SECONDS", "STR_1_MINUTE", "STR_5_MINUTES", "STR_30_MINUTES", "STR_1_HOUR", "STR_1_DAY"];

    private GeoscapeClientSetup _setup;
    private readonly IndexedSurface _frame = new(Width, Height);
    private readonly GlobeRenderer _renderer;
    private readonly ScreenNavigator _screens;
    private readonly Dictionary<GeoscapeMode, GeoscapeModeScreen> _modeScreens = [];
    private readonly List<PopupEntry> _popups = [];
    /// <summary>The saves the campaign requested (ironman or autosave), made one at a tick once no window is open.</summary>
    private readonly List<CampaignSaveRequested> _pendingSaves = [];
    private CampaignUiSession _session;
    private CampaignWorldOverview _world;
    private CampaignOverview _overview;
    private bool _worldReady;
    private GlobeScene _scene = GlobeScene.Empty;
    private GlobeTargets _targets = GlobeTargets.Empty;
    private GlobeTarget? _selected;
    private GlobeRenderOptions _options;
    private string _status = "";
    private string? _entryBlocked;
    private long _revision;
    /// <summary>The host's <see cref="ISessionPort.Revision"/> the last refresh read.</summary>
    private long _hostRevision;
    private TimeSpan _blinkElapsed;
    private TimeSpan _rotationElapsed;
    private bool _blinkOn;
    private int _rotateLongitude;
    private int _rotateLatitude;
    private bool _dragging;
    private bool _globeDirty = true;
    private bool _buildNewBase;

    public GeoscapeClient(GeoscapeClientSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        _setup = setup;
        _screens = new ScreenNavigator(new GeoscapeGlobeScreen(this));
        _session = Hosted(setup.Session);
        if (_session.World is null) throw new ArgumentException("The geoscape needs the campaign world query.", nameof(setup));
        _options = setup.Options;
        View = new GlobeView(GlobeWidth, Height, PixelScale);
        _renderer = new GlobeRenderer(View, setup.Assets, setup.Rules.Campaign.Globe, setup.Font);
        Port.TakeHostNotices();
        _world = _session.World.QueryWorld();
        _overview = _session.Queries.QueryOverview();
        ApplyView(_session.GlobeView);
        EnterWorld();
        Refresh();
        Redraw();
    }

    /// <summary>What the client was set up with, its strings and options as <see cref="UseOptions"/> last gave them.</summary>
    public GeoscapeClientSetup Setup => _setup;

    /// <summary>
    /// <c>OptionsBaseState::restart</c> after the options changed over the campaign: the strings and the options of <paramref name="setup"/> are the geoscape's
    /// and its battle's from now on, as the reference loads the languages again and makes <c>GeoscapeState</c> and <c>BattlescapeState</c> anew. The rest
    /// of the setup stays: the session, the hooks, the font (the content's) and the application's screen context, which has the new language and keys itself.
    /// </summary>
    public void UseOptions(GeoscapeClientSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        _setup = _setup with
        {
            Localize = setup.Localize,
            ShowEtaMode = setup.ShowEtaMode,
            SkipNextTurnScreen = setup.SkipNextTurnScreen,
            HideUnseenPanics = setup.HideUnseenPanics,
            HiddenMovementBackgroundChangeFrequency = setup.HiddenMovementBackgroundChangeFrequency,
        };
        if (_battle is { } battle)
        {
            battle.Localize = _setup.Localize;
            battle.SkipNextTurnScreen = _setup.SkipNextTurnScreen;
            battle.HideUnseenPanics = _setup.HideUnseenPanics;
            battle.HiddenMovementBackgroundChangeFrequency = _setup.HiddenMovementBackgroundChangeFrequency;
        }
        // The globe's labels and targets are named again: at the first step after a command that still runs, during which the host answers nothing.
        if (SessionBusy) _hostRevision = -1;
        else Refresh();
        Redraw();
        _revision++;
    }

    /// <summary>The globe's centre and zoom, for SavedGame's globeLon/globeLat/globeZoom.</summary>
    public GlobeViewState CurrentView => new(View.CenterLongitude, View.CenterLatitude, View.Zoom);

    /// <summary>
    /// Globe's constructor: centre and zoom from the save. Globe::setZoom takes a size_t, so a
    /// negative saved zoom wraps to the closest view and a larger one is clamped to it.
    /// </summary>
    private void ApplyView(GlobeViewState? view)
    {
        if (view is null) return;
        if (double.IsFinite(view.Longitude) && double.IsFinite(view.Latitude)) View.Center(view.Longitude, view.Latitude);
        View.SetZoom(view.Zoom < 0 ? GlobeView.ZoomLevels - 1 : view.Zoom);
        _globeDirty = true;
    }

    public IndexedSurface Frame => _screens.Top?.Frame ?? _frame;
    public IndexedPalette Palette => _screens.Top?.Palette ?? _setup.Assets.Palette;
    public long PresentationRevision => checked(_revision + _screens.PresentationRevision);
    public bool ExitRequested { get; private set; }

    public GlobeView View { get; }
    /// <summary>The host's clock as of now, read only: the client asks it by command (<see cref="IClockCommand"/>) and reports its cover.</summary>
    public SessionClockView Time => Port.ClockView;

    private ISessionPort Port => _session.Port!;

    /// <summary>
    /// The geoscape is a session client (ADR 0053): the app composes the session and hands its port over; a campaign with no session is refused, as no
    /// client builds a host of its own.
    /// </summary>
    private static CampaignUiSession Hosted(CampaignUiSession session) =>
        session.Port is null ? throw new ArgumentException("The geoscape needs a session port; compose a session for the campaign.", nameof(session)) : session;

    private void Send(IClockCommand command) => Port.Execute(command);

    /// <summary>True while a background command (the AI's turn) runs: nothing reads the campaign and no clock request is sent (ADR 0043); the cover stays as it was.</summary>
    private bool SessionBusy => Port.Busy;

    /// <summary>An input that asks the host is refused while a command runs, with its code as the status until that is done; it is given again then.</summary>
    private bool RefusedWhileBusy()
    {
        if (!SessionBusy) return false;
        _status = SessionReasons.CommandRunning;
        return true;
    }

    private void ReportCover(bool covered)
    {
        if (!SessionBusy) Send(new ReportClockCover(covered));
    }

    /// <summary>A popup, a choice or a name box opens: the host stops what the clock owes and learns of the cover now, not a frame later.</summary>
    private void InterruptForCover()
    {
        Send(new InterruptClock());
        ReportCover(true);
    }
    public CampaignWorldOverview World => _world;
    public GlobeTarget? Selected => _selected;
    public IReadOnlyList<GeoscapePopup> Popups => _popups.Select(static entry => entry.Popup).ToArray();
    /// <summary>A base screen or one of a battle is above the geoscape.</summary>
    public bool BasesOpen => ForeignScreens != 0 || _battleShown;
    public string Status => _status;
    public GlobeRenderOptions Options => _options;

    /// <summary>
    /// The host's answer to whether time may run: this client's cover (a popup, name box, destination or site choice, base or battle
    /// screen) is reported first, then the host weighs it with every player's cover, the interception windows and the world entry.
    /// </summary>
    public bool TimeCanRun
    {
        get
        {
            ReportCover(Covered || _entryBlocked is not null);
            return Port.ClockView.TimeCanRun;
        }
    }

    /// <summary>The geoscape is the player's: the world is entered, and no window, choice or other screen is above the globe.</summary>
    public bool Idle => _worldReady && !Covered && !SessionBusy;

    /// <summary>The globe is covered when any screen sits above it: <see cref="ScreenNavigator.Covers"/> of the root, or a battle's on the application's stack.</summary>
    private bool Covered
    {
        // Read-only: a mode that is open but not yet pushed (the stack syncs at the end of a tick or input) already covers.
        get => _screens.Covers(_screens.Root!) || _battleShown || _selecting is not null || _placing is not null || PopupShown || _naming is not null;
    }

    /// <summary>Screens on the stack that the base screens own, not the geoscape's own popups and modes.</summary>
    private int ForeignScreens => _screens.Count - _modeScreens.Count;

    internal IndexedSurface GlobeFrame => _frame;
    internal IndexedPalette GlobePalette => _setup.Assets.Palette;

    /// <summary>
    /// Puts a mode screen on the stack for each of a popup, a name box and a destination or site choice that is open, and
    /// removes it when it ends. A mode that opens while a base or battle screen is up waits for it to close, as the
    /// reference shows its queued popups only when the geoscape is on top.
    /// </summary>
    private void SyncScreens()
    {
        Want(GeoscapeMode.Selecting, _selecting is not null);
        Want(GeoscapeMode.Placing, _placing is not null);
        Want(GeoscapeMode.Popup, PopupShown);
        Want(GeoscapeMode.Naming, _naming is not null);
    }

    private void Want(GeoscapeMode mode, bool wanted)
    {
        var present = _modeScreens.TryGetValue(mode, out var screen);
        if (present && !wanted)
        {
            _modeScreens.Remove(mode);
            _screens.Remove(screen!);
            _revision++;
        }
        else if (!present && wanted && ForeignScreens == 0)
        {
            screen = new GeoscapeModeScreen(this, mode);
            _modeScreens[mode] = screen;
            _screens.Push(screen, opaque: false);
            _revision++;
        }
    }

    public void Tick(TimeSpan fixedInterval)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(fixedInterval, TimeSpan.Zero);
        // The battle's screens cover the geoscape from the moment they open: it does not tick again until they are gone. Another player may have started the next battle by then.
        if (_battleOver) _battleShown = _battleOver = false;
        if (PollBattle())
        {
            ForgetSounds();
            return;
        }
        HearDefenses(fixedInterval);
        if (_status == SessionReasons.CommandRunning && !SessionBusy)
        {
            _status = "";
            Redraw();
        }
        SyncScreens();
        // Base screens above the geoscape cover it for the host clock even though this client stops ticking it.
        if (ForeignScreens != 0) ReportCover(true);
        _screens.Tick(fixedInterval);
        SyncScreens();
        FollowMusic();
    }

    /// <summary>
    /// A popup or the name box is the top state: the reference thinks only the top state, so the globe's timers wait
    /// beneath it. Only the clock cover is reported.
    /// </summary>
    internal void TickCovered(TimeSpan fixedInterval) => ReportCover(true);

    /// <summary>
    /// A state of the application's stack (a menu) is above the geoscape, which then does not tick: the application reports its
    /// cover to the host clock at every step, as the geoscape does for its own windows.
    /// </summary>
    public void Cover() => ReportCover(true);

    /// <summary>
    /// The application's state above is gone (GeoscapeState::init): the globe stops rotating and scrolling, and Shift and Ctrl are
    /// what is held now (<c>SDL_GetModState</c>), as the other state took their events. A screen of the geoscape's own stack on
    /// top is told as a pop tells it.
    /// </summary>
    public void Revealed(InputKeyModifiers held)
    {
        _rotateLongitude = _rotateLatitude = 0;
        _dragging = false;
        HoldModifiers((held & InputKeyModifiers.Shift) != 0, (held & InputKeyModifiers.Control) != 0);
        HearAgain();
        if (!SessionBusy) (_screens.Top as IRevealedScreen)?.Revealed(held);
    }

    public void Revealed() => Revealed(InputKeyModifiers.None);

    private void HoldModifiers(bool shift, bool control)
    {
        _shift = shift;
        // ConfirmLandingState::togglePatrolButton relabels its button as Ctrl goes down and up.
        var relabel = control != _control && PopupShown &&
            _popups[0].Popup.Actions.Any(static action => action.ControlAlternative is not null);
        _control = control;
        if (relabel) Redraw();
    }

    /// <summary>The globe's own tick: the root and the geoscape's mode screens run it.</summary>
    internal void TickGlobe(TimeSpan fixedInterval)
    {
        if (SessionBusy) return;
        var redraw = TickHover(fixedInterval);
        _blinkElapsed += fixedInterval;
        while (_blinkElapsed >= BlinkInterval)
        {
            _blinkElapsed -= BlinkInterval;
            _blinkOn = !_blinkOn;
            _globeDirty = redraw = true;
        }
        if ((_rotateLongitude != 0 || _rotateLatitude != 0) && !PopupShown)
        {
            _rotationElapsed += fixedInterval;
            while (_rotationElapsed >= GlobeView.RotationInterval)
            {
                _rotationElapsed -= GlobeView.RotationInterval;
                View.Rotate(_rotateLongitude, _rotateLatitude);
                _globeDirty = redraw = true;
            }
        }
        if (_popups.Count == 0 && _pendingSaves.Count != 0)
        {
            var save = _pendingSaves[0];
            _pendingSaves.RemoveAt(0);
            if (_setup.SaveRequested is { } requested) Guard(() => requested(save, false));
        }
        // The client reports its cover; the host decides what that pauses and runs the clock and the dogfight timer.
        ReportCover(Covered || _entryBlocked is not null);
        Port.PumpWithoutHostLoop(fixedInterval);
        redraw |= ApplyHostNotices();
        // A player's command moved the host (another player's, or its own the client did not refresh for): refresh from the queries. The host's own steps
        // do not move the revision; they arrive as notices once a step ends.
        if (Port.Revision != _hostRevision)
        {
            Refresh();
            redraw = true;
        }
        if (redraw) Redraw();
    }

    public void HandleInput(in GameInputEvent input)
    {
        if (input.Kind == GameInputEventKind.PointerReleased && input.PointerButton == 2) _dragging = false;
        if (input.Kind == GameInputEventKind.FocusLost) _shift = _control = false;
        _keyText = input.Kind == GameInputEventKind.KeyPressed && input.KeyCode is >= 32 and < 127
            ? ((char)input.KeyCode).ToString()
            : null;
        if (input.Kind is GameInputEventKind.KeyPressed or GameInputEventKind.KeyReleased)
        {
            var shift = (input.Modifiers & InputKeyModifiers.Shift) != 0 ||
                (input.Kind == GameInputEventKind.KeyPressed && input.KeyCode is ShiftLeft or ShiftRight);
            var control = input.KeyCode is ControlLeft or ControlRight
                ? input.Kind == GameInputEventKind.KeyPressed
                : (input.Modifiers & InputKeyModifiers.Control) != 0;
            HoldModifiers(shift, control);
        }
        _screens.HandleInput(input);
        SyncScreens();
    }

    /// <summary>Input for a mode screen: the popup and the name box take it, a destination or site choice is the globe's.</summary>
    internal void HandleModeInput(GeoscapeMode mode, in GameInputEvent input)
    {
        switch (mode)
        {
            case GeoscapeMode.Naming when _naming is not null:
                HandleNamingInput(input);
                Redraw();
                break;
            case GeoscapeMode.Popup when PopupShown && _naming is null:
                HandlePopupInput(input);
                Redraw();
                break;
            default:
                HandleGlobeInput(input);
                break;
        }
    }

    /// <summary>Input for the globe: the open name box or popup first, then the keys and pointer of the geoscape.</summary>
    internal void HandleGlobeInput(in GameInputEvent input)
    {
        if (_naming is not null)
        {
            HandleNamingInput(input);
            Redraw();
            return;
        }
        if (PopupShown)
        {
            HandlePopupInput(input);
            Redraw();
            return;
        }
        switch (input.Kind)
        {
            case GameInputEventKind.KeyPressed when !input.IsRepeat:
                HandleKey(input.KeyCode, pressed: true, input.Modifiers);
                break;
            case GameInputEventKind.KeyReleased:
                HandleKey(input.KeyCode, pressed: false, input.Modifiers);
                break;
            case GameInputEventKind.PointerWheel when input.X < GlobeWidth:
                if (input.DeltaY > 0) View.ZoomIn();
                else if (input.DeltaY < 0) View.ZoomOut();
                _globeDirty = true;
                break;
            case GameInputEventKind.PointerPressed:
                HandlePress(input);
                break;
            case GameInputEventKind.PointerReleased when input.PointerButton == 2:
                _dragging = false;
                break;
            case GameInputEventKind.PointerMoved when _placing is not null && !_dragging && input.X < GlobeWidth:
                // BuildNewBaseState::globeHover: the radar preview follows the pointer.
                HoverBaseSite((int)input.X, (int)input.Y);
                break;
            case GameInputEventKind.PointerMoved when _dragging:
                // Globe::mouseOver drag scrolling, measured in reference pixels.
                var factor = 1.0 / (View.Zoom + 1) / 2 / (GlobeView.DefaultScrollSpeed / 10.0) / PixelScale;
                View.Center(View.CenterLongitude - input.DeltaX * GlobeView.RotateLongitude * factor,
                    View.CenterLatitude - input.DeltaY * GlobeView.RotateLatitude * factor);
                _globeDirty = true;
                break;
            default:
                return;
        }
        Redraw();
    }

    private void HandleKey(uint key, bool pressed, InputKeyModifiers modifiers)
    {
        switch (key)
        {
            case 0x40000050: _rotateLongitude = pressed ? -1 : 0; return; // left
            case 0x4000004F: _rotateLongitude = pressed ? 1 : 0; return; // right
            case 0x40000052: _rotateLatitude = pressed ? -1 : 0; return; // up
            case 0x40000051: _rotateLatitude = pressed ? 1 : 0; return; // down
        }
        if (!pressed) return;
        if (_selecting is not null || _placing is not null)
        {
            if (_placing is not null && key == 27) CancelBasePlacement();
            else HandleSelectionKey(key);
            return;
        }
        if (MenuFor(_setup.Layer, key, modifiers, "keyGeoOptions") is { } menu)
        {
            OpenMenu(menu);
            return;
        }
        // The key of the Intercept button (GeoscapeState::btnSelectMusicTrackClick); the extended links' button comes with them.
        if (_setup.Layer is { Screens: { } screens } layer && key != 0 && key == layer.Keys["keySelectMusicTrack"] && (modifiers & (InputKeyModifiers.Control | InputKeyModifiers.Alt | InputKeyModifiers.Shift)) == 0)
        {
            screens.Push(new SelectMusicTrackState(layer));
            return;
        }
        switch (key)
        {
            case >= '1' and <= '6':
                Send(new SelectClockSpeed((CampaignTimeSpeed)(key - '1')));
                break;
            case '+' or '=' or 0x40000057:
                View.ZoomIn();
                _globeDirty = true;
                break;
            case '-' or 0x40000056:
                View.ZoomOut();
                _globeDirty = true;
                break;
            case 9: // Tab: Globe::toggleDetail
                _options = _options with { Detail = !_options.Detail };
                _globeDirty = true;
                break;
            case 'r':
                _options = _options with { RadarLines = !_options.RadarLines };
                _globeDirty = true;
                break;
            case 'b' or 'f' or 'n' when RefusedWhileBusy():
                break;
            case 'b':
                OpenBases();
                break;
            case 'f' when _session.Funding is { } funding:
                // GeoscapeState's Funding button (FundingState).
                Enqueue(GeoscapeNotifications.Funding(funding.QueryFunding(), _setup.Localize, _setup.CurrencySymbol));
                break;
            case 'i':
                OpenIntercept(new InterceptIntent(), NewGroup());
                break;
            case 'n':
                // BasescapeState's "Build new base" (BuildNewBaseState).
                BeginBasePlacement();
                break;
            case '.' or ',':
                SelectNext(key == '.' ? 1 : -1);
                break;
            case 13 when _selected is not null:
                View.Center(_selected.Longitude, _selected.Latitude);
                OpenTarget(_selected);
                _globeDirty = true;
                break;
        }
    }

    /// <summary>
    /// The menu a key opens by the key options, with the state's own options key; null for any other key. The options key is a button's
    /// (<c>InteractiveSurface::keyboardPress</c>), so it acts only without Ctrl, Alt or Shift held; the save and load keys are the state's own
    /// <c>handle</c>'s and take any modifiers.
    /// </summary>
    internal static CampaignMenu? MenuFor(ScreenContext? layer, uint key, InputKeyModifiers modifiers, string optionsKey)
    {
        var keys = layer?.Keys ?? KeyBindings.Defaults;
        if (key == 0) return null;
        if (key == keys[optionsKey]) return (modifiers & (InputKeyModifiers.Control | InputKeyModifiers.Alt | InputKeyModifiers.Shift)) == 0 ? CampaignMenu.Pause : null;
        if (key == keys["keyQuickSave"]) return CampaignMenu.QuickSave;
        if (key == keys["keyInstaSave"]) return CampaignMenu.InstantSave;
        return key == keys["keyQuickLoad"] ? CampaignMenu.QuickLoad : null;
    }

    private void OpenMenu(CampaignMenu menu)
    {
        if (_setup.Menu is { } open)
        {
            open(menu, null);
            return;
        }
        // A developer command's host has one save file and no menus.
        switch (menu)
        {
            case CampaignMenu.Pause:
                ExitRequested = true;
                break;
            case CampaignMenu.QuickLoad:
                if (_setup.Load is null) _status = PortText("PORT_LOAD_UNAVAILABLE");
                else Guard(LoadCampaign);
                break;
            default:
                if (_setup.Save is null) _status = PortText("PORT_SAVE_UNAVAILABLE");
                else Guard(() =>
                {
                    // A step spread over frames keeps running after the save; the save holds the ticks done so far.
                    _setup.Save();
                    _status = PortText("PORT_CAMPAIGN_SAVED");
                });
                break;
        }
    }

    private void HandlePress(in GameInputEvent input)
    {
        int x = (int)input.X, y = (int)input.Y;
        if (x < GlobeWidth && HandleInterceptionPress(input)) return;
        if (x >= GlobeWidth)
        {
            if (_placing is not null)
            {
                if (input.PointerButton == 1 && y >= CancelTop && y < CancelTop + SpeedHeight) CancelBasePlacement();
                return;
            }
            if (_selecting is not null)
            {
                // SelectDestinationState's Cancel and Cydonia buttons.
                if (input.PointerButton == 1 && y >= CancelTop && y < CancelTop + SpeedHeight) CancelSelection();
                else if (input.PointerButton == 1 && y >= CancelTop + SpeedHeight && y < CancelTop + 2 * SpeedHeight) ChooseCydonia();
                return;
            }
            var row = (y - SpeedTop) / SpeedHeight;
            if (input.PointerButton == 1 && y >= SpeedTop && row < SpeedLabels.Length) Send(new SelectClockSpeed((CampaignTimeSpeed)row));
            else if (input.PointerButton == 1 && y >= InterceptTop && y < InterceptTop + SpeedHeight)
                OpenIntercept(new InterceptIntent(), NewGroup());
            return;
        }
        if (input.PointerButton == 2)
        {
            _dragging = true;
            return;
        }
        if (!View.TryUnproject(x, y, out var longitude, out var latitude)) return;
        if (input.PointerButton == 3)
        {
            // Globe::mouseClick: the right button centres the globe.
            View.Center(longitude, latitude);
            _globeDirty = true;
            return;
        }
        if (input.PointerButton != 1) return;
        if (_placing is not null)
        {
            if (!RefusedWhileBusy()) ChooseBaseSite(longitude, latitude);
            return;
        }
        if (_selecting is not null)
        {
            SelectDestinationAt(x, y, longitude, latitude);
            return;
        }
        var near = _targets.Near(View, x, y);
        if (near.Count == 0) return;
        _selected = near[0];
        if (near.Count == 1) OpenTarget(near[0]);
        else ChooseTarget(near, target =>
        {
            _selected = target;
            OpenTarget(target);
        });
    }

    /// <summary>MultipleTargetsState: one button per target, then cancel.</summary>
    private void ChooseTarget(IReadOnlyList<GlobeTarget> near, Action<GlobeTarget> chosen, int group = 0)
    {
        // The popup has room for this many buttons; the reference scrolls a longer list.
        if (near.Count > MaximumTargetChoices) near = near.Take(MaximumTargetChoices).ToArray();
        var actions = near.Select(target => new GeoscapePopupAction(target.Label)).Append(
            new GeoscapePopupAction(_setup.Localize("STR_CANCEL_UC"), CancelKey: true)).ToArray();
        Push(new GeoscapePopup(_setup.Localize("STR_TARGETS"), [], actions), choice =>
        {
            if (choice < near.Count) chosen(near[choice]);
        }, group);
    }

    private void HandlePopupInput(in GameInputEvent input)
    {
        var popup = _popups[0].Popup;
        var count = popup.Actions.Count;
        int choice;
        if (input.Kind == GameInputEventKind.KeyPressed && !input.IsRepeat)
        {
            choice = input.KeyCode switch
            {
                13 => IndexOf(popup, static action => action.OkKey),
                27 => IndexOf(popup, static action => action.CancelKey),
                >= '1' and <= '9' when input.KeyCode - '1' < count => (int)(input.KeyCode - '1'),
                _ => -1,
            };
        }
        else if (input.Kind == GameInputEventKind.PointerPressed && input.PointerButton == 1)
            choice = PopupButtonAt(popup, (int)input.X, (int)input.Y);
        else return;
        if (choice < 0 || RefusedWhileBusy()) return;
        Choose(choice, _shift || (input.Modifiers & InputKeyModifiers.Shift) != 0,
            _control || (input.Modifiers & InputKeyModifiers.Control) != 0);
    }

    private static int IndexOf(GeoscapePopup popup, Func<GeoscapePopupAction, bool> binding)
    {
        for (var index = 0; index < popup.Actions.Count; index++)
            if (binding(popup.Actions[index])) return index;
        return -1;
    }

    /// <summary>
    /// Applies a popup button: speed reset, centring, the popup's own callback, then the button's
    /// command or the screen it opens. A disabled button keeps the popup open and reports why.
    /// </summary>
    public void Choose(int choice, bool shift = false, bool control = false)
    {
        if (_popups.Count == 0) throw new InvalidOperationException("No popup is open.");
        var entry = _popups[0];
        ArgumentOutOfRangeException.ThrowIfNegative(choice);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(choice, entry.Popup.Actions.Count);
        var action = entry.Popup.Actions[choice];
        if (control && action.ControlAlternative is { } alternative) action = alternative;
        if (action.Disabled is { } disabled && !(shift && action.Intent is InterceptRowIntent))
        {
            _status = disabled;
            Redraw();
            return;
        }
        _popups.RemoveAt(0);
        if (action.ResetSpeed) Send(new ResetClockSpeed());
        if (action.Center is { } center)
        {
            View.Center(center.Longitude, center.Latitude);
            _globeDirty = true;
        }
        entry.Chosen?.Invoke(choice);
        if (action.Next is { } next) Enqueue(next, front: true);
        if (action.Command is { } command) Execute(command, entry.Group);
        if (action.Intent is { } intent) Open(intent, entry, shift);
        Redraw();
    }

    /// <param name="pushed">
    /// The windows a button's command opens: the reference pushes them on its state stack, so they show next, the last
    /// pushed first, ahead of the geoscape's queued popups. A save the command requests is made ahead of the waiting ones too.
    /// </param>
    private void Notify(IReadOnlyList<ICampaignEvent> events, bool pushed = false)
    {
        Hear(events);
        foreach (var notification in events)
        {
            // MonthlyReportState and SavedGame's ironman: the host saves once every window is answered.
            if (notification is CampaignSaveRequested request && !_pendingSaves.Contains(request)) _pendingSaves.Insert(pushed ? 0 : _pendingSaves.Count, request);
            var popups = GeoscapeNotifications.DescribeAll(notification, _world, _setup.Localize, _setup.Rules, _setup.ShowEtaMode, _setup.CurrencySymbol);
            for (var index = popups.Count - 1; index >= 0; index--)
            {
                if (pushed) Enqueue(popups[index], front: true);
                else Enqueue(popups[popups.Count - 1 - index]);
            }
        }
    }

    private void Enqueue(GeoscapePopup popup, Action<int>? chosen = null, bool front = false)
    {
        // GeoscapeState::popup pauses time and stops the globe rotating.
        if (front) _popups.Insert(0, new(popup, chosen, 0));
        else _popups.Add(new(popup, chosen, 0, Queued: true));
        _rotateLongitude = _rotateLatitude = 0;
        _dragging = false;
        InterruptForCover();
        if (popup.ResetsSpeedWhenShown) Send(new ResetClockSpeed());
    }

    private void SelectNext(int direction)
    {
        var visible = _targets.Visible(View);
        if (visible.Count == 0)
        {
            _selected = null;
            return;
        }
        var index = -1;
        if (_selected is not null)
            for (var position = 0; position < visible.Count; position++)
                if (GlobeTargets.Same(visible[position].Reference, _selected.Reference)) index = position;
        index = index < 0 ? (direction > 0 ? 0 : visible.Count - 1) : (index + direction + visible.Count) % visible.Count;
        _selected = visible[index];
    }

    private void OpenBases(int? baseId = null)
    {
        _rotateLongitude = _rotateLatitude = 0;
        _dragging = false;
        _screens.Push(NewBases(baseId), closed: AfterBasesClosed);
        ReportCover(true);
        _revision++;
    }

    // Time belongs to the geoscape: the base screens may not advance it behind its popups. With the application's menus they save and load nothing, as in the reference.
    // Over a battle's last windows no save is loaded: those belong to the campaign that would go.
    private IIndexedLoopClient NewBases(int? baseId) =>
        _setup.OpenBases?.Invoke(_session) ?? new CampaignLogisticsClient(_session, _setup.Font, _setup.Localize,
            _setup.Menu is null ? _setup.Save : null, _setup.Menu is not null || _setup.Load is null || _battleShown ? null : () =>
            {
                var session = _setup.Load();
                Replace(session);
                return session;
            }, advanceTime: false, baseId: baseId, buildNewBase: () => _buildNewBase = true);

    private void AfterBasesClosed()
    {
        // Placing the first base in the base screens enters the world, as GeoscapeState::init does.
        EnterWorld();
        Refresh();
        if (_buildNewBase)
        {
            _buildNewBase = false;
            BeginBasePlacement();
        }
        Redraw();
    }

    /// <summary>A port string (<see cref="PortStrings.Get"/>) in the geoscape's language.</summary>
    private string PortText(string key, params object?[] arguments) => PortStrings.Get(_setup.Localize, key, arguments);

    private void LoadCampaign()
    {
        Replace(_setup.Load!());
        _status = PortText("PORT_CAMPAIGN_LOADED");
    }

    private void Replace(CampaignUiSession session)
    {
        if (session.World is null) throw new InvalidOperationException("The loaded session has no world query.");
        // A session without a port is refused before the running one is touched: its cover and clock stay as they were.
        session = Hosted(session);
        ReportCover(false);
        _session = session;
        Port.TakeHostNotices();
        // Nothing owed by the old campaign's clock may run on the loaded one, nor a save it requested.
        Send(new InterruptClock());
        _pendingSaves.Clear();
        ForgetBattle();
        ForgetMusic();
        ForgetSounds();
        _popups.Clear();
        _selected = null;
        _selecting = null;
        _confirm = null;
        _intercept = null;
        _placing = null;
        _naming = null;
        _hover = _pendingHover = null;
        _rotateLongitude = _rotateLatitude = 0;
        _dragging = false;
        _buildNewBase = false;
        _suppressText = null;
        Send(new SelectClockSpeed(CampaignTimeSpeed.FiveSeconds));
        SyncScreens();
        // A loaded save always has a view: SavedGame's defaults are 0, 0, 0.
        ApplyView(session.GlobeView ?? new GlobeViewState(0, 0, 0));
        EnterWorld();
        Refresh();
    }

    private void EnterWorld()
    {
        var result = _session.Commands.Execute(new EnterCampaignWorld());
        _entryBlocked = result.Events.OfType<CampaignActionBlocked>().FirstOrDefault()?.Reason;
        if (_entryBlocked is not null) _status = PortText("PORT_WORLD_ENTRY_BLOCKED_REASON", _entryBlocked);
        _world = _session.World!.QueryWorld();
        _overview = _session.Queries.QueryOverview();
        _worldReady = _overview.Bases.Count != 0 && _overview.Bases[0].IsPlaced && _entryBlocked is null;
        // A new game whose rules fix the first base's site asks only for its name (BaseNameState with a fixed location).
        if (_naming is null && _overview.Bases.Count != 0 && _overview.Bases[0] is { IsPlaced: false, IsLocated: true } located)
            BeginNaming(name => PlaceStartingBase(0, name, located.Longitude, located.Latitude));
        // Any other starts by choosing the site (BuildNewBaseState for the first base).
        else if (_placing is null && _naming is null && _overview.Bases.Count != 0 && !_overview.Bases[0].IsPlaced && _session.Readiness is not null)
            BeginBasePlacement();
        Notify(result.Events.Where(static e => e is not CampaignActionBlocked).ToArray());
        ReopenPendingWindows();
    }

    /// <summary>
    /// A loaded campaign may stop at a battle request, a base defense or landing confirmations; their
    /// windows open again as they would have when the clock stopped.
    /// </summary>
    private void ReopenPendingWindows()
    {
        if (_session.Landings?.QueryDeploymentRequest() is { } request)
        {
            Notify([new DeploymentRequested(request)]);
            return;
        }
        if (_session.BaseDefense?.QueryBaseDefense() is { } defense)
        {
            Notify([new BaseDefenseStarted(defense.BaseId, defense.UfoUniqueId, defense.InstaHyper)]);
            return;
        }
        foreach (var landing in _session.Landings?.QueryLandingConfirmations() ?? [])
            Notify([new LandingConfirmationRequested(landing.Confirmation, landing.BaseId, landing.CraftTypeId, landing.CraftId,
                landing.Target, landing.MissionTexture, landing.GlobeTexture, landing.Shade)]);
    }

    /// <summary>Re-reads the world and repairs a selection whose target is gone.</summary>
    private void Refresh()
    {
        _hostRevision = Port.Revision;
        _world = _session.World!.QueryWorld();
        _overview = _session.Queries.QueryOverview();
        // The globe shades seasons as the campaign's globeSeasons option says, like the landing shades.
        _options = _options with { Seasons = _world.GlobeSeasons };
        _scene = GlobeScene.Build(_world, _setup.Rules, _setup.Localize, _placing is null ? null : _hover);
        _targets = GlobeTargets.Build(_world, _setup.Localize);
        RefreshInterceptions();
        if (_selected is not null) _selected = _targets.Find(_selected.Reference);
        RepairScreens();
        _globeDirty = true;
    }

    private void Redraw()
    {
        SyncScreens();
        if (_globeDirty)
        {
            // BuildNewBaseState switches radar lines on while a site is chosen.
            _renderer.Render(_scene, _overview.Time, _placing is null ? _options : _options with { RadarLines = true },
                _blinkOn, CraftRange());
            _globeDirty = false;
        }
        _frame.Clear(0);
        _frame.Blit(_renderer.Surface, 0, 0, transparent: false);
        DrawSidebar();
        DrawInterceptions();
        if (_naming is not null) DrawPopup(NamingPopup());
        else if (PopupShown) DrawPopup(_popups[0].Popup);
        _revision++;
    }

    private void DrawSidebar()
    {
        var overview = _overview;
        var time = overview.Time;
        // One value for the whole draw (ADR 0053): each read queries the host again.
        var clock = Time;
        Text(string.Create(CultureInfo.InvariantCulture, $"{time.Hour:00}:{time.Minute:00}:{time.Second:00}"), SidebarLeft, 8);
        Text(string.Create(CultureInfo.InvariantCulture, $"{time.Day:00}.{time.Month:00}.{time.Year}"), SidebarLeft, 20);
        Text(Funding(overview.Funds), SidebarLeft, 32);
        if (_selecting is not null)
        {
            DrawSelectionSidebar(SpeedTop + 2 * SpeedHeight);
            return;
        }
        if (_placing is not null)
        {
            DrawPlacementSidebar(SpeedTop + 2 * SpeedHeight);
            return;
        }
        for (var index = 0; index < SpeedLabels.Length; index++)
        {
            var top = SpeedTop + index * SpeedHeight;
            var current = (int)clock.Speed == index;
            _frame.FillRectangle(GlobeWidth + 2, top, Width - GlobeWidth - 4, SpeedHeight - 2, current ? HighlightColor : ButtonColor);
            Text(_setup.Localize(SpeedLabels[index]), SidebarLeft, top + 4, current ? (byte)0 : TextColor);
        }
        var y = SpeedTop + SpeedLabels.Length * SpeedHeight + 8;
        if (!_worldReady) Text(PortText(_entryBlocked is null ? "PORT_PLACE_A_BASE" : "PORT_WORLD_ENTRY_BLOCKED"), SidebarLeft, y);
        else if (!clock.Running) Text(PortText("PORT_TIME_HALTED"), SidebarLeft, y);
        y += 14;
        Text("B " + _setup.Localize("STR_BASES"), SidebarLeft, y);
        // GeoscapeState's Intercept button (also the I key).
        _frame.FillRectangle(GlobeWidth + 2, InterceptTop, Width - GlobeWidth - 4, SpeedHeight - 2, ButtonColor);
        Text(_setup.Localize("STR_INTERCEPT"), SidebarLeft, InterceptTop + 4, 0);
        y = InterceptTop + SpeedHeight;
        if (_selected is { } selected)
        {
            y += 24;
            Text(selected.Label, SidebarLeft, y);
            if (selected.Target is { Status.Length: > 0 } target) Text(target.Status, SidebarLeft, y + 12);
            if (selected.Craft is { } craft) Text(_setup.Localize(craft.Status), SidebarLeft, y + 12);
        }
        var message = clock.HaltReason ?? _status;
        if (message.Length != 0) Wrap(message, SidebarLeft, Height - 60, Width - SidebarLeft - 2);
    }

    private const int MaximumTargetChoices = 16;

    private void DrawPopup(GeoscapePopup popup)
    {
        var font = _setup.Font;
        PopupWidgets.DrawWindow(_frame, font, popup.Title, popup.Lines, popup.Actions.Count);
        for (var index = 0; index < popup.Actions.Count; index++)
        {
            var action = _control && popup.Actions[index].ControlAlternative is { } alternative ? alternative : popup.Actions[index];
            PopupWidgets.DrawButton(_frame, font, PopupWidgets.ButtonRectangle(font, Height, popup.Title, popup.Lines,
                popup.Actions.Count, index), action.Label, action.Disabled is not null);
        }
    }

    private int PopupButtonAt(GeoscapePopup popup, int x, int y) =>
        PopupWidgets.ButtonAt(_setup.Font, Height, popup.Title, popup.Lines, popup.Actions.Count, x, y);

    private void Text(string text, int x, int y, byte color = TextColor) =>
        _setup.Font.DrawTextShifted(_frame, text, x, y, color);

    /// <summary>Draws word-wrapped text and returns the y below it.</summary>
    private int Wrap(string text, int x, int y, int width, byte color = TextColor) =>
        PopupWidgets.Wrap(_frame, _setup.Font, text, x, y, width, color);

    /// <summary>Save and load report failures in the status line instead of ending the session.</summary>
    private void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                                          InvalidOperationException or ArgumentException or OverflowException or FormatException)
        {
            _status = error.Message;
        }
    }
}
