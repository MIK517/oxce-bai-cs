using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

public sealed record BuildCampaignFacility(int BaseId, string RuleId, int X, int Y) : ICampaignCommand;
public sealed record DismantleCampaignFacility(int BaseId, int X, int Y) : ICampaignCommand;
public sealed record CampaignFacilityChanged(int BaseId, int X, int Y, string RuleId, int BuildTime) : ICampaignEvent;

public sealed partial class CampaignState
{
    private void RegisterBaseConstruction(CampaignCapabilityRegistry registry)
    {
        registry.Command<CreateCampaignBase>(CreateBase);
        registry.Command<BuildCampaignFacility>(BuildFacility);
        registry.Command<DismantleCampaignFacility>(DismantleFacility);
    }

    private RuntimeFacilityRule FacilityRule(FacilityState facility) => _content.RuntimeRules.Facilities[facility.Rule].Value;
    private bool Overlaps(int x, int y, int sizeX, int sizeY, FacilityState b)
    {
        var rule = FacilityRule(b);
        return x < b.X + rule.SizeX && b.X < (long)x + sizeX && y < b.Y + rule.SizeY && b.Y < (long)y + sizeY;
    }
    private bool Adjacent(FacilityState a, FacilityState b)
    {
        var ar = FacilityRule(a); var br = FacilityRule(b);
        return (a.X + ar.SizeX == b.X || b.X + br.SizeX == a.X) && a.Y < b.Y + br.SizeY && b.Y < a.Y + ar.SizeY ||
            (a.Y + ar.SizeY == b.Y || b.Y + br.SizeY == a.Y) && a.X < b.X + br.SizeX && b.X < a.X + ar.SizeX;
    }
    private static string? FacilityActionRestriction(BaseState owner) =>
        !owner.IsPlaced ? "Place the starting base first." : null;

    private CampaignCommandResult BuildFacility(BuildCampaignFacility command)
    {
        var owner = FindBase(command.BaseId);
        if (FacilityActionRestriction(owner) is { } restriction) return Blocked(restriction);
        var handle = _content.RuntimeRules.Facilities.GetRequired(command.RuleId);
        var rule = _content.RuntimeRules.Facilities[handle].Value;
        if (FacilityListRestriction(owner, handle) is { } unavailable) return Blocked(unavailable);
        var removed = owner.Facilities.Where(f => Overlaps(command.X, command.Y, rule.SizeX, rule.SizeY, f)).ToArray();
        var remaining = owner.Facilities.Except(removed).ToList();
        var placed = new FacilityState(handle, command.X, command.Y, rule.BuildTime, 0, false, false, false);
        if (PlacementRestriction(owner, placed, removed, remaining) is { } placement) return Blocked(placement);
        var stock = new Dictionary<RuleHandle<ItemRuleFamily>, int>(owner.Items);
        long funds = _funds[^1], income = _incomes[^1], spending = _expenditures[^1];
        double reduction = 0;
        var upgrading = false;
        long eligibilityFunds = _funds[^1];
        if (PlanRefusal(FacilityRefundPlace, () =>
        {
            foreach (var old in removed.Reverse())
            {
                var oldRule = FacilityRule(old);
                eligibilityFunds = checked(_funds[^1] + RefundValue(old));
                Refund(old, stock, ref funds, ref income, ref spending);
                if (old.BuildTime <= oldRule.BuildTime)
                {
                    reduction += (oldRule.BuildTime - (double)old.BuildTime) * oldRule.SizeX * oldRule.SizeY / (rule.SizeX * rule.SizeY);
                    upgrading |= old.BuildTime == 0;
                }
            }
        }) is { } refundReason) return Blocked(refundReason);
        if (eligibilityFunds < rule.BuildCost) return Blocked("STR_NOT_ENOUGH_MONEY");
        if (rule.BuildTime < 0) return Blocked("Facility construction time cannot be negative.");
        foreach (var item in rule.BuildCostItems)
        {
            if (item.Build < 0) return Blocked("Facility item cost cannot be negative.");
            if (item.Item is not { } id || stock.GetValueOrDefault(id) < item.Build) return Blocked("STR_NOT_ENOUGH_ITEMS");
            ChangeStock(stock, id, -item.Build);
        }
        Account(-(long)rule.BuildCost, ref funds, ref income, ref spending);
        if (upgrading)
        {
            var scaled = Math.Round(reduction * _content.RuntimeRules.Campaign.BuildTimeReductionScaling / 100, MidpointRounding.AwayFromZero);
            if (Math.Abs(scaled) > int.MaxValue || rule.BuildTime - scaled > int.MaxValue) return Blocked("Construction reduction exceeds the supported range.");
            placed = placed with { BuildTime = Math.Max(1, rule.BuildTime - (int)scaled), HadPreviousFacility = true };
        }
        remaining.Add(placed);
        if (Options.AllowBuildingQueue)
        {
            if (!remaining.Any(f => f.IsBuiltOrUpgrading && Adjacent(placed, f))) remaining[^1] = placed with { BuildTime = int.MaxValue };
            // The new facility can bring others forward that waited for a later one.
            RecalculateQueuedBuildings(remaining);
            placed = remaining[^1];
        }
        PublishFacilityChange(owner, remaining, stock, funds, income, spending);
        return new([new CampaignFacilityChanged(owner.Id, command.X, command.Y, command.RuleId, placed.BuildTime)]);
    }

    /// <summary>
    /// Why the list of a base's facilities does not offer one (<c>BuildFacilitiesState::populateBuildList</c>), or null. What a facility that
    /// builds over others provides and forbids is compared with the other facilities where it is placed; here with the base's region and country.
    /// </summary>
    private string? FacilityListRestriction(BaseState owner, RuleHandle<FacilityRuleFamily> handle)
    {
        var rule = _content.RuntimeRules.Facilities[handle].Value;
        if (!IsAvailableForExistingBase(rule, owner.FakeUnderwater)) return "Facility is not available for this base type.";
        if (!MeetsFacilityResearch(rule)) return "Required research is not complete.";
        if (rule.MaximumAllowedPerBase != 0 && owner.Facilities.Count(f => f.Rule == handle) >= rule.MaximumAllowedPerBase)
            return "Maximum facility count reached.";
        if (!HasFunctions(owner, rule.RequiredBaseFunctions)) return "Required base functions are unavailable.";
        return ForbiddenRestriction(owner, rule.BuildOverFacilities.Count == 0 ? owner.Facilities : [], rule);
    }

    private string? ForbiddenRestriction(BaseState owner, IReadOnlyList<FacilityState> others, RuntimeFacilityRule rule)
    {
        if (rule.ProvidedBaseFunctions.Count == 0 && rule.ForbiddenBaseFunctions.Count == 0) return null;
        var (provided, forbidden) = GeographicFunctions(owner);
        foreach (var other in others.Select(FacilityRule))
        {
            provided.UnionWith(other.ProvidedBaseFunctions);
            forbidden.UnionWith(other.ForbiddenBaseFunctions);
        }
        if (rule.ProvidedBaseFunctions.Any(forbidden.Contains)) return "STR_FACILITY_FORBIDDEN_BY_OTHER";
        return rule.ForbiddenBaseFunctions.Any(provided.Contains) ? "STR_FACILITY_OTHER_FORBIDDEN_BY_THIS" : null;
    }

    /// <summary>Why a facility cannot be placed (<c>BaseView::getPlacementError</c>, in its order, with <c>PlaceFacilityState</c>'s messages), or null.</summary>
    private string? PlacementRestriction(BaseState owner, FacilityState placed, FacilityState[] removed, List<FacilityState> remaining)
    {
        var rule = FacilityRule(placed);
        if (!FacilityFits(rule, placed.X, placed.Y)) return "STR_CANNOT_BUILD_HERE";
        if (FacilityUsageRestriction(owner, removed, rule) is { } usage)
            return usage == ProvidesRequired ? "STR_CANNOT_BUILD_HERE" : usage; // The reference's window has no text of its own for it.
        var squares = (from y in Enumerable.Range(placed.Y, rule.SizeY)
                       from x in Enumerable.Range(placed.X, rule.SizeX)
                       select removed.LastOrDefault(f => Covers(f, x, y))).ToArray();
        if (rule.UpgradeOnly && squares.Contains(null)) return "STR_CANNOT_BUILD_UPGRADE_ONLY";
        foreach (var old in squares.OfType<FacilityState>())
        {
            var oldRule = FacilityRule(old);
            if (!oldRule.CanBeBuiltOver && !rule.BuildOverFacilities.Contains(old.Rule))
                return rule.BuildOverFacilities.Count == 0 ? "STR_CANNOT_UPGRADE_FACILITY_DISALLOWED" : "STR_CANNOT_UPGRADE_FACILITY_WRONG_TYPE";
            if (old.X < placed.X || old.Y < placed.Y || old.X + oldRule.SizeX > placed.X + rule.SizeX || old.Y + oldRule.SizeY > placed.Y + rule.SizeY)
                return "STR_CANNOT_UPGRADE_FACILITY_WRONG_SIZE";
            if (old.HadPreviousFacility && old.BuildTime != 0) return "STR_CANNOT_UPGRADE_FACILITY_ALREADY_UPGRADING";
        }
        var adjacent = remaining.Where(f => Adjacent(placed, f)).ToArray();
        if (adjacent.Length == 0) return "STR_CANNOT_BUILD_HERE";
        // The queue takes a facility behind an unfinished one on empty ground only.
        return adjacent.Any(static f => f.IsBuiltOrUpgrading) || Options.AllowBuildingQueue && removed.Length == 0 ? null : "STR_CANNOT_BUILD_QUEUE_OFF";
    }

    private bool Covers(FacilityState facility, int x, int y) => Overlaps(x, y, 1, 1, facility);

    private CampaignCommandResult DismantleFacility(DismantleCampaignFacility command)
    {
        var owner = FindBase(command.BaseId);
        if (FacilityActionRestriction(owner) is { } restriction) return Blocked(restriction);
        var target = owner.Facilities.LastOrDefault(f => Covers(f, command.X, command.Y));
        if (target is null) return Blocked("No facility at that position.");
        var rule = FacilityRule(target);
        // BasescapeState::viewLeftClick's order: a lift with other facilities is not asked at all, the last one like any facility.
        if (rule.Lift && owner.Facilities.Count > 1) return Blocked("Access lift removal requires base abandonment.");
        if (target.BuildTime <= 0 && FacilityUsageRestriction(owner, [target], null) is { } usage) return Blocked(usage);
        var remaining = owner.Facilities.Where(f => f != target).ToList();
        if (rule.LeavesBehindOnSell.Count == 0 && !FacilitiesConnected(remaining)) return Blocked("STR_CANNOT_DISMANTLE_FACILITY");
        if (target.BuildTime > 0 && target.HadPreviousFacility) return Blocked("STR_CANNOT_DISMANTLE_FACILITY_UPGRADING");
        // DismantleFacilityState::btnOkClick removes the base here; the command for it comes with the base screens.
        if (rule.Lift) return Blocked("Removing a base with its last access lift is not ported yet (Phase 8).");
        // DismantleFacilityState hides OK where the funds cannot pay a negative refund.
        if (RefundValue(target) is < 0 and var refund && _funds[^1] < -refund) return Blocked("STR_NOT_ENOUGH_MONEY");
        var stock = new Dictionary<RuleHandle<ItemRuleFamily>, int>(owner.Items);
        long funds = _funds[^1], income = _incomes[^1], spending = _expenditures[^1];
        if (PlanRefusal(FacilityRefundPlace, () =>
        {
            Refund(target, stock, ref funds, ref income, ref spending);
            if (target.BuildTime == 0 && rule.LeavesBehindOnSell.Count > 0) AddRemainders();
        }) is { } refundReason) return Blocked(refundReason);
        if (Options.AllowBuildingQueue) RecalculateQueuedBuildings(remaining);
        PublishFacilityChange(owner, remaining, stock, funds, income, spending);
        return new([new CampaignFacilityChanged(owner.Id, target.X, target.Y, "", 0)]);

        void AddRemainders()
        {
            // The load has checked the sizes: one of the same size, or others of one square each.
            var first = _content.RuntimeRules.Facilities[rule.LeavesBehindOnSell[0]].Value;
            if (first.SizeX == rule.SizeX && first.SizeY == rule.SizeY)
            {
                AddRemainder(rule.LeavesBehindOnSell[0], target.X, target.Y);
                return;
            }
            var slot = 0;
            for (var y = target.Y; y < target.Y + rule.SizeY; y++)
                for (var x = target.X; x < target.X + rule.SizeX; x++)
                {
                    var type = rule.LeavesBehindOnSell[slot++ % rule.LeavesBehindOnSell.Count];
                    var child = _content.RuntimeRules.Facilities[type].Value;
                    if (child.SizeX != 1 || child.SizeY != 1) throw new InvalidDataException("Dismantling remainder facilities do not fit the vacated area.");
                    AddRemainder(type, x, y);
                }
        }

        void AddRemainder(RuleHandle<FacilityRuleFamily> type, int x, int y)
        {
            var time = rule.RemovalTime <= -1 ? _content.RuntimeRules.Facilities[type].Value.BuildTime : rule.RemovalTime;
            if (time < 0) throw new InvalidDataException("Dismantling construction time cannot be negative.");
            remaining.Add(new(type, x, y, time, 0, false, false, time != 0));
        }
    }

    private bool FacilitiesConnected(List<FacilityState> facilities)
    {
        var lift = facilities.LastOrDefault(f => FacilityRule(f).Lift);
        if (lift is null) return true; // Reference returns no disconnected facilities when no lift exists.
        var visited = new HashSet<FacilityState> { lift };
        var pending = new Queue<FacilityState>(); pending.Enqueue(lift);
        while (pending.TryDequeue(out var current))
            foreach (var next in facilities)
                if (!visited.Contains(next) && Adjacent(current, next) &&
                    (current.IsBuiltOrUpgrading || next.BuildTime > FacilityRule(next).BuildTime))
                { visited.Add(next); pending.Enqueue(next); }
        return visited.Count == facilities.Count;
    }

    private const string ProvidesRequired = "STR_FACILITY_IN_USE_PROVIDES_REQUIRED";

    /// <summary>How many kinds of prisons, and of hangars, one facility can replace: <c>Base::isAreaInUse</c> gives up past them.</summary>
    private const int MaximumReplacedKinds = 9;

    /// <summary><c>Base::isAreaInUse</c>, with its order of reasons: what keeps <paramref name="removed"/> from going, for <paramref name="replacement"/> or for nothing.</summary>
    private string? FacilityUsageRestriction(BaseState owner, FacilityState[] removed, RuntimeFacilityRule? replacement)
    {
        var remaining = owner.Facilities.Except(removed).ToArray();
        var rules = remaining.Select(FacilityRule).ToArray();
        var removedRules = removed.Select(FacilityRule).ToArray();
        RuntimeFacilityRule[] operational = [.. remaining.Where(static f => f.IsBuiltOrUpgrading).Select(FacilityRule), .. replacement is null ? [] : new[] { replacement }];
        List<int> prisons = [], hangars = [];
        foreach (var old in removedRules)
        {
            if (old.Aliens > 0 && !prisons.Contains(old.PrisonType))
            {
                if (prisons.Count == MaximumReplacedKinds) return "STR_FACILITY_IN_USE_PRISONS";
                prisons.Add(old.PrisonType);
            }
            if (old.Crafts > 0 && !hangars.Contains(old.HangarType))
            {
                if (hangars.Count == MaximumReplacedKinds) return "STR_FACILITY_IN_USE_HANGARS";
                hangars.Add(old.HangarType);
            }
            if (old.Lift && replacement is { Lift: false }) return "STR_FACILITY_IN_USE";
        }
        if (replacement is not null && ForbiddenRestriction(owner, remaining, replacement) is { } forbidden) return forbidden;
        // What the region and the country provide stays, and the new facility counts as finished; it also needs what it requires.
        var missed = removedRules.SelectMany(static r => r.ProvidedBaseFunctions).ToHashSet(StringComparer.Ordinal);
        missed.ExceptWith(GeographicFunctions(owner).Provided);
        missed.ExceptWith(remaining.Where(static f => f.BuildTime == 0).SelectMany(f => FacilityRule(f).ProvidedBaseFunctions));
        if (replacement is not null) missed.ExceptWith(replacement.ProvidedBaseFunctions);
        if (rules.SelectMany(static r => r.RequiredBaseFunctions).Concat(replacement?.RequiredBaseFunctions ?? []).Any(missed.Contains)) return ProvidesRequired;
        if (removed.Length == 0) return null;
        // Prisons and hangars count by type every facility that is left, finished or not.
        foreach (var type in prisons)
            if (rules.Concat(!Options.StorageLimitsEnforced && replacement is not null ? [replacement] : Array.Empty<RuntimeFacilityRule>())
                .Where(r => r.PrisonType == type).Sum(static r => Math.Max(0L, r.Aliens)) < UsedContainment(owner, type)) return "STR_FACILITY_IN_USE_PRISONS";
        foreach (var type in hangars)
            if (rules.Where(r => r.HangarType == type).Sum(static r => Math.Max(0L, r.Crafts)) < UsedHangars(owner, type)) return "STR_FACILITY_IN_USE_HANGARS";
        // The rest counts what is finished or being upgraded, with the new facility; the stores of both only where the limits are not enforced.
        var stores = Options.StorageLimitsEnforced ? remaining.Where(f => f.BuildTime == 0).Select(FacilityRule).ToArray() : operational;
        if (Rooms(removedRules, static r => r.Storage) > 0 && Rooms(stores, static r => r.Storage) < UsedStores(owner)) return "STR_FACILITY_IN_USE_STORAGE";
        if (TooSmall(static r => r.Personnel, UsedQuarters(owner))) return "STR_FACILITY_IN_USE_QUARTERS";
        if (TooSmall(static r => r.Laboratories, UsedLaboratories(owner))) return "STR_FACILITY_IN_USE_LABORATORIES";
        if (TooSmall(static r => r.Workshops, UsedWorkshopSpace(owner))) return "STR_FACILITY_IN_USE_WORKSHOPS";
        if (TooSmall(static r => r.Crafts, UsedHangars(owner))) return "STR_FACILITY_IN_USE_HANGARS";
        if (TooSmall(static r => r.PsiLaboratories, UsedPsiLabs(owner))) return "STR_FACILITY_IN_USE_PSI_LABS";
        if (TooSmall(static r => r.TrainingRooms, owner.Soldiers.Count(s => s.Personal?.Training == true))) return "STR_FACILITY_IN_USE_GYMS";
        return null;

        static long Rooms(RuntimeFacilityRule[] facilities, Func<RuntimeFacilityRule, int> room) => facilities.Sum(r => (long)room(r));
        bool TooSmall(Func<RuntimeFacilityRule, int> room, long used) => Rooms(removedRules, room) > 0 && Rooms(operational, room) < used;
    }

    private (HashSet<string> Provided, HashSet<string> Forbidden) GeographicFunctions(BaseState owner)
    {
        var provided = new HashSet<string>(StringComparer.Ordinal);
        var forbidden = new HashSet<string>(StringComparer.Ordinal);
        foreach (var country in _countries)
        {
            var rule = _content.RuntimeRules.Countries[country.Rule].Value;
            if (!rule.Areas.Any(a => AreaContains(a, owner.Longitude, owner.Latitude))) continue;
            provided.UnionWith(rule.ProvidedBaseFunctions); forbidden.UnionWith(rule.ForbiddenBaseFunctions); break;
        }
        foreach (var region in _regions)
        {
            var rule = _content.RuntimeRules.Regions[region.Rule].Value;
            if (!rule.Areas.Any(a => AreaContains(a, owner.Longitude, owner.Latitude))) continue;
            provided.UnionWith(rule.ProvidedBaseFunctions); forbidden.UnionWith(rule.ForbiddenBaseFunctions); break;
        }
        return (provided, forbidden);
    }

    private void RecalculateQueuedBuildings(List<FacilityState> facilities)
    {
        var queued = new HashSet<int>();
        for (var index = 0; index < facilities.Count; index++)
            if (!facilities[index].HadPreviousFacility && facilities[index].BuildTime > FacilityRule(facilities[index]).BuildTime)
            { queued.Add(index); facilities[index] = facilities[index] with { BuildTime = int.MaxValue }; }
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var index in queued)
            {
                var facility = facilities[index];
                var ownTime = FacilityRule(facility).BuildTime;
                foreach (var neighbor in facilities.Where((_, candidate) => candidate != index && Adjacent(facility, facilities[candidate])).ToArray())
                {
                    var adjusted = neighbor.HadPreviousFacility ? 0 : neighbor.BuildTime;
                    // A finished facility brings nothing forward (reCalcQueuedBuildings): what it lets be built at once was never queued.
                    if (adjusted is <= 0 or int.MaxValue || (long)adjusted + ownTime >= facility.BuildTime) continue;
                    facilities[index] = facility = facility with { BuildTime = adjusted + ownTime };
                    changed = true;
                }
            }
        }
    }

    private const string FacilityRefundPlace = "the refund of a facility";

    /// <summary>
    /// Runs a part of a command that works on copies, as items that return to the stores can pass the range of a stock. Returns why it
    /// cannot run, with nothing changed (<paramref name="place"/> names a plain overflow), or null.
    /// </summary>
    private static string? PlanRefusal(string place, Action plan)
    {
        try { plan(); return null; }
        catch (Exception error) when (error is InvalidDataException or OverflowException) { return InputRefusal(error, place); }
    }

    private static void ReplaceStock(BaseState owner, Dictionary<RuleHandle<ItemRuleFamily>, int> stock)
    {
        owner.Items.Clear();
        foreach (var pair in stock) owner.Items.Add(pair.Key, pair.Value);
    }

    /// <summary>The whole cost of a facility that is only queued, else its rule's refund.</summary>
    private long RefundValue(FacilityState facility)
    {
        var rule = FacilityRule(facility);
        return facility.BuildTime > rule.BuildTime ? rule.BuildCost : rule.RefundValue;
    }

    private void Refund(FacilityState facility, Dictionary<RuleHandle<ItemRuleFamily>, int> stock, ref long funds, ref long income, ref long spending)
    {
        var rule = FacilityRule(facility);
        var queued = facility.BuildTime > rule.BuildTime;
        Account(RefundValue(facility), ref funds, ref income, ref spending);
        foreach (var item in rule.BuildCostItems)
        {
            var quantity = queued ? item.Build : item.Refund;
            if (quantity < 0 || item.Item is null) throw new InvalidDataException("Invalid facility refund item.");
            ChangeStock(stock, item.Item.Value, quantity);
        }
        if (facility.Ammo > 0 && rule.AmmoItem is { } ammo) ChangeStock(stock, ammo, facility.Ammo);
    }

    /// <summary>Adds to a stock, which an event may have left below 0, or takes from it what must be there; an entry of 0 goes.</summary>
    private static void ChangeStock(Dictionary<RuleHandle<ItemRuleFamily>, int> stock, RuleHandle<ItemRuleFamily> item, int delta)
    {
        var value = checked(stock.GetValueOrDefault(item) + delta);
        if (delta < 0 && value < 0) throw new InvalidDataException("Insufficient facility stock.");
        if (value == 0) stock.Remove(item); else stock[item] = value;
    }

    /// <summary>What an event gives, which can be 0 or less and leave a stock below 0, as <c>ItemContainer::addItem</c> does; an entry of 0 goes.</summary>
    private static void AddAnyNumber(Dictionary<RuleHandle<ItemRuleFamily>, int> stock, RuleHandle<ItemRuleFamily> item, int quantity)
    {
        var value = checked(stock.GetValueOrDefault(item) + quantity);
        if (value == 0) stock.Remove(item); else stock[item] = value;
    }

    private void PublishFacilityChange(BaseState owner, List<FacilityState> facilities,
        Dictionary<RuleHandle<ItemRuleFamily>, int> stock, long funds, long income, long spending)
    {
        var next = _nextIds.GetValueOrDefault("oxcePortFacility", 1);
        for (var i = 0; i < facilities.Count; i++)
            if (!owner.Facilities.Any(previous => SameFacilityEntity(previous, facilities[i])))
            {
                var key = FormattableString.Invariant($"created:{Identity.Id}:facility:{next}");
                next = checked(next + 1);
                facilities[i] = facilities[i] with { PreservationKey = key };
            }
        _nextIds["oxcePortFacility"] = next;
        owner.Facilities.Clear(); owner.Facilities.AddRange(facilities);
        ReplaceStock(owner, stock);
        _funds[^1] = funds; _incomes[^1] = income; _expenditures[^1] = spending;
    }

    private static bool SameFacilityEntity(FacilityState previous, FacilityState current) =>
        ReferenceEquals(previous, current) ||
        previous.Rule == current.Rule && previous.X == current.X && previous.Y == current.Y &&
        (previous.PreservationKey.Length == 0 ||
         string.Equals(previous.PreservationKey, current.PreservationKey, StringComparison.Ordinal));
}
