using System.Collections.ObjectModel;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

internal sealed partial record BattleOptions
{
    /// <summary>These options with the switches of <paramref name="before"/>: a change of the host's options, or the next stage, sets no player's.</summary>
    internal BattleOptions KeepingAutoCombat(BattleOptions before) =>
        this with { Pathing = Pathing with { AutoCombat = before.Pathing.AutoCombat, AutoCombatSwitches = before.Pathing.AutoCombatSwitches } };
}

/// <summary>
/// <c>autoCombat</c> (Phase 8 branch 4 S18, ADR 0056): the AI plays the units of a player whose switch is on. The rules are those of the AI's own turn (<see cref="HandleAi"/>); what differs is the run: one think for each
/// command, over the units of the slot that sent it.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>The player whose units the AI plays in the step that runs, and whether his selection is the saved one.</summary>
    private BattleController? _autoCombat;
    private bool _autoCombatSaves;

    /// <summary>
    /// <c>_AIActionCounter</c> and <c>_playedAggroSound</c> of each slot. As in the reference, the counter of a unit that went out in its own action goes on for the next one
    /// (<c>popState</c> starts it over only on the other sides).
    /// </summary>
    private readonly Dictionary<int, (int Counter, bool Cried)> _autoCombatRuns = [];

    private bool AutoCombatDefaultOf(BattleFaction original) => original == BattleFaction.Player ? Options.AutoCombatDefaultHwp : Options.AutoCombatDefaultMindControl;

    /// <summary>The generator reads the options once its units stand.</summary>
    internal void DeriveAutoCombatDefaults()
    {
        foreach (var unit in _units)
            if (unit.SoldierId is null) unit.AllowAutoCombat = AutoCombatDefaultOf(unit.OriginalFaction);
    }

    /// <summary>The constructor of <c>BattlescapeGame</c>, for a new battle, its next stage and a loaded one.</summary>
    internal IReadOnlyList<ICampaignEvent> AutoCombatOpens() => Options.AutoCombatEachCombat ? [] : TurnOffAutoCombat();

    /// <summary><c>BattlescapeGame::endTurn</c>, at X-COM's new turn.</summary>
    private void AutoCombatTurnStarts()
    {
        _autoCombatRuns.Clear();
        if (!Options.AutoCombatEachTurn) TurnOffAutoCombat();
    }

    /// <summary>Every player hears it, also one whose switch was off: his client may have an "on" that it has not sent yet, and the reference turns that off too.</summary>
    private List<ICampaignEvent> TurnOffAutoCombat()
    {
        var told = new List<ICampaignEvent>();
        var slots = new SortedSet<int>();
        foreach (var unit in _units)
            if (IsXcoms(unit) && unit.Controller.Kind == BattleControllerKind.Player) slots.Add(unit.Controller.PlayerSlot);
        foreach (var slot in slots) told.Add(new AutoCombatChanged(slot, false));
        if (Options.Pathing is not { AutoCombat: false, AutoCombatSwitches.Count: 0 }) SetAutoCombatSwitches(false, ReadOnlyDictionary<int, bool>.Empty);
        foreach (var raised in told) Events.Add(raised);
        return told;
    }

    private void SetAutoCombatSwitches(bool start, IReadOnlyDictionary<int, bool> switches)
    {
        Options = Options with { Pathing = Options.Pathing with { AutoCombat = start, AutoCombatSwitches = switches } };
        MarkChanged();
    }

    private static bool IsXcoms(BattleUnit unit) => unit.OriginalFaction == BattleFaction.Player || unit.Faction == BattleFaction.Player;

    /// <summary>The switch is an option in the reference, so it needs no unit and no turn, only the battlescape.</summary>
    internal CampaignReason? SwitchAutoCombat(int unitId, bool on)
    {
        if (Phase == BattlePhase.Briefing) return BattleSelectionReasons.Unavailable;
        if (UnitById(unitId) is not { Controller: { Kind: BattleControllerKind.Player, PlayerSlot: var slot } } unit || !IsXcoms(unit)) return BattleSelectionReasons.UnitUnknown;
        if (Options.Pathing.AutoCombatOf(unit.Controller) == on) return null;
        SetAutoCombatSwitches(Options.Pathing.AutoCombat, new Dictionary<int, bool>(Options.Pathing.AutoCombatSwitches) { [slot] = on }.AsReadOnly());
        Events.Add(new AutoCombatChanged(slot, on));
        return null;
    }

    internal CampaignReason? SetUnitAutoCombat(int unitId, bool? allowed, bool? leeroyJenkins)
    {
        if (SelectionUnit(unitId, out var unit) is { } refusal) return refusal;
        if (allowed is { } allows) unit!.AllowAutoCombat = allows;
        if (leeroyJenkins is { } leeroy) unit!.LeeroyJenkins = leeroy;
        MarkChanged();
        Events.Add(new UnitAutoCombatChanged(unitId, unit!.AllowAutoCombat, IsLeeroyJenkins(unit)));
        return null;
    }

    internal BattleAutoCombatView? AutoCombatView(BattleViewer viewer)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        if (viewer.Faction != BattleFaction.Player) return null;
        return new(Options.Pathing.AutoCombatOf(BattleController.Human(viewer.PlayerSlot)), Options.Pathing.AutoCombatControlPerUnit,
            [.. _units.Where(unit => !unit.IsOut && IsOfSlot(unit, viewer)).Select(unit =>
                new BattleAutoCombatUnit(unit.Id, unit.AllowAutoCombat, IsLeeroyJenkins(unit), BattleSight.IsAiControlled(unit), AutoCombatNameOf(unit), RankOf(unit)))]);
    }

    /// <summary>The length to which <c>SoldiersAIState</c> cuts a soldier's name with its stat string.</summary>
    private const int AutoCombatNameLength = 19;

    private BattleUnitNameView AutoCombatNameOf(BattleUnit unit) => unit.SoldierId is { } id && CampaignLink?.SoldierOf(id) is { } soldier
        ? new(SoldierNames.WithStats(soldier, RequiredRules, StatStringPsi(), AutoCombatNameLength), "") : DisplayNameOf(unit);

    /// <summary><c>BattleUnit::getRankString</c>.</summary>
    private string RankOf(BattleUnit unit) => unit.SoldierId is { } id ? CampaignLink?.DescribeSoldier(id)?.Rank ?? "" : unit.UnitRule?.Rank ?? "";

    /// <summary>What stops <see cref="RunAutoCombat"/>: <c>think</c>'s own condition.</summary>
    internal CampaignReason? AutoCombatRefusal(int unitId, bool selected)
    {
        BattleUnit? unit;
        if ((selected ? SelectionUnit(unitId, out unit) : Sender(unitId, out unit)) is { } refusal) return refusal;
        if (unit!.Controller.Kind != BattleControllerKind.Player) return BattleSelectionReasons.UnitUnknown;
        if (!Options.Pathing.AutoCombatOf(unit.Controller)) return BattleFlowReasons.AutoCombatOff;
        return selected && !BattleSight.IsAiControlled(unit) ? BattleFlowReasons.AutoCombatUnitPlayed : null;
    }

    /// <summary>
    /// <c>BattlescapeGame::think</c> on X-COM's turn for the player of the unit (<see cref="PlayAutoCombat"/>). When no unit of his is left, and none of another player's, the end of the turn is requested, which the
    /// caller runs. (<c>_debugPlay</c>, which goes on in the debug mode instead, is Phase 8 branch 11's.)
    /// </summary>
    internal void RunAutoCombat(int unitId, bool selected)
    {
        var unit = UnitById(unitId)!;
        var player = unit.Controller;
        var saves = WritesSavedSelection(unit);
        var kept = SelectedUnitId;
        // A reaction asks for the selected unit, which the AI's selection changes.
        _commandActor = null;
        EndSkillAims(player);
        var (counter, cried) = (_aiActionCounter, _playedAggroSound);
        (_aiActionCounter, _playedAggroSound) = _autoCombatRuns.GetValueOrDefault(player.PlayerSlot);
        (_autoCombat, _autoCombatSaves) = (player, saves);
        SelectedUnitId = selected ? unitId : null;
        try
        {
            var ends = false;
            ResetUnitHitStates();
            if (!selected)
            {
                var first = SelectPlayerUnit(null, 1, checkReselect: true, setReselect: false, checkInventory: false);
                SelectAiUnit(first, centers: false);
                ends = first is null;
            }
            else if (!HandlePanickingUnit(unit, aiTurn: true)) ends = HandleAi(unit);
            if (ends && !_units.Any(other => other.Controller.Kind == BattleControllerKind.Player && other.Controller != player && IsSelectable(other, Side, true, false)))
            {
                // (what falls now falls in the next turn, as statePushBack(0) ends this one at once)
                EndTurnRequested = true;
            }
            else
            {
                RunStates();
                ResolveFalls(raise: true);
            }
        }
        finally
        {
            _autoCombatRuns[player.PlayerSlot] = (_aiActionCounter, _playedAggroSound);
            (_aiActionCounter, _playedAggroSound) = (counter, cried);
            _autoCombat = null;
            if (!saves) SelectedUnitId = kept is { } id && UnitById(id) is { IsOut: false } still && still.Faction == Side ? id : null;
        }
        MarkChanged();
    }

    /// <summary><c>popState</c>'s warning of an X-COM unit's action, which a player's own command is refused with.</summary>
    private void WarnOf(BattleUnit unit, CampaignReason? refusal) => WarnOf(unit, refusal?.TextKey ?? "");

    private void WarnOf(BattleUnit unit, string message)
    {
        if (_autoCombat is not null && unit.Faction == BattleFaction.Player && message.Length != 0) Events.Add(new AiActionStopped(unit.Id, message));
    }
}

internal sealed partial class BattleRuntime
{
    /// <summary>Refused before anything changes also when the end of the turn, which the step may lead to, would be (<see cref="BattleState.EndTurnRefusal"/>). A battle with no campaign link keeps the request for the end.</summary>
    private CampaignCommandResult PlayAutoCombat(PlayAutoCombat command)
    {
        if (State.AutoCombatRefusal(command.UnitId, command.Selected) is { } refusal) return Blocked(refusal);
        var campaign = Link?.Campaign;
        var link = campaign is null ? null : BattleRestoreCampaign.From(campaign);
        if (link is not null && State.EndTurnRefusal(command.UnitId, link) is { } stops) return Blocked(stops);
        State.RunAutoCombat(command.UnitId, command.Selected);
        if (link is not null) RunRequestedEndTurns(link);
        return new CampaignCommandResult([]);
    }
}
