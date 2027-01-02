using System.Collections.ObjectModel;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

public sealed partial class CampaignState
{
    private ReadOnlyDictionary<string, int> SaleInventory(BaseState state)
    {
        var items = new Dictionary<string, int>(StringComparer.Ordinal);
        // SellState adds the numbers below 0 of the stores and of the arrivals too.
        foreach (var pair in state.Items)
            Add(_content.RuntimeRules.Items.GetExternalId(pair.Key), pair.Value);
        foreach (var craft in state.Crafts)
            AddCraft(craft.Logistics);
        foreach (var transfer in state.Transfers.Where(t => !t.Delivered))
            if (transfer.Kind == CampaignTransferKind.Item) Add(transfer.RuleId, transfer.Quantity);
            else if (transfer.Craft is { } craft) AddCraft(craft.Logistics);
        return new ReadOnlyDictionary<string, int>(items);

        void AddCraft(CraftLogisticsState logistics)
        {
            foreach (var pair in CraftLogistics.UnloadedItems(logistics, _content.RuntimeRules)) Add(pair.Key, pair.Value);
        }

        void Add(string id, int count) => items[id] = checked(items.GetValueOrDefault(id) + count);
    }

    private CampaignCommandResult CompleteSale(BaseState origin, LogisticsQuote quote, LogisticsSelection[] selections,
        long subtotal, AccountingState accounting)
    {
        var planned = new BaseState(origin.Id, origin.Name, origin.Longitude, origin.Latitude, origin.Facilities,
            origin.Crafts, origin.Soldiers, new(origin.Items), origin.Scientists, origin.Engineers);
        planned.Transfers.AddRange(origin.Transfers);
        try
        {
            foreach (var selection in selections)
            {
                var row = quote.Rows[selection.RowId];
                if (row.Kind == CampaignTransferKind.Item)
                {
                    RemoveSaleItems(planned, row.RuleId, selection.Quantity);
                    continue;
                }
                if (row.Kind == CampaignTransferKind.Soldier)
                {
                    var personal = planned.Soldiers.Single(s => s.Id == row.EntityId).Personal!;
                    var armor = _content.RuntimeRules.Armors.GetRequiredValue(personal.Armor);
                    if (armor.StoreItem is { } item) ChangeStock(planned.Items, item, 1);
                }
                if (row.Kind == CampaignTransferKind.Craft)
                {
                    foreach (var pair in CraftLogistics.UnloadedItems(FindCraft(planned, row).Logistics, _content.RuntimeRules)) Store(planned, pair.Key, pair.Value);
                    for (var i = 0; i < planned.Soldiers.Count; i++)
                        if (planned.Soldiers[i].Personal is { } p && p.CraftType == row.RuleId && p.CraftId == row.EntityId)
                            planned.Soldiers[i] = planned.Soldiers[i] with { Personal = p with { CraftType = "", CraftId = 0 } };
                }
                RemoveStock(planned, row, selection.Quantity);
            }
        }
        catch (OverflowException) { return Blocked("Sale refunds exceed the item quantity range."); }
        // A craft whose clips cannot be counted. Only the copy has changed.
        catch (InvalidDataException error) { return Blocked(error.Message); }
        if (Options.StorageLimitsEnforced && StrategicLogisticsMath.StoresOverfull(AvailableStores(planned), UsedStores(planned)))
            return Blocked("Sell or transfer enough items to bring stores within capacity.");
        origin.Items.Clear();
        foreach (var pair in planned.Items) origin.Items.Add(pair.Key, pair.Value);
        origin.Crafts.Clear(); origin.Crafts.AddRange(planned.Crafts);
        _handlers.Operation<World.ICampaignCraftRemoval>().CloseInterceptionsOfRemovedCrafts();
        origin.Soldiers.Clear(); origin.Soldiers.AddRange(planned.Soldiers);
        origin.Transfers.Clear(); origin.Transfers.AddRange(planned.Transfers);
        origin.Scientists = planned.Scientists; origin.Engineers = planned.Engineers;
        PublishAccounting(accounting);
        _quotes.Remove(_actor);
        return new([new LogisticsOrderCompleted(origin.Id, LogisticsOperation.Sell, subtotal)]);
    }

    private void RemoveSaleItems(BaseState state, string id, int count)
    {
        var handle = _content.RuntimeRules.Items.GetRequired(id);
        var stored = state.Items.GetValueOrDefault(handle);
        // SellState's cleanUpContainer: what the stores lack comes out of the crafts and the arrivals, and what an event left below 0 with it.
        TakeFromStores(state, handle, count);
        count = stored >= count ? 0 : checked(count - stored);
        for (var i = 0; i < state.Crafts.Count && count > 0; i++)
            state.Crafts[i] = state.Crafts[i] with
            {
                Logistics = RemoveFromCraft(state.Crafts[i].Logistics, _content.RuntimeRules.Crafts[state.Crafts[i].Rule].Value)
            };
        for (var i = 0; i < state.Transfers.Count && count > 0;)
        {
            var transfer = state.Transfers[i];
            if (transfer.Delivered) { i++; continue; }
            if (transfer.Kind == CampaignTransferKind.Item && transfer.RuleId == id)
            {
                var removed = Math.Min(count, transfer.Quantity);
                count -= removed;
                if (removed == transfer.Quantity) { state.Transfers.RemoveAt(i); continue; }
                state.Transfers[i] = transfer with { Quantity = transfer.Quantity - removed };
            }
            else if (transfer.Craft is { } craft)
                state.Transfers[i] = transfer with
                {
                    Craft = craft with { Logistics = RemoveFromCraft(craft.Logistics, _content.RuntimeRules.Crafts.GetRequiredValue(craft.RuleId)) }
                };
            i++;
        }
        if (count != 0) throw new InvalidDataException("Sale quantity exceeds available inventory.");

        CraftLogisticsState RemoveFromCraft(CraftLogisticsState craft, RuntimeCraftRule rule)
        {
            var items = new Dictionary<string, int>(craft.Items, StringComparer.Ordinal);
            var stored = items.GetValueOrDefault(id);
            var removed = Math.Min(stored, count);
            count -= removed;
            if (stored == removed) items.Remove(id); else items[id] = stored - removed;
            var weapons = craft.Weapons.ToArray();
            for (var slot = 0; slot < weapons.Length && count > 0; slot++)
            {
                if (weapons[slot] is not { } weapon) continue;
                var sold = _content.RuntimeRules.CraftWeapons.GetRequiredValue(weapon.RuleId);
                var launcher = Take(sold.Launcher, 1);
                var clips = Take(sold.Clip, CraftLogistics.WeaponClipCount(weapon, _content.RuntimeRules));
                if (!launcher.Changed && !clips.Changed) continue;
                Store(state, sold.Launcher, launcher.Remaining);
                Store(state, sold.Clip, clips.Remaining);
                weapons[slot] = null;
            }
            var vehicles = new List<CraftVehicleSnapshot>();
            foreach (var vehicle in craft.Vehicles)
            {
                var ammunition = CraftLogistics.VehicleAmmunition(vehicle, _content.RuntimeRules);
                var launcher = Take(vehicle.RuleId, 1);
                var clips = Take(ammunition.Id, ammunition.Count);
                if (!launcher.Changed && !clips.Changed) { vehicles.Add(vehicle); continue; }
                Store(state, vehicle.RuleId, launcher.Remaining);
                Store(state, ammunition.Id, clips.Remaining);
            }
            // SellState's cleanUpCraft asks for no capacity and calls neither addCraftStats nor checkup: the crew, the fuel, the damage and the status stay.
            var left = craft with
            {
                Items = new ReadOnlyDictionary<string, int>(items),
                Weapons = Array.AsReadOnly(weapons),
                Vehicles = vehicles.AsReadOnly(),
            };
            // There the hull of the sold weapon stays until the next load. Here it goes at once, and never takes the craft with it (ADR 0045).
            return CraftLogistics.IsDestroyed(left, rule, _content.RuntimeRules) && !CraftLogistics.IsDestroyed(craft, rule, _content.RuntimeRules)
                ? left with { Damage = (int)Math.Max(0, CraftLogistics.EffectiveDamageMaximum(left, rule, _content.RuntimeRules) - 1) }
                : left;
        }

        (bool Changed, int Remaining) Take(string type, int quantity)
        {
            if (type != id) return (false, quantity);
            var removed = Math.Min(count, quantity);
            count -= removed;
            return (removed != 0, quantity - removed);
        }
    }

    private void Store(BaseState state, string id, int count)
    {
        if (id.Length == 0 || count <= 0) return;
        var handle = _content.RuntimeRules.Items.GetRequired(id);
        ChangeStock(state.Items, handle, count);
    }
}
