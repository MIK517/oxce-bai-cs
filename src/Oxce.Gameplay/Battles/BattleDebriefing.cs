using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>A row of the debriefing's lists (<c>DebriefingStat</c>): a name, how many and the score they earned; recovery rows are the lists' second half.</summary>
internal sealed class DebriefingStat(string item, bool recovery)
{
    public string Item { get; } = item;
    public bool Recovery { get; } = recovery;
    public int Quantity { get; set; }
    public int Score { get; set; }
}

/// <summary>
/// What <c>prepareDebriefing</c>'s pass over the bases and crafts found: the base or craft whose people fought (empty and -1 for none), the target's kind
/// (<c>Target</c> is the reference's local <c>target</c>, later compared with <c>STR_BASE</c>, <c>STR_UFO</c> and <c>STR_ALIEN_BASE</c> by S4 and S5b) and
/// marker, the region and country at the place (index into the campaign's lists, -1 for none), and for a base defense the UFO above the base.
/// </summary>
internal sealed record DebriefingSite(int BaseId, string CraftType, int CraftId, string Target, string MarkerName, int MarkerId, string Region, int RegionIndex,
    string Country, int CountryIndex, string Ufo, string AlienRace, bool BaseDefense = false)
{
    public static DebriefingSite None { get; } = new(-1, "", 0, "", "", 0, "", -1, "", -1, "", "");

    public bool HasBase => BaseId >= 0;

    public bool HasCraft => CraftType.Length != 0;
}

/// <summary>The UFO that was in the battlescape, as the mission statistics record it (<see cref="AlienRace"/> only outside the quick battle).</summary>
internal sealed record DebriefingUfo(string RuleId, string? AlienRace);

/// <summary>
/// What the debriefing asks of the campaign's world (Phase 7 branch 7 S3), in <c>prepareDebriefing</c>'s order. A world change that can fail
/// is asked about first (<see cref="Refusal"/>), so that nothing refuses after the first change.
/// </summary>
internal interface ICampaignDebriefingWorld
{
    /// <summary>
    /// The reason a later step of the debriefing cannot be run on this world, or null: an iron man game with no base in the battle, a craft that goes home
    /// and whose speed the port cannot work out, a hunter whose original waypoint is lost (of a defended base's craft whatever the outcome, of the battle's craft only when
    /// it may be lost: the mission aborted or no survivor), a UFO waiting on the mission site that cannot take off again, a UFO whose mission has no live count to lower, a
    /// retaliation the port cannot apply (looked at only when the battle was not aborted and a unit survives).
    /// </summary>
    string? Refusal(bool aborted, bool anySurvivor);

    /// <summary>
    /// The pass over the bases and crafts: the craft in the battlescape goes home (its followers with it), crafts bound for the UFO or the mission site in the
    /// battlescape go home, and a base in the battlescape is left with its defenses cleaned up, its hunters stopped and the facilities that the module map shows
    /// demolished damaged (<paramref name="demolished"/> tells by the facility's grid place), with the parts cut off from the lift destroyed.
    /// </summary>
    DebriefingSite PassBases(Func<int, int, bool> demolished);

    /// <summary>The mission site in the battlescape is removed (it goes even when aborted): the UFO that waited on it, and the site's race.</summary>
    (int? IgnoredUfo, string Race)? RemoveMissionSite();

    /// <summary>
    /// The UFO in the battlescape: it ends its stay (a landed one takes off in five seconds after an abort or with no survivor, otherwise it is removed after the
    /// aliens' retaliation and its damage), and the mission statistics name it. Null for none.
    /// </summary>
    DebriefingUfo? ResolveUfo(bool aborted, bool anySurvivor, int craftBaseId);

    /// <summary><c>SavedGame::increaseVehiclesLost</c>: a tank was destroyed (saved with the world).</summary>
    void IncreaseVehiclesLost();

    /// <summary>The craft whose people fought is lost on the ground: erased from its base, its hunters stopped and its soldiers unassigned, and counted.</summary>
    void LoseCraft(int baseId, string craftType, int craftId);

    /// <summary>A defended base's retaliation mission stays in progress (when it may bring more UFOs and the base stands) or is deleted with its UFOs; <paramref name="region"/> is "" for none.</summary>
    void FinishRetaliation(int baseId, string region, bool destroyBase);

    /// <summary>A lost base is removed from the campaign (nothing in a campaign before its first month).</summary>
    void RemoveLostBase(int baseId);

    /// <summary>The UFO that waited on the mission site takes off again, or is destroyed.</summary>
    void FinishIgnoredUfo(int uniqueId, bool destroy);

    /// <summary>The race of the alien base in the battlescape, or null for none.</summary>
    string? AlienBaseInBattlescape();

    /// <summary>The alien base in the battlescape is destroyed (its links cleared, its followers sent home) or stays, out of the battlescape.</summary>
    void FinishAlienBase(bool destroy);
}

/// <summary>
/// <c>DebriefingState::prepareDebriefing</c>, as the state-level entry that tests drive and <c>FinishBattle</c> registers (Phase 7 branch 7). It is built in the
/// reference's order: S3 (to the units loop), S4 (the recovery routines), S5a (the units loop), S5b (after it) and S6 (<c>init</c>'s statistics). The instance
/// holds what the later parts read.
/// </summary>
internal sealed partial class BattleDebriefing
{
    private const int StartPoint = 1;
    private const int EndPoint = 13;
    private const int DeathTraps = 200;
    private const int EscapeNone = 0;
    private const int EscapeExit = 1;
    private const int EscapeEntry = 2;

    private readonly CampaignState _campaign;
    private readonly BattleState _battle;
    private readonly ICampaignDebriefingWorld _world;
    private readonly RuntimeRuleCatalog _rules;
    private readonly List<DebriefingStat> _stats = [];
    private readonly SortedDictionary<int, (string Name, int Value)> _recoveryStats = [];

    private BattleDebriefing(CampaignState campaign, BattleState battle)
    {
        _campaign = campaign;
        _battle = battle;
        _rules = campaign.Content.RuntimeRules;
        _world = campaign.Handlers.Operation<ICampaignDebriefingWorld>();
    }

    /// <summary>The lists' rows in the reference's order: the mission's, the objective lines, the VIPs, the people, the recovery rows and the alien fuel.</summary>
    public IReadOnlyList<DebriefingStat> Stats => _stats;

    /// <summary>The recovery rows by special tile type (<c>_recoveryStats</c>): the item that names the row and its recovery points.</summary>
    public IReadOnlyDictionary<int, (string Name, int Value)> RecoveryStats => _recoveryStats;

    /// <summary>The deployment of the mission (the mission type's, the custom mission's or the UFO's), or null.</summary>
    public RuntimeAlienDeploymentRule? Deployment { get; private set; }

    /// <summary>The objective lines' texts and scores, kept by their names (<c>prepareDebriefing</c>'s locals).</summary>
    public string ObjectiveCompleteText { get; private set; } = "";

    public int ObjectiveCompleteScore { get; private set; }

    public string ObjectiveFailedText { get; private set; } = "";

    public int ObjectiveFailedScore { get; private set; }

    public string MissionCompleteText { get; private set; } = "";

    public string MissionFailedText { get; private set; } = "";

    /// <summary>The mission was aborted; <see cref="Success"/> is true unless it was and the objectives were not all destroyed (later parts lower it).</summary>
    public bool Aborted { get; private set; }

    public bool Success { get; private set; }

    /// <summary>An aborted base defense loses the base (<c>_destroyBase</c>); S5b adds the lost battle's.</summary>
    public bool DestroyBase { get; private set; }

    public DebriefingSite Site { get; private set; } = DebriefingSite.None;

    /// <summary>The UFO that waited on the mission site, for S5b's <c>ufoLifting</c> or destruction.</summary>
    public int? IgnoredUfo { get; private set; }

    /// <summary>The heading of the recovery list when the target set one (<c>STR_UFO_RECOVERY</c>, <c>STR_ALIEN_BASE_RECOVERY</c>), else "".</summary>
    public string RecoveryHeading { get; private set; } = "";

    /// <summary>The counts of the survivors (<c>playersSurvived</c> and the others); S5a lowers the survivors for the missing.</summary>
    public int PlayersSurvived { get; set; }

    public int PlayersUnconscious { get; private set; }

    public int PlayersInExitArea { get; private set; }

    public int PlayersInEntryArea { get; private set; }

    public int PlayersMissing { get; private set; }

    public int DeadSoldiers { get; private set; }

    /// <summary>The fields <c>prepareDebriefing</c> sets on the new mission statistics entry, which S6 writes.</summary>
    public DebriefingMission Mission { get; } = new();

    /// <summary>The reason the debriefing cannot be run now, or null; nothing has changed when it is not null.</summary>
    public static CampaignReason? Refusal(CampaignState campaign, BattleState battle, bool summonedRemoved = false) =>
        // The units loop runs each returning soldier's returnFromMissionUnit script (S5a); a battle that reached its end without a gate (a restored save) is refused here.
        battle.ReturnFromMissionScriptRefusal(campaign.Content) ??
        SoldierRecoveryReason(campaign, battle) ??
        OutcomeRulesReason(campaign, battle, summonedRemoved) ??
        LostBaseEventReason(campaign, battle, summonedRemoved) ??
        PromotionRulesReason(campaign) ??
        ReservedEquipmentReason(campaign, battle) ??
        // The reference runs a lost landed UFO's retaliation only when the battle was not aborted and a unit survives.
        (campaign.Handlers.Operation<ICampaignDebriefingWorld>().Refusal(battle.Aborted, battle.AnySurvivorAfterDebriefing(battle.Aborted, StartPoint, EndPoint, summonedRemoved)) is { } reason
            ? new CampaignReason(DebriefingRefusalCode, reason) : null);

    /// <summary>A unit of the battle that is recovered as a soldier the port cannot generate (the recruit rules' restrictions): <c>genSoldier</c> would run in the middle of the debriefing.</summary>
    private static CampaignReason? SoldierRecoveryReason(CampaignState campaign, BattleState battle)
    {
        var rules = campaign.Content.RuntimeRules;
        // The zombie transformation (TransformSpawningUnits) adds a unit of each hostile unit's spawn type that is up or ignored when it runs; that unit may be recovered as a soldier too. A unit
        // that is up now may be out by then, so every such unit's spawn type counts.
        var spawned = battle.Units.Where(static unit => unit.SpawnUnit.Length != 0 && unit.OriginalFaction == BattleFaction.Hostile &&
            unit.Status is not (BattleUnitStatus.Dead or BattleUnitStatus.Unconscious)).Select(static unit => unit.SpawnUnit);
        foreach (var type in battle.Units.Select(static unit => unit.UnitType).Concat(spawned).Distinct(StringComparer.Ordinal))
        {
            if (!rules.Units.TryGet(type, out var handle) || !rules.Soldiers.TryGet(rules.Units[handle].Value.CivilianRecoveryType, out var soldier)) continue;
            var restriction = SoldierGeneration.GenerationRestriction(rules.Soldiers[soldier].Value);
            if (rules.Units[handle].Value.SpawnedTemplate is { } template)
            {
                if (template.UnsupportedFields.Count != 0) restriction ??= $"The unit's soldier template requires state for {string.Join(", ", template.UnsupportedFields)}.";
                if (template is { TransformationBonusesCount: > 0, RandomTransformationBonuses: { } weights } &&
                    weights.Any(pair => pair.Value > 0 && pair.Key.Length != 0 && pair.Key != "\0" && template.TransformationBonuses?.GetValueOrDefault(pair.Key) == int.MaxValue))
                    restriction ??= "A possible bonus of the unit's soldier template exceeds the counter range.";
            }
            if (restriction is not null) return new CampaignReason(DebriefingRefusalCode, $"Unit {type} is recovered as a soldier that cannot be generated: {restriction}");
        }
        return null;
    }

    /// <summary>
    /// <c>btnOkClick</c> takes a wounded soldier off his craft with <c>setCraftAndMoveEquipment</c>, which with <c>oxceAlternateCraftEquipmentManagement</c> moves the equipment reserved for him from the craft to the
    /// stores. The port keeps no reserved craft equipment (Phase 8's craft equipment screens), so the debriefing stops while the option is on and a soldier of the mission's base with a craft and an equipment layout
    /// may be wounded when it ends (<c>DebriefingState.cpp:912-929</c>: only that base, only after the first month, and the move takes the items of his layout). Only a soldier who is wounded already, or whose unit has lost
    /// health or mana in the battle (wounds are set from those losses in the units loop), can be wounded: a soldier who stayed at the base unhurt, or fought unhurt, does not stop it. The mission's base is the one in the
    /// battlescape or with the craft in it.
    /// </summary>
    private static CampaignReason? ReservedEquipmentReason(CampaignState campaign, BattleState battle)
    {
        if (!campaign.Options.AlternateCraftEquipmentManagement || campaign.MonthsPassed == -1) return null;
        var rules = campaign.Content.RuntimeRules.Campaign;
        bool MayBeWounded(SoldierPersonalState personal, int soldierId) =>
            SoldierReadiness.IsWounded(personal, rules.ManaWoundThreshold, rules.HealthWoundThreshold) ||
            battle.Units.Any(unit => unit.SoldierId == soldierId && unit.Status != BattleUnitStatus.Dead && (unit.Stats.Health > unit.Health || unit.Stats.Mana > unit.Mana));
        return campaign.BaseStates.Any(owner => (owner.InBattlescape || owner.Crafts.Any(static craft => craft.Logistics is { InBattlescape: true })) &&
            owner.Soldiers.Any(soldier => soldier.Personal is { CraftType.Length: > 0, EquipmentLayout.Count: > 0 } personal && MayBeWounded(personal, soldier.Id)))
            ? new CampaignReason(DebriefingRefusalCode, "A wounded soldier leaving his craft would move the equipment reserved for him (oxceAlternateCraftEquipmentManagement), which arrives with Phase 8's craft equipment screens.")
            : null;
    }

    /// <summary>
    /// A failure event after a lost defense of the first base: <c>DebriefingState</c> pushes the event after <c>prepareDebriefing</c> removed the base, and <c>eventLogic</c> reads
    /// <c>getBases()->front()</c>, which is the next base (the trial ran on the first one) or, with no base left, undefined behaviour in the reference. The defense is lost when the mission
    /// is aborted or no X-COM unit survives (the removal of the summoned units counted when <paramref name="summonedRemoved"/>).
    /// </summary>
    private static CampaignReason? LostBaseEventReason(CampaignState campaign, BattleState battle, bool summonedRemoved)
    {
        if (campaign.MonthsPassed == -1 || campaign.BaseStates.Count == 0 || !campaign.BaseStates[0].InBattlescape) return null;
        if (ResolveDeployment(campaign, battle).Rule is not { } deployment || !deployment.Debriefing.FailureEvents.Any(static weight => weight.Weight > 0 && weight.Rule.IsResolved)) return null;
        if (!battle.Aborted && battle.AnySurvivorAfterDebriefing(battle.Aborted, StartPoint, EndPoint, summonedRemoved)) return null;
        return new CampaignReason(DebriefingRefusalCode,
            "The mission's failure event would run after the defense of the first base was lost, with the base removed: the reference's event reads the first base of the list, which may be none.");
    }

    /// <summary>Whether the defense of the first base is lost (<c>_destroyBase</c>): the mission is aborted or no X-COM unit survives (the removal of the summoned units counted when <paramref name="summonedRemoved"/>).</summary>
    private static bool BaseIsLost(CampaignState campaign, BattleState battle, bool summonedRemoved) =>
        campaign.BaseStates.Count != 0 && campaign.BaseStates[0].InBattlescape &&
        (battle.Aborted || !battle.AnySurvivorAfterDebriefing(battle.Aborted, StartPoint, EndPoint, summonedRemoved));

    /// <summary>The code of the refusal of <see cref="Refusal"/>: the world cannot take the debriefing's changes.</summary>
    public const string DebriefingRefusalCode = "battle.debriefing-unsupported";

    /// <summary>
    /// <c>prepareDebriefing</c> up to the units loop (<c>DebriefingState.cpp:1002-1563</c>), on a battle whose outcome is recorded. The caller has asked
    /// <see cref="Refusal"/> first.
    /// </summary>
    public static BattleDebriefing PrepareToUnits(CampaignState campaign, BattleState battle)
    {
        var debriefing = new BattleDebriefing(campaign, battle);
        debriefing.RunToUnits();
        return debriefing;
    }

    private void RunToUnits()
    {
        CollectRecoveryStats();
        Deployment = FindDeployment();
        Aborted = _battle.Aborted;
        Success = !Aborted || _battle.AllObjectivesDestroyed;
        BuildRows();
        Mission.Time = _campaign.Time;
        Mission.Type = _battle.MissionType;
        _stats.Add(new DebriefingStat(_rules.Campaign.AlienFuelName, true));

        Site = _world.PassBases(Demolished);
        // A place outside every region or country leaves the entry's "unknown" names (the reference assigns them only when it finds one).
        if (Site.Region.Length != 0) Mission.Region = Site.Region;
        if (Site.Country.Length != 0) Mission.Country = Site.Country;
        Mission.MarkerName = Site.MarkerName;
        Mission.MarkerId = Site.MarkerId;
        if (Site.Ufo.Length != 0) (Mission.Ufo, Mission.AlienRace) = (Site.Ufo, Site.AlienRace);
        // An aborted base defense is lost.
        DestroyBase = Site.BaseDefense && Aborted;

        if (_world.RemoveMissionSite() is { } site)
        {
            IgnoredUfo = site.IgnoredUfo;
            Mission.AlienRace = site.Race;
        }

        // The units that passed the out threshold are resolved before they are counted.
        _battle.ResolveOutThresholdUnits();
        var counts = _battle.CountSurvivors(Aborted, StartPoint, EndPoint);
        (PlayersSurvived, PlayersUnconscious, PlayersInExitArea, PlayersInEntryArea, PlayersMissing, DeadSoldiers) =
            (counts.Survived, counts.Unconscious, counts.InExit, counts.InEntry, counts.Missing, counts.DeadSoldiers);

        if (_world.ResolveUfo(Aborted, PlayersSurvived != 0, Site.HasCraft ? Site.BaseId : -1) is { } ufo)
        {
            Mission.Ufo = ufo.RuleId;
            if (ufo.AlienRace is not null) Mission.AlienRace = ufo.AlienRace;
            RecoveryHeading = "STR_UFO_RECOVERY";
        }

        // The escape type decides a won mission by where X-COM's units stand.
        if (Deployment is { Battle.EscapeType: not EscapeNone } escape)
        {
            if (escape.Battle.EscapeType != EscapeExit) Success = PlayersInEntryArea > 0;
            if (escape.Battle.EscapeType != EscapeEntry) Success = Success || PlayersInExitArea > 0;
        }

        _battle.MarkLoneSurvivor(PlayersSurvived, DeadSoldiers);
        FinishAlienBase();
        _battle.TransformSpawningUnits();
    }

    /// <summary>The module map's demolished facilities: a facility whose block the saved map lacks (or never counted) is not demolished (ADR 0044).</summary>
    private bool Demolished(int x, int y) =>
        (uint)x < (uint)_battle.BaseModules.Length && (uint)y < (uint)_battle.BaseModules[x].Length && _battle.BaseModules[x][y].Remaining == 0;

    /// <summary>The alien base in the battlescape disappears unless the battle was aborted or lost with its objectives standing, or a next stage follows.</summary>
    private void FinishAlienBase()
    {
        if (_world.AlienBaseInBattlescape() is not { } race) return;
        RecoveryHeading = "STR_ALIEN_BASE_RECOVERY";
        var destroy = true;
        if ((Aborted || PlayersSurvived == 0) && !_battle.AllObjectivesDestroyed) destroy = false;
        if (Deployment is { } deployment && deployment.Debriefing.NextStage.Id.Length != 0)
        {
            Mission.AlienRace = race;
            destroy = false;
        }
        Success = destroy;
        if (destroy && ObjectiveCompleteText.Length != 0) AddStat(ObjectiveCompleteText, 1, ObjectiveCompleteScore);
        _world.FinishAlienBase(destroy);
    }

    /// <summary>The recovery rows: one per special tile type from 2 up to the death traps, named by the last item of that type (<c>getItemsList</c>'s order).</summary>
    private void CollectRecoveryStats()
    {
        // Mod::getItemsList is sorted by listOrder (sortLists), the ids in order within a tie.
        foreach (var item in _rules.Items.Rules.OrderBy(static rule => rule.Value.ListOrder).ThenBy(static rule => rule.Id, StringComparer.Ordinal))
        {
            var recovery = item.Value.Recovery;
            if (recovery.SpecialType <= 1 || recovery.SpecialType >= DeathTraps) continue;
            _recoveryStats[recovery.SpecialType] = (item.Id, recovery.RecoveryPoints);
            Mission.LootValue = recovery.RecoveryPoints;
        }
    }

    /// <summary><c>getDeployment(getMissionType())</c>, overridden by the custom mission, else the deployment of the UFO in the battlescape.</summary>
    private RuntimeAlienDeploymentRule? FindDeployment()
    {
        (DeploymentId, var deployment) = ResolveDeployment(_campaign, _battle);
        return deployment;
    }

    private static (string Id, RuntimeAlienDeploymentRule? Rule) ResolveDeployment(CampaignState campaign, BattleState battle)
    {
        var rules = campaign.Content.RuntimeRules;
        (string Id, RuntimeAlienDeploymentRule? Rule) Find(string id) =>
            id.Length != 0 && rules.AlienDeployments.TryGet(id, out var handle) ? (id, rules.AlienDeployments[handle].Value) : ("", null);
        var found = Find(battle.MissionType);
        if (Find(battle.AlienCustomMission) is { Rule: not null } custom) found = custom;
        if (found.Rule is null) found = Find(campaign.Handlers.Operation<ICampaignDeploymentHandOver>().UfoInBattlescape);
        return found;
    }

    /// <summary>The ID of <see cref="Deployment"/> (<c>ruleDeploy->getType()</c>), "" for none.</summary>
    public string DeploymentId { get; private set; } = "";

    /// <summary>
    /// What the deployment's research, counters and events could not apply (looked at for both outcomes, as the outcome is not known yet): research the port cannot grant now, a
    /// custom counter at its limit and event weights past the supported range.
    /// </summary>
    private static CampaignReason? OutcomeRulesReason(CampaignState campaign, BattleState battle, bool summonedRemoved)
    {
        if (ResolveDeployment(campaign, battle).Rule is not { } deployment) return null;
        var info = deployment.Debriefing;
        string? reason = null;
        foreach (var research in new[] { info.UnlockedResearch.Id, info.UnlockedResearchOnFailure.Id })
            if (research.Length != 0 && reason is null) reason = ResearchReason(campaign, research, BaseIsLost(campaign, battle, summonedRemoved));
        if (reason is null)
            foreach (var changes in new[]
            {
                new CustomCounterChange[] { new(info.CounterSuccess, true), new(deployment.CounterAll, true), new(info.DecreaseCounterSuccess, false), new(deployment.DecreaseCounterAll, false) },
                [new(deployment.CounterFailure, true), new(deployment.CounterAll, true), new(deployment.DecreaseCounterFailure, false), new(deployment.DecreaseCounterAll, false)],
            })
                reason ??= campaign.CustomCounters.CapacityReason(changes, CampaignTimeTrigger.FiveSeconds);
        // WeightedOptions::choose of the events: the total must fit the roll.
        if (reason is null && (info.SuccessEvents.Sum(static weight => (decimal)weight.Weight) > int.MaxValue || info.FailureEvents.Sum(static weight => (decimal)weight.Weight) > int.MaxValue))
            reason = "The deployment's event weights exceed the supported range.";
        // The event the mission spawns opens its window at the end (btnOkClick): each event it may choose is run on a copy of the campaign first, so that it cannot fail after the debriefing changed anything.
        // btnOkClick spawns none before the first month, and WeightedOptions::choose never picks a weight of zero.
        if (reason is null && campaign.MonthsPassed != -1)
            foreach (var weight in info.SuccessEvents.Concat(info.FailureEvents).Where(static weight => weight.Weight > 0).DistinctBy(static weight => weight.Rule.Id))
                if (weight.Rule.IsResolved && campaign.InstantEventReason(weight.Rule.Id) is { } eventReason)
                {
                    reason = $"The event {weight.Rule.Id} that the mission may spawn cannot be run: {eventReason}";
                    break;
                }
        return reason is null ? null : new CampaignReason(DebriefingRefusalCode, reason);
    }

    /// <summary>
    /// Whether the research can be granted whatever the debriefing does to the first base before the grant (<c>handleResearchUnlockedByMissions</c> works on <c>_bases.front()</c>):
    /// the stores of that base change (the recoveries, the bounty and the craft's reequipment), so every item that a free research needs counts as uncertain; a first base whose defense
    /// is <paramref name="lost"/> is removed first, which hands the grant to the next base.
    /// </summary>
    private static string? ResearchReason(CampaignState campaign, string research, bool lost)
    {
        var rules = campaign.Content.RuntimeRules;
        if (lost && campaign.MonthsPassed != -1)
        {
            // A lost first base is removed before the grant, which then goes to the next base (to none when it was the last: nothing happens). The debriefing changes no other base's stores, so the
            // grant is looked at on a copy of the campaign without the first base.
            var random = campaign.Random.State;
            try
            {
                var shadow = campaign.CreateShadow(withoutBattle: true);
                shadow.RemoveBase(shadow.BaseStates[0]);
                return shadow.MissionResearch.GrantReason(research);
            }
            finally { campaign.Random.Restore(random); }
        }
        List<RuleHandle<ItemRuleFamily>> uncertain = [];
        foreach (var entry in rules.Research.Rules)
            if (entry.Value.Cost == 0 && entry.Value.NeedItem && entry.Value.NeededItem is { } needed && rules.Items.TryGet(needed, out var item) && !uncertain.Contains(item)) uncertain.Add(item);
        if (uncertain.Count == 0) return campaign.MissionResearch.GrantReason(research);
        if (campaign.BaseStates.Count == 0 || !rules.Research.TryGet(research, out _)) return null;
        // Each such item may or may not be in the first base's stores by then: the stock as it stands plus one is the most it can hold, and all of it may be missing.
        var stocks = uncertain.ToDictionary(static item => item, item => campaign.BaseStates[0].Items.GetValueOrDefault(item) is var stock && stock < int.MaxValue ? stock + 1 : stock);
        return campaign.MissionResearch.CreateForecast(firstBaseItems: stocks, uncertainFirstBaseItems: uncertain, firstBaseItemUncertainty: stocks).Advance(research);
    }

    /// <summary>The rows in <c>prepareDebriefing</c>'s order, with the abort's penalty added at once.</summary>
    private void BuildRows()
    {
        foreach (var name in new[] { "STR_ALIENS_KILLED", "STR_ALIEN_CORPSES_RECOVERED", "STR_LIVE_ALIENS_RECOVERED", "STR_LIVE_ALIENS_SURRENDERED", "STR_ALIEN_ARTIFACTS_RECOVERED" })
            _stats.Add(new DebriefingStat(name, false));
        if (Deployment is { } deployment)
        {
            var info = deployment.Debriefing;
            // getObjectiveCompleteInfo and getObjectiveFailedInfo write the text, the score and the mission text whether or not the line has a text; only the row needs the text.
            (ObjectiveCompleteText, ObjectiveCompleteScore, MissionCompleteText) = (info.ObjectiveComplete.Text, info.ObjectiveComplete.Score, info.ObjectiveComplete.MissionText);
            if (info.ObjectiveComplete.Present) _stats.Add(new DebriefingStat(ObjectiveCompleteText, false));
            (ObjectiveFailedText, ObjectiveFailedScore, MissionFailedText) = (info.ObjectiveFailed.Text, info.ObjectiveFailed.Score, info.ObjectiveFailed.MissionText);
            if (info.ObjectiveFailed.Present) _stats.Add(new DebriefingStat(ObjectiveFailedText, false));
            if (Aborted && info.AbortPenalty != 0)
            {
                _stats.Add(new DebriefingStat("STR_MISSION_ABORTED", false));
                AddStat("STR_MISSION_ABORTED", 1, -info.AbortPenalty);
            }
        }
        if (_battle.VipSurvivalPercentage > 0)
        {
            _stats.Add(new DebriefingStat("STR_VIPS_LOST", false));
            _stats.Add(new DebriefingStat("STR_VIPS_SAVED", false));
        }
        foreach (var name in new[]
        {
            "STR_CIVILIANS_KILLED_BY_ALIENS", "STR_CIVILIANS_KILLED_BY_XCOM_OPERATIVES", "STR_CIVILIANS_SAVED", "STR_XCOM_OPERATIVES_KILLED",
            "STR_XCOM_OPERATIVES_MISSING_IN_ACTION", "STR_TANKS_DESTROYED", "STR_XCOM_CRAFT_LOST",
        })
            _stats.Add(new DebriefingStat(name, false));
        foreach (var pair in _recoveryStats) _stats.Add(new DebriefingStat(pair.Value.Name, true));
    }

    /// <summary><c>DebriefingState::addStat</c>: the first row of the name takes the quantity and the score; no row, no change.</summary>
    internal void AddStat(string name, int quantity, int score)
    {
        foreach (var stat in _stats)
        {
            if (stat.Item != name) continue;
            stat.Quantity += quantity;
            stat.Score += score;
            break;
        }
    }
}

/// <summary>The fields of the new <c>MissionStatistics</c> entry that <c>prepareDebriefing</c> sets (S6 writes the entry), with the entry's defaults for what is not found.</summary>
internal sealed class DebriefingMission
{
    public CampaignTime Time { get; set; }
    public string Type { get; set; } = "";
    public string Region { get; set; } = "STR_REGION_UNKNOWN";
    public string Country { get; set; } = "STR_UNKNOWN";
    public string MarkerName { get; set; } = "";
    public int MarkerId { get; set; }
    public string Ufo { get; set; } = "NO_UFO";
    public string AlienRace { get; set; } = "STR_UNKNOWN";
    public int LootValue { get; set; }

    /// <summary><c>MissionStatistics::success</c>, set by <c>prepareDebriefing</c>'s end.</summary>
    public bool Success { get; set; }
}
