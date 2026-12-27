using Oxce.Gameplay.Contracts;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;


namespace Oxce.Engine.Geoscape;

/// <summary>
/// The host loop's battle hand-over (Phase 7 branch 3 S6b): when the session has a battle, the screens of its phase
/// (<see cref="BattleUiContext.Open"/>) go on the application's stack above the geoscape's state (ADR 0055), whose cover the
/// application reports to the clock (<see cref="Cover"/>); and the turn-1
/// save of <c>BattlescapeState::init</c> is requested when the first turn starts.
/// </summary>
public sealed partial class GeoscapeClient
{
    private BattleUiContext? _battle;
    private bool _battleShown;
    // The battle shown is over, though the windows that follow it are still above the geoscape.
    private bool _battleOver;
    // A battle in which this player has no unit: no screen opens, but its end lets the world be entered all the same.
    private bool _battleRefused;
    private (string Target, string CraftOrBase) _briefingNames = ("", "");

    /// <summary>The geoscape's own screen stack, with its base screens.</summary>
    public ScreenNavigator Screens => _screens;

    /// <summary>The battle screens' shared context while a battle is open, for tests and the host.</summary>
    public BattleUiContext? BattleContext => _battle;

    private bool CanHostBattle => _session.Battle is not null;

    /// <summary>
    /// Watches the session's battle and opens its screens once when the stack is free. The turn-1 save is requested by the
    /// pre-battle inventory screen that starts the first turn (<see cref="BattleUiContext.FirstTurnStarted"/>), as the reference
    /// sets it in <c>NextTurnState::close</c>, so it does not depend on when a tick sees the phase (a battle loaded already
    /// running makes no save).
    /// </summary>
    /// <returns>Whether it opened the battle's screens, which are above the geoscape now.</returns>
    private bool PollBattle()
    {
        // A busy session is not "no battle": the battle's client keeps its last view until the run is completed.
        if (SessionBusy) return false;
        if (!CanHostBattle)
        {
            _session.BattleFeed?.Take();
            return false;
        }
        // What another player finished while the windows of the last battle were open comes before the next one's.
        if (!_battleShown && _battle?.ShowEndingsHeard() == true)
        {
            _battleShown = true;
            ReportCover(true);
            _revision++;
            return true;
        }
        if (_session.Battle!.QueryBattleRevision() is null)
        {
            var over = _battle is not null || _battleRefused;
            _battleShown = _battleOver = false;
            _battle = null;
            // The port keeps the player's event stream until it is read, and only a battle shows it: what the geoscape hears is dropped.
            _session.BattleFeed?.Take();
            // A battle exists but this player controls none of its units (no slot): the session's refusal is the status, as no screen opens.
            _battleRefused = _session.Battle!.Refusal is not null;
            if (_session.Battle!.Refusal is { } refusal) _status = refusal.Code;
            else if (over && _entryBlocked is not null)
            {
                // A campaign loaded into its battle was refused the world until now (GeoscapeState::init after the battle).
                _status = "";
                EnterWorld();
                Refresh();
                Redraw();
            }
            return false;
        }
        if (_battleShown || ForeignScreens != 0) return false;
        OpenBattle();
        return _battleShown;
    }

    /// <summary>
    /// The application shows the geoscape: the battle's screens go on its stack from now on, and those of a battle that runs already, a
    /// loaded campaign's, at once, as <c>LoadGameState</c> pushes the battlescape over the geoscape it has just set.
    /// </summary>
    public void ShowOn(ScreenContext layer)
    {
        _setup = _setup with { Layer = layer ?? throw new ArgumentNullException(nameof(layer)) };
        PollBattle();
    }

    /// <summary>Pushes the screen of the battle's phase.</summary>
    private void OpenBattle()
    {
        _battle = new BattleUiContext(_session.Commands, _session.Battle!,
            _setup.Layer ?? throw new InvalidOperationException("The battle's screens need the application's stack: the host sets GeoscapeClientSetup.Layer or calls ShowOn."),
            _setup.Font, _setup.Localize)
        {
            SkipNextTurnScreen = _setup.SkipNextTurnScreen,
            HideUnseenPanics = _setup.HideUnseenPanics,
            HiddenMovementBackgroundChangeFrequency = _setup.HiddenMovementBackgroundChangeFrequency,
            VersionDisplay = _setup.VersionDisplay,
            Content = _setup.BattleContent,
        };
        _battle.FirstTurnStarted = RequestTurnOneSave;
        // The end turn command's autosave request (every autosaveFrequency turns) is made the same way, and other players' turns are shown from the feed.
        _battle.AutosaveRequested = RequestTurnOneSave;
        _battle.SaveRequested = (kind, inBattle) =>
        {
            if (_setup.SaveRequested is { } requested) Guard(() => requested(new CampaignSaveRequested(kind), inBattle));
        };
        _battle.Menu = _setup.Menu is { } open ? (menu, battle) => open(menu, battle) : null;
        _battle.Feed = _session.BattleFeed;
        _battle.Ended = () =>
        {
            _battleOver = true;
            _setup.BattleEnded?.Invoke();
        };
        _battle.IsResearched = _session.ResearchProduction is { } research ? research.QueryResearched : null;
        if (_session.Containment is { } containment && _session.EventWindows is { } windows)
        {
            _battle.After = new(containment, windows, id => _session.Queries.QueryOverview().Bases.FirstOrDefault(entry => entry.Id == id)?.Name ?? "", OpenBasesOverBattle, _setup.Rules, () => _session.Queries.QueryOverview().Bases is { Count: > 0 } bases ? bases[0].Id : null);
        }
        if (!_battle.Open(_briefingNames.Target, _briefingNames.CraftOrBase)) return;
        // The lines are the briefing's of this battle only: a battle loaded later is named by its save, not by these.
        _briefingNames = ("", "");
        (_battleShown, _battleOver) = (true, false);
        _rotateLongitude = _rotateLatitude = 0;
        _dragging = false;
        ReportCover(true);
        _revision++;
    }

    /// <summary>
    /// BriefingState's lines, read from the request before <see cref="StartBattle"/> consumes it: the target is the landing's
    /// destination, the second line the craft that landed (or the base that defends).
    /// </summary>
    private void CaptureBriefingNames()
    {
        _briefingNames = ("", "");
        if (_session.Landings?.QueryDeploymentRequest() is not { } request) return;
        var target = request.Target.Kind == WorldTargetKind.Base && request.CraftTypeId.Length == 0
            ? ""
            : GeoscapeScreens.TargetName(_world, request.Target, _setup.Localize);
        var craft = _world.Crafts.FirstOrDefault(entry => entry.BaseId == request.BaseId && entry.TypeId == request.CraftTypeId &&
            entry.Id == request.CraftId);
        // BriefingState: tr("STR_CRAFT_").arg(craft name), or tr("STR_BASE_UC_").arg(base name) for a base defense.
        var owner = craft is not null
            ? GeoscapeNotifications.Format(_setup.Localize("STR_CRAFT_"), GeoscapeScreens.CraftName(craft, _setup.Localize))
            : _overview.Bases.FirstOrDefault(entry => entry.Id == request.BaseId) is { } home
                ? GeoscapeNotifications.Format(_setup.Localize("STR_BASE_UC_"), home.Name)
                : "";
        _briefingNames = (target, owner);
    }

    private void RequestTurnOneSave()
    {
        if (_setup.SaveRequested is { } requested) Guard(() => requested(new CampaignSaveRequested(CampaignSaveKind.BattleTurnOne), true));
    }

    /// <summary>The base screens over the battle's last windows, so on the application's stack, the globe's being covered.</summary>
    private void OpenBasesOverBattle(int baseId) => _battle!.Screens.Push(NewBases(baseId), AfterBasesClosed);

    private void ForgetBattle()
    {
        _battle = null;
        _battleShown = _battleOver = _battleRefused = false;
        _briefingNames = ("", "");
    }
}
