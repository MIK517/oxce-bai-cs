using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// <c>prepareDebriefing</c> after the units loop (<c>DebriefingState.cpp:1783-2283</c>, Phase 7 branch 7 S5b): the lost craft and the lost base's crafts, the VIPs, the sweep over the tiles
/// (the mission's title, the recovery of the map's special tiles and floor items), the recovery dividers, the clips and medikits made of the recovered rounds, the craft's re-equipment, a
/// defended base's retaliation and loss, the armor backups, the deployment's research, bounty, counters and event, and the UFO that waited on the mission site.
/// </summary>
internal sealed partial class BattleDebriefing
{
    private const int AlienAlloys = 10;

    /// <summary>
    /// <c>_showSellButton</c> (<c>hideSellTransferButtons</c> unless a craft came home or a base defense kept its base): the loot page's sell and transfer buttons show. False for a battle whose
    /// base is gone.
    /// </summary>
    public bool SellShown => _campaign.BaseById(Site.BaseId) is { } owner && SellShownFor(owner);

    private bool SellShownFor(CampaignState.BaseState owner) => CraftIndex(owner) >= 0 || Site.Target == WorldTargetReference.BaseType && !DestroyBase;
    private bool _afterUnitsProcessed;

    /// <summary>
    /// The recovered-items page of <c>DebriefingState::init</c> (<c>DebriefingState.cpp:429-476</c>), in the items' list order: what the base's stores hold beyond what the battle found there,
    /// for a base whose sell button shows (a craft that came home, or a base defense that was not lost). Vehicles and the ammunition they hold are skipped, as the reference does (it adds the ammunition
    /// to the original count only when the vehicle comes up, so an ammunition listed before its vehicle still shows); live aliens show only with <c>canSellLiveAliens</c>.
    /// </summary>
    public IReadOnlyList<ReportRecoveredItem> RecoveredStorageItems()
    {
        if (!_afterUnitsProcessed || _campaign.BaseById(Site.BaseId) is not { } owner) return [];
        if (!SellShownFor(owner)) return [];
        var original = _battle.BaseStorageItems.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal);
        List<ReportRecoveredItem> recovered = [];
        foreach (var item in _rules.Items.Rules.OrderBy(static rule => rule.Value.ListOrder).ThenBy(static rule => rule.Id, StringComparer.Ordinal))
        {
            var quantity = owner.Items.GetValueOrDefault(_rules.Items.GetRequired(item.Id));
            if (quantity <= 0 || !_campaign.Options.CanSellLiveAliens && item.Value.IsAlien) continue;
            if (item.Value.VehicleArmor is not null)
            {
                if (CraftLogistics.VehicleClip(item.Value) is { } ammo) original[_rules.Items.GetExternalId(ammo)] = original.GetValueOrDefault(_rules.Items.GetExternalId(ammo)) + 1000000;
                continue;
            }
            quantity -= original.GetValueOrDefault(item.Id);
            var ammunition = item.Value.BattleType == RuntimeBattleItem.AmmoBattleType || item.Value.BattleType == RuntimeBattleItem.NoneBattleType && item.Value.ClipSize > 0;
            if (quantity > 0) recovered.Add(new ReportRecoveredItem(item.Id, quantity, ammunition));
        }
        return recovered;
    }

    /// <summary>The craft whose people fought was erased (<c>lostCraft</c>).</summary>
    public bool LostCraft { get; private set; }

    /// <summary>The VIPs saved reach the deployment's percentage (<c>savedEnoughVIPs</c>); true when the battle has no VIPs to save.</summary>
    public bool SavedEnoughVips { get; private set; } = true;

    /// <summary>The title of the debriefing (the string the window shows), by the target and the outcome.</summary>
    public string Title { get; private set; } = "";

    /// <summary>The geoscape event that a won or lost mission generates (<c>_eventToSpawn</c>), "" for none; S7's <c>btnOkClick</c> spawns it.</summary>
    public string EventToSpawn { get; private set; } = "";

    /// <summary>A defended base that was lost was removed from the campaign (<c>_base</c> is null after it).</summary>
    public bool BaseLost { get; private set; }

    /// <summary>
    /// The rest of <c>prepareDebriefing</c>, after <see cref="ProcessUnits"/>. A debriefing with no base (which no battle the campaign starts has) recovers nothing and changes no base.
    /// </summary>
    internal void ProcessAfterUnits()
    {
        if (!_unitsProcessed) throw new InvalidOperationException("The debriefing's units loop has not run.");
        if (_afterUnitsProcessed) throw new InvalidOperationException("The debriefing's last part runs once.");
        _afterUnitsProcessed = true;
        var owner = _campaign.BaseById(Site.BaseId);
        var craftIndex = CraftIndex(owner);
        var baseDefense = Site.Target == WorldTargetReference.BaseType;
        LoseTheCraft(owner, ref craftIndex);
        if ((Aborted || PlayersSurvived == 0) && baseDefense)
        {
            if (owner is not null)
                foreach (var craft in owner.Crafts) AddStat("STR_XCOM_CRAFT_LOST", 1, -_rules.Crafts[craft.Rule].Value.Score);
            PlayersSurvived = 0;
            Success = false;
        }
        CountVips();
        SweepTiles(owner, craftIndex, baseDefense);
        ConvertRecoveredStats(owner);
        ConvertRounds(owner);
        ConvertMedikits(owner);

        // Reequip the craft after a mission that is not a base defense (it is gone when lost).
        if (owner is not null && CraftIndex(owner) is >= 0 and var reequip) ReequipCraft(owner, reequip);
        if (owner is not null && baseDefense) FinishDefendedBase(owner);
        if (!DestroyBase && owner is not null && !BaseLost) CampaignState.RestoreBackupArmors(owner);
        Mission.Success = Success;
        ApplyDeploymentOutcome(owner);
        if (IgnoredUfo is { } ignored) _world.FinishIgnoredUfo(ignored, destroy: Success && !Aborted && PlayersSurvived > 0);
    }

    private int CraftIndex(CampaignState.BaseState? owner) =>
        owner is not null && Site.HasCraft ? owner.Crafts.FindIndex(craft => craft.Id == Site.CraftId && _rules.Crafts.GetExternalId(craft.Rule) == Site.CraftType) : -1;

    /// <summary>The craft is lost when nobody came back from an aborted mission or nobody survived, unless it was never on the ground or the deployment lets it stay.</summary>
    private void LoseTheCraft(CampaignState.BaseState? owner, ref int craftIndex)
    {
        if (owner is null || craftIndex < 0 || !(PlayersInExitArea2 == 0 && Aborted || PlayersSurvived == 0)) return;
        var rule = _rules.Crafts[owner.Crafts[craftIndex].Rule].Value;
        if (!rule.KeepCraftAfterFailedMission && Deployment?.Debriefing.KeepCraftAfterFailedMission != true)
        {
            AddStat("STR_XCOM_CRAFT_LOST", 1, -rule.Score);
            _world.LoseCraft(Site.BaseId, Site.CraftType, Site.CraftId);
            craftIndex = -1;
            LostCraft = true;
        }
        PlayersSurvived = 0;
        Success = false;
    }

    /// <summary>The VIPs of the battle: the waiting ones settled by the outcome, the neutral ones counted without a score, and too few saved fails the mission.</summary>
    private void CountVips()
    {
        if (_battle.VipSurvivalPercentage <= 0) return;
        _battle.CorrectVipStats(Success, Aborted && PlayersSurvived > 0);
        var subtotal = _battle.VipsSaved + _battle.VipsLost;
        foreach (var unit in _battle.Units)
        {
            if (!unit.IsVip || unit.OriginalFaction != BattleFaction.Neutral || unit.ResummonedFakeCivilian) continue;
            if (unit.Status != BattleUnitStatus.Dead && Success) _battle.AddSavedVip(0);
            else _battle.AddLostVip(0);
        }
        var total = _battle.VipsSaved + _battle.VipsLost;
        if (total > 0)
        {
            if (_battle.VipsSaved * 100 / total < _battle.VipSurvivalPercentage) (SavedEnoughVips, Success) = (false, false);
        }
        else (SavedEnoughVips, Success) = (false, false);
        if (subtotal > 0 || total > 0 && !SavedEnoughVips)
        {
            AddStat("STR_VIPS_LOST", _battle.VipsLost, _battle.VipsLostScore);
            AddStat("STR_VIPS_SAVED", _battle.VipsSaved, _battle.VipsSavedScore);
        }
    }

    /// <summary>The title and the recovery from the map: a won or surviving mission recovers the special tiles and the floor items, an aborted one only the craft's floor.</summary>
    private void SweepTiles(CampaignState.BaseState? owner, int craftIndex, bool baseDefense)
    {
        var craft = craftIndex >= 0 && owner is not null ? owner.Crafts[craftIndex] : null;
        var map = _battle.Map;
        var floor = _battle.Items.Where(static item => item.Tile is not null && item.Slot == BattleState.GroundSlot).GroupBy(item => map.TileIndex(item.Tile!.Value))
            .ToDictionary(static group => group.Key, static group => group.OrderBy(static item => item.ArrivalOrder).ToArray());
        void RecoverFloor(int tile) { if (owner is not null && floor.TryGetValue(tile, out var items)) RecoverItems(items, owner, craft); }
        void RecoverCraftFloor() { for (var tile = 0; tile < map.TileCount; tile++) if (map.FloorSpecialType(tile) == StartPoint) RecoverFloor(tile); }
        var info = Deployment?.Debriefing;
        if ((!Aborted || Success) && PlayersSurvived > 0)
        {
            Title = Site.Target switch
            {
                WorldTargetReference.BaseType => "STR_BASE_IS_SAVED",
                WorldTargetReference.UfoType => "STR_UFO_IS_RECOVERED",
                "STR_ALIEN_BASE" => "STR_ALIEN_BASE_DESTROYED",
                _ => "STR_ALIENS_DEFEATED",
            };
            if (Title == "STR_ALIENS_DEFEATED")
            {
                if (!Aborted && !SavedEnoughVips)
                {
                    if (ObjectiveFailedText.Length != 0) AddStat(ObjectiveFailedText, 1, ObjectiveFailedScore);
                }
                else if (ObjectiveCompleteText.Length != 0) AddStat(ObjectiveCompleteText, ObjectiveVictoryCount(), ObjectiveCompleteScore);
            }
            if (!Aborted && !SavedEnoughVips) Title = MissionFailedText.Length != 0 ? MissionFailedText : "STR_TERROR_CONTINUES";
            else if (MissionCompleteText.Length != 0) Title = MissionCompleteText;
            if (owner is null) return;
            if (!Aborted)
            {
                // A two-stage mission that was not aborted has time to clean up the earlier stages too.
                RecoverItems(_battle.ConditionalRecoveredItems, owner, craft);
                var nonRecoverType = Deployment is { Battle.ObjectiveType: > 0 } && info?.AllowObjectiveRecovery != true ? Deployment.Battle.ObjectiveType : 0;
                for (var tile = 0; tile < map.TileCount; tile++)
                {
                    for (var part = BattleTilePart.Floor; part <= BattleTilePart.ObjectPart; part++)
                        if (map.MapData(tile, part) is { } data && data.SpecialType != nonRecoverType && _recoveryStats.TryGetValue(data.SpecialType, out var recovery))
                            AddStat(recovery.Name, 1, recovery.Value);
                    RecoverFloor(tile);
                }
            }
            else RecoverCraftFloor();
            return;
        }
        if (LostCraft) Title = "STR_CRAFT_IS_LOST";
        else if (baseDefense)
        {
            Title = "STR_BASE_IS_LOST";
            DestroyBase = true;
        }
        else if (Site.Target == WorldTargetReference.UfoType) Title = "STR_UFO_IS_NOT_RECOVERED";
        else if (Site.Target == "STR_ALIEN_BASE") Title = "STR_ALIEN_BASE_STILL_INTACT";
        else
        {
            Title = "STR_TERROR_CONTINUES";
            if (ObjectiveFailedText.Length != 0) AddStat(ObjectiveFailedText, 1, ObjectiveFailedScore);
        }
        if (MissionFailedText.Length != 0) Title = MissionFailedText;
        if (PlayersSurvived > 0 && !DestroyBase) RecoverCraftFloor();
    }

    /// <summary>What the objective line counts: the soldiers on the entry and exit areas the escape type allows, the one objective without an escape type, or one for a VIP mission.</summary>
    private int ObjectiveVictoryCount()
    {
        var count = 0;
        if (Deployment is { Battle.EscapeType: not EscapeNone } escape)
        {
            if (escape.Battle.EscapeType != EscapeExit) count += PlayersInEntryArea;
            if (escape.Battle.EscapeType != EscapeEntry) count += PlayersInExitArea;
        }
        else count = 1;
        return _battle.VipSurvivalPercentage > 0 ? 1 : count;
    }

    /// <summary>
    /// The recovered goods: each row's quantity and score are divided (alien alloys by 10, or 150 at an alien base; an item's own dividers by the deployment, the target or "other") or
    /// multiplied (a divider below -1), and the recovered tiles become items in the stores. Nothing is recovered when nobody survived; the craft's items of an earlier stage come last.
    /// </summary>
    private void ConvertRecoveredStats(CampaignState.BaseState? owner)
    {
        if (PlayersSurvived <= 0) return;
        var alloys = _recoveryStats.TryGetValue(AlienAlloys, out var alloysRow) ? alloysRow.Name : null;
        foreach (var stat in _stats)
        {
            var divider = alloys is not null && stat.Item == alloys ? Site.Target == WorldTargetReference.UfoType ? 10 : 150 : 1;
            if (_rules.Items.TryGet(stat.Item, out var handle) && _rules.Items[handle].Value.Recovery.RecoveryDividers is { Count: > 0 } dividers)
            {
                if (Deployment is not null && dividers.TryGetValue(DeploymentId, out var byDeployment)) divider = byDeployment;
                else if (dividers.TryGetValue(Site.Target, out var byTarget)) divider = byTarget;
                else if (dividers.TryGetValue("STR_OTHER", out var other)) divider = other;
            }
            if (divider > 1) (stat.Quantity, stat.Score) = (stat.Quantity / divider, stat.Score / divider);
            else if (divider < -1) (stat.Quantity, stat.Score) = (unchecked(stat.Quantity * -divider), unchecked(stat.Score * -divider));
            if (stat.Recovery && stat.Quantity > 0 && owner is not null) AddItemsToBaseStores(_rules.Items.GetRequired(stat.Item), owner, stat.Quantity, false);
        }
        if (owner is not null) RecoverItems(_battle.GuaranteedRecoveredItems, owner, CraftIndex(owner) is >= 0 and var index ? owner.Crafts[index] : null);
    }

    /// <summary>The clips of the recovered rounds, in the mod's list order (the reference's order is by pointer): with statistical bullet conservation a partial clip may round up.</summary>
    private void ConvertRounds(CampaignState.BaseState? owner)
    {
        if (owner is null) return;
        var conservation = _rules.Campaign.Combat.StatisticalBulletConservation;
        foreach (var pair in ListOrdered(_rounds))
        {
            var clip = _rules.Items[pair.Key].Value.ClipSize;
            var total = conservation ? (pair.Value + _campaign.Random.NextInclusive(0, clip - 1)) / clip : pair.Value / clip;
            if (total > 0) AddItemsToBaseStores(pair.Key, owner, total, true);
        }
    }

    /// <summary>The medikits of the recovered quantities: the least of what the painkiller, stimulant and healing quantities make (none to limit it makes the whole of int, as the reference).</summary>
    private void ConvertMedikits(CampaignState.BaseState? owner)
    {
        if (owner is null) return;
        var conservation = _rules.Campaign.Combat.StatisticalBulletConservation;
        foreach (var pair in ListOrdered(_roundsPainKiller))
        {
            var battle = _rules.Items[pair.Key].Value.Battle;
            var total = int.MaxValue;
            foreach (var (rounds, quantity) in new[] { (pair.Value, battle.PainKillerQuantity), (_roundsStimulant.GetValueOrDefault(pair.Key), battle.StimulantQuantity), (_roundsHeal.GetValueOrDefault(pair.Key), battle.HealQuantity) })
                if (quantity > 0) total = Math.Min(total, (conservation ? rounds + _campaign.Random.NextInclusive(0, quantity - 1) : rounds) / quantity);
            if (total > 0) AddItemsToBaseStores(pair.Key, owner, total, true);
        }
    }

    private IEnumerable<KeyValuePair<RuleHandle<ItemRuleFamily>, int>> ListOrdered(Dictionary<RuleHandle<ItemRuleFamily>, int> counts) =>
        counts.OrderBy(pair => _rules.Items[pair.Key].Value.ListOrder).ThenBy(pair => _rules.Items.GetExternalId(pair.Key), StringComparer.Ordinal);

    /// <summary>A defended base: its retaliation mission goes (or stays when it may bring more UFOs), then the crafts that are home are reequipped, or a lost base is removed.</summary>
    private void FinishDefendedBase(CampaignState.BaseState owner)
    {
        _world.FinishRetaliation(owner.Id, Site.Region, DestroyBase);
        if (!DestroyBase)
        {
            for (var index = 0; index < owner.Crafts.Count; index++)
                if (owner.Crafts[index].Logistics is { Status: not "STR_OUT" }) ReequipCraft(owner, index);
        }
        else if (_campaign.MonthsPassed != -1)
        {
            _world.RemoveLostBase(owner.Id);
            BaseLost = true;
        }
    }

    /// <summary>
    /// The deployment's research, bounty item, counters and event for a won mission (with a base), or its research, counters and event for a lost one. The research and counters were
    /// checked at <see cref="Refusal"/>.
    /// </summary>
    private void ApplyDeploymentOutcome(CampaignState.BaseState? owner)
    {
        if (Deployment is not { } deployment) return;
        var info = deployment.Debriefing;
        if (Success && owner is not null)
        {
            if (info.UnlockedResearch.Id.Length != 0) _campaign.MissionResearch.Grant(info.UnlockedResearch.Id, DeploymentId);
            if (info.MissionBountyItem.Handle is { } bounty)
            {
                var quantity = Math.Max(1, info.MissionBountyItemCount);
                AddItemsToBaseStores(bounty, owner, quantity, true);
                var special = _rules.Items[bounty].Value.Recovery.SpecialType;
                if (special > 1 && _recoveryStats.TryGetValue(special, out var row)) AddStat(row.Name, quantity, unchecked(quantity * row.Value));
            }
            Count(SuccessCounters(deployment));
            EventToSpawn = Choose(info.SuccessEvents);
        }
        else if (!Success)
        {
            if (info.UnlockedResearchOnFailure.Id.Length != 0) _campaign.MissionResearch.Grant(info.UnlockedResearchOnFailure.Id, DeploymentId);
            Count(FailureCounters(deployment));
            EventToSpawn = Choose(info.FailureEvents);
        }
    }

    /// <summary>The deployment's counter changes on a success, shared by the forecast of <c>OutcomeRulesReason</c> and the application.</summary>
    internal static CustomCounterChange[] SuccessCounters(RuntimeAlienDeploymentRule deployment) =>
        [new(deployment.Debriefing.CounterSuccess, true), new(deployment.CounterAll, true), new(deployment.Debriefing.DecreaseCounterSuccess, false), new(deployment.DecreaseCounterAll, false)];

    /// <summary>The deployment's counter changes on a failure.</summary>
    internal static CustomCounterChange[] FailureCounters(RuntimeAlienDeploymentRule deployment) =>
        [new(deployment.CounterFailure, true), new(deployment.CounterAll, true), new(deployment.DecreaseCounterFailure, false), new(deployment.DecreaseCounterAll, false)];

    private void Count(CustomCounterChange[] changes)
    {
        foreach (var change in changes) _campaign.CustomCounters.Apply(change);
    }

    /// <summary><c>WeightedOptions::choose</c> of the events: the draw of a weighted choice; a deployment with no event (or all weights zero) makes none and draws nothing.</summary>
    private string Choose(IReadOnlyList<RuntimeScriptWeight<EventRuleFamily>> events) =>
        WorldScriptSelection.Choose(events, _campaign.Random) is { Handle: not null } chosen ? chosen.Id : "";
}
