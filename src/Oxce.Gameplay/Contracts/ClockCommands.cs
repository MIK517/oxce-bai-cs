using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// A request to the host clock (ADR 0037 rule 5): a player asks, the host decides. Clock commands are data with a
/// sender like any other command; the session runs them itself under its lock and refuses a sender that is not attached.
/// </summary>
public interface IClockCommand : ICampaignCommand;

/// <summary>A speed button: selects the speed and resumes a halted clock.</summary>
public sealed record SelectClockSpeed(CampaignTimeSpeed Speed) : IClockCommand;

/// <summary>GeoscapeState::timerReset: back to five-second speed.</summary>
public sealed record ResetClockSpeed : IClockCommand;

/// <summary>A popup, a window or a loaded campaign stops what the current clock step still owes.</summary>
public sealed record InterruptClock : IClockCommand;

/// <summary>
/// Whether the sender's screens cover the geoscape; the clock and the dogfight timer wait while any player covers it. Sent every frame the
/// sender's cover is known, so it raises no event.
/// </summary>
public sealed record ReportClockCover(bool Covered) : IClockCommand;

/// <summary>A manual advance under the host's pause policy: refused while a player covers the geoscape or the clock is halted.</summary>
public sealed record AdvanceClock(int Ticks) : IClockCommand;

/// <summary>The clock's speed or running state changed: another client may show it.</summary>
public sealed record ClockChanged(CampaignTimeSpeed Speed, bool Running) : ICampaignEvent;

/// <summary>
/// What one host pump left for a player: the events of a clock step or a dogfight step the host ran (with the command that ran), and the
/// failure the host met, if any (the host has already halted the clock for it).
/// </summary>
public sealed record HostNotice(ICampaignCommand Command, IReadOnlyList<ICampaignEvent> Events, string? Fault);
