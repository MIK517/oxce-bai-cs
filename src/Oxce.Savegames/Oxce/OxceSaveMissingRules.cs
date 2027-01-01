using System.Collections.ObjectModel;
using Oxce.Core.Diagnostics;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Savegames.Oxce;

/// <summary>
/// What the save names and the active mods no longer have, or have differently: the reference's load functions log it ("Failed to load ..."),
/// leave it out or make it fit the rule, and go on with the rest. Reference: <c>SavedGame::load</c>, <c>Base::load</c>, <c>Craft::load</c>, <c>ItemContainer::load</c>,
/// <c>Transfer::load</c> and <c>Soldier::load</c>.
/// </summary>
public static partial class OxceSaveAdapter
{
    /// <summary>A part of the save that the active mods do not have or do not allow there, or an equipment layout entry that cannot be read; the campaign goes on without it.</summary>
    public const string MissingRuleCode = "OXCE-SAVE-RULE";

    private sealed class MissingRules(RuntimeRuleCatalog rules)
    {
        private const string Mana = "mana";

        private readonly List<string> _messages = [];

        public CampaignSnapshot LeaveOut(CampaignSnapshot snapshot, IStatefulRandomSource random)
        {
            ReportWorld(snapshot.World);
            snapshot = snapshot with
            {
                Countries = Known(snapshot.Countries, static country => country.RuleId, rules.Countries, "country"),
                Regions = Known(snapshot.Regions, static region => region.RuleId, rules.Regions, "region"),
                Bases = ReadOnly(snapshot.Bases.Select(Base)),
                DeadSoldiers = ReadOnly(Known(snapshot.DeadSoldiers, static dead => dead.Soldier.RuleId, rules.Soldiers, "dead soldier")
                    .Select(dead => dead with { Soldier = Soldier(dead.Soldier) })),
                CompletedResearch = Known(snapshot.CompletedResearch, static id => id, rules.Research, "research"),
                World = snapshot.World with
                {
                    AlienBases = ReadOnly(snapshot.World.AlienBases.Select(alienBase =>
                        alienBase.PactCountryId.Length == 0 || rules.Countries.TryGet(alienBase.PactCountryId, out _)
                            ? alienBase : alienBase with { PactCountryId = "" })),
                },
            };
            return WithMana(snapshot, random);
        }

        // Soldier::load: a soldier without mana whose type has some now gets it at random, from the save's random source.
        private CampaignSnapshot WithMana(CampaignSnapshot snapshot, IStatefulRandomSource random)
        {
            var before = random.State;
            try
            {
                random.Restore(snapshot.RandomState);
                return snapshot with
                {
                    Bases = ReadOnly(snapshot.Bases.Select(owner => owner with
                    {
                        Soldiers = ReadOnly(owner.Soldiers.Select(Roll)),
                        Transfers = ReadOnly(owner.Transfers.Select(transfer =>
                            transfer.Soldier is { } soldier ? transfer with { Soldier = Roll(soldier) } : transfer)),
                    })),
                    DeadSoldiers = ReadOnly(snapshot.DeadSoldiers.Select(dead => dead with { Soldier = Roll(dead.Soldier) })),
                    RandomState = random.State,
                };
            }
            finally
            {
                random.Restore(before);
            }

            SoldierSnapshot Roll(SoldierSnapshot soldier)
            {
                var rule = rules.Soldiers.GetRequiredValue(soldier.RuleId);
                if (soldier.Personal is not { } personal || personal.CurrentStats.GetValueOrDefault(Mana) != 0 ||
                    rule.MaximumStats.GetValueOrDefault(Mana) <= 0) return soldier;
                var mana = checked((short)random.NextInclusive(rule.MinimumStats.GetValueOrDefault(Mana), rule.MaximumStats.GetValueOrDefault(Mana)));
                return soldier with { Personal = personal with { InitialStats = With(personal.InitialStats), CurrentStats = With(personal.CurrentStats) } };

                ReadOnlyDictionary<string, short> With(IReadOnlyDictionary<string, short> stats) =>
                    new(new Dictionary<string, short>(stats, StringComparer.Ordinal) { [Mana] = mana });
            }
        }

        /// <summary>The messages as warnings, for a load that succeeded.</summary>
        public void ReportTo(IDiagnosticSink? diagnostics)
        {
            foreach (var message in _messages) diagnostics?.Report(new DiagnosticEvent(MissingRuleCode, DiagnosticSeverity.Warning, message));
        }

        public bool Has<TFamily, TRule>(RuntimeRuleFamily<TFamily, TRule> family, string id, string kind)
            where TRule : notnull
        {
            if (family.TryGet(id, out _)) return true;
            Report(kind, id);
            return false;
        }

        public void Report(string kind, string id) => _messages.Add($"Failed to load {kind} {id}: the active mods do not have it.");

        /// <summary>A part that the reference's load function gives up alone, with its error in the log ("Error loading Layout").</summary>
        public void ReportDamaged(string kind, string reason) => _messages.Add($"Failed to load {kind}: {reason}");

        private ReadOnlyCollection<T> Known<T, TFamily, TRule>(IEnumerable<T> entries, Func<T, string> id, RuntimeRuleFamily<TFamily, TRule> family, string kind)
            where TRule : notnull => ReadOnly(entries.Where(entry => Has(family, id(entry), kind)));

        private static ReadOnlyCollection<T> ReadOnly<T>(IEnumerable<T> entries) => Array.AsReadOnly(entries.ToArray());

        // The campaign's world drops these itself, under the same conditions.
        private void ReportWorld(WorldSnapshot world)
        {
            foreach (var alienBase in world.AlienBases) Has(rules.AlienDeployments, alienBase.DeploymentId, "deployment for alien base");
            foreach (var mission in world.Missions)
            {
                if (!Has(rules.AlienMissions, mission.RuleId, "mission")) continue;
                // AlienMission::load: the mission stays, interrupted, with the first region or race.
                if (!rules.Regions.TryGet(mission.RegionId, out _)) Report($"region of mission {mission.RuleId} ({mission.Id}), which is interrupted,", mission.RegionId);
                if (!rules.AlienRaces.TryGet(mission.Race, out _)) Report($"race of mission {mission.RuleId} ({mission.Id}), which is interrupted,", mission.Race);
            }
            foreach (var missions in world.Strategy.RegionMissions) Has(rules.Regions, missions.Key, "missions of the alien strategy for region");
            foreach (var ufo in world.Ufos) Has(rules.Ufos, ufo.RuleId, "UFO");
            foreach (var scheduled in world.Events) Has(rules.Events, scheduled.RuleId, "geoscape event");
            foreach (var site in world.MissionSites)
                if (!rules.AlienMissions.TryGet(site.MissionRuleId, out _) || !rules.AlienDeployments.TryGet(site.DeploymentId, out _))
                    Report("mission", $"{site.MissionRuleId} deployment {site.DeploymentId}");
        }

        private BaseSnapshot Base(BaseSnapshot owner)
        {
            var facilities = Known(owner.Facilities, static facility => facility.RuleId, rules.Facilities, "facility");
            ReportOverlaps(owner, facilities);
            var crafts = owner.Crafts.Select(static craft => (craft.RuleId, craft.Id)).ToHashSet();
            var travelling = owner.Transfers.Where(static transfer => !transfer.Delivered && transfer.Craft is not null)
                .Select(static transfer => (transfer.RuleId, transfer.Craft!.Id, transfer.Hours)).ToHashSet();
            return owner with
            {
                Facilities = facilities,
                Crafts = ReadOnly(Known(owner.Crafts, static craft => craft.RuleId, rules.Crafts, "craft").Select(Craft)),
                Soldiers = ReadOnly(Known(owner.Soldiers, static soldier => soldier.RuleId, rules.Soldiers, "soldier")
                    .Select(soldier => Soldier(soldier, (type, id) => crafts.Contains((type, id))))),
                Items = Items(owner.Items),
                Transfers = ReadOnly(owner.Transfers.Where(IsKnown).Select(transfer => transfer with
                {
                    Soldier = transfer.Soldier is { } soldier
                        ? Soldier(soldier, (type, id) => transfer.Delivered || travelling.Contains((type, id, transfer.Hours))) : null,
                    Craft = transfer.Craft is { } craft ? Craft(craft) : null,
                })),
            };
        }

        // Base::isOverlappingOrOverflowing: "don't crash, just report in the log file".
        private void ReportOverlaps(BaseSnapshot owner, IReadOnlyList<FacilitySnapshot> facilities)
        {
            var occupied = new HashSet<(int X, int Y)>();
            foreach (var facility in facilities)
            {
                var rule = rules.Facilities.GetRequiredValue(facility.RuleId);
                var overlaps = false;
                // Outside the grid the campaign refuses the base.
                for (var x = Math.Max(0, facility.X); x < facility.X + rule.SizeX && x < CampaignState.BaseGridSize; x++)
                    for (var y = Math.Max(0, facility.Y); y < facility.Y + rule.SizeY && y < CampaignState.BaseGridSize; y++)
                        overlaps |= !occupied.Add((x, y));
                if (overlaps) _messages.Add($"Facility {facility.RuleId} at [{facility.X}, {facility.Y}] of base {owner.Name} overlaps another one.");
            }
        }

        // A transfer of a person has no rule.
        private bool IsKnown(TransferSnapshot transfer) => transfer.Kind switch
        {
            CampaignTransferKind.Soldier => Has(rules.Soldiers, transfer.RuleId, "soldier"),
            CampaignTransferKind.Craft => Has(rules.Crafts, transfer.RuleId, "craft"),
            CampaignTransferKind.Item => Has(rules.Items, transfer.RuleId, "item"),
            _ => true,
        };

        // An entry of 0 is as good as none.
        private ReadOnlyDictionary<string, int> Items(IReadOnlyDictionary<string, int> items) =>
            new ReadOnlyDictionary<string, int>(items.Where(item => item.Value != 0 && Has(rules.Items, item.Key, "item")).ToDictionary(StringComparer.Ordinal));

        private CraftSnapshot Craft(CraftSnapshot craft)
        {
            // The campaign gives the craft its rule's slots; what is past them is not read (Craft::load).
            var slots = rules.Crafts.GetRequiredValue(craft.RuleId).WeaponSlots;
            return craft with
            {
                Logistics = craft.Logistics with
                {
                    // The slot stays, empty.
                    Weapons = ReadOnly(craft.Logistics.Weapons.Select((weapon, slot) =>
                        weapon is not null && slot < slots && Has(rules.CraftWeapons, weapon.RuleId, "craft weapon") ? weapon : null)),
                    Items = new ReadOnlyDictionary<string, int>(Items(craft.Logistics.Items)
                        .Where(item => IsCraftItem(craft, item.Key, item.Value)).ToDictionary(StringComparer.Ordinal)),
                    Vehicles = ReadOnly(craft.Logistics.Vehicles.Where(IsVehicle)),
                },
            };
        }

        // RuleItem::canBeEquippedToCraftInventory.
        private bool IsCraftItem(CraftSnapshot craft, string id, int quantity)
        {
            if (!rules.Items.GetRequiredValue(id).Battle.IgnoreInCraftEquip) return true;
            _messages.Add($"Item {id} cannot be equipped in the craft inventory ({craft.RuleId}, {craft.Id}): {quantity} left out.");
            return false;
        }

        // An item that only the mod made a vehicle has no vehicle unit now (RuleItem::getVehicleUnit).
        private bool IsVehicle(CraftVehicleSnapshot vehicle)
        {
            if (!Has(rules.Items, vehicle.RuleId, "vehicles item")) return false;
            if (rules.Items.GetRequiredValue(vehicle.RuleId).VehicleArmor is not null) return true;
            Report("vehicle", vehicle.RuleId);
            return false;
        }

        // Soldier::load: the first soldier type's armor for one that is gone or not saved (silently then), none for the other three; Base::load: no craft when it is not in the base.
        // A crew in transit keeps the craft that travels with it, where Transfer::load forgets it.
        private SoldierSnapshot Soldier(SoldierSnapshot soldier, Func<string, int, bool>? hasCraft = null) => soldier.Personal is not { } personal ? soldier : soldier with
        {
            Personal = personal with
            {
                Armor = personal.Armor.Length != 0 && Has(rules.Armors, personal.Armor, "armor")
                    ? personal.Armor : rules.Armors.GetExternalId(rules.Soldiers.Rules[0].Value.Armor),
                ReplacedArmor = KnownArmor(personal.ReplacedArmor),
                TransformedArmor = KnownArmor(personal.TransformedArmor),
                PersonalEquipmentArmor = KnownArmor(personal.PersonalEquipmentArmor),
                CraftType = KeepsCraft(personal, hasCraft) ? personal.CraftType : "",
                CraftId = KeepsCraft(personal, hasCraft) ? personal.CraftId : 0,
            },
        };

        private bool KeepsCraft(SoldierPersonalState personal, Func<string, int, bool>? hasCraft) =>
            rules.Crafts.TryGet(personal.CraftType, out _) && hasCraft?.Invoke(personal.CraftType, personal.CraftId) != false;

        private string KnownArmor(string armor) => rules.Armors.TryGet(armor, out _) ? armor : "";
    }
}
