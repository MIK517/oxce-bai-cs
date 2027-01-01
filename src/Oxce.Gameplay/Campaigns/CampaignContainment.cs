using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// The pending containment decision (Phase 7 branch 7 S10a, ADR 0044): after the debriefing's <c>btnOkClick</c> refresh, each prison type still overfull at the base is a decision with an ID that holds time and
/// saves until the aliens fit (the reference's containment screen hides OK and Cancel while overcrowded and its autosave waits below it). <see cref="ManageContainment"/> and <see cref="CleanupPrisons"/> answer it, and
/// so does any other command that makes the prison type fit (the screen's Transfer button). A decision is never saved: saving is refused while one is pending.
/// </summary>
public sealed partial class CampaignState : IContainmentQuery
{
    private sealed record ContainmentDecision(int Id, int BaseId, int PrisonType);

    private sealed class ContainmentQuery(CampaignState campaign) : IContainmentQuery
    {
        public IReadOnlyList<ContainmentDecisionView> QueryContainmentDecisions() => ((IContainmentQuery)campaign).QueryContainmentDecisions();

        public bool IsPending(int decisionId) => campaign.Read(() => campaign.FindContainmentDecision(decisionId) is not null);
    }

    private readonly List<ContainmentDecision> _containmentDecisions = [];
    private int _nextContainmentDecision = 1;

    private void RegisterContainment(CampaignCapabilityRegistry registry)
    {
        // An adapter, not the campaign: a client built from a session handle reads the decisions without holding the campaign.
        registry.Query<IContainmentQuery>(new ContainmentQuery(this));
        registry.Command<ManageContainment>(ManageContainmentCommand);
        registry.Command<CleanupPrisons>(CleanupPrisonsCommand);
        registry.Preflight(CampaignPreflightOrder.ContainmentDecision, "containment decision", _ => _containmentDecisions.Count != 0 ? ContainmentReasons.Pending.Text : null);
        registry.SaveGate(() => _containmentDecisions.Count != 0 ? ContainmentReasons.Pending.Text : null);
        registry.Transient("containment decisions", this, static (source, shadow) =>
        {
            Replace(shadow._containmentDecisions, source._containmentDecisions);
            shadow._nextContainmentDecision = source._nextContainmentDecision;
        });
        registry.Adopt("containment decisions", this, static (shadow, campaign) =>
        {
            Replace(campaign._containmentDecisions, shadow._containmentDecisions);
            campaign._nextContainmentDecision = shadow._nextContainmentDecision;
        });
    }

    /// <summary>
    /// <c>ManageAlienContainmentState</c>'s overcrowded test: the prison type holds fewer aliens than it has (the stores', the ones in transfer and the interrogations), where it has none or the limits are
    /// enforced (otherwise the reference lets the base keep more than the prison holds).
    /// </summary>
    private bool ContainmentOvercrowded(BaseState owner, int prisonType, long taken = 0)
    {
        var available = AvailableContainment(owner, prisonType);
        return (available == 0 || Options.StorageLimitsEnforced) && available - (UsedContainment(owner, prisonType) - taken) < 0;
    }

    /// <summary><c>Base::getUsedContainment</c> with <c>onlyExternal</c>: the aliens in transfer and the interrogations, not the stores'.</summary>
    private long ExternalContainment(BaseState owner, int prisonType) =>
        owner.Transfers.Where(transfer => IsPrisonerTransfer(transfer, prisonType)).Sum(transfer => (long)transfer.Quantity) + owner.Research.Count(project => HeldAlien(project, prisonType) is not null);

    /// <summary>Whether the transfer is an undelivered live alien item of the prison type.</summary>
    private bool IsPrisonerTransfer(TransferSnapshot transfer, int prisonType) =>
        !transfer.Delivered && transfer.Kind == CampaignTransferKind.Item && _content.RuntimeRules.Items.GetRequiredValue(transfer.RuleId) is { IsAlien: true } rule && rule.PrisonType == prisonType;

    /// <summary>The live alien item a research project holds, when it is of the prison type (<c>isHoldingNeededItem</c>, <c>isAlien</c>, <c>getPrisonType</c>).</summary>
    private (string Id, RuntimeItemRule Rule)? HeldAlien(ResearchProjectState project, int prisonType)
    {
        var research = _content.RuntimeRules.Research[project.Rule].Value;
        if (!HoldsResearchItem(research) || research.NeededItem is not { } needed || !_content.RuntimeRules.Items.TryGet(needed, out var item)) return null;
        var rule = _content.RuntimeRules.Items[item].Value;
        return rule is { IsAlien: true } && rule.PrisonType == prisonType ? (needed, rule) : null;
    }

    /// <summary>The cleanup button (<c>ManageAlienContainmentState::resetListAndTotals</c>): an overcrowded prison type whose prisoners in transfer and interrogation alone exceed its space.</summary>
    private bool CleanupShown(BaseState owner, int prisonType)
    {
        var external = ExternalContainment(owner, prisonType);
        return ContainmentOvercrowded(owner, prisonType) && external > 0 && AvailableContainment(owner, prisonType) < external;
    }

    /// <summary>
    /// After <c>btnOkClick</c>'s refresh: each prison type still in state 2 that the base cannot hold becomes a pending decision, in ascending prison type order (the reference opens the screens in that order, so the player sees the highest type first). A base already
    /// holding a decision for the type keeps it.
    /// </summary>
    internal void RaiseContainmentDecisions(BaseState owner, IReadOnlyDictionary<int, int> states)
    {
        foreach (var prisonType in states.Where(static pair => pair.Value == 2).Select(static pair => pair.Key).Order())
            if (ContainmentOvercrowded(owner, prisonType) && !_containmentDecisions.Any(decision => decision.BaseId == owner.Id && decision.PrisonType == prisonType))
                _containmentDecisions.Add(new ContainmentDecision(_nextContainmentDecision++, owner.Id, prisonType));
    }

    /// <summary>Closes the decisions whose prison type now fits (or whose base is gone); run after every command. The ones closed are returned.</summary>
    private List<ContainmentDecision> CloseFittingContainmentDecisions()
    {
        var closed = _containmentDecisions.Where(decision => BaseById(decision.BaseId) is not { } owner || !ContainmentOvercrowded(owner, decision.PrisonType)).ToList();
        _containmentDecisions.RemoveAll(closed.Contains);
        return closed;
    }

    /// <summary>A command other than the containment screen's two that made a prison type fit: each decision it closed is announced after the command's own events.</summary>
    private CampaignCommandResult CloseContainmentAfter(CampaignCommandResult result)
    {
        var closed = CloseFittingContainmentDecisions();
        return closed.Count == 0 ? result : new([.. result.Events, .. closed.Select(static decision => new ContainmentDecisionClosed(decision.Id, decision.BaseId, decision.PrisonType))]);
    }

    private (ContainmentDecision Decision, BaseState Owner)? FindContainmentDecision(int id) =>
        _containmentDecisions.Find(candidate => candidate.Id == id) is { } decision && BaseById(decision.BaseId) is { } owner ? (decision, owner) : null;

    IReadOnlyList<ContainmentDecisionView> IContainmentQuery.QueryContainmentDecisions() => Read<IReadOnlyList<ContainmentDecisionView>>(() =>
        [.. _containmentDecisions.Select(decision => (decision, owner: BaseById(decision.BaseId))).Where(static pair => pair.owner is not null).Select(pair => ContainmentView(pair.decision, pair.owner!))]);

    private ContainmentDecisionView ContainmentView(ContainmentDecision decision, BaseState owner)
    {
        var rules = _content.RuntimeRules;
        var type = decision.PrisonType;
        // The research that holds an alien of the type: a row's interrogation count (each research once), and the rows of what the stores no longer hold.
        var research = owner.Research.Where(project => HeldAlien(project, type) is not null).Select(project => rules.Research.GetExternalId(project.Rule)).ToList();
        List<ContainmentAlienRow> rows = [];
        foreach (var entry in rules.Items.Rules)
        {
            var stored = owner.Items.GetValueOrDefault(rules.Items.GetRequired(entry.Id));
            if (stored <= 0 || entry.Value is not { IsAlien: true } rule || rule.PrisonType != type) continue;
            var interrogated = research.Remove(entry.Id) ? 1 : 0;
            long? price = null;
            if (Options.CanSellLiveAliens && ItemPrice(entry.Id, rule, false, out var unavailable) is var adjusted && unavailable is null) price = adjusted;
            rows.Add(new ContainmentAlienRow(entry.Id, stored, interrogated, price));
        }
        rows.AddRange(research.Select(static name => new ContainmentAlienRow(name, 0, 1, null)));
        var overcrowded = ContainmentOvercrowded(owner, type);
        return new ContainmentDecisionView(decision.Id, owner.Id, owner.Name, type, Shown(AvailableContainment(owner, type)), Shown(UsedContainment(owner, type)), overcrowded, overcrowded,
            CleanupShown(owner, type), KillAllowed: !(Options.CanSellLiveAliens && !Options.RetainCorpses), SellAllowed: Options.CanSellLiveAliens, rows);
    }

    private static CampaignCommandResult Refused(CampaignReason reason) => new([CampaignActionBlocked.From(reason)]);

    private CampaignCommandResult ManageContainmentCommand(ManageContainment command)
    {
        if (FindContainmentDecision(command.DecisionId) is not var (decision, owner)) return Refused(ContainmentReasons.NoDecision);
        // The screen's OK sells exactly when live aliens can be sold and no corpses are kept; its Sell button needs both options.
        if (command.Sell ? !Options.CanSellLiveAliens : Options.CanSellLiveAliens && !Options.RetainCorpses)
            return Refused(command.Sell ? ContainmentReasons.SellUnavailable : ContainmentReasons.KillUnavailable);
        var rules = _content.RuntimeRules;
        var picks = new Dictionary<string, int>(StringComparer.Ordinal);
        long taken = 0;
        foreach (var selection in command.Selections ?? [])
        {
            if (selection is null || selection.Quantity <= 0 || picks.ContainsKey(selection.Item) || !rules.Items.TryGet(selection.Item, out var handle) ||
                rules.Items[handle].Value is not { IsAlien: true } rule || rule.PrisonType != decision.PrisonType || owner.Items.GetValueOrDefault(handle) <= 0)
                return Refused(ContainmentReasons.SelectionInvalid);
            if (selection.Quantity > owner.Items[handle]) return Refused(ContainmentReasons.BeyondStock);
            picks[selection.Item] = selection.Quantity;
            taken += selection.Quantity;
        }
        // updateStrings: OK and Sell show only while the prison type holds what remains.
        if (ContainmentOvercrowded(owner, decision.PrisonType, taken)) return Refused(ContainmentReasons.StillOvercrowded);
        long proceeds = 0;
        var accounting = default(AccountingState);
        try
        {
            if (command.Sell)
            {
                foreach (var (id, quantity) in picks)
                {
                    var price = ItemPrice(id, rules.Items.GetRequiredValue(id), false, out var unavailable);
                    if (unavailable is not null) return Refused(ContainmentReasons.PriceUnavailable(unavailable));
                    proceeds = checked(proceeds + (long)price * quantity);
                }
                if (!TryStageAccounting(proceeds, out accounting)) return Refused(ContainmentReasons.FundsRange);
            }
        }
        catch (OverflowException) { return Refused(ContainmentReasons.FundsRange); }
        foreach (var (id, quantity) in picks)
        {
            var handle = rules.Items.GetRequired(id);
            TakeFromStores(owner, handle, quantity);
            // A killed alien leaves its corpse when the armor's corpse is recoverable.
            if (!command.Sell && rules.Units.TryGet(id, out var unit) && rules.Units[unit].Value.Armor is { } armor && rules.Armors[armor].Value.CorpseGeoscape is { } corpse &&
                rules.Items[corpse].Value is { Recoverable: true, CorpseRecoverable: true })
                AddToStores(owner, corpse, quantity);
        }
        if (command.Sell) PublishAccounting(accounting);
        CloseFittingContainmentDecisions();
        return new([new ContainmentManaged(decision.Id, owner.Id, decision.PrisonType, command.Sell, proceeds, _containmentDecisions.All(open => open.Id != decision.Id))]);
    }

    /// <summary><c>Base::cleanupPrisons</c>: the interrogations of the prison type end (the scientists freed, one alien back in the stores each) and its incoming prisoners arrive at once.</summary>
    private CampaignCommandResult CleanupPrisonsCommand(CleanupPrisons command)
    {
        if (FindContainmentDecision(command.DecisionId) is not var (decision, owner)) return Refused(ContainmentReasons.NoDecision);
        if (!CleanupShown(owner, decision.PrisonType)) return Refused(ContainmentReasons.CleanupUnavailable);
        var rules = _content.RuntimeRules;
        // The scientists are summed before anything changes, so a staff count past the supported range refuses with the campaign untouched.
        var freed = owner.Research.Where(project => HeldAlien(project, decision.PrisonType) is not null).Sum(static project => (long)project.Assigned);
        if (owner.Scientists + freed > int.MaxValue) return Refused(ContainmentReasons.StaffRange);
        owner.Scientists += (int)freed;
        foreach (var project in owner.Research.ToArray())
        {
            if (HeldAlien(project, decision.PrisonType) is not { } held) continue;
            AddToStores(owner, rules.Items.GetRequired(held.Id), 1);
            owner.Research.Remove(project);
        }
        for (var index = 0; index < owner.Transfers.Count;)
        {
            var transfer = owner.Transfers[index];
            if (IsPrisonerTransfer(transfer, decision.PrisonType))
            {
                AddToStores(owner, rules.Items.GetRequired(transfer.RuleId), transfer.Quantity);
                owner.Transfers.RemoveAt(index);
            }
            else index++;
        }
        CloseFittingContainmentDecisions();
        return new([new PrisonsCleaned(decision.Id, owner.Id, decision.PrisonType, _containmentDecisions.All(open => open.Id != decision.Id))]);
    }
}
