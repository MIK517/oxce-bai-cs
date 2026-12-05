using Oxce.Core.Random;
using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// BattlescapeGame::tallyUnits' counts: live aliens (units of the aliens' side), live X-COM soldiers, and the soldiers standing in the exit area
/// that stay in the next stage (<c>inExit</c>, which a forced abort reports). The abort window's counts are the rest: X-COM's units in the entrance area, in
/// the field (outside both areas, or in the exit and banned in the next stage), and the summoned VIPs in each place (<c>vipIn…</c>).
/// </summary>
internal readonly record struct BattleTally(int LiveAliens, int LiveSoldiers, int InExit = 0, int InEntrance = 0, int InField = 0, int VipInEntrance = 0,
    int VipInExit = 0, int VipInField = 0);

/// <summary>
/// The briefing and the first turn (Phase 7 branch 3 S3): <c>BriefingState</c>'s naming, <c>spawnFromPrimedItems</c>,
/// <c>tallyUnits</c>, <c>NextTurnState</c>'s turn-0 work, <c>SavedBattleGame::startFirstTurn</c> with
/// <c>randomizeItemLocations</c>, <c>resetUnitTiles</c> and <c>BattleUnit::prepareNewTurn(false)</c>.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>Where the battle stands: the briefing, the pre-battle inventory, or in progress.</summary>
    public BattlePhase Phase { get; internal set; } = BattlePhase.Briefing;

    /// <summary>Whether the briefing's craft is a craft (else a base), and the base of a base defense (-1 for none).</summary>
    public bool BriefingFromCraft { get; internal set; }

    public int BriefingBaseId { get; internal set; } = -1;

    /// <summary>Whether the briefing has named the mission (BriefingState's constructor runs once).</summary>
    public bool BriefingOpened { get; internal set; }
    // (Not saved: CampaignBattles derives the craft or base from the campaign's inBattlescape flags when it restores a battle before turn 1.)

    /// <summary>
    /// BriefingState's constructor: the target is the craft's destination (when it has one), the craft or base line is set,
    /// and the mod's operation names replace the target with a random name from <see cref="Seedless"/>.
    /// </summary>
    internal void NameMission(string destination, string craftOrBase)
    {
        if (BriefingFromCraft && destination.Length != 0) TargetName = destination;
        CraftOrBaseName = craftOrBase;
        var first = RequiredRules.Campaign.OperationNamesFirst;
        if (first.Count != 0)
        {
            var name = first[Seedless.NextInclusive(0, first.Count - 1)];
            var last = RequiredRules.Campaign.OperationNamesLast;
            if (last.Count != 0) name += " " + last[Seedless.NextInclusive(0, last.Count - 1)];
            TargetName = name;
        }
        BriefingOpened = true;
        MarkChanged();
    }

    /// <summary>
    /// What the battlescape's constructor does for every battle it opens, a loaded one included (<c>BattlescapeGame.cpp:194</c>):
    /// <c>checkForCasualties</c> as a hidden explosion kills, stuns or converts the units past the out threshold, and queues the units that
    /// have no floor to fall. The falls are the caller's to resolve (<see cref="ResolveFalls()"/>).
    /// </summary>
    internal IReadOnlyList<BattleCasualty> OpenBattlescape()
    {
        return CheckForCasualties(null, default, hiddenExplosion: true);
    }

    /// <summary>
    /// BattlescapeGame::tallyUnits: units that are not out (or are over the out threshold but turn into another unit), by original faction. A
    /// hostile unit that X-COM mind controls is not counted under <see cref="BattleOptions.AllowPsionicCapture"/> when it can be captured, nor is a
    /// capturable one that <see cref="IsSurrendering"/> (which keeps its decision for the turn, as the reference does). A summoned X-COM unit counts
    /// for nothing; the others count as soldiers (or as aliens while mind controlled) and, standing on an exit tile, as in the exit
    /// (<see cref="BattleTally.InExit"/>: the units of the end point that stay in the next stage). The entrance, field and VIP counts only feed the
    /// abort screen's lines: a summoned VIP is counted by place and nothing else, and a unit in the exit that the next stage bans is in the field.
    /// </summary>
    /// <param name="record">False for a read-only query: the surrender decisions are worked out but not stored on the units.</param>
    internal BattleTally Tally(bool record = true)
    {
        var aliens = 0;
        var soldiers = 0;
        var inExit = 0;
        var inEntrance = 0;
        var inField = 0;
        var vipInEntrance = 0;
        var vipInExit = 0;
        var vipInField = 0;
        var surrenderMode = Rules?.Campaign.Combat.SurrenderMode ?? 0;
        foreach (var unit in _units)
        {
            if (unit.IsOut || unit.IsOutThresholdExceeded && unit.SpawnUnit.Length == 0) continue;
            if (unit.OriginalFaction == BattleFaction.Hostile)
            {
                if (Options.AllowPsionicCapture && unit.Faction == BattleFaction.Player && IsCapturable(unit))
                {
                    // don't count psi-captured units
                }
                else if (IsSurrenderingNow(unit, surrenderMode, record) && IsCapturable(unit))
                {
                    // don't count surrendered units
                }
                else
                {
                    aliens++;
                }
            }
            else if (unit.OriginalFaction == BattleFaction.Player)
            {
                var area = unit.Position is { } at ? Map.FloorSpecialType(Map.TileIndex(at)) : -1;
                if (unit.SummonedPlayerUnit)
                {
                    // Used only for the abort window: the player-controlled VIPs, not the civilian ones.
                    if (!unit.IsVip) continue;
                    if (area == StartPointTile) vipInEntrance++;
                    else if (area == EndPointTile && !unit.BannedInNextStage) vipInExit++;
                    else vipInField++;
                    continue;
                }
                if (area == StartPointTile) inEntrance++;
                else if (area == EndPointTile && !unit.BannedInNextStage) inExit++;
                else inField++;
                if (unit.Faction == BattleFaction.Player) soldiers++;
                else aliens++;
            }
        }
        return new(aliens, soldiers, inExit, inEntrance, inField, vipInEntrance, vipInExit, vipInField);
    }

    /// <summary>SpecialTileType START_POINT: the tiles of the entrance area.</summary>
    internal const int StartPointTile = 1;

    /// <summary>SpecialTileType END_POINT: the tiles of the exit area.</summary>
    internal const int EndPointTile = 13;

    /// <summary>
    /// BattlescapeGame::isSurrendering: a unit that has decided to surrender this turn keeps its decision; under the mod's surrender mode an
    /// auto-surrendering unit does, mode 1 a unit that can surrender and panics or runs berserk, mode 2 one that can and wants to, and mode 3 one
    /// with empty hands that wants to. The decision is kept on the unit (<see cref="BattleUnit.IsSurrendering"/>) until its next turn.
    /// </summary>
    private bool IsSurrenderingNow(BattleUnit unit, int surrenderMode, bool record = true)
    {
        if (unit.IsSurrendering) return true;
        var rule = unit.UnitRule;
        // The reference reads the unit rule of a unit that began as an alien, which always has one.
        if (surrenderMode > 0 && rule is { AutoSurrender: true })
        {
            if (record)
            {
                unit.IsSurrendering = true;
                MarkChanged();
            }
            return true;
        }
        var surrenders = surrenderMode switch
        {
            1 => rule is { CanSurrender: true } && unit.Status is BattleUnitStatus.Panicking or BattleUnitStatus.Berserk,
            2 => rule is { CanSurrender: true } && unit.WantsToSurrender,
            3 => HandWeapon(unit, LeftHand) is null && HandWeapon(unit, RightHand) is null && unit.WantsToSurrender,
            _ => false,
        };
        if (surrenders && record)
        {
            unit.IsSurrendering = true;
            MarkChanged();
        }
        return surrenders || unit.IsSurrendering;
    }

    /// <summary>
    /// BattlescapeGame::spawnFromPrimedItems' list: items on a tile that spawn a unit or an item, are not X-COM's or a unit's
    /// special weapon, and are grenades primed with a fuse that ran out (timer 0, enabled).
    /// </summary>
    internal List<BattleItem> PrimedSpawnItems()
    {
        var result = new List<BattleItem>();
        foreach (var item in _items)
        {
            if (item.Tile is null || item.XcomProperty || item.IsSpecialWeapon) continue;
            if (!item.HasRule || !item.BattleRule.Spawns) continue;
            if (item.Rule.BattleType == RuntimeBattleItem.GrenadeBattleType && item.FuseTimer == 0 && item.FuseEnabled)
                result.Add(item);
        }
        return result;
    }

    /// <summary>Whether a primed item spawns a unit while the mod lists no ten alien item levels for the month (the reference throws).</summary>
    internal bool SpawnLacksItemLevels()
    {
        var levels = RequiredRules.Campaign.AlienItemLevels;
        var missing = AlienItemLevel < 0 || AlienItemLevel >= levels.Count || levels[AlienItemLevel].Count < 10;
        return missing && PrimedSpawnItems().Any(item => item.BattleRule.SpawnUnit.Length != 0);
    }

    /// <summary>The briefing is confirmed: the pre-battle inventory follows.</summary>
    internal void EnterInventory()
    {
        Phase = BattlePhase.Inventory;
        // InventoryState::init: a selected unit without an inventory gives way to the next unit that has one. When none has (only vehicles),
        // the reference closes the inventory at once; the selection then stays and the client sends StartFirstTurn.
        if (SelectedUnitId is { } id && UnitById(id) is { } selected && !HasInventory(selected))
            SelectedUnitId = SelectPlayerUnit(selected, 1, checkReselect: false, setReselect: false, checkInventory: true)?.Id;
        MarkChanged();
    }

    /// <summary>
    /// BattlescapeGame::spawnFromPrimedItems: for each primed item, spawnNewUnit, spawnNewItem, then the item leaves the game
    /// (removeItem), whether or not anything spawned.
    /// </summary>
    internal (int Units, int Items) SpawnFromPrimedItems(RuntimeContent content)
    {
        // The campaign's stream and difficulty are the runtime's: the state holds the stream, the link the difficulty.
        var random = Random;
        // A battle always has the campaign's link (SavedBattleGame::createTempUnit reads the geoscape save's difficulty): none is a wiring defect.
        var difficulty = (CampaignLink ?? throw new InvalidOperationException("The battle has no campaign link to read the difficulty from.")).Difficulty;
        var equipment = new UnitEquipment(this, RequiredRules, random);
        var units = 0;
        var items = 0;
        foreach (var item in PrimedSpawnItems())
        {
            var rule = item.BattleRule;
            if (SpawnNewUnit(item, rule, equipment, difficulty, random)) units++;
            if (SpawnNewItem(item, rule, equipment, random)) items++;
            RemoveItem(item);
        }
        return (units, items);
    }

    private BattleUnit? OwnerOf(BattleItem item)
    {
        var id = item.OwnerUnitId ?? item.PreviousOwnerUnitId;
        return id is { } owner ? UnitById(owner) : null;
    }

    /// <summary>spawnNewUnit's faction: the rule's, or the owner's for -1 (any other value, or no owner, is the aliens').</summary>
    private static BattleFaction SpawnFaction(BattleUnit? owner, RuntimeBattleItem rule) =>
        rule.SpawnUnitFaction == -1 && owner is not null ? owner.Faction : rule.SpawnUnitFaction switch
        {
            0 => BattleFaction.Player,
            1 => BattleFaction.Hostile,
            2 => BattleFaction.Neutral,
            _ => BattleFaction.Hostile,
        };

    /// <summary>BattlescapeGame::spawnNewUnit(item): the briefing's form, for a primed item lying on its tile (its owner's faction for -1).</summary>
    private bool SpawnNewUnit(BattleItem item, RuntimeBattleItem rule, UnitEquipment equipment, int difficulty,
        IRandomSource random)
    {
        if (rule.SpawnUnit.Length == 0 || !RandomChance.Percent(random, rule.SpawnUnitChance)) return false;
        return PlaceSpawnedUnit(rule, OwnerOf(item), difficulty, item.Tile!.Value, checkInside: false, startDirection: 0, facing: null, random,
            equipment) is not null;
    }

    /// <summary>
    /// The body both forms of spawnNewUnit share once the chance passed: createTempUnit (the next ID after the last unit's; a player unit made
    /// this way is a summoned one), the placement on the tile or beside it (searched from <paramref name="startDirection"/>; with
    /// <paramref name="checkInside"/>, a position off the map places nothing), the facing (<paramref name="facing"/>, else a draw from
    /// <paramref name="random"/>), a tank's weapon and clip, the item level, then the unit joins the battle unseen by the player unless it is
    /// theirs, is equipped and takes gravity on its tile. Null when it could not be placed.
    /// </summary>
    private BattleUnit? PlaceSpawnedUnit(RuntimeBattleItem rule, BattleUnit? owner, int difficulty, BattlePosition position, bool checkInside,
        int startDirection, int? facing, IRandomSource random, UnitEquipment equipment)
    {
        var faction = SpawnFaction(owner, rule);
        var (unitRule, armor) = UnitRule(rule.SpawnUnit);
        var unit = TempUnit((_units.Count == 0 ? -1 : _units[^1].Id) + 1, faction,
            faction == BattleFaction.Player ? BattleController.Human(0) : BattleController.Ai, rule.SpawnUnit, unitRule, armor, difficulty,
            summoned: faction == BattleFaction.Player);
        if ((checkInside && !Contains(position)) ||
            BattlePlacement.ValidForUnit(Map, unit, position, surrounding: true, startDirection: startDirection) is not { } placed)
            return null;
        var direction = facing ?? random.NextInclusive(0, 7);
        // A tank is armed with its weapon (the item named like the unit) and that weapon's clip.
        if (RequiredRules.TryGetBattleItem(unit.UnitType, out var weaponRule) && weaponRule.Fixed)
        {
            equipment.CreateItemForUnit(unit.UnitType, unit, fixedWeapon: true);
            if (equipment.VehicleClipAmmo(unit.UnitType) is { } clip && equipment.CreateItemForUnit(clip, unit) is { } ammo)
                ammo.AmmoQuantity = equipment.VehicleClipSize(unit.UnitType);
            unit.TurretType = weaponRule.TurretType;
        }
        var itemLevel = equipment.DrawItemLevel();
        unit.Position = placed;
        unit.SetDirection(direction);
        unit.TimeUnits = 0;
        unit.PreviousOwnerId = owner?.Id;
        AddUnit(unit);
        SetSpotted(unit, BattleFaction.Player, faction == BattleFaction.Player);
        equipment.InitUnit(unit, unitRule, "", itemLevel);
        // applyGravity on the unit's tile: it falls with the first turn's falls (or the attack's), or its tile's items drop.
        ApplyGravity(unit.Position);
        return unit;
    }

    /// <summary>BattlescapeGame::spawnNewItem(item): the briefing's form, for a primed item lying on its tile.</summary>
    private bool SpawnNewItem(BattleItem item, RuntimeBattleItem rule, UnitEquipment equipment, IRandomSource random)
    {
        if (rule.SpawnItem.Length == 0 || !RandomChance.Percent(random, rule.SpawnItemChance)) return false;
        PlaceSpawnedItem(rule, OwnerOf(item), item.Tile, equipment);
        return true;
    }

    /// <summary>
    /// The body both forms of spawnNewItem share once the chance passed: the rule's spawn item lies on the tile, remembers its previous owner and
    /// falls to a floor (where it landed is returned with it).
    /// </summary>
    private (BattleItem Created, BattlePosition? Landed) PlaceSpawnedItem(RuntimeBattleItem rule, BattleUnit? owner, BattlePosition? tile,
        UnitEquipment equipment)
    {
        var created = equipment.CreateItemForTile(rule.SpawnItem, tile);
        created.PreviousOwnerUnitId = owner?.Id;
        return (created, ApplyGravity(created.Tile));
    }

    /// <summary>SavedBattleGame::removeItem: a special weapon stays; the item and the ammo loaded in it leave the battle's items.</summary>
    internal void RemoveItem(BattleItem item)
    {
        if (item.IsSpecialWeapon || !_items.Remove(item)) return;
        MoveToOwner(item, null);
        foreach (var slot in item.AmmoSlots)
            if (slot is { } id && id != item.Id) _items.RemoveAll(ammo => ammo.Id == id);
        MarkChanged();
    }

    /// <summary>
    /// NextTurnState::checkBugHuntMode on the first turn: bug hunt starts when the minimum turn came and the aliens left are
    /// few, hidden, no leaders and powerless (no weapon in hand, low morale or too many time units left).
    /// </summary>
    internal void CheckBugHuntMode()
    {
        var campaign = RequiredRules.Campaign;
        if (Math.Max(Turn, 1) < BughuntMinTurn || BughuntMode) return;
        var count = 0;
        foreach (var unit in _units)
        {
            if (unit.IsOut || unit.OriginalFaction != BattleFaction.Hostile) continue;
            // (BattleUnit::getVisible: a unit X-COM controls now or of always visible armor counts as seen, as a spotted one does.)
            if (unit.IsVisibleToPlayer(RequiredRules) || unit.Rank <= campaign.BughuntRank) return;
            if (++count > campaign.BughuntMaxEnemies) return;
            var hasWeapon = InventoryOf(unit).Any(static item => item.Slot is "STR_LEFT_HAND" or "STR_RIGHT_HAND");
            var ruleTime = unit.UnitRule is { } unitRule ? unitRule.Stats.GetValueOrDefault("tu") : 0;
            if (hasWeapon && unit.Morale >= campaign.BughuntLowMorale && unit.TimeUnits <= ruleTime * campaign.BughuntTimeUnitsLeft / 100) return;
        }
        BughuntMode = true;
    }

    /// <summary>
    /// What stops <see cref="StartFirstTurn"/> before it changes anything: a new-turn or recovery script the rules bind (the
    /// reference runs them; script bindings in battle are branch 8's), with the script families a running battle's commands refuse
    /// (<see cref="ScriptRefusal"/>), the health recovery a hit reads among them.
    /// </summary>
    internal CampaignReason? FirstTurnRefusal(RuntimeContent content, BattleRestoreCampaign campaign)
    {
        if (NewTurnScriptRefusal(content) is { } newTurn) return newTurn;
        if (ReturnFromMissionScriptRefusal(content) is { } returning) return returning;
        if (AutoCombatRefusal(content) is { } autoCombat) return autoCombat;
        if (FixedOptionRefusal(content) is { } fixedOption) return fixedOption;
        var reachable = ReachableRules(content.RuntimeRules);
        if (VisibilityScriptRefusal(content, reachable.Armors) is { } visibility) return visibility;
        if (VoxelDataFault() is not null) return BattleFlowReasons.LineOfFireDataInvalid;
        if (CombatScriptRefusal(content, reachable) is { } combat) return combat;
        if (HealthRecoveryScriptRefusal(content, reachable.Armors, campaign.Soldiers) is { } health) return health;
        // (Any side's unit wakes up; only X-COM's live units prepare their first turn.)
        return RecoveryScriptRefusal(content, campaign, static unit => unit.OriginalFaction == BattleFaction.Player && !unit.IsOut) ??
            CreationScriptRefusal(content, reachable);
    }

    /// <summary>
    /// The time and energy recovery scripts (the armor's and the soldier bonuses' bonuses written as code, and the global events) run for a unit that
    /// wakes up (<c>reviveUnconsciousUnits(false)</c> recovers a small unconscious unit's time units as a unit of the new turn does) and for a unit
    /// <paramref name="preparesTurn"/> says starts a turn (with <paramref name="allStats"/>, its health, mana, morale and stun recovery scripts too);
    /// the reference runs them and script bindings in battle are branch 8's.
    /// </summary>
    private CampaignReason? RecoveryScriptRefusal(RuntimeContent content, BattleRestoreCampaign campaign, Func<BattleUnit, bool> preparesTurn,
        bool allStats = false, bool wakesUnconscious = true)
    {
        foreach (var unit in _units)
        {
            var wakes = wakesUnconscious && unit.ArmorSize == 1 && unit.Status == BattleUnitStatus.Unconscious && !unit.IsOutThresholdExceeded;
            var starts = preparesTurn(unit);
            if (!wakes && !starts) continue;
            // (The coefficient form is evaluated natively; only a bonus written as code, or a global event of the parser, is a script.)
            var armorRecovery = ArmorOf(unit).StatBonuses.Recovery;
            if (HasEventPlan(content, "timeRecoveryBonusStats") || HasEventPlan(content, "energyRecoveryBonusStats") ||
                armorRecovery.Time.IsScript || armorRecovery.Energy.IsScript)
                return BattleFlowReasons.TurnRecoveryScriptUnsupported;
            // A unit that starts a turn also recovers health, mana, morale and stun (updateUnitStats(false, true)).
            var rests = allStats && starts;
            if (rests && (armorRecovery.HasScript || RecoveryEventRefusal(content)))
                return BattleFlowReasons.TurnRecoveryScriptUnsupported;
            if (unit.SoldierId is { } soldierId && campaign.Soldiers(soldierId) is { } soldier)
                foreach (var bonus in CampaignState.SoldierBonuses(soldier.Personal, RequiredRules))
                {
                    // Every bonus of a soldier runs the soldier recovery events of the time and energy it recovers (getTimeRecovery, getEnergyRecovery).
                    if (HasEventPlan(content, "timeSoldierRecoveryBonusStats") || HasEventPlan(content, "energySoldierRecoveryBonusStats"))
                        return BattleFlowReasons.TurnRecoveryScriptUnsupported;
                    var soldierRecovery = RequiredRules.SoldierBonuses[bonus].Value.Recovery;
                    if (soldierRecovery.Time.IsScript || soldierRecovery.Energy.IsScript || rests && soldierRecovery.HasScript)
                        return BattleFlowReasons.TurnRecoveryScriptUnsupported;
                }
        }
        return null;
    }

    /// <summary>
    /// The recovery scripts of the armors of units a run of <see cref="EndTurn"/> can create (a wave's, a spawn's or a zombie's, <see cref="ReachableRules"/>): such a unit
    /// was never in the units when the sides' starts were checked, and it starts its turns as any other unit does.
    /// </summary>
    private CampaignReason? ReachableArmorRecoveryRefusal(RuntimeContent content)
    {
        var rules = content.RuntimeRules;
        foreach (var id in ReachableRules(rules).Armors)
            if (rules.TryGetBattleArmor(id, out var armor) && armor.StatBonuses.Recovery.HasScript)
                return BattleFlowReasons.TurnRecoveryScriptUnsupported;
        return null;
    }

    /// <summary>
    /// A successful mind control recovers the victim's time units and energy as a unit of a new turn does (<c>TileEngine::psiAttack</c>'s <c>recoverTimeUnits</c>), so the recovery
    /// scripts of any unit still in play are refused before the attack runs (<see cref="RecoveryScriptRefusal"/>; the victim is not known until the target is read, and a
    /// sleeping unit is not the victim). A psi amp's use line never reaches <c>psiAttack</c>, so it is not gated.
    /// </summary>
    internal CampaignReason? MindControlRecoveryRefusal(RuntimeContent content, BattleRestoreCampaign campaign) =>
        RecoveryScriptRefusal(content, campaign, static unit => !unit.IsOut, wakesUnconscious: false);

    private static bool RecoveryEventRefusal(RuntimeContent content)
    {
        foreach (var parser in (string[])["moraleRecoveryBonusStats", "healthRecoveryBonusStats", "manaRecoveryBonusStats", "stunRecoveryBonusStats",
            "timeSoldierRecoveryBonusStats", "energySoldierRecoveryBonusStats", "moraleSoldierRecoveryBonusStats", "healthSoldierRecoveryBonusStats",
            "manaSoldierRecoveryBonusStats", "stunSoldierRecoveryBonusStats"])
            if (HasEventPlan(content, parser)) return true;
        return false;
    }

    /// <summary>A mod that fixes <c>autoCombat</c> on hands the player's units to the AI, which the battle does not run (Phase 8's, <see cref="BattleOptions.AutoCombatFixed"/>).</summary>
    internal static CampaignReason? AutoCombatRefusal(RuntimeContent content) =>
        BattleOptions.AutoCombatFixed(content.RuntimeRules.Campaign.FixedUserOptions) ? BattleFlowReasons.AutoCombatUnsupported : null;

    /// <summary>A mod that fixes a battle option to a value other than the one the rules model (<see cref="BattleOptions.UnportedFixed"/>): the battle would play the wrong rule.</summary>
    internal static CampaignReason? FixedOptionRefusal(RuntimeContent content) =>
        BattleOptions.UnportedFixed(content.RuntimeRules.Campaign.FixedUserOptions) is not null ? BattleFlowReasons.FixedOptionUnsupported : null;

    /// <summary>
    /// <c>newTurnUpdateScripts</c>' scripts (the armor's <c>newTurnUnit</c> of a unit still in play, an item's <c>newTurnItem</c> unless its owner is out of
    /// the game, and the global events of those names) run at the first turn and at every side change; the reference runs them, and script bindings in
    /// battle are branch 8's.
    /// </summary>
    internal CampaignReason? NewTurnScriptRefusal(RuntimeContent content)
    {
        if (HasEventPlan(content, "newTurnUnit") || HasEventPlan(content, "newTurnItem")) return BattleFlowReasons.NewTurnScriptUnsupported;
        foreach (var unit in _units)
        {
            if (unit.Status == BattleUnitStatus.IgnoreMe) continue;
            if (HasRuleScript(content, "armors", unit.ArmorId, "newTurnUnit")) return BattleFlowReasons.NewTurnScriptUnsupported;
        }
        foreach (var item in _items)
        {
            var owner = item.OwnerUnitId is { } id ? UnitById(id) : null;
            if (owner?.Status == BattleUnitStatus.IgnoreMe) continue;
            if (HasRuleScript(content, "items", item.ItemType, "newTurnItem")) return BattleFlowReasons.NewTurnScriptUnsupported;
        }
        return null;
    }

    /// <summary>
    /// <c>BattleUnit::postMissionProcedures</c> runs the armor's <c>returnFromMissionUnit</c> script (and the global events of that name) for each soldier who comes back from the battle,
    /// which ends in any outcome the battle reaches; script bindings in battle are branch 8's. The port ports the procedure with the script's no-op default, so a battle whose soldiers
    /// wear an armor with such a script, or whose rules bind such an event, is refused where the battle begins, at every end of turn and at an abort, and again by the debriefing.
    /// The check is deliberately wider than the call site (the reference runs the script only for a soldier who returns): it covers every soldier unit, the dead and missing too, because a refusal must come before the battle's end.
    /// </summary>
    internal CampaignReason? ReturnFromMissionScriptRefusal(RuntimeContent content)
    {
        if (HasEventPlan(content, "returnFromMissionUnit")) return BattleFlowReasons.ReturnFromMissionScriptUnsupported;
        foreach (var unit in _units)
            if (unit.SoldierId is not null && HasRuleScript(content, "armors", unit.ArmorId, "returnFromMissionUnit")) return BattleFlowReasons.ReturnFromMissionScriptUnsupported;
        return null;
    }

    /// <summary>
    /// The armor's <c>visibilityUnit</c> script (or a global event of that name) runs in <c>TileEngine::visible</c> (<see cref="BattleVisibilityScripts"/>).
    /// A script that calls a binding the script host lacks would fail in the middle of a command, after its first change, so a battle whose units wear
    /// such an armor, or whose mods bind such an event, stops here, before any change.
    /// </summary>
    internal CampaignReason? VisibilityScriptRefusal(RuntimeContent content) => VisibilityScriptRefusal(content, ReachableRules(content.RuntimeRules).Armors);

    /// <summary><see cref="VisibilityScriptRefusal(RuntimeContent)"/> for the reachable armors the caller already computed.</summary>
    internal static CampaignReason? VisibilityScriptRefusal(RuntimeContent content, HashSet<string> reachableArmors)
    {
        // The armors of the units a command can create (a zombie's conversion, a spawn) are looked at as well (ReachableRules).
        foreach (var script in BattleVisibilityScripts.Programs(content, reachableArmors))
            foreach (var binding in script.Program.Bindings)
                if (!BattleScriptBindings.IsBound(binding)) return BattleFlowReasons.VisibilityScriptBindingUnsupported;
        return null;
    }

    internal static bool HasRuleScript(RuntimeContent content, string section, string id, string parser) =>
        content.Scripts.Any(artifact => artifact.OwnerSection == section && artifact.OwnerId == id && artifact.ParserName == parser);

    internal static bool HasEventPlan(RuntimeContent content, string parser) =>
        content.EventPlans.Any(plan => plan.ParserName == parser && plan.Plan.Count != 0);

    /// <summary>
    /// SavedBattleGame::startFirstTurn: the ground items of the selected unit's tile (the craft inventory tile, <see cref="TileOf"/>)
    /// go to random storage tiles (a base defense), the units are put back on their tiles, the unit standing on that tile is selected, every live X-COM
    /// unit prepares its first turn, the turn is 1, and the unconscious that wake up revive and the infected turn into their spawn units. The
    /// new-turn scripts are refused beforehand (<see cref="FirstTurnRefusal"/>). Without a selected unit on the map (a null dereference in the reference) the
    /// inventory-tile steps are skipped (ADR 0039).
    /// </summary>
    internal void StartFirstTurn(RuntimeContent content, BattleRestoreCampaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        var random = Random;
        var equipment = new UnitEquipment(this, content.RuntimeRules, Seedless);
        var selected = SelectedUnitId is { } id ? UnitById(id) : null;
        var inventoryTile = selected is null ? null : TileOf(selected);
        if (inventoryTile is { } tile) RandomizeItemLocations(tile, random);
        ResetUnitTiles();
        if (inventoryTile is { } pile && Map.UnitAt(Map.TileIndex(pile)) is { } standing) SelectedUnitId = standing;
        foreach (var unit in _units)
            if (unit.OriginalFaction == BattleFaction.Player && !unit.IsOut) PrepareNewTurn(unit, equipment, campaign, fullProcess: false);
        Turn = 1;
        Phase = BattlePhase.InProgress;
        // newTurnUpdateScripts (the scripts themselves are refused beforehand): the unconscious that wake up, and the infected that turn.
        ReviveUnconsciousUnits(noTU: false, campaign);
        ConvertInfected();
        // The falls the spawns and the inventory's gravity started run when the battlescape first thinks.
        RequeueFallingUnits();
        CloseInventory();
        ResolveFalls();
    }

    /// <summary>
    /// InventoryState's destructor, as the inventory closes: gravity on the selected unit's tile, the items' light (a flare dropped or picked
    /// up), then everyone's field of view. The falls that gravity queues are the caller's to resolve.
    /// </summary>
    internal void CloseInventory()
    {
        ApplyGravity(SelectedUnitId is { } chosen ? UnitById(chosen)?.Position : null);
        CalculateLighting(BattleLightLayer.Items);
        RecalculateFov();
    }

    /// <summary>
    /// SavedBattleGame::randomizeItemLocations: the inventory tile leaves the storage space for good (an endless loop
    /// otherwise), and each ground item on it goes to a storage tile drawn at random.
    /// </summary>
    private void RandomizeItemLocations(BattlePosition tile, IRandomSource random)
    {
        StorageSpace = [.. StorageSpace.Where(position => position != tile)];
        if (StorageSpace.Count == 0) return;
        foreach (var item in ItemsOnTile(tile).ToArray())
        {
            AddToTile(item, StorageSpace[random.NextInclusive(0, StorageSpace.Count - 1)]);
        }
    }

    /// <summary>SavedBattleGame::resetUnitTiles: a unit that is not out stands on its tiles; X-COM's units are visible.</summary>
    private void ResetUnitTiles()
    {
        foreach (var unit in _units)
        {
            unit.InventoryTile = null;
            if (!unit.IsOut && unit.Position is { } position)
            {
                foreach (var covered in BattleMap.Footprint(position, unit.ArmorSize)) Map.SetUnitAt(Map.TileIndex(covered), unit.Id);
                // setTile ends with updateTileFloorState.
                UpdateTileFloorState(unit);
            }
            if (unit.Faction == BattleFaction.Player) unit.SetSpottedBy(BattleFaction.Player, true);
        }
        IsBeforeGame = false;
    }

}

internal sealed partial class BattleUnit
{
    /// <summary>BattleUnit::isOutThresholdExceed: no health left, or no more than the stun.</summary>
    public bool IsOutThresholdExceeded => Health <= 0 || Health <= StunLevel;
}
