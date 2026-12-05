using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>One alien item (<see cref="Item"/>, its string ID) and how many of it a containment decision's command takes.</summary>
public sealed record ContainmentSelection(string Item, int Quantity);

/// <summary>
/// The containment screen's OK and Sell buttons (<c>ManageAlienContainmentState::dealWithSelectedAliens</c>) for a pending containment decision (Phase 7 branch 7 S10a): the selected live aliens leave the
/// base's stores, and are killed (<see cref="Sell"/> false: the corpses join the stores when the alien's armor has a recoverable corpse) or sold (the funds gain their adjusted sell cost). The hidden OK is a
/// refusal: the prison type must hold the aliens that remain (<c>containment.still-overcrowded</c>), and the quantities stay within the stock (<c>containment.beyond-stock</c>). The screen's OK sells exactly
/// when the mod lets live aliens be sold and keeps no corpses; its Sell button exists only when both options are on. A decision whose prison type now fits closes.
/// </summary>
public sealed record ManageContainment(int DecisionId, IReadOnlyList<ContainmentSelection> Selections, bool Sell) : ICampaignCommand;

/// <summary>
/// The containment screen's cleanup button (<c>Base::cleanupPrisons</c>): the prison type's interrogations are cancelled (the scientists freed, the alien back in the stores) and its incoming prisoners
/// delivered at once. Refused when the screen would hide the button (<c>containment.cleanup-unavailable</c>).
/// </summary>
public sealed record CleanupPrisons(int DecisionId) : ICampaignCommand;

/// <summary>A row of the containment screen's list: the alien item (or the research that holds one with none in the stores), how many are stored and under interrogation, and the sell cost when it can be sold.</summary>
public sealed record ContainmentAlienRow(string Item, int Stored, int Interrogated, long? SellPrice);

/// <summary>
/// A pending containment decision as the containment screen shows it (<c>ManageAlienContainmentState::resetListAndTotals</c>): the space the prison type has and uses at the base, the Transfer and cleanup
/// buttons, which of the kill and sell actions the options allow, and the list. A decision is raised when the debriefing leaves a prison type overfull, and holds time and saves until it closes.
/// </summary>
public sealed record ContainmentDecisionView(int Id, int BaseId, string BaseName, int PrisonType, int Available, int Used, bool Overcrowded, bool TransferShown, bool CleanupShown,
    bool KillAllowed, bool SellAllowed, IReadOnlyList<ContainmentAlienRow> Aliens);

/// <summary>The campaign's pending containment decisions, by ID.</summary>
public interface IContainmentQuery
{
    /// <summary>The decisions waiting for an answer, oldest first; none when time and saves are free of them.</summary>
    IReadOnlyList<ContainmentDecisionView> QueryContainmentDecisions();

    /// <summary>Whether the decision still waits for an answer. Cheap (no view is built), for a client that polls it every frame.</summary>
    bool IsPending(int decisionId) => QueryContainmentDecisions().Any(decision => decision.Id == decisionId);
}

/// <summary>A containment decision answered by <see cref="ManageContainment"/>: what was sold (<see cref="Proceeds"/>, the funds gained) and whether the decision closed.</summary>
public sealed record ContainmentManaged(int DecisionId, int BaseId, int PrisonType, bool Sold, long Proceeds, bool Closed) : ICampaignEvent;

/// <summary>A prison type cleaned up by <see cref="CleanupPrisons"/>, and whether the decision closed.</summary>
public sealed record PrisonsCleaned(int DecisionId, int BaseId, int PrisonType, bool Closed) : ICampaignEvent;

/// <summary>A containment decision closed by a command other than the screen's own two (Phase 6's transfer that made the prison type fit): the client refreshes its window from <see cref="IContainmentQuery"/>.</summary>
public sealed record ContainmentDecisionClosed(int DecisionId, int BaseId, int PrisonType) : ICampaignEvent;

/// <summary>The reasons the containment decision's commands, time and saves refuse.</summary>
internal static class ContainmentReasons
{
    internal static readonly CampaignReason Pending = new("containment.pending",
        "A containment decision is pending: live aliens at a base have no containment for them, and the debriefing's containment screen does not close until they fit (kill, sell, transfer or clean up). Time does not advance and the campaign is not saved meanwhile.");

    internal static readonly CampaignReason NoDecision = new("containment.no-decision",
        "No pending containment decision has this ID.");

    internal static readonly CampaignReason SelectionInvalid = new("containment.selection-invalid",
        "A selection names an item that is not a live alien of the decision's prison type in the base's stores, names one twice, or has a quantity of zero or less.");

    internal static readonly CampaignReason BeyondStock = new("containment.beyond-stock",
        "A selection takes more of an alien than the base's stores hold.");

    internal static readonly CampaignReason KillUnavailable = new("containment.kill-unavailable",
        "The screen's OK sells the aliens when the mod lets live aliens be sold and keeps no corpses: they cannot be killed then.");

    internal static readonly CampaignReason SellUnavailable = new("containment.sell-unavailable",
        "The mod does not let live aliens be sold (canSellLiveAliens).");

    internal static readonly CampaignReason FundsRange = new("containment.funds-range",
        "The sale exceeds the supported funds range.");

    internal static readonly CampaignReason StaffRange = new("containment.staff-range",
        "The scientists freed by the cleanup would exceed the supported staff range.");

    /// <summary>
    /// The port's work bound on an item price script (Phase 6's forecast bound; the reference always sells at the adjusted cost). With live aliens sellable and corpses not kept, the screen's OK only sells,
    /// so a decision whose price the port cannot compute can be answered by a transfer or a cleanup only, and <c>containment.pending</c> holds time and saves until one makes the prison type fit.
    /// </summary>
    internal static CampaignReason PriceUnavailable(string detail) => new("containment.price-unavailable", detail);

    internal static readonly CampaignReason StillOvercrowded = new("containment.still-overcrowded",
        "The prison type would still not hold the aliens that remain: the screen hides OK and Sell until it does.");

    internal static readonly CampaignReason CleanupUnavailable = new("containment.cleanup-unavailable",
        "The screen shows the cleanup button only for an overcrowded prison type with prisoners under interrogation or on their way that exceed its space.");
}
