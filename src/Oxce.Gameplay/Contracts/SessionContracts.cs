using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// A player of the host's session (ADR 0037). Single-player has one: <see cref="Local"/>. The value is data, so it
/// can be sent over a wire later.
/// </summary>
public readonly record struct PlayerId(int Value)
{
    /// <summary>The one player of a single-player session.</summary>
    public static PlayerId Local => new(0);

    /// <summary>The host itself: the clock's time advances and extension commands.</summary>
    public static PlayerId Host => new(-1);

    public override string ToString() => Value == -1 ? "the host" : $"player {Value}";
}

/// <summary>A command target that also learns who sent the command.</summary>
public interface IActorCommandTarget : ICampaignCommandTarget
{
    CampaignCommandResult Execute(PlayerId actor, ICampaignCommand command);
}

/// <summary>
/// A layer under the session that originates commands of its own (extensions). The session hands it a route so
/// those commands are executed and broadcast through the session instead of bypassing it.
/// </summary>
public interface IHostRoutedCommands
{
    ICampaignCommandTarget? HostRoute { get; set; }
}

/// <summary>
/// A command that addresses one battle unit by its stable ID. The session checks that the sender controls the unit
/// before the simulation sees the command; rules never check ownership (Phase 7 plan D2).
/// </summary>
public interface IUnitCommand : ICampaignCommand
{
    int UnitId { get; }
}

/// <summary>
/// Marks a command the session may run on a worker (<c>SessionHandle.Submit</c>, ADR 0043): it keeps the session busy until the frame thread completes it.
/// <c>EndTurn</c> alone, since the AI's whole turn runs inside it.
/// </summary>
public interface IBackgroundCommand : ICampaignCommand;

/// <summary>Which player controls a unit. The battle supplies it; the session only asks.</summary>
public interface IUnitControllers
{
    /// <summary>The controlling player, or null when the unit does not exist or no player controls it (AI units).</summary>
    PlayerId? ControllerOf(int unitId);
}

/// <summary>
/// Receives the events the session commits that its player's viewer may see, whoever caused them (ADR 0037 rule 3); a batch with
/// nothing left to see is not delivered. Calls come in commit order, one at a time, and must not submit commands. They come on the thread that commits
/// the command: the caller's for a command that runs at once, and for a background one (<see cref="IBackgroundCommand"/>) the thread that completes the run (the frame thread), never the
/// worker that ran it.
/// </summary>
public interface ISessionClient
{
    void OnEvents(SessionEvents batch);
}

/// <summary>
/// The events of one committed command, as the receiving client may see them, and the player who sent it. <see cref="Command"/> is the
/// sender's own command: the sender and every client hearing a host command get it, other players get null (they get the events,
/// not what another player asked for).
/// </summary>
public sealed record SessionEvents(PlayerId Actor, ICampaignCommand? Command, IReadOnlyList<ICampaignEvent> Events);

/// <summary>Classified refusals the session itself produces.</summary>
public static class SessionReasons
{
    public const string PlayerNotAttached = "session.player-not-attached";
    public const string ClockCovered = "session.clock-covered";
    public const string ClockHalted = "session.clock-halted";
    public const string UnitNotControlled = "session.unit-not-controlled";
    public const string UnitUnknown = "session.unit-unknown";
    public const string PlayerHasNoSlot = "session.player-has-no-slot";
    public const string UnitCommandsUnavailable = "session.unit-commands-unavailable";
    public const string ClockSpeedInvalid = "session.clock-speed-invalid";
    public const string ClockCommandFromHost = "session.clock-command-from-host";
    public const string ClockRequestUnknownCode = "session.clock-request-unknown";
    public const string CommandRunning = "session.command-running";

    /// <summary>A transient refusal: a background command is running, so nothing else is accepted until its run is completed.</summary>
    public static CampaignReason Running() =>
        new(CommandRunning, "A command is still running; wait for it to finish.");

    public static CampaignReason NotAttached(PlayerId player) =>
        new(PlayerNotAttached, $"{player} is not attached to the session.");

    public static CampaignReason Covered() =>
        new(ClockCovered, "A screen above the geoscape has paused time.");

    public static CampaignReason Halted(string? reason) =>
        new(ClockHalted, reason ?? "Time is halted until a speed is selected.");

    public static CampaignReason NotControlled(PlayerId player, int unitId) =>
        new(UnitNotControlled, $"{player} does not control unit {unitId}.");

    public static CampaignReason NoSlot() =>
        new(PlayerHasNoSlot, "The player controls no unit of the battle, so it has no view of it.");

    /// <summary>A unit no human slot controls: an AI unit or none at all, which the refusal does not tell apart (a hidden unit stays hidden).</summary>
    public static CampaignReason Unknown(int unitId) => new(UnitUnknown, $"No unit {unitId} is available to command.");

    public static CampaignReason NoUnits() =>
        new(UnitCommandsUnavailable, "The session has no battle whose units can be commanded.");

    public static CampaignReason SpeedInvalid(CampaignTimeSpeed speed) =>
        new(ClockSpeedInvalid, $"{(int)speed} is not a clock speed.");

    public static CampaignReason ClockRequestUnknown(ICampaignCommand command) =>
        new(ClockRequestUnknownCode, $"{command.GetType().Name} is not a known clock request.");

    public static CampaignReason ClockFromHost() =>
        new(ClockCommandFromHost, "A clock request comes from a player; the host runs its own clock.");
}

/// <summary>
/// A long command in flight that a screen polls (ADR 0053): open until the host completes it, then its result is taken once. The exception that escaped the
/// command is rethrown by <see cref="TryTake"/>, once.
/// </summary>
public interface IPendingCommand
{
    /// <summary>True until the host has completed the command.</summary>
    bool IsOpen { get; }

    /// <summary>The sender's result once the command is complete: false before, and false after it was taken.</summary>
    bool TryTake(out CampaignCommandResult result);
}

/// <summary>A pending command that was answered at once: a refusal, or a command run without a worker.</summary>
public static class PendingCommands
{
    public static IPendingCommand Answered(CampaignCommandResult result) => new AnsweredCommand(result ?? throw new ArgumentNullException(nameof(result)));

    private sealed class AnsweredCommand(CampaignCommandResult result) : IPendingCommand
    {
        private bool _taken;

        public bool IsOpen => false;

        public bool TryTake(out CampaignCommandResult taken)
        {
            taken = _taken ? default! : result;
            if (_taken) return false;
            _taken = true;
            return true;
        }
    }
}

/// <summary>
/// The host clock as a client sees it in one frame (ADR 0053): an immutable value, read again each frame. <see cref="Time"/> is null while a command
/// runs (the client keeps its last view).
/// </summary>
public readonly record struct SessionClockView(CampaignTime? Time, CampaignTimeSpeed Speed, bool Running, string? HaltReason, bool TimeCanRun, bool Busy)
{
    /// <summary>
    /// True when time does not advance now: the clock was halted or the host does not let it run. A client's aggregate, not GeoscapeState's
    /// <c>_pause</c> (timeAdvance's interrupt for a dogfight or a zoom), which the host handles within the frame.
    /// </summary>
    public bool Paused => !Running || !TimeCanRun;
}

/// <summary>
/// The only way a screen reaches the host (ADR 0053): commands as one player, a long command with a pending result, the clock as a value, the
/// player's event stream and the typed queries registered for clients (any other query type is null). Single-player screens use it as a remote one will.
/// </summary>
public interface ISessionPort : ICampaignCommandTarget, ICampaignQueryProvider
{
    /// <summary>The player the port acts as.</summary>
    PlayerId Player { get; }

    /// <summary>True while a long command runs: queries are refused, and the client keeps its last view.</summary>
    bool Busy { get; }

    /// <summary>The clock as of now.</summary>
    SessionClockView ClockView { get; }

    /// <summary>This player's battle queries, the viewer fixed by the host; null when the host publishes no battle.</summary>
    IBattlePlayerQueries? Battle { get; }

    /// <summary>
    /// Sends a command that may run on a worker (<see cref="IBackgroundCommand"/>); the result is polled. Any other command, and a refusal, comes back
    /// already answered.
    /// </summary>
    IPendingCommand Submit(ICampaignCommand command);

    /// <summary>
    /// The events the player's view heard since the last call, in commit order (as <see cref="ISessionClient"/> hears them): the first call asks for them and
    /// returns none, so a port nobody reads keeps nothing.
    /// After that call the stream is kept until it is taken, every host step included, so a reader drains it every frame.
    /// </summary>
    IReadOnlyList<SessionEvents> TakeEvents();

    /// <summary>
    /// Counts the players' commands the host has committed, any player's (a refusal or a clock request without events is not counted, nor the host's own
    /// commands: clock chunks, dogfight steps and extension commands reach a client as <see cref="TakeHostNotices"/> once a step ends). A client polls it and
    /// refreshes from its queries when it moves, so another player's command is seen without reading the event stream, which one reader drains. It moves
    /// even when the player's view keeps nothing of the batch.
    /// </summary>
    long Revision { get; }

    /// <summary>The host's clock and dogfight steps since the last call, in order: the first call asks for them and returns none.</summary>
    IReadOnlyList<HostNotice> TakeHostNotices();

    /// <summary>
    /// A client's frame for a host no host loop pumps (a test or the app's smoke run): the host runs one frame. While a host loop runs it
    /// does nothing, so no client ticks the clock on top of the host.
    /// </summary>
    void PumpWithoutHostLoop(TimeSpan elapsed);
}
