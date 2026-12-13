using System.Collections.ObjectModel;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.CampaignStart;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

public sealed partial class CampaignState
{
    private void RegisterLogistics(CampaignCapabilityRegistry registry)
    {
        registry.Command<PrepareLogisticsQuote>(QuoteLogistics);
        registry.Command<SubmitLogisticsOrder>(SubmitLogistics);
        registry.Command<SellRandomProducedItems>(SellRandomProduced);
        registry.Preflight(CampaignPreflightOrder.Transfers, "transfers", (_, highest) =>
            highest >= CampaignTimeTrigger.OneHour ? PreflightTransfers() : null);
        registry.Timed(CampaignTimeTrigger.OneHour, CampaignTimeOrder.HourTransfers, "transfers", AdvanceTransfers);
        registry.Timed(CampaignTimeTrigger.OneMonth, CampaignTimeOrder.MonthPurchaseLimits, "purchase limits",
            _ => _monthlyPurchaseLog.Clear());
        registry.Capture(snapshot => snapshot with
        {
            MonthlyPurchaseLog = CampaignSnapshot.ReadOnlyIds(_monthlyPurchaseLog),
            CustomRuleCraftDeployments = CustomRuleCraftDeployments,
        });
        registry.Restore(snapshot =>
        {
            _monthlyPurchaseLog = new Dictionary<string, int>(snapshot.MonthlyPurchaseLog, StringComparer.Ordinal);
            CustomRuleCraftDeployments = CopyCraftDeployments(snapshot.CustomRuleCraftDeployments);
        });
    }

    private static ReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<int>>> CopyCraftDeployments(
        IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<int>>> source) =>
        new ReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<int>>>(source.ToDictionary(
            static pair => string.IsNullOrWhiteSpace(pair.Key) ? throw new InvalidDataException("A custom craft deployment has no craft type.") : pair.Key,
            static pair => CampaignSnapshot.ReadOnly((pair.Value ?? throw new InvalidDataException("A custom craft deployment is missing."))
                .Select(static point => point ?? throw new InvalidDataException("A custom craft deployment point is missing."))
                .Select(static point => CampaignSnapshot.ReadOnly(point))),
            StringComparer.Ordinal));

    /// <summary>SavedGame::_customRuleCraftDeployments: craft type to [x, y, z, dir] points overriding the rule's deployment.</summary>
    internal IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<int>>> CustomRuleCraftDeployments { get; private set; } =
        CampaignSnapshot.EmptyCraftDeployments;

    public const int MaximumLogisticsLines = 10_000;
    private long _nextQuoteId;

    /// <summary>
    /// The open logistics quote of each actor (ADR 0037 rule 6): another actor's command or a time advance never
    /// clears it, and a submit revalidates it against the campaign as it is then.
    /// </summary>
    private readonly Dictionary<Contracts.PlayerId, OpenQuote> _quotes = [];

    private sealed record OpenQuote(PrepareLogisticsQuote Request, LogisticsQuote Quote);

    private BaseState FindBase(int id) => _bases.FirstOrDefault(b => b.Id == id) ??
        throw new ArgumentException($"Base {id} does not exist.", nameof(id));

    private CampaignCommandResult QuoteLogistics(PrepareLogisticsQuote command)
    {
        _quotes.Remove(_actor);
        var result = BuildLogisticsQuote(command, checked(_nextQuoteId + 1));
        if (result.Events.Count == 1 && result.Events[0] is LogisticsQuoted quoted)
        {
            _nextQuoteId = quoted.Quote.Id;
            _quotes[_actor] = new(command, quoted.Quote);
        }
        return result;
    }

    /// <summary>True when quoting the same request now gives the same rows: the open quote is still honest.</summary>
    private bool QuoteStillHolds(OpenQuote open)
    {
        CampaignCommandResult now;
        try { now = BuildLogisticsQuote(open.Request, open.Quote.Id); }
        catch (ArgumentException) { return false; }
        if (now.Events.Count != 1 || now.Events[0] is not LogisticsQuoted { Quote: var current }) return false;
        var quote = open.Quote;
        return current.BaseId == quote.BaseId && current.Operation == quote.Operation &&
            current.DestinationBaseId == quote.DestinationBaseId && current.Rows.SequenceEqual(quote.Rows);
    }

    private CampaignCommandResult BuildLogisticsQuote(PrepareLogisticsQuote command, long quoteId)
    {
        if (!Enum.IsDefined(command.Operation)) throw new ArgumentOutOfRangeException(nameof(command));
        var origin = FindBase(command.BaseId);
        var destination = command.Operation == LogisticsOperation.Transfer
            ? FindBase(command.DestinationBaseId ?? throw new ArgumentException("Transfer destination is required.", nameof(command)))
            : origin;
        if (!origin.IsPlaced || !destination.IsPlaced)
            return Blocked(WorldCommandReasons.BaseUnplacedLogistics);
        if (command.Operation == LogisticsOperation.Transfer && origin == destination)
            return Blocked(WorldCommandReasons.SameBase);
        var restriction = LogisticsRestriction(origin) ?? LogisticsRestriction(destination);
        if (restriction is not null) return Blocked(restriction);
        var rows = new List<LogisticsRow>();
        var distance = StrategicLogisticsMath.TransferDistance(origin.Longitude, origin.Latitude, destination.Longitude, destination.Latitude);
        var hours = StrategicLogisticsMath.TransferHours(distance);
        if (command.Operation == LogisticsOperation.Purchase)
        {
            AddRecruitRows(origin, rows);
            AddCraftPurchaseRows(origin, rows);
        }
        else
        {
            AddSoldierRows(origin, destination, rows, command.Operation, distance, hours);
            AddCraftRows(origin, destination, rows, command.Operation, distance, hours);
        }
        AddStaff(CampaignTransferKind.Scientist, "STR_SCIENTIST", origin.Scientists,
            _content.RuntimeRules.Campaign.CostHireScientist, _content.RuntimeRules.Campaign.HireScientistsUnlockResearch,
            _content.RuntimeRules.Campaign.HireScientistsBaseFunctions);
        AddStaff(CampaignTransferKind.Engineer, "STR_ENGINEER", origin.Engineers,
            _content.RuntimeRules.Campaign.CostHireEngineer, _content.RuntimeRules.Campaign.HireEngineersUnlockResearch,
            _content.RuntimeRules.Campaign.HireEngineersBaseFunctions);
        var criticalSale = command.Operation == LogisticsOperation.Sell && Options.StorageLimitsEnforced &&
            StrategicLogisticsMath.StoresOverfull(AvailableStores(origin), UsedStores(origin) -
                origin.Items.Sum(p => _content.RuntimeRules.Items[p.Key].Value.Size * p.Value));
        IReadOnlyDictionary<string, int>? saleInventory = null;
        if (criticalSale)
        {
            try { saleInventory = SaleInventory(origin); }
            catch (OverflowException) { return Blocked("Sale inventory exceeds the supported quantity range."); }
        }
        foreach (var entry in _content.RuntimeRules.Items.Rules)
        {
            var handle = _content.RuntimeRules.Items.GetRequired(entry.Id);
            var rule = entry.Value;
            if (command.Operation == LogisticsOperation.Sell && rule.IsAlien && !Options.CanSellLiveAliens) continue;
            var owned = origin.Items.GetValueOrDefault(handle);
            if (saleInventory is not null) owned = saleInventory.GetValueOrDefault(entry.Id);
            if (command.Operation != LogisticsOperation.Purchase && owned == 0) continue;
            string? unavailable = null;
            var cost = command.Operation switch
            {
                LogisticsOperation.Transfer => StrategicLogisticsMath.TransferUnitCost(distance, CampaignTransferKind.Item),
                _ => ItemPrice(entry.Id, rule, command.Operation == LogisticsOperation.Purchase, out unavailable),
            };
            if (command.Operation == LogisticsOperation.Purchase)
            {
                if (rule.CostBuy == 0) unavailable ??= "This item is not purchasable.";
                if (!_debugMode && rule.Requirements.Any(r => !_completedResearch.Contains(_content.RuntimeRules.Research.GetExternalId(r))))
                    unavailable ??= "Required research is not complete.";
                unavailable ??= PurchaseRestriction(origin, rule.Purchase);
                if (cost == 0) unavailable ??= "The reference purchase path cannot divide by a zero adjusted price.";
            }
            var max = command.Operation == LogisticsOperation.Purchase ? int.MaxValue : owned;
            if (command.Operation != LogisticsOperation.Sell)
            {
                if (command.Operation == LogisticsOperation.Purchase && cost > 0) max = (int)Math.Min(max, Math.Max(0, _funds[^1] / cost));
                if (command.Operation == LogisticsOperation.Purchase && rule.Purchase.MonthlyLimit > 0)
                    max = Math.Min(max, Math.Max(0, rule.Purchase.MonthlyLimit - _monthlyPurchaseLog.GetValueOrDefault(entry.Id)));
                max = StorageLimit(destination, rule, max, command.Operation);
            }
            if (max <= 0) unavailable ??= "Funds, capacity or purchase limit leaves no available quantity.";
            if (unavailable is not null) max = 0;
            rows.Add(new(rows.Count, CampaignTransferKind.Item, entry.Id, 0,
                rule.Name.Length == 0 ? entry.Id : rule.Name, owned, cost, max,
                command.Operation == LogisticsOperation.Transfer ? hours : rule.TransferTime, unavailable));
        }
        if (rows.Count > MaximumLogisticsLines) return Blocked("The logistics catalog exceeds the bounded row limit.");
        var quote = new LogisticsQuote(quoteId, origin.Id, command.Operation,
            command.Operation == LogisticsOperation.Transfer ? destination.Id : null, _funds[^1], UsedStores(destination),
            AvailableStores(destination), UsedQuarters(destination), AvailableQuarters(destination), CampaignSnapshot.ReadOnly(rows))
        {
            TransferCostMultiplier = _content.RuntimeRules.Campaign.GlobalTransferCostMultiplier,
            TransferCostDivisor = _content.RuntimeRules.Campaign.GlobalTransferCostDivisor,
        };
        return new CampaignCommandResult([new LogisticsQuoted(quote)]);

        void AddStaff(CampaignTransferKind kind, string label, int owned, int hireCost,
            RuleHandle<ResearchRuleFamily>? unlock, IReadOnlyList<string> functions)
        {
            if (command.Operation != LogisticsOperation.Purchase && owned == 0) return;
            var cost = command.Operation switch
            {
                LogisticsOperation.Purchase => hireCost,
                LogisticsOperation.Transfer => StrategicLogisticsMath.TransferUnitCost(distance, kind),
                _ => 0,
            };
            string? unavailable = null;
            var max = command.Operation == LogisticsOperation.Purchase ? int.MaxValue : owned;
            if (command.Operation == LogisticsOperation.Purchase)
            {
                if (unlock is { } research && !_debugMode && !_completedResearch.Contains(_content.RuntimeRules.Research.GetExternalId(research)))
                    unavailable = "Hiring research is not complete.";
                if (!HasFunctions(origin, functions)) unavailable = "Required base functions are missing.";
                if (cost == 0) unavailable = "The reference purchase path cannot divide by a zero hire price.";
            }
            if (command.Operation != LogisticsOperation.Sell)
            {
                max = Math.Min(max, Math.Max(0, AvailableQuarters(destination) - UsedQuarters(destination)));
                if (command.Operation == LogisticsOperation.Purchase && cost > 0) max = (int)Math.Min(max, Math.Max(0, _funds[^1] / cost));
            }
            if (max <= 0) unavailable ??= "No available staff, funds or living space.";
            rows.Add(new(rows.Count, kind, "", 0, label, owned, cost, unavailable is null ? max : 0,
                command.Operation == LogisticsOperation.Transfer ? hours : _content.RuntimeRules.Campaign.PersonnelTransferTime, unavailable));
        }
    }

    private CampaignCommandResult SubmitLogistics(SubmitLogisticsOrder command)
    {
        ArgumentNullException.ThrowIfNull(command.Lines);
        if (!_quotes.TryGetValue(_actor, out var open) || open.Quote.Id != command.QuoteId)
            return Blocked("This quote has expired; reopen the logistics screen.");
        if (!QuoteStillHolds(open))
        {
            _quotes.Remove(_actor);
            return Blocked("This quote has expired; reopen the logistics screen.");
        }
        var quote = open.Quote;
        if (command.Lines.Count == 0 || command.Lines.Count > MaximumLogisticsLines)
            return Blocked("An order must contain a bounded non-empty selection.");
        var selections = command.Lines.OrderBy(s => s.RowId).ToArray();
        var origin = FindBase(quote.BaseId);
        var destination = FindBase(quote.DestinationBaseId ?? quote.BaseId);
        var seen = new HashSet<int>();
        long subtotal = 0;
        var storageAdded = 0.0;
        var hasStoredItem = false;
        long peopleAdded = 0;
        var prisoners = new Dictionary<int, long>();
        var hangars = new Dictionary<int, long>();
        foreach (var selection in selections)
        {
            if (!seen.Add(selection.RowId) || (uint)selection.RowId >= (uint)quote.Rows.Count)
                return Blocked("Order contains a duplicate or invalid row.");
            var row = quote.Rows[selection.RowId];
            if (selection.Quantity <= 0 || selection.Quantity > row.MaximumQuantity)
                return Blocked(row.UnavailableReason ?? "Quantity exceeds the legal limit.");
            subtotal = checked(subtotal + (long)selection.Quantity * row.UnitCost);
            if (row.Kind == CampaignTransferKind.Item)
            {
                var rule = _content.RuntimeRules.Items.GetRequiredValue(row.RuleId);
                storageAdded += rule.Size * selection.Quantity;
                hasStoredItem |= rule.Size > 0;
                if (rule.IsAlien) prisoners[rule.PrisonType] = prisoners.GetValueOrDefault(rule.PrisonType) + selection.Quantity;
            }
            else if (row.Kind == CampaignTransferKind.Craft)
            {
                var type = _content.RuntimeRules.Crafts.GetRequiredValue(row.RuleId).HangarType;
                hangars[type] = hangars.GetValueOrDefault(type) + selection.Quantity;
                if (quote.Operation == LogisticsOperation.Transfer)
                {
                    storageAdded += CraftLogistics.StoredSize(FindCraft(origin, row).Logistics!, _content.RuntimeRules);
                    peopleAdded += Crew(origin, row.RuleId, row.EntityId).Count();
                }
            }
            else peopleAdded += selection.Quantity;
        }
        if (quote.Operation != LogisticsOperation.Sell)
        {
            if (subtotal is < int.MinValue or > int.MaxValue) return Blocked("Order exceeds the reference 32-bit transaction range.");
            if ((quote.Operation == LogisticsOperation.Purchase || Options.StorageLimitsEnforced || hasStoredItem) &&
                storageAdded > 0 && StrategicLogisticsMath.StoresOverfull(AvailableStores(destination), UsedStores(destination), storageAdded))
                return Blocked("STR_NOT_ENOUGH_STORE_SPACE");
            if (peopleAdded > 0 && peopleAdded > AvailableQuarters(destination) - (long)UsedQuarters(destination)) return Blocked("STR_NOT_ENOUGH_LIVING_SPACE");
            foreach (var pair in prisoners)
                if (quote.Operation == LogisticsOperation.Transfer && !Options.StorageLimitsEnforced
                    ? AvailableContainment(destination, pair.Key) < 1
                    : pair.Value > AvailableContainment(destination, pair.Key) - (long)UsedContainment(destination, pair.Key))
                    return Blocked("STR_NOT_ENOUGH_PRISON_SPACE");
            foreach (var pair in hangars)
                if (pair.Value > AvailableHangars(destination, pair.Key) - (long)UsedHangars(destination, pair.Key))
                    return Blocked("STR_NO_FREE_HANGARS_FOR_PURCHASE");
            if (quote.Operation == LogisticsOperation.Transfer)
                subtotal = StrategicLogisticsMath.TransferTotal((int)subtotal, _content.RuntimeRules.Campaign.GlobalTransferCostMultiplier,
                    _content.RuntimeRules.Campaign.GlobalTransferCostDivisor);
            if (subtotal > _funds[^1]) return Blocked("STR_NOT_ENOUGH_MONEY");
        }
        var delta = quote.Operation == LogisticsOperation.Sell ? subtotal : -subtotal;
        if (!TryStageAccounting(delta, out var accounting))
            return Blocked("Order accounting exceeds the supported range.");
        if (quote.Operation == LogisticsOperation.Sell)
            return CompleteSale(origin, quote, selections, subtotal, accounting);
        // All eligibility/capacity/cost checks precede stock and fund mutation.
        var transfers = new List<TransferSnapshot>();
        var nextTransferId = NextTransferId();
        // An airborne craft changes base at once, with its crew, and queues no transfer.
        bool ChangesBase(LogisticsRow row) => quote.Operation == LogisticsOperation.Transfer && row.Kind == CampaignTransferKind.Craft &&
            IsAirborne(FindCraft(origin, row));
        var transferCount = quote.Operation == LogisticsOperation.Sell ? 0L : selections.Where(s => !ChangesBase(quote.Rows[s.RowId])).Sum(s =>
            quote.Rows[s.RowId].Kind is CampaignTransferKind.Soldier or CampaignTransferKind.Craft ? (long)s.Quantity : 1);
        if (quote.Operation == LogisticsOperation.Transfer)
            transferCount += selections.Where(s => quote.Rows[s.RowId].Kind == CampaignTransferKind.Craft && !ChangesBase(quote.Rows[s.RowId]))
                .Sum(s => (long)Crew(origin, quote.Rows[s.RowId].RuleId, quote.Rows[s.RowId].EntityId).Count());
        if (transferCount > MaximumLogisticsLines) return Blocked("Order exceeds the bounded transfer count.");
        if (transferCount > int.MaxValue - nextTransferId)
            return Blocked("Transfer identity range is exhausted.");
        var recruitCount = quote.Operation == LogisticsOperation.Purchase ? selections.Where(s =>
            quote.Rows[s.RowId].Kind == CampaignTransferKind.Soldier).Sum(s => s.Quantity) : 0;
        var nextSoldierId = NextSoldierId();
        if (recruitCount > int.MaxValue - nextSoldierId) return Blocked("Soldier identity range is exhausted.");
        var craftIds = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var selection in selections)
        {
            var row = quote.Rows[selection.RowId];
            if (row.Kind != CampaignTransferKind.Craft || quote.Operation != LogisticsOperation.Purchase) continue;
            var next = NextCraftId(row.RuleId);
            if (selection.Quantity > int.MaxValue - next) return Blocked("Craft identity range is exhausted.");
            craftIds.Add(row.RuleId, next);
        }
        var names = _bases.SelectMany(b => b.Soldiers.Select(s => s.Personal?.Name).Concat(
            b.Transfers.Select(t => t.Soldier?.Personal?.Name))).OfType<string>().ToHashSet(StringComparer.Ordinal);
        long bonusWork = 0;
        if (quote.Operation == LogisticsOperation.Purchase)
            foreach (var selection in selections)
            {
                var row = quote.Rows[selection.RowId];
                if (row.Kind != CampaignTransferKind.Soldier) continue;
                var template = _content.RuntimeRules.Soldiers.GetRequiredValue(row.RuleId).SpawnedTemplate;
                var count = template?.RandomTransformationBonuses?.Count ?? 0;
                bonusWork += (long)selection.Quantity * count * Math.Clamp(template?.TransformationBonusesCount ?? 0, 0, count);
                if (bonusWork > MaximumCommandTicks) return Blocked("Soldier bonus generation exceeds the bounded command workload.");
            }
        foreach (var selection in selections)
        {
            var row = quote.Rows[selection.RowId];
            if (quote.Operation != LogisticsOperation.Sell)
            {
                if (row.Kind == CampaignTransferKind.Craft)
                {
                    if (quote.Operation == LogisticsOperation.Transfer)
                    {
                        if (ChangesBase(row)) continue;
                        var original = FindCraft(origin, row);
                        foreach (var member in Crew(origin, row.RuleId, row.EntityId))
                        {
                            var personal = member.Personal!;
                            var soldier = new SoldierSnapshot(_content.RuntimeRules.Soldiers.GetExternalId(member.Rule), member.Id)
                            {
                                PreservationKey = member.PreservationKey,
                                Personal = personal with
                                {
                                    PsiTraining = false,
                                    Training = false,
                                    ReturnToTrainingWhenHealed = personal.Training || personal.ReturnToTrainingWhenHealed
                                },
                            };
                            var crewTransferId = nextTransferId++;
                            transfers.Add(new(crewTransferId, row.Hours, CampaignTransferKind.Soldier, soldier.RuleId, 1, soldier)
                            { PreservationKey = $"{Identity.Id}:transfer:{crewTransferId}" });
                        }
                        var moved = new CraftSnapshot(row.RuleId, original.Id) { Logistics = original.Logistics, PreservationKey = original.PreservationKey, ScriptValues = original.ScriptValues?.Capture() ?? [] };
                        var transferId = nextTransferId++;
                        transfers.Add(new(transferId, row.Hours, row.Kind, row.RuleId, 1, Craft: moved)
                        { PreservationKey = $"{Identity.Id}:transfer:{transferId}" });
                        continue;
                    }
                    var rule = _content.RuntimeRules.Crafts.GetRequiredValue(row.RuleId);
                    for (var i = 0; i < selection.Quantity; i++)
                    {
                        var craftId = craftIds[row.RuleId]++;
                        var craft = new CraftSnapshot(row.RuleId, craftId)
                        {
                            Logistics = CraftLogistics.Purchase(rule, _content.RuntimeRules, origin.Longitude, origin.Latitude),
                            PreservationKey = $"{Identity.Id}:craft:{row.RuleId}:{craftId}",
                        };
                        var transferId = nextTransferId++;
                        transfers.Add(new(transferId, row.Hours, row.Kind, row.RuleId, 1, Craft: craft)
                        {
                            PreservationKey = $"{Identity.Id}:transfer:{transferId}",
                        });
                    }
                    continue;
                }
                if (row.Kind == CampaignTransferKind.Soldier)
                {
                    if (quote.Operation == LogisticsOperation.Transfer)
                    {
                        var original = origin.Soldiers.Single(s => s.Id == row.EntityId);
                        var personal = original.Personal!;
                        var soldier = new SoldierSnapshot(row.RuleId, original.Id)
                        {
                            PreservationKey = original.PreservationKey,
                            Personal = personal with
                            {
                                PsiTraining = false,
                                Training = false,
                                ReturnToTrainingWhenHealed = personal.Training || personal.ReturnToTrainingWhenHealed,
                            },
                        };
                        var transferId = nextTransferId++;
                        transfers.Add(new(transferId, row.Hours, row.Kind, row.RuleId, 1, soldier)
                        { PreservationKey = $"{Identity.Id}:transfer:{transferId}" });
                        continue;
                    }
                    var rule = _content.RuntimeRules.Soldiers.GetRequiredValue(row.RuleId);
                    for (var i = 0; i < selection.Quantity; i++)
                    {
                        var soldierId = nextSoldierId++;
                        var personal = SoldierGeneration.Generate(rule, _content.RuntimeRules.Armors.GetExternalId(rule.Armor),
                            SelectNationality(rule, origin), names, _random) with
                        { AllowAutoCombat = Options.AutoCombatDefaultSoldier };
                        if (rule.SpawnedTemplate is { } template)
                        {
                            var nationality = personal.Nationality;
                            personal = SoldierGeneration.ApplyTemplate(personal, template, rule, _content.RuntimeRules, _random, tags: _content.Tags);
                            if (personal.Nationality != nationality) personal = SoldierGeneration.RegenerateName(personal, rule, _random);
                        }
                        names.Add(personal.Name);
                        var soldier = new SoldierSnapshot(row.RuleId, soldierId)
                        {
                            Personal = personal,
                            PreservationKey = $"{Identity.Id}:soldier:{soldierId}",
                        };
                        var transferId = nextTransferId++;
                        transfers.Add(new(transferId, row.Hours, row.Kind, row.RuleId, 1, soldier)
                        {
                            PreservationKey = $"{Identity.Id}:transfer:{transferId}",
                        });
                    }
                    continue;
                }
                var id = nextTransferId++;
                transfers.Add(new(id, row.Hours, row.Kind, row.RuleId, selection.Quantity)
                {
                    PreservationKey = $"{Identity.Id}:transfer:{id}",
                });
            }
        }
        foreach (var selection in selections)
        {
            var row = quote.Rows[selection.RowId];
            if (quote.Operation != LogisticsOperation.Purchase)
            {
                if (ChangesBase(row))
                {
                    MoveCraftToBase(origin, destination, FindCraft(origin, row), sendHome: false);
                    continue;
                }
                if (row.Kind == CampaignTransferKind.Craft)
                    origin.Soldiers.RemoveAll(s => s.Personal is { } p && p.CraftType == row.RuleId && p.CraftId == row.EntityId);
                RemoveStock(origin, row, selection.Quantity);
            }
            if (quote.Operation == LogisticsOperation.Purchase && MonthlyLimit(row) > 0)
                _monthlyPurchaseLog[row.RuleId] = checked(_monthlyPurchaseLog.GetValueOrDefault(row.RuleId) + selection.Quantity);
        }
        destination.Transfers.AddRange(transfers);
        PublishAccounting(accounting);
        if (transfers.Count != 0) _nextIds["oxcePortTransfer"] = nextTransferId;
        if (recruitCount != 0) _nextIds["STR_SOLDIER"] = nextSoldierId;
        foreach (var pair in craftIds) _nextIds[pair.Key] = pair.Value;
        _quotes.Remove(_actor);
        return new CampaignCommandResult([new LogisticsOrderCompleted(origin.Id, quote.Operation, subtotal)]);
    }

    /// <summary>
    /// Craft::evacuateCrew: a crew member who survived the loss of their craft leaves it and any
    /// training (remembering to return when healed) and travels home as a personnel transfer.
    /// </summary>
    internal void QueueEvacuatedSoldier(BaseState owner, SoldierState soldier)
    {
        var personal = soldier.Personal!;
        owner.Soldiers.Remove(soldier);
        QueueTransfer(owner, _content.RuntimeRules.Campaign.PersonnelTransferTime, CampaignTransferKind.Soldier,
            _content.RuntimeRules.Soldiers.GetExternalId(soldier.Rule), 1, soldier: new SoldierSnapshot(
                _content.RuntimeRules.Soldiers.GetExternalId(soldier.Rule), soldier.Id)
            {
                PreservationKey = soldier.PreservationKey,
                Personal = personal with
                {
                    CraftType = "",
                    CraftId = 0,
                    Training = false,
                    ReturnToTrainingWhenHealed = personal.ReturnToTrainingWhenHealed || personal.Training,
                },
            });
    }

    /// <summary>Whether <paramref name="count"/> more transfers can still get identities.</summary>
    internal bool CanQueueTransfers(int count) => NextTransferId() <= int.MaxValue - count;

    private int NextTransferId()
    {
        const string key = "oxcePortTransfer";
        var minimum = _bases.SelectMany(b => b.Transfers).Select(t => t.Id).DefaultIfEmpty(0).Max();
        return Math.Max(_nextIds.GetValueOrDefault(key, 1), minimum == int.MaxValue ? int.MaxValue : minimum + 1);
    }

    private void RemoveStock(BaseState origin, LogisticsRow row, int count)
    {
        switch (row.Kind)
        {
            case CampaignTransferKind.Scientist: origin.Scientists -= count; break;
            case CampaignTransferKind.Engineer: origin.Engineers -= count; break;
            case CampaignTransferKind.Soldier: origin.Soldiers.RemoveAll(s => s.Id == row.EntityId); break;
            case CampaignTransferKind.Craft:
                origin.Crafts.Remove(FindCraft(origin, row));
                break;
            case CampaignTransferKind.Item:
                var handle = _content.RuntimeRules.Items.GetRequired(row.RuleId);
                var remainder = origin.Items[handle] - count;
                if (remainder == 0) origin.Items.Remove(handle); else origin.Items[handle] = remainder;
                break;
            default: throw new InvalidOperationException("Unsupported stock kind.");
        }
    }

    private string? LogisticsRestriction(BaseState state) =>
        _restrictions.FirstOrDefault(r => r.BlocksLogistics && (r.BaseId is null || r.BaseId == state.Id))?.Feature ?? MissingCraftInventory(state);

    private static string? MissingCraftInventory(BaseState state) =>
        state.Crafts.Any(c => c.Logistics is null) || state.Transfers.Any(t => t.Craft is { Logistics: null })
            ? "Craft inventory must be resolved before capacity-dependent logistics actions." : null;

    private string? PurchaseRestriction(BaseState state, RuntimePurchaseRequirements rule)
    {
        if (!_debugMode && rule.BuyResearch.Any(r => !_completedResearch.Contains(r))) return "Required purchase research is not complete.";
        if (!HasFunctions(state, rule.BaseFunctions)) return "Required base functions are missing.";
        if (rule.AlliedCountry.Length != 0 && _countries.Any(c => c.Pact && _content.RuntimeRules.Countries.GetExternalId(c.Rule) == rule.AlliedCountry))
            return "Required country has signed an alien pact.";
        return null;
    }

    private bool HasFunctions(BaseState state, IReadOnlyList<string> required, int completedBuildTime = 0)
    {
        if (required.Count == 0) return true;
        var provided = state.Facilities.Where(f => f.BuildTime <= completedBuildTime).SelectMany(f => _content.RuntimeRules.Facilities[f.Rule].Value.ProvidedBaseFunctions).ToHashSet(StringComparer.Ordinal);
        // Base location services are added by their containing country/region.
        foreach (var country in _countries)
        {
            var rule = _content.RuntimeRules.Countries[country.Rule].Value;
            if (!rule.Areas.Any(a => AreaContains(a, state.Longitude, state.Latitude))) continue;
            provided.UnionWith(rule.ProvidedBaseFunctions);
            break;
        }
        foreach (var region in _regions)
        {
            var rule = _content.RuntimeRules.Regions[region.Rule].Value;
            if (!rule.Areas.Any(a => AreaContains(a, state.Longitude, state.Latitude))) continue;
            provided.UnionWith(rule.ProvidedBaseFunctions);
            break;
        }
        return required.All(provided.Contains);
    }

    private int AvailableStores(BaseState state) => state.Facilities.Where(f => f.BuildTime == 0).Sum(f => _content.RuntimeRules.Facilities[f.Rule].Value.Storage);
    private int AvailableQuarters(BaseState state) => state.Facilities.Where(f => f.BuildTime == 0).Sum(f => _content.RuntimeRules.Facilities[f.Rule].Value.Personnel);
    private int UsedQuarters(BaseState state) => checked((int)UsedQuartersWide(state));
    private long UsedQuartersWide(BaseState state) =>
        (long)state.Soldiers.Count + state.Scientists + state.Engineers +
        state.Research.Sum(project => (long)project.Assigned) +
        state.Productions.Sum(project => (long)project.Assigned) +
        state.Productions.Count(project => _content.RuntimeRules.Manufacture[project.Rule].Value.SpawnedPersonType.Length != 0) +
        state.Transfers.Where(t => !t.Delivered && t.Kind is CampaignTransferKind.Soldier or
            CampaignTransferKind.Scientist or CampaignTransferKind.Engineer).Sum(t => (long)t.Quantity);
    private double UsedStores(BaseState state) => state.Items.Sum(p => _content.RuntimeRules.Items[p.Key].Value.Size * p.Value) +
        state.Crafts.Sum(c => c.Logistics is { } logistics ? CraftLogistics.StoredSize(logistics, _content.RuntimeRules) : 0) +
        state.Transfers.Where(t => !t.Delivered).Sum(t => t.Kind == CampaignTransferKind.Item
            ? _content.RuntimeRules.Items.GetRequiredValue(t.RuleId).Size * t.Quantity
            : t.Craft?.Logistics is { } craft ? CraftLogistics.StoredSize(craft, _content.RuntimeRules) : 0);
    private int AvailableContainment(BaseState state, int prisonType) => state.Facilities.Where(f => f.BuildTime == 0).Select(f => _content.RuntimeRules.Facilities[f.Rule].Value).Where(f => f.PrisonType == prisonType).Sum(f => f.Aliens);
    // Base::getUsedContainment: the stores' live aliens, then the external ones (a research project that holds its needed live alien still occupies a cell).
    private int UsedContainment(BaseState state, int prisonType) => state.Items.Where(p => _content.RuntimeRules.Items[p.Key].Value is { IsAlien: true } rule && rule.PrisonType == prisonType).Sum(p => p.Value) +
        ExternalContainment(state, prisonType);

    private int StorageLimit(BaseState state, RuntimeItemRule rule, int maximum, LogisticsOperation operation)
    {
        if (rule.IsAlien)
            maximum = operation == LogisticsOperation.Transfer && !Options.StorageLimitsEnforced
                ? AvailableContainment(state, rule.PrisonType) < 1 ? 0 : maximum
                : Math.Min(maximum, Math.Max(0, AvailableContainment(state, rule.PrisonType) - UsedContainment(state, rule.PrisonType)));
        if (rule.Size > 0.000001)
        {
            var limit = (AvailableStores(state) - UsedStores(state) + 0.05) / rule.Size;
            maximum = (int)Math.Min(maximum, Math.Clamp(limit, 0, int.MaxValue));
        }
        return maximum;
    }

    private static CampaignCommandResult Blocked(string reason) => new([new CampaignActionBlocked(reason)]);

    private string? PreflightTransfers()
    {
        long reuseWork = 0;
        foreach (var state in _bases)
        {
            if (state.Transfers.Count == 0) continue;
            long scientists = state.Scientists, engineers = state.Engineers;
            var incoming = new Dictionary<string, long>(StringComparer.Ordinal);
            var reusableItems = 0;
            var incomingCrafts = 0;
            foreach (var transfer in state.Transfers)
            {
                if (transfer.Delivered || transfer.Hours > 1) continue;
                if (transfer.Hours <= 0) return "Undelivered transfer arrival requires positive remaining hours.";
                switch (transfer.Kind)
                {
                    case CampaignTransferKind.Scientist: scientists += transfer.Quantity; break;
                    case CampaignTransferKind.Engineer: engineers += transfer.Quantity; break;
                    case CampaignTransferKind.Item:
                        if (_content.RuntimeRules.Items.GetRequiredValue(transfer.RuleId).BattleType == RuntimeBattleItem.NoneBattleType)
                            reusableItems++;
                        var current = incoming.GetValueOrDefault(transfer.RuleId,
                            state.Items.GetValueOrDefault(_content.RuntimeRules.Items.GetRequired(transfer.RuleId)));
                        incoming[transfer.RuleId] = current + transfer.Quantity;
                        if (incoming[transfer.RuleId] > int.MaxValue) return "Arrival exceeds the item quantity range.";
                        break;
                    case CampaignTransferKind.Soldier:
                        if (transfer.Soldier?.Personal is null) return "Soldier arrival requires complete personal state.";
                        break;
                    case CampaignTransferKind.Craft:
                        incomingCrafts++;
                        if (transfer.Craft?.Logistics is null) return "Craft arrival requires complete logistics state.";
                        break;
                }
            }
            reuseWork += reusableItems * ((long)state.Crafts.Count + incomingCrafts);
            if (reuseWork > ForecastLimits.Work) return "Arrival item reuse exceeds the supported work limit.";
            if (scientists > int.MaxValue || engineers > int.MaxValue) return "Arrival exceeds the personnel quantity range.";
            // Pure arithmetic preflight includes the half-hour handler after all hourly deliveries.
            foreach (var transfer in state.Transfers)
            {
                if (transfer.Delivered || transfer.Hours > 1 || transfer.Craft is not { } craft) continue;
                var rule = _content.RuntimeRules.Crafts.GetRequiredValue(craft.RuleId);
                var arrived = CraftLogistics.Arrive(craft.Logistics!, rule, _content.RuntimeRules, state.Longitude, state.Latitude);
                if (arrived.Status != "STR_REFUELLING") continue;
                var item = rule.RefuelItem;
                var id = item is { } handle ? _content.RuntimeRules.Items.GetExternalId(handle) : "";
                var quantity = item is { } fuelItem ? incoming.GetValueOrDefault(id, state.Items.GetValueOrDefault(fuelItem)) : 0;
                var refuel = CraftLogistics.Refuel(arrived, rule, _content.RuntimeRules, checked((int)quantity));
                if (item is not null)
                {
                    incoming[id] = quantity + refuel.FuelItemChange;
                    if (incoming[id] is < 0 or > int.MaxValue) return "Arrival refuelling exceeds the item quantity range.";
                }
            }
        }
        return null;
    }

    private void AdvanceTransfers(TimeEffects effects)
    {
        foreach (var state in _bases)
        {
            List<int>? arrived = null;
            List<RuleHandle<ItemRuleFamily>>? reusableItems = null;
            for (var index = 0; index < state.Transfers.Count; index++)
            {
                var transfer = state.Transfers[index];
                if (transfer.Delivered) continue;
                transfer = transfer with { Hours = transfer.Hours - 1 };
                if (transfer.Hours <= 0)
                {
                    switch (transfer.Kind)
                    {
                        case CampaignTransferKind.Scientist: state.Scientists += transfer.Quantity; break;
                        case CampaignTransferKind.Engineer: state.Engineers += transfer.Quantity; break;
                        case CampaignTransferKind.Soldier:
                            var soldier = transfer.Soldier!;
                            state.Soldiers.Add(new(_content.RuntimeRules.Soldiers.GetRequired(soldier.RuleId), soldier.Id)
                            {
                                Personal = soldier.Personal,
                                PreservationKey = soldier.PreservationKey,
                            });
                            break;
                        case CampaignTransferKind.Craft:
                            var craft = transfer.Craft!;
                            var craftRule = _content.RuntimeRules.Crafts.GetRequired(craft.RuleId);
                            state.Crafts.Add(new(craftRule, craft.Id)
                            {
                                Logistics = CraftLogistics.Arrive(craft.Logistics!, _content.RuntimeRules.Crafts[craftRule].Value,
                                    _content.RuntimeRules, state.Longitude, state.Latitude),
                                PreservationKey = craft.PreservationKey,
                                ScriptValues = RestoreScriptValues(_content, "Craft", craft.ScriptValues),
                            });
                            break;
                        case CampaignTransferKind.Item:
                            var handle = _content.RuntimeRules.Items.GetRequired(transfer.RuleId);
                            ChangeStock(state.Items, handle, transfer.Quantity);
                            if (_content.RuntimeRules.Items[handle].Value.BattleType == RuntimeBattleItem.NoneBattleType)
                                (reusableItems ??= []).Add(handle);
                            break;
                        default: throw new InvalidOperationException("Arrival provider was not preflighted.");
                    }
                    (arrived ??= []).Add(transfer.Id);
                    transfer = transfer with { Delivered = true };
                }
                state.Transfers[index] = transfer;
            }
            if (arrived is not null)
            {
                // ItemsArrivingState is constructed after every Transfer::advance.
                // Reuse applies to all craft already delivered, in item transfer order.
                if (reusableItems is not null)
                    foreach (var handle in reusableItems)
                        for (var craftIndex = 0; craftIndex < state.Crafts.Count; craftIndex++)
                        {
                            var craft = state.Crafts[craftIndex];
                            if (craft.Logistics is null) continue;
                            state.Crafts[craftIndex] = craft with
                            {
                                Logistics = CraftServicing.ReuseItem(craft.Logistics,
                                    _content.RuntimeRules.Crafts[craft.Rule].Value, _content.RuntimeRules, handle),
                            };
                        }
                state.Transfers.RemoveAll(static transfer => transfer.Delivered);
                effects.Notify(new SuppliesArrived(state.Id, CampaignSnapshot.ReadOnly(arrived)));
            }
        }
    }

    private static bool AreaContains(GeographicArea area, double longitude, double latitude)
    {
        var inLongitude = area.LongitudeMinimum <= area.LongitudeMaximum
            ? longitude >= area.LongitudeMinimum && longitude < area.LongitudeMaximum
            : longitude >= area.LongitudeMinimum || longitude < area.LongitudeMaximum;
        var inLatitude = latitude > 0 ? latitude > area.LatitudeMinimum && latitude <= area.LatitudeMaximum
            : latitude >= area.LatitudeMinimum && latitude < area.LatitudeMaximum;
        return inLongitude && inLatitude;
    }
}
