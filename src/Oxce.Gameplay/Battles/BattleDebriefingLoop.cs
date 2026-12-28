using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>What a returning soldier's training added to his statistics (<c>DebriefingState::_soldierStats</c>): his name and the growth of each statistic, in <see cref="BattleUnitStats.Keys"/>' order.</summary>
internal sealed record DebriefingStatGrowth(string Name, IReadOnlyDictionary<string, int> Growth);

/// <summary>
/// <c>prepareDebriefing</c>'s units loop (<c>DebriefingState.cpp:1564-1782</c>, Phase 7 branch 7 S5a): every unit of the battle, in the order of the battle's list, is counted by what it
/// did and where it stands. X-COM's dead are scored and, if soldiers, buried; its survivors come back (the experience turned into statistics, the wounds, the items); the missing are
/// lost; captured aliens and saved civilians are recovered.
/// </summary>
internal sealed partial class BattleDebriefing
{
    private readonly List<DebriefingStatGrowth> _soldierStats = [];
    private readonly SortedSet<int> _killedInAction = [];
    private readonly SortedSet<int> _missingInAction = [];
    private readonly SortedSet<int> _promoted = [];

    /// <summary>The soldiers' growth, in the order they came back (<c>_soldierStats</c>).</summary>
    public IReadOnlyList<DebriefingStatGrowth> SoldierStats => _soldierStats;

    /// <summary><c>Mod::isManaFeatureEnabled</c>: the soldier page shows the mana growth instead of the psionic strength growth.</summary>
    public bool ManaEnabled => _rules.Campaign.Combat.ManaEnabled;

    /// <summary>The soldier IDs marked <c>KIA</c> and <c>MIA</c> (<c>BattleUnitStatistics</c>, which the port does not save); S6's diaries read them.</summary>
    public IReadOnlySet<int> KilledInAction => _killedInAction;

    public IReadOnlySet<int> MissingInAction => _missingInAction;

    /// <summary>The soldiers whom a mission promoted above squaddie (<c>_recentlyPromoted</c>, which the promotions window reads and clears).</summary>
    public IReadOnlySet<int> Promoted => _promoted;

    /// <summary>X-COM's units that came back (<c>playersInExitArea2</c>): without any of them after an abort the craft is lost (S5b).</summary>
    public int PlayersInExitArea2 { get; private set; }

    private bool _unitsProcessed;

    /// <summary>
    /// The units loop, on the instance <see cref="PrepareToUnits"/> returns. The base and craft are the ones whose people fought; a debriefing with no base (which no battle the
    /// campaign starts has) recovers nothing.
    /// </summary>
    internal void ProcessUnits()
    {
        // A second pass would double every statistic, kill and promotion.
        if (_unitsProcessed) throw new InvalidOperationException("The debriefing's units loop runs once.");
        _unitsProcessed = true;
        var owner = _campaign.BaseById(Site.BaseId);
        var craft = owner is not null && Site.HasCraft ? _campaign.CraftById(owner, Site.CraftId, Site.CraftType) : null;
        var ignoreLivingCivilians = Deployment?.Debriefing.IgnoreLivingCivilians == true;
        foreach (var unit in _battle.Units.ToArray())
        {
            var geoscape = unit.SoldierId is { } id ? _campaign.BattleSoldier(id) : null;
            var personal = geoscape?.Personal;
            var value = UnitValue(unit, geoscape);
            if (unit.Status == BattleUnitStatus.Dead) DeadUnit(unit, personal, owner, value);
            else if (unit.OriginalFaction == BattleFaction.Player) XcomSurvivor(unit, personal, owner, craft, value);
            else if (unit.OriginalFaction == BattleFaction.Hostile && (!Aborted || _battle.InExitArea(unit, StartPoint)) && !DestroyBase &&
                unit.Faction == BattleFaction.Player && (!unit.IsOut || unit.Status == BattleUnitStatus.IgnoreMe))
                // A mind controlled unit may as well count as unconscious.
                CaptureHostile(unit, owner, craft);
            else if (unit.OriginalFaction == BattleFaction.Hostile && !Aborted && !DestroyBase && PlayersSurvived > 0 && unit.Faction != BattleFaction.Player &&
                (!unit.IsOut || unit.Status == BattleUnitStatus.IgnoreMe) && (unit.IsSurrendering || _battle.ChronoTrigger == BattleState.ForceWinSurrender))
                // A surrendered unit may as well count as unconscious too.
                CaptureHostile(unit, owner, craft);
            else if (unit.OriginalFaction == BattleFaction.Neutral && !ignoreLivingCivilians) Civilian(unit, owner, craft, value);
        }
    }

    /// <summary>The unit's score (<c>BattleUnit::getValue</c>): a soldier's rule value, his missions and a rank bonus; any other unit's rule value.</summary>
    private int UnitValue(BattleUnit unit, BattleSoldier? soldier)
    {
        if (unit.SoldierId is null) return StrategicUnit(unit)?.Value ?? 0;
        if (soldier is null || !_rules.Soldiers.TryGet(soldier.SoldierType, out var handle)) return 0;
        var bonus = soldier.Personal.Rank switch { 2 => 1, 3 => 3, 4 => 6, 5 => 10, _ => 0 };
        return unchecked(_rules.Soldiers[handle].Value.Value + soldier.Personal.Missions + bonus);
    }

    private void DeadUnit(BattleUnit unit, SoldierPersonalState? personal, CampaignState.BaseState? owner, int value)
    {
        var killedByXcom = unit.KilledBy == (int)BattleFaction.Player;
        if (unit.OriginalFaction == BattleFaction.Hostile && killedByXcom) AddStat("STR_ALIENS_KILLED", 1, value);
        else if (unit.OriginalFaction == BattleFaction.Player)
        {
            if (personal is not null)
            {
                AddStat("STR_XCOM_OPERATIVES_KILLED", 1, -value);
                UpdateGeoscapeStats(unit);
                LoseSoldier(unit, owner);
                _killedInAction.Add(unit.SoldierId!.Value);
            }
            else
            {
                // A player unit that is no soldier is a tank.
                AddStat("STR_TANKS_DESTROYED", 1, -value);
                _world.IncreaseVehiclesLost();
            }
        }
        else if (unit.OriginalFaction == BattleFaction.Neutral && !BattleState.IsCosmetic(unit))
            // A civilian who kills himself costs X-COM nothing.
            AddStat(killedByXcom ? "STR_CIVILIANS_KILLED_BY_XCOM_OPERATIVES" : "STR_CIVILIANS_KILLED_BY_ALIENS", 1,
                killedByXcom ? -value - 2 * (value / 3) : -value);
    }

    /// <summary>
    /// <c>Soldier::addMissionCount</c> and <c>addKillCount</c> (<c>BattleUnit::updateGeoscapeStats</c>), then the armor backup of a starting condition goes back to the stores, the
    /// transformed armor is dropped, and <c>killSoldier</c> buries the soldier (in case the battle missed his death) or lists him as missing.
    /// </summary>
    private void LoseSoldier(BattleUnit unit, CampaignState.BaseState? owner)
    {
        var id = unit.SoldierId!.Value;
        if (_campaign.BattleSoldier(id)?.Personal is { ReplacedArmor.Length: > 0 } personal &&
            _rules.Armors.TryGet(personal.ReplacedArmor, out var armor) && _rules.Armors[armor].Value.StoreItem is { } store && owner is not null)
            AddItemsToBaseStores(store, owner, 1, false);
        _campaign.ChangeSoldier(id, state => state with { ReplacedArmor = "", TransformedArmor = "" });
        _campaign.KillSoldierInDebriefing(id);
    }

    /// <summary><c>BattleUnit::updateGeoscapeStats</c>: one more mission and the unit's kills.</summary>
    private void UpdateGeoscapeStats(BattleUnit unit) =>
        _campaign.ChangeSoldier(unit.SoldierId!.Value, state => state with { Missions = unchecked(state.Missions + 1), Kills = unchecked(state.Kills + unit.Kills) });

    private void XcomSurvivor(BattleUnit unit, SoldierPersonalState? personal, CampaignState.BaseState? owner, CampaignState.CraftState? craft, int value)
    {
        // A unit that stands in the exit, or whose battle is not aborted, or who is on the exit of an aborted battle, comes back.
        if (((_battle.InExitArea(unit, StartPoint) || unit.Status == BattleUnitStatus.IgnoreMe) && (_battle.MissionType != "STR_BASE_DEFENSE" || Success)) ||
            !Aborted || _battle.InExitArea(unit, EndPoint))
        {
            if (personal is not null) PostMissionProcedures(unit);
            PlayersInExitArea2++;
            if (owner is null) return;
            RecoverItems(_battle.InventoryOf(unit), owner, craft);
            // (The stat string of the soldier is presentation: Phase 8 works it out from his statistics when it shows it.)
            if (personal is null)
            {
                // A player unit that is no soldier is a tank: it goes back to the stores with the ammunition of its fixed weapons.
                if (_rules.Items.TryGet(unit.UnitType, out var tank)) AddItemsToBaseStores(tank, owner, 1, false);
                UnloadVehicleWeapon(_battle.Inventory.HandItem(unit, right: true), owner);
                UnloadVehicleWeapon(_battle.Inventory.HandItem(unit, right: false), owner);
            }
            return;
        }
        // The battle is aborted and the unit is not on the exit: it is left behind.
        AddStat("STR_XCOM_OPERATIVES_MISSING_IN_ACTION", 1, -value);
        PlayersSurvived--;
        if (personal is null) return;
        UpdateGeoscapeStats(unit);
        LoseSoldier(unit, owner);
        _missingInAction.Add(unit.SoldierId!.Value);
    }

    /// <summary>A tank's fixed weapon gives back its fixed ammunition: whole clips when the weapon holds several (<c>unloadWeapon</c>).</summary>
    private void UnloadVehicleWeapon(BattleItem? weapon, CampaignState.BaseState owner)
    {
        if (weapon is null) return;
        var rule = weapon.Rule;
        if (rule.VehicleArmor is null || VehicleClipAmmo(rule) is not { } ammo) return;
        if (rule.VehicleFixedAmmoSlot < 0 || rule.VehicleFixedAmmoSlot >= BattleItem.AmmoSlotCount ||
            weapon.AmmoSlots[rule.VehicleFixedAmmoSlot] is not { } id || id == weapon.Id || _battle.FindItem(id) is not { } fixedAmmo || fixedAmmo.AmmoQuantity <= 0)
            return;
        var total = fixedAmmo.AmmoQuantity;
        // A weapon that holds several clips counts them; a clip with no size would divide by zero in the reference and counts none here (ADR 0044).
        if (rule.ClipSize != 0) total = fixedAmmo.Rule.ClipSize != 0 ? total / fixedAmmo.Rule.ClipSize : 0;
        AddItemsToBaseStores(ammo, owner, total, false);
    }

    /// <summary>A hostile unit that X-COM controls, or that surrendered, is recovered if its armor's first corpse can be, after it drops what it carries.</summary>
    private void CaptureHostile(BattleUnit unit, CampaignState.BaseState? owner, CampaignState.CraftState? craft)
    {
        if (InventoryTile(unit) is { } tile) _battle.ItemDropInventory(tile, unit, deleteFixedItems: false);
        if (owner is null) return;
        if (unit.Armor is { } armor && armor.Script.CorpseBattle.Count != 0 && armor.Script.CorpseBattle[0] is { } corpse && _rules.Items[corpse].Value.Recoverable)
            RecoverAlien(unit, owner, craft);
    }

    private void Civilian(BattleUnit unit, CampaignState.BaseState? owner, CampaignState.CraftState? craft, int value)
    {
        var counted = !unit.ResummonedFakeCivilian && !BattleState.IsCosmetic(unit);
        // If the mission fails, all civilians die.
        if (Aborted && !Success || PlayersSurvived == 0)
        {
            if (counted) AddStat("STR_CIVILIANS_KILLED_BY_ALIENS", 1, -value);
            return;
        }
        if (counted) AddStat("STR_CIVILIANS_SAVED", 1, value);
        if (owner is not null) RecoverCivilian(unit, owner, craft);
    }

    /// <summary>
    /// The unit's tile, or where <c>prepareDebriefing</c> sets it (<c>setInventoryTile</c>): the place it lies, else the place of the unit that carries its body or of the body's tile. Null
    /// when none of them is on the map.
    /// </summary>
    private BattlePosition? InventoryTile(BattleUnit unit)
    {
        if (unit.Position is { } at) return at;
        // The reference looks for the unit's body in the items only when its position is invalid, which is a carried unit's; one off the map keeps the position it left (no tile there).
        var position = _battle.RestingPosition(unit);
        if (_battle.IsCarried(unit))
            foreach (var item in _battle.Items)
            {
                if (item.CorpseUnitId != unit.Id) continue;
                if (item.OwnerUnitId is { } holder) position = _battle.UnitById(holder) is { } carrier ? carrier.Position ?? carrier.SavedPosition : position;
                else if (item.Tile is { } tile) position = tile;
            }
        return position is { } found && _battle.Contains(found) ? found : null;
    }

    /// <summary>
    /// <c>BattleUnit::postMissionProcedures</c> and <c>improveStat</c>: the wound recovery is drawn first, then the experience becomes statistics up to the soldier's caps (bravery
    /// by a draw against its experience), a rookie with any experience is promoted and the basic statistics grow a little, the wounds and the missing mana and health are set, and a wounded soldier leaves
    /// his training for later. The armor's <c>returnFromMissionUnit</c> script (and the mods' events of that name) runs after the statistics and rank are set and before the wounds and losses are (Phase 7 branch 8 S10).
    /// </summary>
    private void PostMissionProcedures(BattleUnit unit)
    {
        var id = unit.SoldierId!.Value;
        if (_campaign.BattleSoldier(id) is not { } soldier) return;
        UpdateGeoscapeStats(unit);
        var rule = _rules.Soldiers.GetRequiredValue(soldier.SoldierType);
        var settings = _rules.Campaign.Debriefing;
        var stats = new Dictionary<string, short>(soldier.Personal.CurrentStats, StringComparer.Ordinal);
        var old = new Dictionary<string, short>(stats, StringComparer.Ordinal);
        var caps = rule.StatCaps;
        var experience = unit.Experience;
        var manaLossOriginal = unit.Stats.Mana - unit.Mana;
        var healthLossOriginal = unit.Stats.Health - unit.Health;
        var manaLoss = settings.ReplenishManaAfterMission ? 0 : manaLossOriginal;
        var healthLoss = settings.ReplenishHealthAfterMission ? 0 : healthLossOriginal;
        var random = _campaign.Random;

        // RNG::generate(double, double) with the loss halved and a half more, truncated.
        var low = healthLossOriginal * 0.5;
        var recovery = (int)(low + random.NextUnit() * (healthLossOriginal * 1.5 - low));

        short Get(string key) => stats.GetValueOrDefault(key);
        short Cap(string key) => caps.GetValueOrDefault(key);
        void Add(string key, int amount) => stats[key] = unchecked((short)(Get(key) + amount));
        void Improve(string key, short exp)
        {
            if (exp != 0 && Get(key) < Cap(key)) Add(key, ImproveStat(exp));
        }

        if (experience.Bravery != 0 && Get("bravery") < Cap("bravery") && experience.Bravery > random.NextInclusive(0, 10)) Add("bravery", 10);
        Improve("reactions", experience.Reactions);
        Improve("firing", experience.Firing);
        Improve("melee", experience.Melee);
        Improve("throwing", experience.Throwing);
        Improve("psiSkill", experience.PsiSkill);
        Improve("psiStrength", experience.PsiStrength);
        if (settings.ManaTrainingPrimary) Improve("mana", experience.Mana);

        var rank = soldier.Personal.Rank;
        if (HasGainedAnyExperience(unit))
        {
            if (rank == 0 && rule.AllowPromotion && CampaignState.BelowTopRank(rule.RankStrings, rank))
            {
                // Soldier::promoteRank records only a promotion above squaddie, and a rookie becomes a squaddie: nothing is added to _promoted here.
                rank++;
            }
            void Grow(string key, int divisor)
            {
                var room = Cap(key) - Get(key);
                if (room > 0) Add(key, random.NextInclusive(0, room / divisor + 2));
            }
            Grow("tu", 10);
            Grow("health", 10);
            if (settings.ManaTrainingSecondary) Grow("mana", 10);
            Grow("strength", 10);
            Grow("stamina", 15);
        }
        if (unit.Armor?.Battle.InstantWoundRecovery == true) recovery = 0;

        // The soldier already has the grown statistics and rank when the script runs (the reference changes them in place), and it reads and writes him through the campaign.
        var scripted = _battle.Hooks is not DefaultBattleHooks;
        if (scripted)
        {
            _campaign.ChangeSoldier(id, state => state with { CurrentStats = new System.Collections.ObjectModel.ReadOnlyDictionary<string, short>(stats), Rank = rank });
            var values = _battle.Hooks.ReturnFromMissionUnit(_battle, unit, Difference(stats, old), Difference(old, new Dictionary<string, short>(StringComparer.Ordinal)), manaLossOriginal,
                healthLossOriginal, new(recovery, manaLoss, healthLoss));
            (recovery, manaLoss, healthLoss) = (values.Recovery, values.ManaLoss, values.HealthLoss);
            // What the script wrote to the statistics stands (and the growth below is counted after it).
            if (_campaign.BattleSoldier(id) is { } scriptedSoldier) stats = new Dictionary<string, short>(scriptedSoldier.Personal.CurrentStats, StringComparer.Ordinal);
            rank = _campaign.BattleSoldier(id)?.Personal.Rank ?? rank;
        }

        var wounds = Math.Max(recovery, 0);
        _campaign.ChangeSoldier(id, state =>
        {
            var changed = state with
            {
                CurrentStats = new System.Collections.ObjectModel.ReadOnlyDictionary<string, short>(stats),
                Rank = rank,
                Recovery = wounds,
                ManaMissing = Math.Max(manaLoss, 0),
                HealthMissing = Math.Max(healthLoss, 0),
            };
            // A wounded soldier leaves his training, to return to it when healed.
            if (SoldierReadiness.IsWounded(changed, _rules.Campaign.ManaWoundThreshold, _rules.Campaign.HealthWoundThreshold))
                changed = changed with { ReturnToTrainingWhenHealed = changed.Training || changed.ReturnToTrainingWhenHealed, Training = false };
            return changed;
        });
        _soldierStats.Add(new DebriefingStatGrowth(soldier.Personal.Name,
            BattleUnitStats.Keys.ToDictionary(static key => key, key => Get(key) - old.GetValueOrDefault(key), StringComparer.Ordinal)));
    }

    /// <summary>The statistics' growth as a <c>StatAdjustment</c>'s values: <paramref name="now"/> less <paramref name="before"/> for each statistic.</summary>
    private static Dictionary<string, int> Difference(Dictionary<string, short> now, Dictionary<string, short> before) =>
        BattleUnitStats.Keys.ToDictionary(static key => key, key => now.GetValueOrDefault(key) - before.GetValueOrDefault(key), StringComparer.Ordinal);

    /// <summary><c>BattleUnit::improveStat</c>: the growth an experience count earns.</summary>
    private int ImproveStat(int exp) => exp switch
    {
        > 10 => _campaign.Random.NextInclusive(2, 6),
        > 5 => _campaign.Random.NextInclusive(1, 4),
        > 2 => _campaign.Random.NextInclusive(1, 3),
        > 0 => _campaign.Random.NextInclusive(0, 1),
        _ => 0,
    };
}
