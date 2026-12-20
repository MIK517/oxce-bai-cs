using System.Globalization;
using Oxce.Core.Options;
using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary>What follows the options' OK.</summary>
public enum OptionsOutcome
{
    /// <summary>The section the options were opened from is opened again.</summary>
    Applied,

    /// <summary>The display changed: the player has fifteen seconds to keep it (<see cref="OptionsConfirmState"/>).</summary>
    ConfirmDisplay,

    /// <summary>An option needs the content loaded again.</summary>
    Restart,

    /// <summary>The open campaign cannot take a changed option (<see cref="GameOptions.Refused"/>): nothing was applied or saved.</summary>
    Refused,
}

/// <summary>
/// The options as the options screens edit them (ADR 0054): a draft over the running application's options, with the display's second
/// set in it. Nothing of the draft counts before <see cref="Apply"/> but the mouse capture.
/// </summary>
public sealed class GameOptions
{
    /// <summary>The refusal of an option that the open campaign plays with.</summary>
    public const string CampaignCode = "menu.campaign-options-unsupported (Phase 8 branch 2 S13)";

    private static readonly (string Id, string Text)[] DeveloperValues =
    [
        ("debug", "true"), ("language", "en-US"), ("musicVolume", "15"), ("soundVolume", "15"), ("uiVolume", "15"), ("keyFps", "0"),
        ("playIntro", "false"), ("autosave", "false"), ("showFundsOnGeoscape", "true"), ("battleFireSpeed", "16"), ("battleXcomSpeed", "1"),
        ("battleNotifyDeath", "true"), ("battleNewPreviewPath", "3"), ("battleUFOExtenderAccuracy", "true"), ("showMoreStatsInInventoryView", "true"),
        ("battleAutoEnd", "true"), ("disableAutoEquip", "true"), ("strafe", "true"), ("skipNextTurnScreen", "true"), ("alienBleeding", "true"),
    ];

    private readonly ScreenApp _app;
    private readonly Func<UserOptions> _load;
    private readonly Action<UserOptions> _save;

    // The globals of the reference: what the pages changed, with the display in use.
    private UserOptions? _edited;

    // The new* variables: only its display options count.
    private UserOptions _display = UserOptions.Defaults;

    // The application's options the draft has taken its last changes from.
    private UserOptions _seen = UserOptions.Defaults;

    // After an OK: the display that was in use before it.
    private UserOptions? _previous;

    // Both sets as they were before the defaults, which a refusal brings back.
    private (UserOptions Edited, UserOptions Display)? _beforeDefaults;

    /// <param name="app">The application the options are applied to.</param>
    /// <param name="load">The options as last saved.</param>
    /// <param name="save">Saves the options; a failure is its own to log.</param>
    public GameOptions(ScreenApp app, Func<UserOptions> load, Action<UserOptions> save)
    {
        _app = app ?? throw new ArgumentNullException(nameof(app));
        _load = load ?? throw new ArgumentNullException(nameof(load));
        _save = save ?? throw new ArgumentNullException(nameof(save));
    }

    /// <summary>
    /// <c>Options::reload</c>: a page changed what only a new load of the content takes. The next OK from the main menu restarts, also
    /// when the change was made over a campaign; Cancel forgets it.
    /// </summary>
    public bool RestartNeeded { get; set; }

    /// <summary>The options the open campaign could not take at the last OK; empty when it was not refused.</summary>
    public IReadOnlyList<string> Refused { get; private set; } = [];

    /// <summary>The options as the pages show them, with the display the player chose.</summary>
    public UserOptions Draft => Edited().WithFrom(_display, DisplayOptions.Ids);

    /// <summary><c>Options::backupDisplay</c>: a new draft of the application's options, made by the menu that opens the options.</summary>
    public void Begin()
    {
        _edited = _display = _seen = _app.Options;
        _previous = null;
        _beforeDefaults = null;
        Refused = [];
    }

    /// <summary>Changes an option of the draft. The mouse capture acts at once, as in the reference, and the volumes are told to the application.</summary>
    public void Set(string id, string text)
    {
        var edited = Edited();
        if (DisplayOptions.Ids.Contains(id))
        {
            _display = _display.With(id, text);
            return;
        }
        _edited = edited.With(id, text);
        if (id is "soundVolume" or "musicVolume" or "uiVolume") _app.SetVolumes(_edited);
        if (id != "captureMouse") return;
        _app.CaptureMouse(_edited.GetBool(id));
        _seen = _app.Options;
    }

    /// <summary>
    /// <c>OptionsBaseState::resize</c>: the player resized the window, so its size is the one chosen. While the display is asked about it is
    /// the old display's too, as the reference sets both sets: No keeps the size and brings back the rest.
    /// </summary>
    public void FollowWindow(int width, int height)
    {
        if (_edited is null && _previous is { } previous)
        {
            _previous = WithSize(previous);
            return;
        }
        Edited();
        _display = WithSize(_display);

        UserOptions WithSize(UserOptions options) => options
            .With("displayWidth", width.ToString(CultureInfo.InvariantCulture))
            .With("displayHeight", height.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// <c>Options::resetDefault(false)</c>: every option at its default, the entries of another fork gone (<c>Options::save(true)</c>) and
    /// the mods' recommended options due again at the next load. Both sets of the display are the defaults, so it is not asked about.
    /// </summary>
    /// <param name="developer">With the Ctrl key: the values the reference's developer prefers.</param>
    public void RestoreDefaults(bool developer)
    {
        _beforeDefaults = (Edited(), _display);
        _display = UserOptions.Defaults;
        _edited = developer
            ? DeveloperValues.Aggregate(UserOptions.Defaults, static (options, value) => options.With(value.Id, value.Text))
            : UserOptions.Defaults;
    }

    /// <summary>
    /// <c>OptionsBaseState::btnOkClick</c>: the draft becomes the application's options and is saved. Over a campaign a change of an option
    /// it plays with is refused before anything else (ADR 0054): the draft goes on, as it was before the defaults were restored.
    /// </summary>
    public OptionsOutcome Apply(OptionsOrigin origin)
    {
        var previous = Edited();
        var applied = Draft;
        // A video mode without a width or a height keeps the window's own (SDL_SetVideoMode).
        foreach (var id in new[] { "displayWidth", "displayHeight" })
        {
            if (applied.GetInt(id) <= 0) applied = applied.With(id, previous.Get(id));
        }
        Refused = origin == OptionsOrigin.Menu ? [] : ApplicationOptions.CampaignChanges(_app.Options, applied);
        if (Refused.Count != 0)
        {
            if (_beforeDefaults is { } before) (_edited, _display) = before;
            _beforeDefaults = null;
            return OptionsOutcome.Refused;
        }
        Change(applied, origin);
        (_previous, _edited, _beforeDefaults) = (previous, null, null);
        if (RestartNeeded && origin == OptionsOrigin.Menu) return OptionsOutcome.Restart;
        return DisplayOptions.NeedConfirmation(previous, applied) ? OptionsOutcome.ConfirmDisplay : OptionsOutcome.Applied;
    }

    /// <summary><c>OptionsConfirmState::btnNoClick</c>: the display from before the OK comes back; the other options stay.</summary>
    public void RevertDisplay(OptionsOrigin origin)
    {
        var previous = _previous ?? throw new InvalidOperationException("No display was applied.");
        _previous = null;
        Change(_app.Options.WithFrom(previous, DisplayOptions.Ids), origin);
    }

    /// <summary><c>OptionsBaseState::btnCancelClick</c>: the draft is dropped and the saved options count again. The window stays as it is, and so
    /// does what an open campaign plays with, should the file differ: the menus and the campaign keep one language and one set of keys.</summary>
    public void Cancel(OptionsOrigin origin)
    {
        Edited();
        _edited = null;
        RestartNeeded = false;
        var saved = _load();
        _app.ApplyOptions(saved.WithFrom(_app.Options,
            origin == OptionsOrigin.Menu ? DisplayOptions.Ids : DisplayOptions.Ids.Concat(ApplicationOptions.CampaignChanges(_app.Options, saved))));
        _app.CaptureMouse(_app.MouseCaptured);
    }

    private void Change(UserOptions options, OptionsOrigin origin)
    {
        _app.ChangeOptions(options, origin == OptionsOrigin.Battlescape);
        // With the ID of the language loaded, which the defaults leave empty.
        _save(_app.Options);
    }

    // What a key or the window changed in the application meanwhile (Ctrl+G, Ctrl+U, Alt+Enter, a resize) is in the draft too: in the
    // reference both are the same variables.
    private UserOptions Edited()
    {
        var edited = _edited ?? throw new InvalidOperationException("The options are not being edited.");
        if (ReferenceEquals(_seen, _app.Options)) return edited;
        var (before, now) = (_seen, _app.Options);
        _seen = now;
        return _edited = edited.WithFrom(now, now.ToTextMap().Where(option => before.Get(option.Key) != option.Value).Select(static option => option.Key));
    }
}
