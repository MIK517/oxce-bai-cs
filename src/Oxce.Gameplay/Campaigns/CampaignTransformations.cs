using System.Collections.ObjectModel;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

public sealed record TransformCampaignSoldier(int BaseId, int SoldierId, string TransformationRuleId, string? Name = null) : ICampaignCommand;
public sealed record CampaignSoldierTransformed(int BaseId, int SoldierId, string TransformationRuleId, int TransferHours) : ICampaignEvent;
public sealed record CampaignTransformationEventSelected(string RuleId) : ICampaignEvent;

public sealed partial class CampaignState
{
    private static readonly string[] TransformationStats =
    ["tu", "stamina", "health", "bravery", "reactions", "firing", "throwing", "strength", "psiStrength", "psiSkill", "melee", "mana"];

    private CampaignCommandResult TransformSoldier(TransformCampaignSoldier command)
    {
        var owner = FindBase(command.BaseId);
        if (FacilityActionRestriction(owner) is { } restriction) return Blocked(restriction);
        var index = owner.Soldiers.FindIndex(s => s.Id == command.SoldierId);
        // SoldierTransformationListState offers the soldiers of the memorial at every base.
        var memorial = index < 0 ? _deadSoldiers.FindIndex(d => d.Soldier.Id == command.SoldierId) : -1;
        var (held, soldierType, preservationKey) = index >= 0 ? (owner.Soldiers[index].Personal, _content.RuntimeRules.Soldiers.GetExternalId(owner.Soldiers[index].Rule), owner.Soldiers[index].PreservationKey)
            : memorial >= 0 ? (_deadSoldiers[memorial].Soldier.Personal, _deadSoldiers[memorial].Soldier.RuleId, _deadSoldiers[memorial].Soldier.PreservationKey)
            : (null, "", "");
        if (held is not { } personal) return Blocked("Soldier was not found or is unresolved.");
        var sourcePersonal = personal!;
        var transformation = _content.RuntimeRules.SoldierTransformations[
            _content.RuntimeRules.SoldierTransformations.GetRequired(command.TransformationRuleId)].Value;
        ulong eventWeight = 0;
        foreach (var pair in transformation.Events)
        {
            if (pair.Value > (ulong)int.MaxValue - eventWeight)
                return Blocked("Transformation event weights exceed the supported random range.");
            eventWeight += pair.Value;
        }
        if (!_debugMode && transformation.Requirements.Any(r => !_completedResearch.Contains(r))) return Blocked("Required research is not complete.");
        if (!HasFunctions(owner, transformation.RequiredBaseFunctions)) return Blocked("Required base functions are unavailable.");
        if (personal.Rank < transformation.Integers["minRank"]) return Blocked("Soldier rank is too low.");
        var wounded = SoldierReadiness.IsWounded(personal, _content.RuntimeRules.Campaign.ManaWoundThreshold,
            _content.RuntimeRules.Campaign.HealthWoundThreshold);
        // Soldier::isEligibleForTransformation: a soldier with a death record is a dead one, and every one of the memorial has it.
        var dead = memorial >= 0 || personal.Death is not null;
        if (dead ? !transformation.Booleans["allowsDeadSoldiers"] : wounded ? !transformation.Booleans["allowsWoundedSoldiers"] : !transformation.Booleans["allowsLiveSoldiers"])
            return Blocked("Soldier health is incompatible with this transformation.");
        if (dead && !personal.CorpseRecovered && transformation.Booleans["needsCorpseRecovered"])
            return Blocked("Soldier corpse was not recovered.");
        // SoldierTransformationListState passes over the crew of a craft that is out.
        if (memorial < 0 && personal.CraftType.Length != 0 && owner.Crafts.Any(craft => craft.Id == personal.CraftId && IsAirborne(craft) &&
                string.Equals(_content.RuntimeRules.Crafts.GetExternalId(craft.Rule), personal.CraftType, StringComparison.Ordinal)))
            return Blocked("The soldier's craft is out.");
        if (!transformation.AllowedSoldierTypes.Contains(soldierType, StringComparer.Ordinal)) return Blocked("Soldier type is not allowed.");
        if (transformation.RequiredPreviousTransformations.Any(r => !personal.PreviousTransformations.ContainsKey(r)) ||
            transformation.ForbiddenPreviousTransformations.Any(personal.PreviousTransformations.ContainsKey))
            return Blocked("Soldier transformation history is incompatible.");
        if (!StatsEligible(personal, transformation)) return Blocked("Soldier stats are outside transformation requirements.");
        if (transformation.RequiredCommendations.Any(required => !personal.Commendations.Any(c =>
            c.RuleId == required.Key && c.DecorationLevel >= required.Value))) return Blocked("Required commendation is missing.");
        if (_funds[^1] < transformation.Integers["cost"]) return Blocked("STR_NOT_ENOUGH_MONEY");
        // SoldierTransformationState::initTransformationData: a clone, or a resurrection, needs a free living space.
        if (AvailableQuarters(owner) <= UsedQuarters(owner) &&
            (transformation.Booleans["createsClone"] || transformation.Booleans["allowsDeadSoldiers"] && dead))
            return Blocked("STR_NOT_ENOUGH_LIVING_SPACE");
        // btnStartClick passes over an item that no rule defines.
        foreach (var item in transformation.RequiredItems)
            if (_content.RuntimeRules.Items.TryGet(item.Key, out var handle) && owner.Items.GetValueOrDefault(handle) < item.Value)
                return Blocked("STR_NOT_ENOUGH_ITEMS");

        var producedItem = Named("producedItem");
        var createsClone = transformation.Booleans["createsClone"];
        var producedType = Named("producedSoldierType");
        var producedArmor = Named("producedSoldierArmor");
        var awardedBonus = Named("soldierBonusType");
        var transferHours = Math.Max(0, transformation.Integers["transferTime"]);
        if (producedItem.Length != 0
                ? !_content.RuntimeRules.Items.TryGet(producedItem, out _)
                : producedType.Length != 0 && !_content.RuntimeRules.Soldiers.TryGet(producedType, out _) ||
                    producedArmor.Length != 0 && !transformation.Booleans["keepSoldierArmor"] && !_content.RuntimeRules.Armors.TryGet(producedArmor, out _))
            return Blocked("What the transformation makes does not exist.");

        var createsTransfer = producedItem.Length != 0 || createsClone || transferHours > 0 || dead;
        var nextTransferId = createsTransfer ? NextTransferId() : 0;
        if (createsTransfer && nextTransferId == int.MaxValue) return Blocked("Transformation identity range is exhausted.");
        long funds = 0; long income = 0; long spending = 0;
        Dictionary<RuleHandle<ItemRuleFamily>, int> stock = null!;
        string? scheduledEvent = null;
        // The event is the first thing drawn, so that the draw after the checks gives the same one.
        if (_random.WithStreamRestored(DrawEvent) is { } drawn && _handlers.Operation<ICampaignEventScheduling>().ScheduleReason(drawn) is { } eventReason)
            return Blocked(eventReason);

        if (producedItem.Length != 0)
        {
            if (PlanRefusal(TransformationPlace, PlanResources) is { } itemRefusal) return Blocked(itemRefusal);
            PublishTransformationResources();
            // retire(), whether or not the rule also creates a clone: a soldier with a death record is looked for in the memorial only, so a template-dead one stays on the base.
            if (memorial >= 0) _deadSoldiers.RemoveAt(memorial);
            else if (!dead) owner.Soldiers.RemoveAt(index);
            var hours = transferHours > 0 ? transferHours : 1;
            owner.Transfers.Add(new(nextTransferId, hours, CampaignTransferKind.Item, producedItem, 1)
            { PreservationKey = $"{Identity.Id}:transfer:{nextTransferId}" });
            TakeNumber(TransferCounter, nextTransferId);
            return TransformationEvents(command.SoldierId, hours);
        }

        var destinationRuleId = producedType.Length == 0 ? soldierType : producedType;
        var destinationHandle = _content.RuntimeRules.Soldiers.GetRequired(destinationRuleId);
        var destinationRule = _content.RuntimeRules.Soldiers[destinationHandle].Value;
        // keepSoldierArmor leaves the armor alone: a clone keeps the one it was made with, the default of its type.
        var destinationArmor = !transformation.Booleans["keepSoldierArmor"] ? producedArmor : createsClone ? "" : sourcePersonal.Armor;
        if (destinationArmor.Length == 0) destinationArmor = _content.RuntimeRules.Armors.GetExternalId(destinationRule.Armor);
        var resets = transformation.Booleans["reset"];
        if ((createsClone || !resets) &&
            sourcePersonal.PreviousTransformations.GetValueOrDefault(command.TransformationRuleId) == int.MaxValue)
            return Blocked("Transformation history exceeds the supported range.");
        if (!createsClone && !resets && awardedBonus.Length != 0 &&
            sourcePersonal.TransformationBonuses.GetValueOrDefault(awardedBonus) == int.MaxValue)
            return Blocked("Transformation bonuses exceed the supported range.");
        RuleHandle<ItemRuleFamily>? returnedArmor = null;
        if (!createsClone && sourcePersonal.Armor != destinationArmor)
            returnedArmor = _content.RuntimeRules.Armors.GetRequiredValue(sourcePersonal.Armor).StoreItem;
        // setCraftAndMoveEquipment(0, base, false), on the source of a clone too: what he wears in the craft goes to the stores.
        var leftCraft = memorial < 0 && Options.AlternateCraftEquipmentManagement ? CraftIndex(owner, personal.CraftId, personal.CraftType) : -1;
        Dictionary<string, int>? leftItems = null;
        var nextSoldierId = createsClone ? NextSoldierId() : command.SoldierId;
        if (createsClone && nextSoldierId == int.MaxValue) return Blocked("Transformation identity range is exhausted.");
        var generates = createsClone || transformation.StatSets["rerollStats"].Any(pair => pair.Value != 0);
        if (generates && SoldierGeneration.GenerationRestriction(destinationRule) is { } generationReason) return Blocked(generationReason);
        if (PlanRefusal(TransformationPlace, () =>
        {
            PlanResources();
            if (leftCraft >= 0) leftItems = MoveLayout(owner.Crafts[leftCraft].Logistics.Items, stock, personal, toStores: true);
            if (returnedArmor is { } oldArmor) ChangeStock(stock, oldArmor, 1);
        }) is { } refusal) return Blocked(refusal);
        PublishTransformationResources();
        if (leftItems is not null) SetCraftItems(owner, leftCraft, leftItems);

        var generated = generates
            ? SoldierGeneration.Generate(destinationRule, _content.RuntimeRules.Armors.GetExternalId(destinationRule.Armor), sourcePersonal.Nationality,
                _bases.SelectMany(b => b.Soldiers).Select(s => s.Personal?.Name).OfType<string>().ToHashSet(StringComparer.Ordinal), _random, Options.AutoCombatDefaultSoldier)
            : null;
        var result = createsClone ? generated! : sourcePersonal;
        result = ApplyTransformationStats(result, sourcePersonal, transformation, destinationRule,
            string.Equals(soldierType, destinationRuleId, StringComparison.Ordinal), generated?.CurrentStats ?? result.CurrentStats);
        if (!createsClone && !string.Equals(soldierType, destinationRuleId, StringComparison.Ordinal))
            result = SoldierGeneration.NormalizeNationality(result, destinationRule, _random);
        if (createsClone)
            // performTransformation: the name is that of the edit field, which begins with the source's, and only a soldier of the same type keeps a
            // nationality that the clone's names do not have.
            result = result with
            {
                InitialStats = result.CurrentStats,
                Name = sourcePersonal.Name,
                Gender = sourcePersonal.Gender,
                Look = sourcePersonal.Look,
                LookVariant = sourcePersonal.LookVariant,
                Nationality = string.Equals(soldierType, destinationRuleId, StringComparison.Ordinal) ? sourcePersonal.Nationality : result.Nationality,
            };
        var history = transformation.Booleans["reset"] ? new Dictionary<string, int>(StringComparer.Ordinal) :
            new Dictionary<string, int>(result.PreviousTransformations, StringComparer.Ordinal);
        var bonuses = transformation.Booleans["reset"] ? new Dictionary<string, int>(StringComparer.Ordinal) :
            new Dictionary<string, int>(result.TransformationBonuses, StringComparer.Ordinal);
        foreach (var removed in transformation.RemovedTransformations)
        {
            var count = history.GetValueOrDefault(removed);
            history.Remove(removed);
            if (count > 0 && _content.RuntimeRules.SoldierTransformations.TryGet(removed, out var removedHandle))
            {
                var removedBonus = NamedIn(_content.RuntimeRules.SoldierTransformations[removedHandle].Value, "soldierBonusType");
                if (removedBonus.Length != 0 && bonuses.TryGetValue(removedBonus, out var existing))
                { if (existing > count) bonuses[removedBonus] = existing - count; else bonuses.Remove(removedBonus); }
            }
        }
        if (!createsClone) history[command.TransformationRuleId] = checked(history.GetValueOrDefault(command.TransformationRuleId) + 1);
        if (awardedBonus.Length != 0) bonuses[awardedBonus] = checked(bonuses.GetValueOrDefault(awardedBonus) + 1);
        // Soldier::transform demotes a soldier for the new type alone; a clone begins as a rookie.
        var rank = string.Equals(soldierType, destinationRuleId, StringComparison.Ordinal) ? result.Rank : !destinationRule.AllowPromotion ? 0 :
            destinationRule.RankCount == 0 ? result.Rank : Math.Min(result.Rank, destinationRule.RankCount - 1);
        result = result with
        {
            Name = command.Name ?? result.Name,
            Armor = destinationArmor,
            Rank = transformation.Booleans["resetRank"] ? 0 : rank,
            Recovery = transformation.Integers["recoveryTime"] > 0 ? transformation.Integers["recoveryTime"] : result.Recovery,
            CraftType = "",
            CraftId = 0,
            PreviousTransformations = new ReadOnlyDictionary<string, int>(history),
            TransformationBonuses = new ReadOnlyDictionary<string, int>(bonuses),
        };
        // Soldier::transform: the soldier is no corpse and no dead man any more.
        if (dead && !createsClone) result = result with { Death = null, CorpseRecovered = false };
        if (!createsClone && !dead && transferHours == 0)
        {
            if (!string.Equals(soldierType, destinationRuleId, StringComparison.Ordinal) &&
                destinationRule.TrainingStatCaps.GetValueOrDefault("psiSkill") <= 0)
                result = result with { PsiTraining = false };
            var trainingState = sourcePersonal with { Recovery = result.Recovery };
            if (result.Training && SoldierReadiness.IsWounded(trainingState,
                _content.RuntimeRules.Campaign.ManaWoundThreshold, _content.RuntimeRules.Campaign.HealthWoundThreshold))
                result = result with { Training = false, ReturnToTrainingWhenHealed = true };
        }
        var transformed = new SoldierState(destinationHandle, nextSoldierId)
        { Personal = result, PreservationKey = createsClone ? $"{Identity.Id}:soldier:{nextSoldierId}" : preservationKey };
        if (createsClone)
        {
            var sourceHistory = new Dictionary<string, int>(sourcePersonal.PreviousTransformations, StringComparer.Ordinal)
            { [command.TransformationRuleId] = sourcePersonal.PreviousTransformations.GetValueOrDefault(command.TransformationRuleId) + 1 };
            var remembered = sourcePersonal with
            {
                CraftType = "",
                CraftId = 0,
                PreviousTransformations = new ReadOnlyDictionary<string, int>(sourceHistory)
            };
            if (memorial >= 0) _deadSoldiers[memorial] = _deadSoldiers[memorial] with { Soldier = _deadSoldiers[memorial].Soldier with { Personal = remembered } };
            else owner.Soldiers[index] = owner.Soldiers[index] with { Personal = remembered };
        }
        else if (memorial >= 0) _deadSoldiers.RemoveAt(memorial);
        else owner.Soldiers.RemoveAt(index);
        if (transferHours > 0 || createsClone || dead)
        {
            var hours = transferHours > 0 ? transferHours : 24;
            var snapshot = new SoldierSnapshot(destinationRuleId, transformed.Id)
            {
                Personal = result with
                { PsiTraining = false, Training = false, ReturnToTrainingWhenHealed = result.Training || result.ReturnToTrainingWhenHealed },
                PreservationKey = transformed.PreservationKey
            };
            owner.Transfers.Add(new(nextTransferId, hours, CampaignTransferKind.Soldier, destinationRuleId, 1, snapshot)
            { PreservationKey = $"{Identity.Id}:transfer:{nextTransferId}" });
            TakeNumber(TransferCounter, nextTransferId);
            if (createsClone) _nextIds["STR_SOLDIER"] = nextSoldierId + 1;
            transferHours = hours;
        }
        else owner.Soldiers.Insert(index, transformed);
        return TransformationEvents(transformed.Id, transferHours);

        CampaignCommandResult TransformationEvents(int soldierId, int hours)
        {
            var events = new List<ICampaignEvent>
            { new CampaignSoldierTransformed(owner.Id, soldierId, command.TransformationRuleId, hours) };
            if (scheduledEvent is not null) events.Add(new CampaignTransformationEventSelected(scheduledEvent));
            return new(events.AsReadOnly());
        }

        // Mod::isEmptyRuleName.
        static string NamedIn(RuntimeSoldierTransformationRule rule, string key) => rule.Strings[key] is var name && name == "STR_NULL" ? "" : name;
        string Named(string key) => NamedIn(transformation, key);

        // RuleSoldierTransformation::chooseEvent.
        string? DrawEvent()
        {
            if (eventWeight == 0) return null;
            var choice = _random.NextInclusive(1, (int)eventWeight);
            foreach (var pair in transformation.Events)
                if ((choice -= (int)pair.Value) <= 0) return pair.Key;
            throw new InvalidOperationException("Random source returned an invalid weighted choice.");
        }

        void PlanResources()
        {
            funds = _funds[^1]; income = _incomes[^1]; spending = _expenditures[^1];
            Account(-(long)transformation.Integers["cost"], ref funds, ref income, ref spending);
            stock = new Dictionary<RuleHandle<ItemRuleFamily>, int>(owner.Items);
            // ItemContainer::removeItem changes only what the stores have, so that a negative number adds to it.
            foreach (var item in transformation.RequiredItems)
                if (_content.RuntimeRules.Items.TryGet(item.Key, out var required) && stock.ContainsKey(required))
                    ChangeStock(stock, required, checked(-item.Value));
        }

        void PublishTransformationResources()
        {
            ReplaceStock(owner, stock);
            _funds[^1] = funds;
            _incomes[^1] = income;
            _expenditures[^1] = spending;
            // spawnEvent: an event that no rule defines is none.
            if (DrawEvent() is { } selected && _handlers.Operation<ICampaignEventScheduling>().Schedule(selected)) scheduledEvent = selected;
        }
    }

    private const string TransformationPlace = "the transformation of a soldier";

    private bool StatsEligible(SoldierPersonalState soldier, RuntimeSoldierTransformationRule rule)
    {
        var minimum = rule.StatSets["requiredMinStats"];
        var maximum = rule.StatSets["requiredMaxStats"];
        var minimumStats = rule.Booleans["includeBonusesForMinStats"] ? StatsWithSoldierBonusesOnly(soldier, _content.RuntimeRules) : soldier.CurrentStats;
        var maximumStats = rule.Booleans["includeBonusesForMaxStats"] ? StatsWithSoldierBonusesOnly(soldier, _content.RuntimeRules) : soldier.CurrentStats;
        foreach (var key in TransformationStats)
        {
            var minimumValue = minimumStats.GetValueOrDefault(key);
            if (minimumValue < minimum.GetValueOrDefault(key) && (key != "psiSkill" || minimum.GetValueOrDefault(key) != 0) ||
                maximumStats.GetValueOrDefault(key) > maximum.GetValueOrDefault(key)) return false;
        }
        return true;
    }

    /// <summary>
    /// Soldier::getStatsWithSoldierBonusesOnly: no statistic below 0, nor health below 1, no psi skill that only a bonus would unlock, and a
    /// pilot's armor counted as a bonus. The reference reads what the last screen computed, the port what is so now.
    /// </summary>
    internal static Dictionary<string, short> StatsWithSoldierBonusesOnly(SoldierPersonalState soldier, RuntimeRuleCatalog rules)
    {
        var stats = StatsWithBonuses(soldier, rules);
        var armor = rules.Armors.GetRequiredValue(soldier.Armor);
        foreach (var key in TransformationStats)
        {
            var value = stats.GetValueOrDefault(key);
            if (armor.IsPilotArmor) value = unchecked((short)(value + armor.Stats.GetValueOrDefault(key)));
            stats[key] = Math.Max(value, key == "health" ? (short)1 : (short)0);
        }
        var psiSkill = soldier.CurrentStats.GetValueOrDefault("psiSkill");
        if (!armor.IsPilotArmor && psiSkill <= 0 && stats["psiSkill"] > 0) stats["psiSkill"] = psiSkill;
        return stats;
    }

    /// <summary>Soldier::prepareStatsWithBonuses before the armor: current statistics plus every soldier bonus (Soldier::getBonuses).</summary>
    internal static Dictionary<string, short> StatsWithBonuses(SoldierPersonalState soldier, RuntimeRuleCatalog rules)
    {
        var stats = new Dictionary<string, short>(soldier.CurrentStats, StringComparer.Ordinal);
        foreach (var bonus in SoldierBonuses(soldier, rules))
            foreach (var pair in rules.SoldierBonuses[bonus].Value.Stats)
                stats[pair.Key] = unchecked((short)(stats.GetValueOrDefault(pair.Key) + pair.Value));
        return stats;
    }

    /// <summary>Soldier::getBonuses: the transformation bonuses and each commendation's bonus at its decoration level, once each.</summary>
    internal static HashSet<RuleHandle<SoldierBonusRuleFamily>> SoldierBonuses(SoldierPersonalState soldier, RuntimeRuleCatalog rules)
    {
        var bonuses = new HashSet<RuleHandle<SoldierBonusRuleFamily>>();
        foreach (var id in soldier.TransformationBonuses.Keys)
            if (rules.SoldierBonuses.TryGet(id, out var handle)) bonuses.Add(handle);
        foreach (var commendation in soldier.Commendations)
            if (rules.Commendations.TryGet(commendation.RuleId, out var commendationHandle))
            {
                var types = rules.Commendations[commendationHandle].Value.SoldierBonusTypes;
                if (types.Count != 0 && rules.SoldierBonuses.TryGet(types[Math.Clamp(commendation.DecorationLevel, 0, types.Count - 1)], out var bonus))
                    bonuses.Add(bonus);
            }
        return bonuses;
    }

    private SoldierPersonalState ApplyTransformationStats(SoldierPersonalState destination, SoldierPersonalState source,
        RuntimeSoldierTransformationRule transformation, RuntimeSoldierRule destinationRule, bool isSameSoldierType,
        IReadOnlyDictionary<string, short> rerolledStats)
    {
        var stats = new Dictionary<string, short>(destination.CurrentStats, StringComparer.Ordinal);
        foreach (var key in TransformationStats)
        {
            var current = source.CurrentStats.GetValueOrDefault(key);
            // UnitStats holds each step in 16 bits that wrap, before the limits as well.
            var gained = unchecked((short)(current - source.InitialStats.GetValueOrDefault(key)));
            var change = (int)transformation.StatSets["flatOverallStatChange"].GetValueOrDefault(key);
            change += RandomBetween(transformation.StatSets["flatMin"].GetValueOrDefault(key), transformation.StatSets["flatMax"].GetValueOrDefault(key));
            change += current * transformation.StatSets["percentOverallStatChange"].GetValueOrDefault(key) / 100;
            change += current * RandomBetween(transformation.StatSets["percentMin"].GetValueOrDefault(key), transformation.StatSets["percentMax"].GetValueOrDefault(key)) / 100;
            change += gained * transformation.StatSets["percentGainedStatChange"].GetValueOrDefault(key) / 100;
            change += gained * RandomBetween(transformation.StatSets["percentGainedMin"].GetValueOrDefault(key), transformation.StatSets["percentGainedMax"].GetValueOrDefault(key)) / 100;
            change = unchecked((short)change);
            if (key == "bravery") change = unchecked((short)((change + (change < 0 ? -5 : 5)) / 10 * 10));
            if (transformation.Booleans["lowerBoundAtMinStats"]) change = Math.Max(change, unchecked((short)(destinationRule.MinimumStats.GetValueOrDefault(key) - current)));
            if (transformation.Booleans["upperBoundAtMaxStats"] || transformation.Booleans["upperBoundAtStatCaps"])
            {
                var upper = (transformation.Booleans["upperBoundAtMaxStats"] ? destinationRule.MaximumStats : destinationRule.StatCaps).GetValueOrDefault(key);
                var boundType = transformation.Integers["upperBoundType"];
                var softLimit = boundType == 1 || boundType == 0 && isSameSoldierType;
                var room = unchecked((short)(upper - current));
                change = softLimit
                    ? change <= 0 ? change : current <= upper ? Math.Min(change, room) : 0
                    : Math.Min(change, room);
            }
            stats[key] = transformation.StatSets["rerollStats"].GetValueOrDefault(key) != 0
                ? rerolledStats.GetValueOrDefault(key) : unchecked((short)(current + change));
        }
        return destination with { CurrentStats = new ReadOnlyDictionary<string, short>(stats) };

        int RandomBetween(int left, int right) => left == right ? left : _random.NextInclusive(Math.Min(left, right), Math.Max(left, right));
    }
}
