using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// Selection and the battlescape queries (Phase 7 branch 3 S5): <c>SavedBattleGame::selectPlayerUnit</c>,
/// <c>selectNextPlayerUnitByDistance</c>, <c>BattleUnit::isSelectable</c>, <c>BattlescapeState::btnNextSoldierClick</c>,
/// <c>btnNextStopLClick</c>, <c>btnNextStopMClick</c>, <c>btnNextStopRClick</c> and <c>updateSoldierInfo</c>,
/// <c>BattlescapeGame::primaryAction</c>'s unit selection, and what <c>Map::drawTerrain</c> draws of a tile.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>The selection is open after the briefing, on the player side's turn (<c>BattlescapeState::allowButtons</c>; nothing is ever busy here).</summary>
    internal CampaignReason? SelectionAvailable(bool inventoryWalk = false) =>
        Phase == BattlePhase.Briefing || Side != BattleFaction.Player || Phase == BattlePhase.Inventory && !inventoryWalk
            ? BattleSelectionReasons.Unavailable : null;

    internal BattleUnit? UnitById(int id) => _unitsById.GetValueOrDefault(id);

    /// <summary>BattleUnit::hasInventory: the unit's armor has an inventory.</summary>
    private static bool HasInventory(BattleUnit unit) =>
        unit.Armor?.Battle is { } armor && armor.HasInventory;

    /// <summary>BattleUnit::isSelectable.</summary>
    private static bool IsSelectable(BattleUnit unit, BattleFaction side, bool checkReselect, bool checkInventory) =>
        unit.Faction == side && !unit.IsOut && (!checkReselect || !unit.DontReselect) && (!checkInventory || HasInventory(unit));

    /// <summary>
    /// The slot whose selection is the saved one (ADR 0039): the lowest human slot among the units that are on the side on turn now
    /// (X-COM's in single player; a unit another side holds counts for its holder's side, as in <see cref="IsHumanSide"/>), or -1 when no human controls one.
    /// </summary>
    internal int WritingSlot()
    {
        var slot = -1;
        foreach (var unit in _units)
            if (unit.Faction == Side && unit.Controller.Kind == BattleControllerKind.Player && (slot < 0 || unit.Controller.PlayerSlot < slot))
                slot = unit.Controller.PlayerSlot;
        return slot;
    }

    internal bool WritesSavedSelection(BattleUnit unit) =>
        unit.Controller.Kind == BattleControllerKind.Player && unit.Controller.PlayerSlot == WritingSlot();

    /// <summary>
    /// SavedBattleGame::selectPlayerUnit: from <paramref name="from"/> (the selected unit) the next unit in the list direction that
    /// <c>isSelectable</c>, wrapping around. Coming back to the start returns the unit itself, or nothing when it may not be reselected.
    /// Nothing is changed but the <c>dontReselect</c> flag of <paramref name="from"/> when <paramref name="setReselect"/>.
    /// With <paramref name="heldBy"/> only the units of that controller are taken.
    /// </summary>
    private BattleUnit? SelectPlayerUnit(BattleUnit? from, int direction, bool checkReselect, bool setReselect, bool checkInventory, BattleController? heldBy = null)
    {
        var selected = from;
        if (selected is not null && setReselect) selected.DontReselect = true;
        if (_units.Count == 0) return null;
        var begin = direction > 0 ? 0 : _units.Count - 1;
        var end = direction > 0 ? _units.Count - 1 : 0;
        var index = selected is null ? _units.Count : _units.IndexOf(selected);
        if (index < 0) index = _units.Count;
        do
        {
            // No unit selected: start at the beginning, which the loop condition then tests (the reference's `continue`).
            if (index == _units.Count)
            {
                index = begin;
                continue;
            }
            index = index != end ? index + direction : begin;
            // Back where it started: no other unit; the selection stays unless it may not be reselected.
            if (ReferenceEquals(_units[index], selected))
            {
                if (checkReselect && selected!.DontReselect) selected = null;
                return selected;
            }
            if (selected is null && index == begin) return null;
        }
        while (!IsSelectable(_units[index], Side, checkReselect, checkInventory) || !AiThinksFor(_units[index]) || heldBy is { } holder && _units[index].Controller != holder);
        return _units[index];
    }

    /// <summary>
    /// SavedBattleGame::selectNextPlayerUnitByDistance: the selectable unit nearest to <paramref name="from"/> (squared distance in
    /// three dimensions; ties go to the list order, which <c>std::sort</c> leaves open), of the same controller. With <paramref name="setReselect"/> the
    /// selection is first dropped, so none is left when no unit is a candidate.
    /// </summary>
    private BattleUnit? SelectPlayerUnitByDistance(BattleUnit from, bool checkReselect, bool setReselect, bool checkInventory)
    {
        BattleUnit? selected = from;
        if (setReselect)
        {
            from.DontReselect = true;
            selected = null;
        }
        BattleUnit? best = null;
        var bestDistance = 0;
        foreach (var unit in _units)
        {
            if (ReferenceEquals(unit, selected) || !IsSelectable(unit, Side, checkReselect, checkInventory) || unit.Controller != from.Controller) continue;
            var distance = DistanceSquared(from, unit);
            if (best is null || distance < bestDistance)
            {
                best = unit;
                bestDistance = distance;
            }
        }
        return best ?? selected;
    }

    private static int DistanceSquared(BattleUnit left, BattleUnit right)
    {
        var a = left.Position ?? left.SavedPosition;
        var b = right.Position ?? right.SavedPosition;
        return (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z);
    }

    /// <summary>The unit a selection command starts from: a live unit of the side on turn.</summary>
    internal CampaignReason? SelectionUnit(int unitId, out BattleUnit? unit, bool inventoryWalk = false)
    {
        unit = null;
        if (SelectionAvailable(inventoryWalk) is { } closed) return closed;
        var found = UnitById(unitId);
        if (found is null || found.Faction != Side || found.IsOut) return BattleSelectionReasons.UnitUnknown;
        unit = found;
        _commandActor = found;
        return null;
    }

    /// <summary>The primary action's selection: a unit of the side on turn that is on the map becomes the selection.</summary>
    internal CampaignReason? Select(int unitId, out bool saved)
    {
        saved = false;
        if (SelectionUnit(unitId, out var unit) is { } refusal) return refusal;
        if (unit!.Position is null) return BattleSelectionReasons.UnitUnknown;
        saved = WritesSavedSelection(unit);
        if (saved) SelectedUnitId = unit.Id;
        MarkChanged();
        return null;
    }

    /// <summary>
    /// Next or previous soldier among the units of the unit's own slot, also for a player that holds more than one (ADR 0039), the saved selection written when that slot is the writing one. The inventory's
    /// walk (<paramref name="inventoryOnly"/>) hands the open inventory on (ADR 0056), and from a unit that may be selected it always has a result: the unit itself when there is no other. The walk of a unit's page
    /// (<paramref name="includeStopped"/>) does not check the reselect flag either.
    /// </summary>
    internal CampaignReason? SelectAdjacent(int unitId, bool backwards, bool inventoryOnly, bool includeStopped, out BattleUnit? result, out bool saved)
    {
        result = null;
        saved = false;
        if (SelectionUnit(unitId, out var from, inventoryOnly) is { } refusal) return refusal;
        saved = WritesSavedSelection(from!);
        result = SelectPlayerUnit(from, backwards ? -1 : 1, checkReselect: !inventoryOnly && !includeStopped, setReselect: false, checkInventory: inventoryOnly,
            heldBy: from!.Controller);
        if (saved) SelectedUnitId = result?.Id;
        MarkChanged();
        return null;
    }

    /// <summary>"Next and stop": the unit becomes the undo unit and may not be reselected; the next unit by list order or distance is selected.</summary>
    internal CampaignReason? Skip(int unitId, bool byDistance, out BattleUnit? result, out bool saved)
    {
        result = null;
        saved = false;
        if (SelectionUnit(unitId, out var from) is { } refusal) return refusal;
        saved = WritesSavedSelection(from!);
        if (saved) UndoUnitId = from!.Id;
        result = byDistance
            ? SelectPlayerUnitByDistance(from!, checkReselect: true, setReselect: true, checkInventory: false)
            : SelectPlayerUnit(from, 1, checkReselect: true, setReselect: true, checkInventory: false, heldBy: from!.Controller);
        if (saved) SelectedUnitId = result?.Id;
        MarkChanged();
        return null;
    }

    /// <summary>
    /// <c>btnVisibleUnitClick</c>'s right click: the selectable unit of the unit's own slot that sees the target with the most time units left (a percent
    /// of its base time units) is selected; none that sees it is a refusal (the reference does nothing).
    /// </summary>
    internal CampaignReason? SelectSpotter(int unitId, int targetId, out BattleUnit? result, out bool saved)
    {
        result = null;
        saved = false;
        if (SelectionUnit(unitId, out var from) is { } refusal) return refusal;
        if (UnitById(targetId) is not { } target || !IsShownTo(Side, target)) return BattleSelectionReasons.UnitUnknown;
        var spotter = _units
            .Where(unit => IsSelectable(unit, Side, false, false) && unit.Controller == from!.Controller && unit.HasVisibleUnit(target))
            .OrderByDescending(static unit => unit.Stats.TimeUnits > 0 ? unit.TimeUnits * 100 / unit.Stats.TimeUnits : 0)
            .FirstOrDefault();
        if (spotter is null) return BattleSelectionReasons.NoSpotter;
        if (Select(spotter.Id, out saved) is { } failed) return failed;
        result = spotter;
        return null;
    }

    /// <summary>The undo unit of the saved selection, when it can be selected again (<c>isSelectable(side, false, false)</c>).</summary>
    internal BattleUnit? UndoCandidate() =>
        UndoUnitId is { } id && UnitById(id) is { } unit && IsSelectable(unit, Side, false, false) ? unit : null;

    internal CampaignReason? ReselectSkipped(int unitId)
    {
        if (SelectionAvailable() is { } closed) return closed;
        if (UndoCandidate() is not { } candidate || candidate.Id != unitId) return BattleSelectionReasons.NothingToUndo;
        candidate.DontReselect = false;
        SelectedUnitId = candidate.Id;
        UndoUnitId = null;
        MarkChanged();
        return null;
    }

    // ---- Queries -------------------------------------------------------------------------------------------------------------

    private bool IsViewersSide(BattleViewer viewer) => Enum.IsDefined(viewer.Faction) ? viewer.Faction == Side : throw new ArgumentOutOfRangeException(nameof(viewer));

    /// <summary>The unit is on the viewer's side and the viewer's slot commands it.</summary>
    private static bool IsOfSlot(BattleUnit unit, BattleViewer viewer) => unit.Faction == viewer.Faction && unit.Controller == BattleController.Human(viewer.PlayerSlot);

    internal BattleSelectionView SelectionView(BattleViewer viewer)
    {
        var own = IsViewersSide(viewer) && Phase != BattlePhase.Briefing;
        int? selected = own && SelectedUnitId is { } id && UnitById(id) is { } chosen && IsOfSlot(chosen, viewer) ? id : null;
        int? undo = own && UndoCandidate() is { } skipped && IsOfSlot(skipped, viewer) ? skipped.Id : null;
        var selectable = own
            ? _units.Where(unit => IsSelectable(unit, Side, true, false) && IsOfSlot(unit, viewer)).Select(static unit => unit.Id).ToArray()
            : [];
        return new BattleSelectionView(selected, undo, selectable, own ? WritingSlot() : -1, Revision, own ? ReserveKind : BattleReserveKind.None, own && KneelReserved);
    }

    internal BattleLegalActions? LegalActions(BattleViewer viewer, int unitId)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        var unit = UnitById(unitId);
        if (unit is null || unit.Faction != viewer.Faction || unit.IsOut) return null;
        var actions = new List<BattleActionKind>();
        var others = new List<int>();
        if (Phase == BattlePhase.Inventory && Side == viewer.Faction && Side == BattleFaction.Player)
        {
            // The pre-battle inventory only walks the units that have an inventory.
            actions.Add(BattleActionKind.SelectNextInventoryUnit);
            actions.Add(BattleActionKind.SelectPreviousInventoryUnit);
        }
        else if (Phase == BattlePhase.InProgress && Side == viewer.Faction && Side == BattleFaction.Player)
        {
            actions.Add(BattleActionKind.SelectNextInventoryUnit);
            actions.Add(BattleActionKind.SelectPreviousInventoryUnit);
            actions.Add(BattleActionKind.SelectNextUnit);
            actions.Add(BattleActionKind.SelectPreviousUnit);
            actions.Add(BattleActionKind.SkipUnit);
            actions.Add(BattleActionKind.SkipUnitByDistance);
            if (UndoCandidate() is { } skipped && IsOfSlot(skipped, viewer)) actions.Add(BattleActionKind.ReselectSkippedUnit);
            // btnInventoryClick: a selected unit whose armor has an inventory.
            if (Inventory.Available(unitId, out _) is null) actions.Add(BattleActionKind.OpenInventory);
            // The movement buttons and clicks (S10): what each lists is what the command can start; the time units it needs are the command's refusal.
            if (unit.Position is not null)
            {
                actions.Add(BattleActionKind.Turn);
                if (AllowsKneeling(unit) && !unit.Floating) actions.Add(BattleActionKind.Kneel);
                if (ArmorOf(unit).AllowsMoving) actions.Add(BattleActionKind.Walk);
                if (UpDownLegal(unit, up: true)) actions.Add(BattleActionKind.MoveUp);
                if (UpDownLegal(unit, up: false)) actions.Add(BattleActionKind.MoveDown);
            }
            foreach (var other in _units)
                if (other.Id != unitId && IsOfSlot(other, viewer) && !other.IsOut && other.Position is not null) others.Add(other.Id);
        }
        return new BattleLegalActions(unitId, actions, others);
    }

    /// <summary>The stun level, as a percentage of the health left, from which a standing unit is shown as about to pass out.</summary>
    private const int PassingOutPercent = 75;

    internal BattleUnitInfo? UnitInfo(BattleViewer viewer, int unitId)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        var unit = UnitById(unitId);
        if (unit is null || unit.Faction != viewer.Faction || unit.IsOut) return null;
        BattleTileItemView? Hand(bool right) => Inventory.HandItem(unit, right) is { } held ? new BattleTileItemView(held.Id, held.ItemType) : null;
        // updateSoldierInfo: the units this unit sees (its visible-unit list, in order), then the hostile units any unit of its side sees.
        var direct = unit.VisibleUnits;
        var visible = direct.Concat(_units.Where(other => other.OriginalFaction == BattleFaction.Hostile && !other.IsOut &&
                (viewer.Faction == BattleFaction.Player || other.Faction != viewer.Faction) && IsShownTo(viewer.Faction, other) && !direct.Contains(other.Id))
            .Select(static other => other.Id)).ToArray();
        // updateSoldierInfo's wounded list: units under the player's control (the unconscious too) with fatal wounds; burning ones are the
        // client's option (oxceShowBurningAsWounded).
        var indicated = _units.Where(other => other.Faction == viewer.Faction && other.Status is not (BattleUnitStatus.Dead or BattleUnitStatus.IgnoreMe) && !other.DisableIndicators).ToArray();
        var wounded = indicated.Where(static other => other.FatalWounds.Sum() > 0).Select(static other => other.Id).ToArray();
        var burning = indicated.Where(static other => other.Fire > 0).Select(static other => other.Id).ToArray();
        // Its two lists of units about to pass out: the first asks for the side that a unit came with, the second for the one it is on.
        var passingOut = _units.Where(other => other.OriginalFaction == viewer.Faction && other.Status == BattleUnitStatus.Unconscious && !other.DisableIndicators && HasNegativeHealthRegen(other))
            .Concat(_units.Where(other => other.Faction == viewer.Faction && other is { IsOut: false, Health: > 0, DisableIndicators: false } && other.StunLevel * 100 / other.Health >= PassingOutPercent));
        var soldier = unit.SoldierId is { } soldierId ? CampaignLink?.SoldierOf(soldierId) : null;
        var name = DisplayNameOf(unit);
        return new BattleUnitInfo(unit.Id, unit.SoldierId, unit.UnitType, unit.TimeUnits, unit.Stats.TimeUnits, unit.Energy, unit.Stats.Stamina,
            unit.Health, unit.Stats.Health, unit.StunLevel, unit.Morale, unit.Mana, unit.Stats.Mana, unit.Kneeled,
            Hand(right: true), Hand(right: false), visible, wounded, burning, unit.FatalWounds.Sum(),
            SpecialIconWeapon(unit) is { } icon ? new BattleTileItemView(icon.Id, icon.ItemType) : null,
            EmptyHandSpecialWeapon(unit) is { } empty ? new BattleTileItemView(empty.Id, empty.ItemType) : null,
            SpecialWeapons(unit).Select(static special => special.Id).ToArray(),
            unit.PreferredHandForReactions, unit.ReactionsDisabledForLeftHand, unit.ReactionsDisabledForRightHand,
            EmptyHandSpecialWeapon(unit, shown: true) is { } shown ? new BattleTileItemView(shown.Id, shown.ItemType) : null, HasSkills(unit), PsiButton(unit))
        {
            Name = name.Name,
            NameId = name.NameId,
            SoldierName = soldier?.Personal.Name,
            DirectlyVisibleCount = direct.Count,
            WoundedOrBurningUnitIds = [.. indicated.Where(static other => other.FatalWounds.Sum() > 0 || other.Fire > 0).Select(static other => other.Id)],
            PassingOutUnitIds = [.. passingOut.Select(static other => other.Id)],
            Soldier = SoldierLookOf(unit),
        };
    }

    internal BattleUnitStatsView? UnitStats(BattleViewer viewer, int unitId)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        return UnitById(unitId) is { IsOut: false } unit && unit.Faction == viewer.Faction ? StatsOf(unit) : null;
    }

    /// <summary>UnitInfoState::init's values.</summary>
    private BattleUnitStatsView StatsOf(BattleUnit unit)
    {
        var stats = unit.Stats;
        var psi = InventoryStats(unit);
        var mana = Rules?.Campaign.Combat is { ManaEnabled: true };
        return new(unit.Id, DisplayNameOf(unit), unit.SoldierId is { } soldier ? CampaignLink?.DescribeSoldier(soldier)?.Rank ?? "" : "", unit.TimeUnits, stats.TimeUnits, unit.Energy, stats.Stamina,
            unit.Health, stats.Health, unit.StunLevel, unit.Morale, unit.Mana, stats.Mana, unit.FatalWounds.Sum(), stats.Firing, stats.Throwing, stats.Strength, stats.Reactions, stats.Melee,
            stats.PsiStrength, stats.PsiSkill, stats.Bravery, unit.CurrentArmor[..(BattleUnit.SideUnder + 1)], unit.MaxArmor[..(BattleUnit.SideUnder + 1)])
        {
            ShowsPsiSkill = psi.ShowsPsiSkill,
            ShowsPsiStrength = psi.ShowsPsiStrength,
            HasMana = mana,
            ShowsMana = mana && ManaUnlocked(CampaignLink?.Research ?? BattleResearchGate.Everything),
        };
    }

    /// <summary><c>AlienInventoryState</c>'s constructor and <c>AlienInventory::drawItems</c>, for a unit that a click finds (<c>SavedBattleGame::selectUnit</c>) and the side sees (<c>getVisible</c>).</summary>
    internal BattleAlienInventoryView? AlienInventory(BattleViewer viewer, int unitId)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        if (UnitById(unitId) is not { IsOut: false } unit || !IsShownTo(viewer.Faction, unit)) return null;
        BattleHandItemView[] hands = [.. OrderedInventoryOf(unit).Where(item => Inventory.Section(item.Slot) is { Type: RuntimeBattleInventory.Hand })
            .Select(static item => new BattleHandItemView(item.Id, item.ItemType, item.Slot))];
        // "e.g. Sectoid Leader" or "Sectoid"; a civilian's type, and a soldier's name.
        var name = unit.OriginalFaction == BattleFaction.Neutral ? new BattleUnitNameView("", unit.UnitType)
            : unit.SoldierId is null && unit.UnitRule is { } rule && !(rule.ShowsFullNameInAlienInventory ?? RequiredRules.Campaign.AlienInventory.ShowsFullName) ? new BattleUnitNameView("", rule.Race)
            : DisplayNameOf(unit);
        return new(unit.Id, name, unit.ArmorId, unit.IsBigUnit, hands)
        {
            Soldier = SoldierLookOf(unit),
            FatalWounds = unit.DisableIndicators ? [] : [.. unit.FatalWounds],
            Burns = !unit.DisableIndicators && unit.Fire > 0,
            ItemScripts = ScriptValuesOf(viewer.Faction, hands.Select(static item => item.ItemId)),
        };
    }

    private BattleSoldierLook? SoldierLookOf(BattleUnit unit) => unit.SoldierId is { } id && CampaignLink?.SoldierOf(id) is { Personal: var personal } soldier
        ? new(soldier.SoldierType, personal.Rank, personal.Armor, personal.Gender != 0, personal.Look, personal.LookVariant) : null;

    /// <summary><c>BattleUnit::getName</c>: a soldier's name with its stat string, or its callsign while the battle shows callsigns; the string of any other unit's.</summary>
    private BattleUnitNameView DisplayNameOf(BattleUnit unit)
    {
        var soldier = unit.SoldierId is { } soldierId ? CampaignLink?.SoldierOf(soldierId) : null;
        return new(soldier is null ? "" : soldier.Personal.Callsign.Length != 0 && !NameDisplay ? $"\"{SoldierNames.Cut(soldier.Personal.Callsign, SoldierNames.MaximumLength)}\"" : SoldierNames.WithStats(soldier, RequiredRules, StatStringPsi()),
            soldier is not null || unit.SoldierId is not null ? "" : unit.UnitType.Contains("STR_", StringComparison.Ordinal) ? unit.UnitType : unit.UnitRule?.Race ?? "");
    }

    /// <summary>The <c>psiStrengthEval</c> of <c>Soldier::calcStatString</c>: the option, once the research of the psi laboratory is done, which it is in the debug mode.</summary>
    private bool StatStringPsi() => CampaignLink is { Campaign.Options.PsiStrengthEval: true, Research: var research } &&
        (research.DebugMode || RequiredRules.Campaign.Debriefing.PsiRequirements.All(research.IsResearched));

    /// <summary>
    /// <c>updateUiButton</c>'s psi button: the unit's psi amp special weapon unless it is the special button's one, when its rule has a panic or a use cost; <c>psiButtonAction</c> aims the panic
    /// when the panic costs time units, else the use.
    /// </summary>
    private BattlePsiButtonView? PsiButton(BattleUnit unit)
    {
        if (SpecialWeapon(unit, RuntimeBattleItem.PsiAmpBattleType) is not { } amp || amp == SpecialIconWeapon(unit)) return null;
        var costs = amp.BattleRule.ActionCosts;
        if (costs.Of(RuntimeItemActionCosts.Panic).Cost.Time > 0) return new BattlePsiButtonView(amp.Id, BattleAimKind.Panic);
        return costs.Of(RuntimeItemActionCosts.Use).Cost.Time > 0 ? new BattlePsiButtonView(amp.Id, BattleAimKind.Use) : null;
    }

    /// <summary>
    /// One level as the viewer sees it (<see cref="TileViewOf"/>).
    /// </summary>
    internal BattleLevelView? LevelView(BattleViewer viewer, int level)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        if (level < 0 || level >= Height) return null;
        var tiles = new List<BattleTileView>();
        var withItems = PlacesWithItems();
        for (var tile = Map.TileIndex(new(0, 0, level)); tile < Map.TileIndex(new(0, 0, level + 1)); tile++)
            if (TileViewOf(viewer.Faction, tile, withItems) is { } view) tiles.Add(view);
        return new BattleLevelView(level, Width, Length, Height, tiles, Revision);
    }

    /// <summary>The parts and items that the viewer's side does not know, on tiles whose floor it does not know (<see cref="BattleDarkTerrain"/>).</summary>
    internal BattleDarkTerrain DarkTerrain(BattleViewer viewer)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        var parts = new BattleDarkPart[Map.TileCount * BattleMap.PartCount];
        var items = new BattleDarkItem[Map.TileCount];
        var sight = new BattleTileSight[Map.TileCount];
        for (var tile = 0; tile < Map.TileCount; tile++)
        {
            var known = sight[tile] = SightOf(viewer.Faction, tile);
            items[tile] = BattleDarkItem.None;
            for (var part = BattleTilePart.Floor; part <= BattleTilePart.ObjectPart; part++) parts[tile * BattleMap.PartCount + (int)part] = DarkPartOf(known, tile, part);
        }
        foreach (var place in PlacesWithItems())
        {
            var tile = Map.TileIndex(place);
            items[tile] = DarkItemOf(sight[tile], tile, place);
        }
        return new BattleDarkTerrain(Array.AsReadOnly([.. Map.DataSets.Select(static set => set.Name)]), parts, items, sight);
    }

    private BattleDarkPart DarkPartOf(BattleTileSight known, int tile, BattleTilePart part) => !known.Knows(part) && Map.Part(tile, part) is { Id: >= 0, Set: >= 0 } object_
        ? new BattleDarkPart(checked((short)object_.Set), Map.IsUfoDoorOpen(tile, part), object_.Id) : BattleDarkPart.None;

    private BattleDarkItem DarkItemOf(BattleTileSight known, int tile, BattlePosition place)
    {
        if (known.FloorKnown || ItemsOnTile(place).ToList() is not { Count: > 0 } lying || TopItem(lying) is not { HasRule: true } top) return BattleDarkItem.None;
        var mark = MarkOf(top, ShownMarks);
        return Math.Max(-1, top.BattleRule.Presentation.FloorSprite) is var sprite && (sprite >= 0 || mark != BattleBodyMark.None) ? new BattleDarkItem(sprite, Map.TerrainLevel(tile), mark) : BattleDarkItem.None;
    }

    /// <summary>The tiles with a body whose mark may have changed since the last settling.</summary>
    private IEnumerable<int> TilesOfWrittenBodies() => WroteBodies
        ? _items.Where(item => item.CorpseUnitId is { } body && _unitWatch!.Written.Contains(body) && LiesAt(item) is not null).Select(item => Map.TileIndex(LiesAt(item)!.Value)) : [];

    /// <summary>
    /// Tells a watched side the black shapes that changed: what the reference draws black is what stands there now, so a wall destroyed out of sight is gone at once. (Players trust each other: ADR 0037.)
    /// </summary>
    void IBattleFieldOutput.DarkTerrainChanged(BattleFaction side, IReadOnlyCollection<int> tiles)
    {
        List<BattleDarkTile>? changed = null;
        foreach (var tile in new SortedSet<int>(tiles.Concat(_itemWatch?.Changed ?? []).Concat(TilesOfWrittenBodies())))
        {
            var known = SightOf(side, tile);
            if (known.FloorKnown) continue;
            var place = Map.PositionOf(tile);
            (changed ??= []).Add(new BattleDarkTile(place, DarkPartOf(known, tile, BattleTilePart.Floor), DarkPartOf(known, tile, BattleTilePart.WestWall), DarkPartOf(known, tile, BattleTilePart.NorthWall),
                DarkPartOf(known, tile, BattleTilePart.ObjectPart), DarkItemOf(known, tile, place)));
        }
        if (changed is not null) Events.Add(new BattleDarkTerrainChanged(side, changed.AsReadOnly()));
    }
}
