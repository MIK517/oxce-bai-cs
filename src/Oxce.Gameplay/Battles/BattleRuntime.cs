using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The battle's runtime (ADR 0038): the state, the rules, the random source, the campaign link, the hooks and the event sink a battle command needs,
/// set once when the battle is generated or restored, and the battle's own registry of commands (<see cref="Commands"/>). <see cref="CampaignBattles"/> forwards a battle
/// command to <see cref="Execute"/> once; no entry point assigns the random source or the link again. An exception in a command is a defect: it
/// faults the battle, which refuses every later command, and the host offers the last save. A command the registry does not know is a refusal.
/// </summary>
internal sealed partial class BattleRuntime
{
    private readonly Dictionary<Type, Func<IBattleCommand, CampaignCommandResult>> _commands = new(Commands.Count);

    public BattleRuntime(BattleState state, RuntimeRuleCatalog rules, IRandomSource random, IBattleCampaignLink? link,
        IBattleHooks? hooks = null, BattleOptions? options = null)
    {
        State = state ?? throw new ArgumentNullException(nameof(state));
        Rules = rules ?? throw new ArgumentNullException(nameof(rules));
        Random = random ?? throw new ArgumentNullException(nameof(random));
        Link = link;
        // Set once, here: a rule that draws or reads the campaign finds them on the state.
        if (!ReferenceEquals(state.Rules, rules)) throw new ArgumentException("The battle's rules are not the campaign's.", nameof(state));
        state.Random = random;
        state.CampaignLink = link;
        state.Hooks = hooks ?? DefaultBattleHooks.Instance;
        state.Options = options ?? BattleOptions.Default;
        foreach (var command in Commands) _commands.Add(command.Command, sent => command.Run(this, sent));
    }

    /// <summary>The user options the battle's rules read (<see cref="BattleState.Options"/> holds the same set).</summary>
    public BattleOptions Options => State.Options;

    public BattleState State { get; }

    public RuntimeRuleCatalog Rules { get; }

    /// <summary>The campaign's stream, which every rule of the battle draws from.</summary>
    public IRandomSource Random { get; }

    public IBattleCampaignLink? Link { get; }

    /// <summary>The events the rules raise, in order; a command returns what it held and empties it.</summary>
    public BattleEventSink Events => State.Events;

    public long Revision => State.Revision;

    /// <summary>What stopped the battle (the exception's description), or null while it runs.</summary>
    public string? Fault { get; private set; }

    /// <summary>
    /// Gives a trial copy of the battle what the live battle has (the campaign's stream, a link that reads what the live link reads but changes
    /// nothing, and the hooks), so both runs see the same values.
    /// </summary>
    internal void Adopt(BattleState copy)
    {
        copy.Random = Random;
        copy.CampaignLink = TrialLinkOf(Link);
        copy.Hooks = State.Hooks;
        // The copy's script host (made by the hooks its restore installed) is dropped: the live hooks make the copy its own (the campaign's one tag table is shared, so the copy's mod and skill tag writes are not kept).
        copy.ScriptHost = null;
        copy.Options = State.Options;
        copy.IsTrialCopy = true;
    }

    /// <summary>The link a trial copy of a battle with <paramref name="live"/> has: it reads what the live link reads and changes nothing.</summary>
    internal static IBattleCampaignLink? TrialLinkOf(IBattleCampaignLink? live) => live is null ? null : new TrialLink(live);

    /// <summary>The live link for a copy: the campaign's values, with the memorial left alone (a death in a trial must not reach the campaign).</summary>
    private sealed class TrialLink(IBattleCampaignLink live) : IBattleCampaignLink
    {
        public int MissionCount => live.MissionCount;

        public int Difficulty => live.Difficulty;

        public BattleResearchGate Research => live.Research;

        public CampaignState? Campaign => live.Campaign;

        public BattleSoldierDescription? DescribeSoldier(int soldierId) => live.DescribeSoldier(soldierId);

        public BattleSoldier? SoldierOf(int soldierId) => live.SoldierOf(soldierId);

        public bool ChangeSoldier(int soldierId, Func<SoldierPersonalState, SoldierPersonalState> change) => live.SoldierOf(soldierId) is not null;

        public void ChangeCampaign(Action<CampaignState> change)
        {
        }

        public void KillSoldier(int soldierId, BattleUnitKillSnapshot cause)
        {
        }

        public bool TogglePersonalLight
        {
            get => live.TogglePersonalLight;
            set { }
        }

        public BattleMapVision MapVision
        {
            get => live.MapVision;
            set { }
        }
    }

    /// <summary>Registers the handler of one more command type (exact type) for this battle alone, which the campaign does not forward (the tests' own); a second handler is a defect.</summary>
    internal void Register<TCommand>(Func<TCommand, CampaignCommandResult> handler)
        where TCommand : class, IBattleCommand
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (!_commands.TryAdd(typeof(TCommand), command => handler((TCommand)command)))
            throw new InvalidOperationException($"Battle command '{typeof(TCommand).Name}' has more than one handler.");
    }

    /// <summary>
    /// Runs a battle command: a faulted battle and an unknown command are refused before anything changes; an exception faults the battle.
    /// The sink starts empty, and what the command raised is what it returns (a refusal returns its reason alone). A command that the open inventory of the sending slot does not
    /// stay open over closes it first (<see cref="ClosingInventory"/>).
    /// </summary>
    public CampaignCommandResult Execute(IBattleCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (Fault is not null) return Blocked(BattleHostReasons.Faulted);
        if (!_commands.ContainsKey(command.GetType())) return Blocked(BattleHostReasons.UnknownCommand);
        return InventoryClosedBy(command) is { } opened ? ClosingInventory(opened, command) : Run(command);
    }

    private CampaignCommandResult Run(IBattleCommand command) => Guard(() => AutoEnding(_commands[command.GetType()], command));

    /// <summary>
    /// A command of a battle with <c>battleAutoEnd</c> on: refused before anything changes when the end of the turn it may lead to would be refused (<see cref="BattleState.AutoEndRefusal"/>),
    /// and followed by that end of the turn when the command asked for it (<c>requestEndTurn</c> from <c>autoEndBattle</c> waits for the list of states to run dry, which a command's own run
    /// has done by now). A battle with no campaign link keeps the request.
    /// </summary>
    private CampaignCommandResult AutoEnding(Func<IBattleCommand, CampaignCommandResult> handler, IBattleCommand command)
    {
        var campaign = Link?.Campaign;
        var watching = State.Options.AutoEnd && State.Phase == BattlePhase.InProgress && State.Side == BattleFaction.Player && !State.IsTrialCopy && campaign is not null;
        var link = watching ? BattleRestoreCampaign.From(campaign!) : null;
        // (a command that cannot take a unit out or move an objective is not stopped: the abort, a selection, a reserve and the hands stay available)
        if (link is not null && !CannotEndTheMission(command) && State.AutoEndRefusal(link) is { } refusal) return Blocked(refusal);
        var result = handler(command);
        if (link is null || result.Events.Any(static raised => raised is CampaignActionBlocked)) return result;
        RunRequestedEndTurns(link);
        return result;
    }

    /// <summary>
    /// The commands that change no unit's health, status or side and no objective, so they never reach <see cref="BattleState.AutoEndBattle"/>. The exception is the inventory's close: a fall it
    /// starts can set off a proximity grenade. It is named all the same, as a close is never to be refused; an end of the turn that would be refused then stays requested.
    /// </summary>
    private static bool CannotEndTheMission(IBattleCommand command) =>
        command is Contracts.AbortMission or Contracts.SelectUnit or Contracts.SelectNextUnit or Contracts.SkipUnit or Contracts.ReselectSkippedUnit or Contracts.SelectSpotter
            or Contracts.SetAutoCombat or Contracts.SetUnitAutoCombat or Contracts.SetTimeUnitReserve or Contracts.ToggleKneelReserve or Contracts.SetNameDisplay or Contracts.SetPersonalLight or Contracts.KeepMapVision or Contracts.MarkUnit or Contracts.ClearTimeUnits or Contracts.ClearAllTimeUnits or Contracts.SetActiveHand or Contracts.ToggleHandForReactions
            or Contracts.CancelAction or Contracts.MoveInventoryItem or Contracts.AutoPlaceInventoryItem or Contracts.UseInventoryFeature or Contracts.PrimeItem or Contracts.UnprimeItem
            or Contracts.ClearInventory or Contracts.AutoEquipInventory or Contracts.ApplyInventoryLayout or Contracts.RenameSoldier
            or Contracts.SaveGlobalInventoryLayout or Contracts.LoadGlobalInventoryLayout or Contracts.SavePersonalInventoryLayout or Contracts.LoadPersonalInventoryLayout
            or Contracts.OpenInventory or Contracts.CloseInventory or Contracts.ReloadWeapon or Contracts.ReadyItem or Contracts.ClearLeftHand;

    /// <summary>
    /// The end of the turn <c>requestEndTurn</c> left once the list of states ran dry, for as long as X-COM's turn asks for it (the new turn's panics can end the mission again).
    /// </summary>
    internal void RunRequestedEndTurns(BattleRestoreCampaign link)
    {
        // (a later turn whose end would be refused keeps the request: every command is refused up front then, as the first end's would be)
        while (State is { EndTurnRequested: true, Phase: BattlePhase.InProgress, PendingOutcome: null, Side: BattleFaction.Player } && State.AutoEndRefusal(link) is null)
        {
            SettleInventories();
            State.RunEndTurn(link);
        }
    }

    /// <summary>
    /// The battlescape's constructor and the panics of a loaded battle may have asked for the end of the turn (<c>autoEndBattle</c>): the states drain, the turn ends as the reference's
    /// does before the first command. A battle whose end would be refused keeps the request (every command is refused then).
    /// </summary>
    internal void RunLoadedAutoEnd()
    {
        if (Fault is not null || Link?.Campaign is not { } campaign) return;
        if (State is not { EndTurnRequested: true, Phase: BattlePhase.InProgress, PendingOutcome: null, Side: BattleFaction.Player, IsTrialCopy: false, PanicsPending: false } || !State.Options.AutoEnd) return;
        var link = BattleRestoreCampaign.From(campaign);
        if (State.AutoEndRefusal(link) is not null) return;
        Guard(() =>
        {
            RunRequestedEndTurns(link);
            return new CampaignCommandResult([]);
        }, returnRaised: false);
    }

    /// <summary>
    /// Runs one step of the battle with the fault path: a faulted battle refuses it before anything changes, and an exception faults the battle.
    /// The campaign-side commands of the pre-battle flow (the briefing, its confirmation and the first turn) run through here too.
    /// </summary>
    internal CampaignCommandResult Guard(Func<CampaignCommandResult> run, bool returnRaised = true)
    {
        if (Fault is not null) return Blocked(BattleHostReasons.Faulted);
        Events.Clear();
        State.BeginCommand();
        try
        {
            // The changes of the map and of what the players' sides see are told only where a client gets them: not in the campaign's own steps (the pre-battle flow, the finish, a loaded battle's).
            if (returnRaised) State.WatchSight();
            var result = run();
            // The result of a step of the campaign's own is its own event alone (the pre-battle flow's hidden casualty check and falls are not shown to the client).
            if (!returnRaised)
            {
                Events.Clear();
                Events.Stamp(result.Events);
                return result;
            }
            // A command's own result carries its own events; what the rules raised along the way follows in order. A refusal returns its reason alone.
            // The result's events are stamped with who sees their units (the rules' events were stamped as they were raised), for the session's per-viewer filter.
            if (Events.Count == 0)
            {
                Events.Stamp(result.Events);
                return result;
            }
            if (result.Events.Any(static raised => raised is CampaignActionBlocked))
            {
                Events.Clear();
                return result;
            }
            Events.Stamp(result.Events);
            return new CampaignCommandResult([.. result.Events, .. Events.Drain()]);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            FaultWith(failure);
            Events.Clear();
            return Blocked(BattleHostReasons.Faulted);
        }
        finally
        {
            State.UnwatchSight();
            // One bump of the revision for the command, whatever it changed (a refusal that changed nothing leaves it).
            State.EndCommand();
        }
    }

    /// <summary>
    /// Stops the battle after an internal error (ADR 0038): every later command is refused and the save with it. A query
    /// that runs the rules (the aim's sight runs the visibility scripts, audit BA10) faults through here too.
    /// </summary>
    internal void FaultWith(Exception failure) => Fault ??= $"{failure.GetType().Name}: {failure.Message}";

    internal static CampaignCommandResult Blocked(CampaignReason reason) => new([CampaignActionBlocked.From(reason)]);

    /// <summary>
    /// The battle's own commands, each stated once: its handler, and the reason it is refused with while the campaign has no battle. The campaign forwards every one of them
    /// (<see cref="CampaignBattles.Register"/>), so a new command needs its line here and no other.
    /// </summary>
    internal static IReadOnlyList<BattleCommandRegistration> Commands { get; } = CommandTable();

    private static List<BattleCommandRegistration> CommandTable()
    {
        var commands = new BattleCommandTable();
        // The inventory (btnInventoryClick's cancelAllActions), a selection change (cancelAllActions), a turn (the right click that cancels no aim), a move and a priming chosen anew end the aim a
        // skill chosen during another aim left the unit (BattleUnit.SkillAim).
        commands.Add<MoveInventoryItem>(BattleInventoryReasons.Unavailable, static (runtime, command) => runtime.EndingSkillAim(command.UnitId, runtime.MoveInventory(command)));
        commands.Add<AutoPlaceInventoryItem>(BattleInventoryReasons.Unavailable, static (runtime, command) => runtime.EndingSkillAim(command.UnitId, runtime.AutoPlaceInventory(command)));
        commands.Add<OpenInventory>(BattleInventoryReasons.Unavailable, static (runtime, command) => runtime.OpenInventory(command));
        commands.Add<CloseInventory>(BattleInventoryReasons.Unavailable, static (runtime, command) => runtime.CloseInventory(command));
        commands.Add<ClearInventory>(BattleInventoryReasons.Unavailable, static (runtime, command) =>
            runtime.State.Inventory.PlanClear(command.UnitId, out var clear) is { } refusal ? Blocked(refusal) : runtime.Applied(command.UnitId, clear!));
        commands.Add<AutoEquipInventory>(BattleInventoryReasons.Unavailable, static (runtime, command) =>
            runtime.State.Inventory.PlanAutoEquip(command.UnitId, out var equip) is { } refusal ? Blocked(refusal) : runtime.Applied(command.UnitId, equip!));
        commands.Add<ApplyInventoryLayout>(BattleInventoryReasons.Unavailable, static (runtime, command) =>
            runtime.State.Inventory.PlanLayout(command.UnitId, command.Layout, out var apply) is { } refusal ? Blocked(refusal) : runtime.Applied(command.UnitId, apply!));
        commands.Add<RenameSoldier>(BattleInventoryReasons.Unavailable, static (runtime, command) => runtime.RenameSoldier(command));
        commands.Add<SaveGlobalInventoryLayout>(BattleInventoryReasons.Unavailable, static (runtime, command) => runtime.SaveGlobalLayout(command));
        commands.Add<LoadGlobalInventoryLayout>(BattleInventoryReasons.Unavailable, static (runtime, command) => runtime.LoadGlobalLayout(command));
        commands.Add<SavePersonalInventoryLayout>(BattleInventoryReasons.Unavailable, static (runtime, command) => runtime.SavePersonalLayout(command));
        commands.Add<LoadPersonalInventoryLayout>(BattleInventoryReasons.Unavailable, static (runtime, command) => runtime.LoadPersonalLayout(command));
        commands.Add<ReloadWeapon>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.RunOnLiveBattle(battle => battle.ReloadWeapon(command.UnitId)));
        commands.Add<ReadyItem>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.RunOnLiveBattle(battle => battle.ReadyItem(command.UnitId, command.Item)));
        commands.Add<ClearLeftHand>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.RunOnLiveBattle(battle => battle.ClearLeftHand(command.UnitId)));
        commands.Add<SelectUnit>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.Selecting(command.UnitId, () => runtime.SelectUnit(command)));
        commands.Add<SelectNextUnit>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.Selecting(command.UnitId, () => runtime.SelectNextUnit(command)));
        commands.Add<SkipUnit>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.Selecting(command.UnitId, () => runtime.SkipUnit(command)));
        commands.Add<ReselectSkippedUnit>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.Selecting(command.UnitId, () => runtime.ReselectSkippedUnit(command)));
        commands.Add<SelectSpotter>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.Selecting(command.UnitId, () => runtime.SelectSpotter(command)));
        commands.Add<TurnUnit>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.EndingSkillAim(command.UnitId, runtime.TurnUnit(command)));
        commands.Add<KneelUnit>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.KneelUnit(command));
        commands.Add<SetTimeUnitReserve>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.Reserve(command.UnitId, command.Kind));
        commands.Add<ToggleKneelReserve>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.Reserve(command.UnitId, null));
        commands.Add<SetNameDisplay>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.State.SetNameDisplay(command.UnitId, command.Names) is { } refusal
            ? Blocked(refusal) : new CampaignCommandResult([new NameDisplayChanged(command.UnitId, command.Names)]));
        commands.Add<SetPersonalLight>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.RunOnLiveBattle(battle => battle.SetPersonalLight(command.UnitId, command.On)));
        commands.Add<KeepMapVision>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.RunOnLiveBattle(battle => battle.KeepMapVision(command.UnitId, new(command.NightVision, command.Brightness))));
        commands.Add<MarkUnit>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.RunOnLiveBattle(battle => battle.MarkUnit(command.UnitId, command.Position)));
        commands.Add<ClearAllTimeUnits>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.RunOnLiveBattle(battle => battle.ClearAllTimeUnits(command.UnitId)));
        commands.Add<ClearTimeUnits>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.State.ClearTimeUnitsOf(command.UnitId) is { } refusal
            ? Blocked(refusal) : new CampaignCommandResult([new TimeUnitsCleared(command.UnitId)]));
        commands.Add<SetActiveHand>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.State.SetActiveHand(command.UnitId, command.RightHand) is { } refusal
            ? Blocked(refusal) : new CampaignCommandResult([new ActiveHandChanged(command.UnitId, command.RightHand)]));
        commands.Add<ToggleHandForReactions>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.State.ToggleHandForReactions(command.UnitId, command.RightHand, command.Ctrl, out var unit) is { } refusal
            ? Blocked(refusal) : new CampaignCommandResult([new HandForReactionsChanged(command.UnitId, unit!.PreferredHandForReactions, unit.ReactionsDisabledForLeftHand, unit.ReactionsDisabledForRightHand)]));
        commands.Add<WalkUnit>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.EndingSkillAim(command.UnitId, runtime.RunOnLiveBattle(battle => battle.Walk(command.UnitId, command.Target, command.Move, command.IgnoreSpottedEnemies, command.StepLimit, command.Route, command.KeepsFacing, command.SpottedCount))));
        commands.Add<MoveUnitUpDown>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.EndingSkillAim(command.UnitId, runtime.RunOnLiveBattle(battle => battle.MoveUpDown(command.UnitId, command.Up))));
        commands.Add<Attack>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.Attack(command));
        commands.Add<PrimeItem>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.EndingSkillAim(command.UnitId, runtime.RunOnLiveBattle(battle => runtime.PrimeItem(battle, command.UnitId, command.ItemId, true, command.Turns))));
        commands.Add<UnprimeItem>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.EndingSkillAim(command.UnitId, runtime.RunOnLiveBattle(battle => runtime.PrimeItem(battle, command.UnitId, command.ItemId, false, 0))));
        commands.Add<UseInventoryFeature>(BattleInventoryReasons.Unavailable, static (runtime, command) => runtime.EndingSkillAim(command.UnitId, runtime.UseInventoryFeature(command)));
        commands.Add<UseSkill>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.RunOnLiveBattle(battle => battle.UseSkillAction(runtime.State.ResearchGate, command.UnitId, command.SkillId, command.Fuse, command.Aiming)));
        commands.Add<CancelAction>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.CancelAction(command));
        // The abort window's OK: the outcome is recorded (and told as an event); FinishBattle consumes it.
        commands.Add<AbortMission>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.State.AbortRefusal(command.UnitId) is { } refusal ? Blocked(refusal) : runtime.Aborting());
        commands.Add<SetAutoCombat>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.RunOnLiveBattle(battle => battle.SwitchAutoCombat(command.UnitId, command.On)));
        commands.Add<SetUnitAutoCombat>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.RunOnLiveBattle(battle => battle.SetUnitAutoCombat(command.UnitId, command.Allowed, command.LeeroyJenkins)));
        commands.Add<PlayAutoCombat>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.PlayAutoCombat(command));
        commands.Add<UseMedikit>(BattleSelectionReasons.Unavailable, static (runtime, command) => runtime.RunOnLiveBattle(battle => battle.MedikitAction(runtime.State.ResearchGate, command.UnitId, command.ItemId, command.Action, command.BodyPart)));
        return commands.Registrations;
    }

    private CampaignCommandResult Aborting()
    {
        State.AbortMission();
        return new CampaignCommandResult([]);
    }

    /// <summary>A command of the unit that passed its checks ends the aim a skill chosen during another aim left it (<c>cancelCurrentAction</c>, <c>cancelAllActions</c>); a refusal leaves it.</summary>
    private CampaignCommandResult EndingSkillAim(int unitId, CampaignCommandResult result)
    {
        if (!result.Events.Any(static raised => raised is CampaignActionBlocked)) State.EndSkillAim(unitId);
        return result;
    }

    /// <summary>
    /// A selection command that passed its checks ends the aims of the units of the sending player's slot (<c>cancelAllActions</c>): the client's current action is the slot's own, so whichever
    /// unit that slot had selected loses its aim, whether or not the slot writes the saved selection, and another slot's aims stay (the unit the command names is the slot's).
    /// </summary>
    private CampaignCommandResult Selecting(int unitId, Func<CampaignCommandResult> select)
    {
        var controller = State.UnitById(unitId)?.Controller;
        var result = select();
        if (!result.Events.Any(static raised => raised is CampaignActionBlocked) && controller is { } slot) State.EndSkillAims(slot);
        return result;
    }

    /// <summary>The client's cancel of a skill's aim (<c>cancelCurrentAction</c>): the unit's kept aim ends. A unit that is not of the side on turn is refused; nothing changes otherwise.</summary>
    private CampaignCommandResult CancelAction(CancelAction command)
    {
        if (State.SelectionUnit(command.UnitId, out _) is { } refusal) return Blocked(refusal);
        State.EndSkillAim(command.UnitId);
        return new CampaignCommandResult([]);
    }

    /// <summary>The unload and the pre-battle priming of the inventory screen.</summary>
    private CampaignCommandResult UseInventoryFeature(UseInventoryFeature command)
    {
        Func<IReadOnlyList<ICampaignEvent>>? apply;
        switch (command.Feature)
        {
            case InventoryFeature.UnloadAmmo:
                if (State.Inventory.PlanUnload(command.UnitId, command.ItemId, command.Shift, out apply) is { } unloadRefusal) return Blocked(unloadRefusal);
                return Applied(command.UnitId, apply!);
            case InventoryFeature.Prime:
                if (State.Inventory.PlanPrime(command.UnitId, command.ItemId, command.Turns, out apply) is { } primeRefusal) return Blocked(primeRefusal);
                return Applied(command.UnitId, apply!);
            default:
                return Blocked(BattleInventoryReasons.FeatureUnknown);
        }
    }

    /// <summary>The pick-up and drop of <c>Inventory::mouseClick</c> (a drop on a weapon loads it); a refusal changes nothing.</summary>
    private CampaignCommandResult MoveInventory(MoveInventoryItem command)
    {
        if (State.Inventory.PlanMove(command.UnitId, command.ItemId, command.Slot ?? "", command.SlotX, command.SlotY, command.Shift, out var move, out var load, command.OntoItemId) is { } refusal)
            return Blocked(refusal);
        return load is not null ? Applied(command.UnitId, load) : Moved(move!);
    }

    private CampaignCommandResult AutoPlaceInventory(AutoPlaceInventoryItem command)
    {
        if (State.Inventory.PlanAutoPlace(command.UnitId, command.ItemId, command.Smart, out var move) is { } refusal)
            return Blocked(refusal);
        // Smart choice with no section that takes a ground item: the reference "moves" it to the ground it lies on, at no cost.
        if (move is null)
            return new CampaignCommandResult([new InventoryItemMoved(command.UnitId, command.ItemId, BattleState.GroundSlot, BattleState.GroundSlot, 0, 0, 0)]);
        return Moved(move);
    }

    private CampaignCommandResult Moved(InventoryMove move) => Applied(move.Unit.Id, () =>
    {
        State.Inventory.ApplyMove(move);
        return [new InventoryItemMoved(move.Unit.Id, move.Item.Id, move.From.Id, move.To.Id, move.X, move.Y, move.Cost)];
    });

    /// <summary>An inventory change that is planned and checked: it runs, and in a running battle it settles by itself unless the unit's inventory is open, whose close settles all of its changes at once.</summary>
    private CampaignCommandResult Applied(int unitId, Func<IReadOnlyList<ICampaignEvent>> apply)
    {
        var events = apply();
        if (State.Phase == BattlePhase.InProgress && !HasInventoryOpen(unitId)) Settle(unitId);
        return new CampaignCommandResult(events);
    }

    private CampaignCommandResult SelectUnit(SelectUnit command)
    {
        if (State.Select(command.UnitId, out var saved) is { } refusal) return Blocked(refusal);
        return new CampaignCommandResult([new UnitSelected(command.UnitId, saved)]);
    }

    private CampaignCommandResult SelectNextUnit(SelectNextUnit command)
    {
        if (State.SelectAdjacent(command.UnitId, command.Backwards, command.InventoryOnly, command.IncludeStopped, out var result, out var saved) is { } refusal)
            return Blocked(refusal);
        if (command.InventoryOnly) InventoryGoesTo(result!);
        // Nothing to select leaves the selection empty, as in the reference; the event names the unit, or -1.
        return new CampaignCommandResult([new UnitSelected(result?.Id ?? -1, saved)]);
    }

    private CampaignCommandResult SkipUnit(SkipUnit command)
    {
        if (State.Skip(command.UnitId, command.ByDistance, out var result, out var saved) is { } refusal) return Blocked(refusal);
        return new CampaignCommandResult([new UnitSkipped(command.UnitId, result?.Id ?? -1, saved)]);
    }

    private CampaignCommandResult TurnUnit(TurnUnit command)
    {
        if (State.TurnTowards(command.UnitId, command.Target, out var turn, command.Turret, command.Aiming) is { } refusal) return Blocked(refusal);
        return new CampaignCommandResult([new UnitTurned(command.UnitId, turn.Direction, turn.Eighths, turn.TimeUnitsSpent, turn.Stop, turn.Door, turn.DoorsOpened, turn.DoorCentre)
        {
            Result = turn.Result,
            Turret = turn.Turret,
            Sound = State.UnitById(command.UnitId) is { } unit ? State.DoorSound(unit, turn.Door) : null,
        }]);
    }

    private CampaignCommandResult Reserve(int unitId, BattleReserveKind? kind)
    {
        if (State.SetReserve(unitId, kind, out var saved) is { } refusal) return Blocked(refusal);
        return new CampaignCommandResult([new TimeUnitReserveChanged(unitId, State.ReserveKind, State.KneelReserved, saved)]);
    }

    private CampaignCommandResult KneelUnit(KneelUnit command) => RunOnLiveBattle(battle => battle.KneelAction(command.UnitId));

    private CampaignCommandResult SelectSpotter(SelectSpotter command)
    {
        if (State.SelectSpotter(command.UnitId, command.TargetUnitId, out var result, out var saved) is { } refusal) return Blocked(refusal);
        return new CampaignCommandResult([new UnitSelected(result!.Id, saved)]);
    }

    private CampaignCommandResult ReselectSkippedUnit(ReselectSkippedUnit command)
    {
        if (State.ReselectSkipped(command.UnitId) is { } refusal) return Blocked(refusal);
        return new CampaignCommandResult([new UnitSelected(command.UnitId, true)]);
    }

    /// <summary>
    /// The attack command (S6: the hit, S7: the aimed, snap and auto shots). The events are the rules' own, in order (the turn's, each shot, then its hit, deaths and blasts).
    /// </summary>
    private CampaignCommandResult Attack(Attack command)
    {
        var research = State.ResearchGate;
        return RunOnLiveBattle(battle =>
        {
            // The aim a skill chosen during another aim left the unit, when the attack is its click or another action of the same aim (a spray of an auto shot aim).
            var own = battle.SkillAimOf(command.UnitId, command.Skill, command.Kind, command.ItemId);
            // A skill's action runs the same attack with the skill's cost and weapon (BattleState.SkillAttack checks the skill, the action and the weapon first).
            var reason = command.Skill.Length != 0
                ? battle.SkillAttack(command.UnitId, command.Skill, command.Kind, command.ItemId, () => AttackAction(battle, command, research))
                : AttackAction(battle, command, research);
            if (reason is null && EndsSkillAim(battle, own)) battle.EndSkillAim(command.UnitId);
            return reason;
        });
    }

    /// <summary>
    /// Whether an attack that ran ends the unit's skill aim: any action of another aim does (the client chose it, replacing the aim); the aim's own action keeps it, as the reference keeps
    /// targeting after a shot, a psi attack or a click that failed, but a launch that was done and a mind probe end it (<c>popState</c>'s <c>cancelCurrentAction</c>, the probe branch's).
    /// </summary>
    private static bool EndsSkillAim(BattleState battle, BattleSkillAim? own) => own switch
    {
        null => true,
        { TurnOnly: true } => false,
        { Kind: BattleAimKind.Launch } => !battle.Events.All.Any(static raised => raised is UnitAttackStopped),
        _ => battle.Events.All.Any(static raised => raised is MindProbed),
    };

    /// <summary>The click of a turn-only aim, which only an aim the rules left the unit (<see cref="SkillUsed.TurnOnly"/>) has; its action of none is the host's, not the client's.</summary>
    private static CampaignReason? TurnOnlyClick(BattleState battle, Attack command) =>
        battle.SkillAimOf(command.UnitId, command.Skill, command.Kind, command.ItemId) is { TurnOnly: true } aim
            ? battle.SkillTargetAction(command.UnitId, command.ItemId, command.Kind, command.Target, aim.NoAction)
            : BattleSkillReasons.ActionMismatch;

    private static CampaignReason? AttackAction(BattleState battle, Attack command, BattleResearchGate research) => command.Kind switch
    {
        // A skill chosen while an aim was in progress that the rules answered with an aim whose click only turns the unit (SkillUsed.TurnOnly, BattleSkills.SkillTargetAction).
        _ when command.TurnOnly && command.Skill.Length != 0 => TurnOnlyClick(battle, command),
        BattleAimKind.Hit => battle.MeleeAttackAction(research, command.UnitId, command.ItemId, command.AltPressed),
        BattleAimKind.AutoShot or BattleAimKind.SnapShot or BattleAimKind.AimedShot =>
            battle.ShootAction(research, command.UnitId, command.ItemId, command.Kind, command.Target, command.ForceFire, command.SprayWaypoints),
        BattleAimKind.MindControl or BattleAimKind.Panic => battle.PsiAttackAction(research, command.UnitId, command.ItemId, command.Kind, command.Target),
        BattleAimKind.Use => battle.UseItemAction(research, command.UnitId, command.ItemId, command.Target),
        // A priming skill chosen while an aim was in progress leaves an aim of the prime kind whose click only turns (BattleSkills.SkillTargetAction); without that aim no prime click exists.
        BattleAimKind.Prime or BattleAimKind.Unprime when command.Skill.Length != 0 => TurnOnlyClick(battle, command),
        BattleAimKind.Prime or BattleAimKind.Unprime => BattleAttackReasons.PrimeIsItsOwnCommand,
        BattleAimKind.Throw => battle.ThrowAction(command.UnitId, command.ItemId, command.Target, command.ForceFire),
        BattleAimKind.Launch => battle.LaunchAction(research, command.UnitId, command.ItemId, command.Waypoints),
        BattleAimKind.Turn or BattleAimKind.Walk or BattleAimKind.Kneel or BattleAimKind.Rethink or BattleAimKind.CloseQuarters =>
            battle.SkillTargetAction(command.UnitId, command.ItemId, command.Kind, command.Target),
        _ => BattleAttackReasons.KindUnknown,
    };

    /// <summary>Priming or unpriming: the state's change and its event (the research is the saved game's, as for a shot).</summary>
    private CampaignReason? PrimeItem(BattleState battle, int unitId, int itemId, bool prime, int turns)
    {
        var research = State.ResearchGate;
        var place = battle.Events.Count;
        if (battle.PrimeAction(research, unitId, itemId, prime, turns, out var fuse) is { } refusal) return refusal;
        // The priming comes before the fuse and the light it changed (ADR 0055).
        battle.Events.Insert(place, battle.PrimingOf(unitId, battle.ItemById(itemId)!, prime, fuse));
        return null;
    }

    /// <summary>
    /// A command that runs a state of the list (<c>UnitWalkBState</c>, <c>MeleeAttackBState</c>): run on the battle, with the events the rules raised. A refusal comes
    /// before the first change (S11 retired the trial copy that used to run each of these first: no state refuses after it has changed something any more).
    /// </summary>
    internal CampaignCommandResult RunOnLiveBattle(Func<BattleState, CampaignReason?> move)
    {
        Events.Clear();
        var before = State.Changes;
        if (move(State) is { } refusal)
        {
            // With no copy to fall back on, a refusal after a change would leave the battle changed and the command's events lost: a rule that does it is a defect.
            if (State.Changes != before) throw new InvalidOperationException($"The command was refused with '{refusal.Code}' after it had changed the battle.");
            return Blocked(refusal);
        }
        return new CampaignCommandResult(Events.Drain());
    }
}
