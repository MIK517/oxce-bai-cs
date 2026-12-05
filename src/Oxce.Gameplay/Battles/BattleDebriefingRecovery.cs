using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>An item a craft could not get back from the stores (<c>ReequipStat</c>): its type, how many are missing and the craft that lacks them.</summary>
internal readonly record struct DebriefingMissingItem(string Item, int Quantity, string CraftType, int CraftId, string CraftName = "");

/// <summary>
/// <c>DebriefingState</c>'s recovery routines (Phase 7 branch 7 S4): <c>recoverItems</c>, <c>recoverAlien</c>, <c>recoverCivilian</c>, <c>addItemsToBaseStores</c> and <c>reequipCraft</c>, which S5a's
/// units loop and S5b's sweep call. The clips' rounds and the medikits' quantities wait in the instance for S5b's conversion. The reference keeps its maps ordered by pointer, so the
/// order of the recovery transformations is the port's: by item ID, and the draws follow it; the craft's items and vehicles go by the mod's list order (<c>listOrder</c>, then the ID).
/// </summary>
internal sealed partial class BattleDebriefing
{
    private readonly Dictionary<RuleHandle<ItemRuleFamily>, int> _rounds = [];
    private readonly Dictionary<RuleHandle<ItemRuleFamily>, int> _roundsPainKiller = [];
    private readonly Dictionary<RuleHandle<ItemRuleFamily>, int> _roundsStimulant = [];
    private readonly Dictionary<RuleHandle<ItemRuleFamily>, int> _roundsHeal = [];
    private readonly SortedDictionary<int, int> _containmentStates = [];
    private readonly List<DebriefingMissingItem> _missingItems = [];

    /// <summary>The rounds of the recovered clips (and of the weapons with built-in ammunition), by item: S5b turns them into clips.</summary>
    public IReadOnlyDictionary<RuleHandle<ItemRuleFamily>, int> Rounds => _rounds;

    /// <summary>The recovered consumable medikits' remaining quantities, by item: S5b turns them into medikits.</summary>
    public IReadOnlyDictionary<RuleHandle<ItemRuleFamily>, int> RoundsPainKiller => _roundsPainKiller;

    /// <summary>The recovered consumable medikits' remaining stimulant, by item.</summary>
    public IReadOnlyDictionary<RuleHandle<ItemRuleFamily>, int> RoundsStimulant => _roundsStimulant;

    /// <summary>The recovered consumable medikits' remaining healing, by item.</summary>
    public IReadOnlyDictionary<RuleHandle<ItemRuleFamily>, int> RoundsHeal => _roundsHeal;

    /// <summary>The containment state by prison type (<c>_containmentStateInfo</c>): 1 for no containment in any base (the aliens were killed), 2 for a base left overfull.</summary>
    public IReadOnlyDictionary<int, int> ContainmentStates => _containmentStates;

    /// <summary>The items and vehicles a reequipped craft lacked, in the order they were found.</summary>
    public IReadOnlyList<DebriefingMissingItem> MissingItems => _missingItems;

    /// <summary><c>DebriefingState::addItemsToBaseStores</c>: the items go to the stores, or with <paramref name="considerTransformations"/> become what their rule says (a weighted list rolls each item).</summary>
    internal void AddItemsToBaseStores(RuleHandle<ItemRuleFamily> item, CampaignState.BaseState owner, int quantity, bool considerTransformations)
    {
        var transformations = _rules.Items[item].Value.Recovery.RecoveryTransformations;
        if (!considerTransformations || transformations.Count == 0)
        {
            CampaignState.AddToStores(owner, item, quantity);
            return;
        }
        foreach (var transformation in transformations.OrderBy(static candidate => candidate.Item.Id, StringComparer.Ordinal))
        {
            if (transformation.Item.Handle is not { } target) continue;
            var weights = transformation.Weights;
            if (weights.Count > 1)
            {
                var total = 0;
                foreach (var weight in weights) total = unchecked(total + weight);
                // A total below one is a division by zero (or a negative range) in the reference: the port draws nothing and adds nothing (ADR 0044).
                if (total < 1) continue;
                // Each item rolls on its own; outcome i adds i items of the target (the first adds none).
                for (var count = 0; count < quantity; count++)
                {
                    var roll = _campaign.Random.NextInclusive(1, total);
                    var running = 0;
                    for (var position = 0; position < weights.Count; position++)
                    {
                        running += weights[position];
                        if (running < roll) continue;
                        CampaignState.AddToStores(owner, target, position);
                        break;
                    }
                }
            }
            else if (weights.Count == 1) CampaignState.AddToStores(owner, target, (int)Math.Clamp((long)quantity * weights[0], int.MinValue, int.MaxValue));
        }
    }

    /// <summary>
    /// <c>DebriefingState::recoverItems</c> (<c>:2462-2653</c>): the alien fuel is a stat; the corpses go by their unit's status; the artifacts score by research; the dead soldiers' bodies
    /// are marked recovered; weapons, clips and medikits are counted by rounds or recovered whole; the fixed weapons of X-COM's soldiers and vehicles give their ammunition.
    /// </summary>
    internal void RecoverItems(IEnumerable<BattleItem> from, CampaignState.BaseState owner, CampaignState.CraftState? craft)
    {
        foreach (var item in from.ToArray())
        {
            var rule = item.Rule;
            var handle = _rules.Items.GetRequired(item.ItemType);
            if (rule.Name == _rules.Campaign.AlienFuelName)
            {
                // The alien fuel is counted as a stat, not recovered.
                AddStat(_rules.Campaign.AlienFuelName, _rules.Campaign.AlienFuelQuantity, rule.Recovery.RecoveryPoints);
                continue;
            }
            if (rule.Recoverable && !item.XcomProperty) ScoreOrRecoverBody(item, rule, owner, craft);

            // The bodies of the dead soldiers that were left count as recovered, even if nothing is recovered, for the burial.
            if (BodyOf(item) is { Status: BattleUnitStatus.Dead, SoldierId: { } soldierId }) _campaign.MarkCorpseRecovered(soldierId);

            if (item.IsAmmo)
            {
                // Ammunition loaded into a weapon is handled by the weapon.
            }
            else if (CheckForRecovery(item, rule)) RecoverWhole(item, handle, rule, owner);
            // A fixed weapon on a soldier's armor (or a vehicle): its ammunition is still recovered.
            else if (rule.Battle.Fixed && OwnerOf(item) is { OriginalFaction: BattleFaction.Player } carrier &&
                rule.BattleType is RuntimeBattleItem.FirearmBattleType or RuntimeBattleItem.MeleeBattleType)
            {
                // The vehicle's fixed ammunition is recovered elsewhere (S5a, with the vehicle), so that slot is left out.
                var skip = carrier.SoldierId is null && rule.VehicleArmor is not null && VehicleClipAmmo(rule) is not null ? rule.VehicleFixedAmmoSlot : -1;
                RecoverAmmoInWeapon(item, owner, skip);
            }
        }
    }

    /// <summary>The corpse of a unit by its status, or the unit's research-gated score as an artifact (the part of <c>recoverItems</c> for a recoverable item that is not X-COM's).</summary>
    private void ScoreOrRecoverBody(BattleItem item, RuntimeItemRule rule, CampaignState.BaseState owner, CampaignState.CraftState? craft)
    {
        if (rule.BattleType == RuntimeBattleItem.CorpseBattleType)
        {
            if (BodyOf(item) is not { } corpse) return;
            if (corpse.Status == BattleUnitStatus.Dead)
            {
                if (rule.CorpseRecoverable && corpse.Armor?.CorpseGeoscape is { } geoscape)
                {
                    AddItemsToBaseStores(geoscape, owner, 1, true);
                    AddStat("STR_ALIEN_CORPSES_RECOVERED", 1, rule.Recovery.RecoveryPoints);
                }
            }
            // Unconscious, or from the previous stage and stunned past its health (a unit in timeout and alive is assumed to flee).
            else if (corpse.Status == BattleUnitStatus.Unconscious || corpse.Status == BattleUnitStatus.IgnoreMe && corpse.Health > 0 && corpse.Health < corpse.StunLevel)
            {
                if (corpse.OriginalFaction == BattleFaction.Hostile) RecoverAlien(corpse, owner, craft);
            }
        }
        // Points only for artifacts that are not researched yet, or all of them when the mod says so.
        else if (!Researched(rule.Requirements) || _rules.Campaign.Debriefing.GiveScoreAlsoForResearchedArtifacts)
            AddStat("STR_ALIEN_ARTIFACTS_RECOVERED", 1, rule.Recovery.RecoveryPoints);
    }

    /// <summary>The recovery of an item that is not fixed and not a primed consumable: by battle type, then the weapon and its ammunition.</summary>
    private void RecoverWhole(BattleItem item, RuleHandle<ItemRuleFamily> handle, RuntimeItemRule rule, CampaignState.BaseState owner)
    {
        var recoverWeapon = true;
        switch (rule.BattleType)
        {
            case RuntimeBattleItem.CorpseBattleType:
                // Corpses are handled above.
                break;
            case RuntimeBattleItem.MedikitBattleType:
                if (rule.Battle.Consumable)
                {
                    // All three are remembered.
                    Add(_roundsPainKiller, handle, item.PainKillerQuantity);
                    Add(_roundsStimulant, handle, item.StimulantQuantity);
                    Add(_roundsHeal, handle, item.HealQuantity);
                }
                else AddItemsToBaseStores(handle, owner, 1, true);
                break;
            case RuntimeBattleItem.AmmoBattleType:
                RecoverAmmo(item, handle, rule, owner);
                break;
            default:
                if (rule.BattleType is RuntimeBattleItem.FirearmBattleType or RuntimeBattleItem.MeleeBattleType)
                {
                    // Built-in ammunition (a throwing knife, a bamboo stick): its rounds are counted and the weapon itself is not recovered.
                    if (!NeedsAmmoInFirstSlot(item) && rule.ClipSize > 0)
                    {
                        Add(_rounds, handle, rule.Battle.AmmoRechargeable ? rule.ClipSize : item.AmmoQuantity);
                        recoverWeapon = false;
                    }
                    RecoverAmmoInWeapon(item, owner, -1);
                }
                if (recoverWeapon) AddItemsToBaseStores(handle, owner, 1, true);
                break;
        }
        if (rule.BattleType == RuntimeBattleItem.NoneBattleType) _campaign.ReuseItem(owner, handle);
    }

    /// <summary>A clip counts its rounds (all of them when it is rechargeable); an ammunition with no clip size is recovered whole.</summary>
    private void RecoverAmmo(BattleItem clip, RuleHandle<ItemRuleFamily> handle, RuntimeItemRule rule, CampaignState.BaseState owner)
    {
        if (rule.BattleType == RuntimeBattleItem.AmmoBattleType && rule.ClipSize > 0) Add(_rounds, handle, rule.Battle.AmmoRechargeable ? rule.ClipSize : clip.AmmoQuantity);
        else AddItemsToBaseStores(handle, owner, 1, true);
    }

    /// <summary>The ammunition loaded in each slot of a weapon (not the weapon itself, which stands for a slot that needs none), except the slot left out.</summary>
    private void RecoverAmmoInWeapon(BattleItem weapon, CampaignState.BaseState owner, int skipSlot)
    {
        for (var slot = 0; slot < BattleItem.AmmoSlotCount; slot++)
        {
            if (slot == skipSlot || weapon.AmmoSlots[slot] is not { } id || id == weapon.Id || _battle.FindItem(id) is not { } clip) continue;
            var rule = clip.Rule;
            if (CheckForRecovery(clip, rule)) RecoverAmmo(clip, _rules.Items.GetRequired(clip.ItemType), rule, owner);
        }
    }

    private static bool CheckForRecovery(BattleItem item, RuntimeItemRule rule) =>
        !rule.Battle.Fixed && rule.Recoverable && (!rule.Battle.Consumable || item.FuseTimer < 0);

    private static bool NeedsAmmoInFirstSlot(BattleItem weapon) => weapon.IsWeaponWithAmmo && weapon.AmmoSlots[0] != weapon.Id;

    private static void Add(Dictionary<RuleHandle<ItemRuleFamily>, int> counts, RuleHandle<ItemRuleFamily> item, int quantity) =>
        counts[item] = counts.GetValueOrDefault(item) + quantity;

    private BattleUnit? BodyOf(BattleItem item) => item.CorpseUnitId is { } id ? _battle.Units.FirstOrDefault(unit => unit.Id == id) : null;

    private BattleUnit? OwnerOf(BattleItem item) => item.OwnerUnitId is { } id ? _battle.Units.FirstOrDefault(unit => unit.Id == id) : null;

    /// <summary><c>SavedGame::isResearched</c> on a list: none needed, debug mode, or every one discovered.</summary>
    private bool Researched(RuleHandleList<ResearchRuleFamily> requirements) =>
        requirements.All(requirement => _campaign.ArcResearch.IsResearched(_rules.Research.GetExternalId(requirement)));

    /// <summary><c>RuleItem::getVehicleClipAmmo</c>: the ammunition item of the vehicle's fixed slot, or null for none or a slot the item lacks.</summary>
    private static RuleHandle<ItemRuleFamily>? VehicleClipAmmo(RuntimeItemRule rule) =>
        rule.VehicleFixedAmmoSlot > -1 && rule.VehicleFixedAmmoSlot < rule.CompatibleAmmo.Count && rule.CompatibleAmmo[rule.VehicleFixedAmmoSlot].Count != 0
            ? rule.CompatibleAmmo[rule.VehicleFixedAmmoSlot][0] : null;

    /// <summary><c>RuleItem::getVehicleClipSize</c>: the rounds a vehicle holds.</summary>
    private int VehicleClipSize(RuntimeItemRule rule) =>
        VehicleClipAmmo(rule) is { } ammo ? _rules.Items[ammo].Value.ClipSize > 0 && rule.ClipSize > 0 ? rule.ClipSize : _rules.Items[ammo].Value.ClipSize : rule.ClipSize;

    /// <summary><c>RuleItem::getVehicleClipsLoaded</c>: the clips that fill a vehicle (none without ammunition).</summary>
    private int VehicleClipsLoaded(RuntimeItemRule rule) =>
        VehicleClipAmmo(rule) is { } ammo ? _rules.Items[ammo].Value.ClipSize > 0 && rule.ClipSize > 0 ? rule.ClipSize / _rules.Items[ammo].Value.ClipSize : _rules.Items[ammo].Value.ClipSize : 0;

    private RuntimeUnitRule? StrategicUnit(BattleUnit unit) => _rules.Units.TryGet(unit.UnitType, out var handle) ? _rules.Units[handle].Value : null;

    /// <summary>
    /// <c>DebriefingState::recoverAlien</c> (<c>:2757-2854</c>): a live alien that transforms is only transformed; one with no live alien item is recovered as a civilian when it can be (and
    /// otherwise nothing, where the reference throws: ADR 0044); with no containment anywhere it is killed and its corpse recovered; else it is scored (more when its research is open,
    /// or surrendered) and added, and a base left over capacity is marked.
    /// </summary>
    internal void RecoverAlien(BattleUnit from, CampaignState.BaseState owner, CampaignState.CraftState? craft)
    {
        if (StrategicUnit(from) is not { } unitRule) return;
        // Transform a live alien into one or more recovered items: no points and nothing else.
        if (unitRule.LiveAlien is { } live && _rules.Items[live].Value.Recovery.RecoveryTransformations.Count != 0)
        {
            AddItemsToBaseStores(live, owner, 1, true);
            return;
        }
        if (unitRule.LiveAlien is not { } alienItem)
        {
            if (unitRule.CivilianRecoveryType.Length != 0) RecoverCivilian(from, owner, craft);
            return;
        }
        var prisonType = _rules.Items[alienItem].Value.PrisonType;
        if (!_campaign.AnyContainment(prisonType))
        {
            // No base can keep it.
            _containmentStates[prisonType] = 1;
            if (from.Armor is { } armor && armor.Script.CorpseBattle.Count != 0 && armor.Script.CorpseBattle[0] is { } corpse && _rules.Items[corpse].Value is { Recoverable: true, CorpseRecoverable: true } corpseRule &&
                armor.CorpseGeoscape is { } geoscape)
            {
                AddStat("STR_ALIEN_CORPSES_RECOVERED", 1, corpseRule.Recovery.RecoveryPoints);
                AddItemsToBaseStores(geoscape, owner, 1, true);
            }
            return;
        }
        var surrendered = (!from.IsOut || from.Status == BattleUnitStatus.IgnoreMe) && (from.IsSurrendering || _battle.ChronoTrigger == BattleState.ForceWinSurrender);
        var name = surrendered ? "STR_LIVE_ALIENS_SURRENDERED" : "STR_LIVE_ALIENS_RECOVERED";
        var unresearched = _rules.Research.TryGet(unitRule.Type, out _) && !_campaign.ArcResearch.IsResearched(unitRule.Type);
        // More points when its research is open (or the mod gives them anyway), else ten for the recovery.
        AddStat(name, 1, unresearched || _rules.Campaign.Debriefing.GiveScoreAlsoForResearchedArtifacts ? unitRule.Value * 2 : 10);
        AddAndCheckContainment(alienItem, prisonType, owner);
    }

    /// <summary>The live alien goes to the stores untransformed; a base with no containment or with the stores over its capacity is overfull.</summary>
    private void AddAndCheckContainment(RuleHandle<ItemRuleFamily> alienItem, int prisonType, CampaignState.BaseState owner)
    {
        AddItemsToBaseStores(alienItem, owner, 1, false);
        var available = _campaign.ContainmentAvailable(owner, prisonType);
        var free = available - _campaign.ContainmentUsed(owner, prisonType) * (_campaign.Options.StorageLimitsEnforced ? 1 : 0);
        if (available == 0 || free < 0) _containmentStates[prisonType] = 2;
    }

    /// <summary>
    /// <c>DebriefingState::recoverCivilian</c> (<c>:2660-2750</c>): a scientist or an engineer arrives in 24 hours, a soldier is generated from the unit's template and name (the draws:
    /// nationality, <c>genSoldier</c>, the template, the name), an item is recovered (a live alien the way <see cref="RecoverAlien"/> keeps one). A civilian type that names none of them recovers nothing.
    /// </summary>
    internal void RecoverCivilian(BattleUnit from, CampaignState.BaseState owner, CampaignState.CraftState? craft)
    {
        if (StrategicUnit(from) is not { CivilianRecoveryType.Length: > 0 } unitRule) return;
        if (unitRule.CivilianRecoveryType == "STR_SCIENTIST") _campaign.RecoverStaff(owner, CampaignTransferKind.Scientist);
        else if (unitRule.CivilianRecoveryType == "STR_ENGINEER") _campaign.RecoverStaff(owner, CampaignTransferKind.Engineer);
        else if (_rules.Soldiers.TryGet(unitRule.CivilianRecoveryType, out _))
        {
            var place = craft?.Logistics is { } logistics ? new WorldPosition(logistics.Longitude, logistics.Latitude) : (WorldPosition?)null;
            _campaign.RecoverSoldier(owner, place, unitRule.CivilianRecoveryType, unitRule.SpawnedTemplate, unitRule.SpawnedPersonName);
        }
        else if (unitRule.CivilianRecoveryItem is { } item)
        {
            var rule = _rules.Items[item].Value;
            if (!rule.IsAlien) AddItemsToBaseStores(item, owner, 1, true);
            else if (!_campaign.AnyContainment(rule.PrisonType)) _containmentStates[rule.PrisonType] = 1;
            else AddAndCheckContainment(item, rule.PrisonType, owner);
        }
    }

    /// <summary>
    /// <c>DebriefingState::reequipCraft</c> (<c>:2291-2375</c>): the craft takes its items from the stores (what is lacking is taken off the craft and listed), then its vehicles, each with its
    /// clips; a vehicle the stores or its ammunition cannot supply is dropped and listed.
    /// </summary>
    internal void ReequipCraft(CampaignState.BaseState owner, int craftIndex)
    {
        var craft = owner.Crafts[craftIndex];
        if (craft.Logistics is not { } state) return;
        var items = new Dictionary<string, int>(state.Items, StringComparer.Ordinal);
        foreach (var pair in ListOrdered(state.Items))
        {
            var handle = _rules.Items.GetRequired(pair.Key);
            var stock = owner.Items.GetValueOrDefault(handle);
            if (stock >= pair.Value) Take(owner, handle, pair.Value);
            else
            {
                var missing = pair.Value - stock;
                Take(owner, handle, stock);
                items[pair.Key] = pair.Value - missing;
                if (items[pair.Key] <= 0) items.Remove(pair.Key);
                _missingItems.Add(new DebriefingMissingItem(pair.Key, missing, _rules.Crafts.GetExternalId(craft.Rule), craft.Id, state.Name));
            }
        }

        var craftType = _rules.Crafts.GetExternalId(craft.Rule);
        var wanted = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var vehicle in state.Vehicles) wanted[vehicle.RuleId] = wanted.GetValueOrDefault(vehicle.RuleId) + 1;
        var vehicles = new List<CraftVehicleSnapshot>();
        foreach (var pair in ListOrdered(wanted))
        {
            var handle = _rules.Items.GetRequired(pair.Key);
            var tank = _rules.Items[handle].Value;
            var stock = owner.Items.GetValueOrDefault(handle);
            var canBeAdded = Math.Min(stock, pair.Value);
            if (stock < pair.Value) _missingItems.Add(new DebriefingMissingItem(pair.Key, pair.Value - stock, craftType, craft.Id, state.Name));
            if (VehicleClipAmmo(tank) is not { } ammo)
            {
                // A vehicle that needs no ammunition.
                for (var count = 0; count < canBeAdded; count++) vehicles.Add(new CraftVehicleSnapshot(pair.Key, VehicleClipSize(tank)));
                Take(owner, handle, canBeAdded);
                continue;
            }
            var perVehicle = VehicleClipsLoaded(tank);
            var clipStock = owner.Items.GetValueOrDefault(ammo);
            if (clipStock < pair.Value * perVehicle)
                _missingItems.Add(new DebriefingMissingItem(_rules.Items.GetExternalId(ammo), pair.Value * perVehicle - clipStock, craftType, craft.Id, state.Name));
            // A vehicle that loads no clips (the reference divides by zero) is limited by nothing but the stock of vehicles; a negative count of clips leaves none.
            if (perVehicle != 0) canBeAdded = Math.Min(canBeAdded, clipStock / perVehicle);
            if (canBeAdded <= 0) continue;
            for (var count = 0; count < canBeAdded; count++)
            {
                vehicles.Add(new CraftVehicleSnapshot(pair.Key, VehicleClipSize(tank)));
                Take(owner, ammo, perVehicle);
            }
            Take(owner, handle, canBeAdded);
        }
        owner.Crafts[craftIndex] = craft with { Logistics = state with { Items = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(items), Vehicles = vehicles } };
    }

    /// <summary>The craft's items by the mod's list order.</summary>
    private IEnumerable<KeyValuePair<string, int>> ListOrdered(IEnumerable<KeyValuePair<string, int>> items) =>
        items.OrderBy(pair => _rules.Items.GetRequiredValue(pair.Key).ListOrder).ThenBy(static pair => pair.Key, StringComparer.Ordinal);

    /// <summary><c>ItemContainer::removeItem</c>: the quantity leaves, and an entry that reaches zero is gone.</summary>
    private static void Take(CampaignState.BaseState owner, RuleHandle<ItemRuleFamily> item, int quantity)
    {
        if (quantity <= 0) return;
        var left = owner.Items.GetValueOrDefault(item) - quantity;
        if (left > 0) owner.Items[item] = left;
        else owner.Items.Remove(item);
    }
}
