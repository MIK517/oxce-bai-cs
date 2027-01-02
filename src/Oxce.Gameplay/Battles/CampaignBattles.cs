using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>The pending deployment request, handed over to the battle generator once (ADR 0038).</summary>
internal interface ICampaignDeploymentHandOver
{
    CampaignDeploymentRequest? PendingDeploymentRequest { get; }

    /// <summary>Clears the pending request after its battle was generated.</summary>
    void ConsumeDeploymentRequest();

    /// <summary>Marks the request's world target (a UFO, mission site or alien base) as in the battlescape.</summary>
    void EnterBattlescape(WorldTargetReference target);

    /// <summary>
    /// BriefingState's constructor for a base defense: the base is no longer a retaliation target, and a multi-UFO retaliation
    /// mission is marked as in progress.
    /// </summary>
    void BriefBaseDefense(int baseId);

    /// <summary>The rule of the campaign's UFO in the battlescape, or "".</summary>
    string UfoInBattlescape { get; }

    /// <summary>The race of the mission site in the battlescape, else of the alien base in it (<c>nextStage</c>'s race search), or "".</summary>
    string TargetRaceInBattlescape { get; }
}

/// <summary>The battle's side of the host's set-options action (<see cref="CampaignState.SetOptions"/>).</summary>
internal interface ICampaignBattleOptions
{
    /// <summary>The running battle plays with <paramref name="options"/> from its next command, but the players' <c>autoCombat</c> switches stay as they are (ADR 0056); its revision moves once. Nothing without a battle.</summary>
    void UseOptions(BattleOptions options);

    /// <summary>Whether the campaign has a battle, in any phase.</summary>
    bool HasBattle { get; }
}

/// <summary>
/// The campaign's battle (<c>SavedGame::_battleGame</c>): at most one, generated from the pending deployment
/// request. While it exists the campaign refuses every strategic command and time.
/// </summary>
internal sealed class CampaignBattles(CampaignState campaign) : ICampaignCapability, IBattleQuery, IBattleBriefingQuery, IBattleInventoryQuery, IBattleViewQuery, IBattleHostQueries, IBattleAiProgressQuery, IBattleOutcomeQuery, ICampaignBattleOptions
{
    /// <summary>A save holding a battle restores the battle's map, which loads the installation's terrain files.</summary>
    internal const string RestoreNeedsTerrainFiles =
        "The save holds a battle, whose map needs the installation's terrain files, which the host has not attached.";

    private BattleState? _battle;

    /// <summary>No lock: the worker running the AI's turn holds the campaign's gate, and the published progress is an immutable record read by one volatile load.</summary>
    public BattleAiProgress? QueryRunProgress() => Volatile.Read(ref _battle)?.AiProgress;
    private BattleRuntime? _runtime;
    private readonly BattleLink _link = new(campaign);
    private BattleTerrainLoader? _loader;
    private IBattleTerrainFiles? _loaderFiles;

    /// <inheritdoc/>
    public bool HasBattle => _battle is not null;

    /// <inheritdoc/>
    public void UseOptions(BattleOptions options)
    {
        if (_battle is null) return;
        _battle.Options = options.KeepingAutoCombat(_battle.Options);
        _battle.MarkChanged();
    }

    /// <summary>
    /// The battle the campaign holds, and the runtime that owns what its commands need (the campaign's stream, its link and the hooks), set once
    /// here when the battle is generated or restored; null for no battle.
    /// </summary>
    internal void SetBattle(BattleState? battle)
    {
        _battle = battle;
        _runtime = battle is null ? null : new BattleRuntime(battle, campaign.Content.RuntimeRules, campaign.Random, _link, ScriptHooksOf(battle),
            // The one factory (ADR 0054): the host's user options, else the mods' fixed ones, with the campaign's psi strength option.
            BattleOptions.For(campaign.Content.RuntimeRules, campaign.UserOptions, campaign.Options));
    }

    /// <summary>
    /// The visibility hooks a battle runs: the ones a load already installed, or the content's.
    /// </summary>
    private IBattleHooks? ScriptHooksOf(BattleState battle) =>
        battle.Hooks as BattleScriptHooks ?? BattleScriptHooks.For(campaign.ScriptTags);

    /// <summary>Hands a battle command to the battle's runtime; with no battle it is refused with <paramref name="unavailable"/>.</summary>
    private CampaignCommandResult Forward(IBattleCommand command, CampaignReason unavailable) =>
        _runtime is { } runtime ? runtime.Execute(command) : Blocked(unavailable);

    /// <summary>A step of the pre-battle flow, run with the runtime's fault path: a faulted battle refuses it, and an exception faults the battle.</summary>
    private CampaignCommandResult Guarded(Func<CampaignCommandResult> run) => _runtime is { } runtime ? runtime.Guard(run, returnRaised: false) : run();

    public void Register(CampaignCapabilityRegistry registry)
    {
        registry.Query<IBattleQuery>(this);
        registry.Query<IBattleBriefingQuery>(this);
        registry.Query<IBattleInventoryQuery>(this);
        registry.Query<IBattleViewQuery>(this);
        registry.Query<IBattleHostQueries>(this);
        registry.Query<IBattleAiProgressQuery>(this);
        registry.Query<IBattleOutcomeQuery>(this);
        registry.Query<ICampaignBattleOptions>(this);
        registry.Command<StartBattle>(command => Start(command));
        // The pre-battle flow needs the campaign's storage, layouts and trial, so its handlers stay here; they run through the runtime's fault path.
        registry.Command<BeginBriefing>(command => Guarded(() => BeginBriefing(command)));
        registry.Command<ConfirmBriefing>(_ => Guarded(ConfirmBriefing));
        registry.Command<StartFirstTurn>(_ => Guarded(StartFirstTurn));
        // The battle's own commands run in its runtime: its table says which they are and what each answers without a battle.
        foreach (var command in BattleRuntime.Commands) command.Forward(registry, Forward);
        // The debriefing changes the campaign (the stores, the soldiers, the world), so it runs here, with the runtime's fault path, and deletes the battle.
        registry.Command<FinishBattle>(_ => FinishBattleCommand());
        // The end of the turn needs the campaign's content and soldiers (the recovery bonuses, the scripts' gates), so it runs here, with the runtime's fault path.
        registry.Command<EndTurn>(EndTurnCommand);
        // A faulted battle is not saved over the last good save (ADR 0038); nor is one whose outcome is pending (the reference never saves in that state).
        registry.SaveGate(() => _runtime?.Fault is not null ? BattleHostReasons.Faulted.Text
            : _battle?.PendingOutcome is not null ? BattleFlowReasons.OutcomePending.Text
            : _battle is { Phase: BattlePhase.InProgress, Side: not BattleFaction.Player } ? BattleFlowReasons.SaveOffTurnUnsupported.Text
            : _battle is { Phase: BattlePhase.Inventory, StartWavesRan: true } ? BattleFlowReasons.SaveAfterStartWavesUnsupported.Text : null);
        // The geoscape is frozen during a battle: time stops in the preflight, every other command here.
        registry.Preflight(CampaignPreflightOrder.Battle, "battle", _ => _battle is not null ? BattleHostReasons.BattleInProgress.Text : null);
        registry.CommandGate(command =>
        {
            if (_battle is null) return null;
            if (command is not (AdvanceCampaignTime or IBattleCommand)) return Blocked(BattleHostReasons.BattleInProgress);
            // A battle whose end was recorded (an end check, an abort, the first turn's close or the aliens' crash in the briefing) takes no more commands until the
            // debriefing (FinishBattle), which consumes the outcome.
            if (command is IBattleCommand && _battle.PendingOutcome is not null && command is not FinishBattle) return Blocked(BattleFlowReasons.OutcomePending);
            return null;
        });
        registry.Capture(snapshot => _battle is null ? snapshot : snapshot with { Battle = _battle.Capture() });
        registry.Restore(Restore);
        // A battle holds the clock, so no tick runs with one and no shadow that is adopted has one.
        registry.Adopt("battle", this, static (shadow, campaign) =>
        {
            if (shadow._battle is not null || campaign._battle is not null) throw new InvalidOperationException("A tick with a battle cannot be adopted.");
        });
    }

    /// <summary>
    /// <c>BattlescapeGame::requestEndTurn</c> through <c>NextTurnState</c> and the panics (S11): refused before anything changes when the unit is not the side's,
    /// or a script gate, a reinforcement wave the reference could not deploy or another check of <see cref="BattleState.EndTurnRefusal"/> would stop a side change the command runs.
    /// </summary>
    private CampaignCommandResult EndTurnCommand(EndTurn command)
    {
        if (_runtime is not { } runtime) return Blocked(BattleSelectionReasons.Unavailable);
        return runtime.Guard(() =>
        {
            var battle = runtime.State;
            var link = BattleRestoreCampaign.From(campaign);
            if (battle.EndTurnRefusal(command.UnitId, link) is { } refusal) return Blocked(refusal);
            // The turn is the whole side's, so every slot's open inventory closes with it, once the turn does end: a refused end leaves them open.
            runtime.SettleInventories();
            battle.RunEndTurn(link);
            // The end of the turn X-COM's new turn asked for itself (battleAutoEnd), as a command's own does (BattleRuntime.Execute).
            runtime.RunRequestedEndTurns(link);
            return new CampaignCommandResult([]);
        });
    }

    /// <summary>
    /// <see cref="FinishBattle"/>: the recorded outcome is consumed by <see cref="BattleFinish"/>, which is asked what stops it before it changes anything. A battle that ran it is deleted
    /// (<c>setBattleGame(0)</c>) and the geoscape runs again, unless it entered its next stage, which replaces it in the briefing; a refusal leaves the outcome pending (the app's exit then writes no save).
    /// </summary>
    private CampaignCommandResult FinishBattleCommand()
    {
        if (_runtime is not { } runtime || runtime.State.PendingOutcome is not { } outcome) return Blocked(BattleFlowReasons.NoOutcome);
        BattleState? next = null;
        var result = runtime.Guard(() =>
        {
            var battle = runtime.State;
            if (BattleFinish.Refusal(campaign, battle, outcome) is { } refusal) return Blocked(refusal);
            var events = BattleFinish.Run(campaign, battle, outcome, out next);
            // The battle is over: what its units raised along the way (the dropped equipment) is not for the screens.
            battle.Events.Clear();
            return new CampaignCommandResult(events);
        }, returnRaised: false);
        if (runtime.Fault is null && !result.Events.Any(static raised => raised is CampaignActionBlocked))
        {
            SetBattle(next);
            // The reference's option is as the stage before left it.
            if (next is not null) next.Options = next.Options.KeepingAutoCombat(runtime.Options);
        }
        return result;
    }

    /// <summary>
    /// SavedGame::load's <c>battleGame</c>: the battle restored with the campaign's soldiers and difficulty, its map's data
    /// sets loaded from the attached terrain files, and the deployment derived with the campaign's UFO in the battlescape.
    /// </summary>
    private void Restore(CampaignSnapshot snapshot)
    {
        SetBattle(null);
        if (snapshot.Battle is not { } saved) return;
        var files = campaign.BattleTerrainFiles ?? throw new InvalidDataException(RestoreNeedsTerrainFiles);
        var ufo = campaign.Handlers.Operation<ICampaignDeploymentHandOver>().UfoInBattlescape;
        SetBattle(BattleState.Restore(saved, campaign.Content, Loader(files), ufo, BattleRestoreCampaign.From(campaign), _link));
        if (_battle!.Phase == BattlePhase.InProgress)
        {
            OpenLoadedBattlescape(_battle);
            RunLoadedPanics();
            _runtime?.RunLoadedAutoEnd();
        }
        // A battle before its first turn is briefed again: the briefing's craft or base is the one the campaign flags in the battlescape.
        // A save keeps the lines the briefing set (not that it ran): lines present mean the briefing already named the mission, so
        // a client that opens the briefing after the load cannot name it twice or draw a second operation name.
        if (_battle.Turn < 1)
            _battle.BriefingOpened = _battle.TargetName.Length != 0 || _battle.CraftOrBaseName.Length != 0;
        if (_battle.Turn < 1)
            foreach (var owner in campaign.BaseStates)
            {
                if (owner.Crafts.Any(static craft => craft.Logistics is { InBattlescape: true }))
                {
                    _battle.BriefingFromCraft = true;
                    _battle.BriefingBaseId = owner.Id;
                    break;
                }
                if (owner.InBattlescape) _battle.BriefingBaseId = owner.Id;
            }
    }

    /// <summary>
    /// The battlescape's constructor for a loaded battle that is under way: <c>checkForCasualties</c> (a unit past the out threshold dies, is stunned or
    /// converts) and the falls it queues, which run at once.
    /// </summary>
    private static void OpenLoadedBattlescape(BattleState battle)
    {
        battle.OpenBattlescape();
        battle.AutoCombatOpens();
        battle.ResolveFalls();
        // BattlescapeGame::init: a battle that opens on a human-played side's turn (X-COM's past turn 1) handles the panics the save holds before the first command.
        battle.PanicsPending = battle.IsHumanSide(battle.Side) && (battle.Side != BattleFaction.Player || battle.Turn > 1);
    }

    /// <summary>
    /// Runs the panics a loaded save holds (<see cref="BattleState.PanicsPending"/>) as a command of the runtime, so a failure faults the battle and the step ends as a
    /// command's does. Left pending when a line-of-fire data fault is there.
    /// </summary>
    private void RunLoadedPanics()
    {
        if (_runtime is not { } runtime || runtime.State is not { PanicsPending: true } battle) return;
        if (battle.Field.VoxelDataFault() is not null) return;
        battle.PanicsPending = false;
        runtime.Guard(() =>
        {
            battle.HandlePanics(battle.Side);
            return new CampaignCommandResult([]);
        }, returnRaised: false);
    }

    private BattleTerrainLoader Loader(IBattleTerrainFiles files)
    {
        if (!ReferenceEquals(files, _loaderFiles))
        {
            _loader = new BattleTerrainLoader(campaign.Content.RuntimeRules.Battle, files);
            _loaderFiles = files;
        }
        return _loader!;
    }

    internal BattleState? Battle => _battle;

    /// <summary>The runtime of the held battle, or null for none.</summary>
    internal BattleRuntime? Runtime => _runtime;

    public bool OutcomePending() => campaign.Read(() => _battle?.PendingOutcome is not null);

    public IReadOnlyList<BattleUnitController> QueryControllers() => campaign.Read(() => _battle is { } battle
        ? battle.Units.Select(unit => new BattleUnitController(unit.Id, unit.Faction, SlotOf(unit.Controller))
        {
            // As PrepareNewTurn gives it back.
            Home = HomeSlotOf(unit) is { } home ? (unit.OriginalFaction, home) : null,
            InventoryOpen = _runtime?.HasInventoryOpen(unit.Id) == true,
        }).ToArray()
        : []);

    public bool AnyController(Func<int, bool> isPlayers)
    {
        ArgumentNullException.ThrowIfNull(isPlayers);
        return campaign.Read(static asked =>
        {
            if (asked.Battles._battle is not { } battle) return false;
            var units = battle.Units;
            // By the index: the list's enumerator would be an object.
            for (var index = 0; index < units.Count; index++)
                if (asked.IsPlayers(SlotOf(units[index].Controller)) || HomeSlotOf(units[index]) is { } home && asked.IsPlayers(home)) return true;
            return false;
        }, (Battles: this, IsPlayers: isPlayers));
    }

    /// <summary>The slot that gets a unit back which another side holds, as <c>PrepareNewTurn</c> gives it, -1 for the AI; null for a unit on its own side.</summary>
    private static int? HomeSlotOf(BattleUnit unit) =>
        unit.Faction == unit.OriginalFaction ? null : SlotOf(unit.HomeController ?? BattleUnitSnapshot.DefaultController(unit.OriginalFaction));

    private static int SlotOf(BattleController controller) => controller.Kind == BattleControllerKind.Player ? controller.PlayerSlot : -1;

    public IReadOnlyList<ICampaignEvent> FilterEvents(IReadOnlyList<ICampaignEvent> events, Func<BattleViewer?> viewer) =>
        campaign.Read(() => _battle is { } battle ? battle.Events.ShownTo(events, viewer) : [.. events.Where(static raised => !BattleEventAudience.IsFiltered(raised))]);

    public BattleOverview? QueryBattle(BattleViewer viewer) => campaign.Read(() => _battle?.Overview(viewer));

    public long? QueryBattleRevision() => campaign.Read(static battles => battles._battle?.Revision, this);

    public BattleAbortView? QueryAbort(BattleViewer viewer) => campaign.Read(() => _battle?.AbortView(viewer));

    private CampaignCommandResult Start(StartBattle command)
    {
        // The craft deployment preview skips the briefing's inventory and the new-turn scripts (isPreview); it is a battle mode of its own.
        if (command.Preview) return Blocked(BattleFlowReasons.PreviewUnsupported);
        var handOver = campaign.Handlers.Operation<ICampaignDeploymentHandOver>();
        if (handOver.PendingDeploymentRequest is not { } request)
            return Blocked(WorldCommandReasons.For(WorldCommandReasons.NoDeploymentRequest));
        if (BattleGenerator.Refusal(campaign, request) is { } refusal) return Blocked(refusal);
        if (campaign.BattleTerrainFiles is not { } files) return Blocked(BattleHostReasons.NoTerrainFiles);
        var loader = Loader(files);
        // A failed generation leaves nothing behind: its draws are put back, so the refusal changes nothing.
        var random = campaign.Random.State;
        BattleState battle;
        try
        {
            battle = BattleGenerator.Generate(campaign, request, loader, _link);
        }
        catch (Generation.MapGenerationException failure)
        {
            campaign.Random.Restore(random);
            return Blocked(new CampaignReason(BattleHostReasons.GenerationFailedCode, failure.Message));
        }
        battle.Validate();
        battle.BriefingFromCraft = request.CraftTypeId.Length != 0;
        battle.BriefingBaseId = request.BaseId;
        // deployXCOM sends disabled vehicles and items back to the base's storage; a base defense takes its stored
        // vehicles and the stores its defenders equip out of it.
        var owner = campaign.BaseById(request.BaseId)!;
        ChangeStorage(owner, battle.ReturnedToBase, 1);
        ChangeStorage(owner, battle.TakenFromBase, -1);
        ChangeArmor(owner, battle.SoldierArmors);
        EnterBattlescape(owner, request, handOver);
        handOver.ConsumeDeploymentRequest();
        SetBattle(battle);
        return new CampaignCommandResult([new BattleStarted(battle.MissionType, battle.DeploymentId)]);
    }

    /// <summary>
    /// deployXCOM's armor pass on the geoscape soldiers: each soldier wears its battle armor, its own remembered as
    /// <c>transformedArmor</c> (the environment's transformation) or <c>replacedArmor</c> (the starting condition's).
    /// </summary>
    private static void ChangeArmor(CampaignState.BaseState owner, IReadOnlyDictionary<int, BattleSoldierArmor> armors)
    {
        for (var index = 0; index < owner.Soldiers.Count; index++)
        {
            var soldier = owner.Soldiers[index];
            if (!armors.TryGetValue(soldier.Id, out var change) || soldier.Personal is not { } personal) continue;
            owner.Soldiers[index] = soldier with
            {
                Personal = change.Transformed
                    ? personal with { Armor = change.Armor, TransformedArmor = personal.Armor }
                    : personal with { Armor = change.Armor, ReplacedArmor = personal.Armor },
            };
        }
    }

    /// <summary>
    /// The <c>inBattlescape</c> flags BattlescapeGenerator's setters set: the craft (setCraft) and its landing's target
    /// (setUfo, setMissionSite, setAlienBase), or the defended base (setBase) for a base defense.
    /// </summary>
    private void EnterBattlescape(CampaignState.BaseState owner, CampaignDeploymentRequest request, ICampaignDeploymentHandOver handOver)
    {
        if (request.CraftTypeId.Length == 0)
        {
            owner.InBattlescape = true;
            return;
        }
        var index = campaign.CraftIndex(owner, request.CraftId, request.CraftTypeId);
        if (index >= 0 && owner.Crafts[index] is { Logistics: { } logistics } craft)
            // Craft::setInBattlescape(true) stops the craft (setSpeed(0): no speed, no speed vector).
            owner.Crafts[index] = craft with
            {
                Logistics = logistics with { InBattlescape = true, Speed = 0, SpeedRadian = 0, SpeedLongitude = 0, SpeedLatitude = 0 },
            };
        handOver.EnterBattlescape(request.Target);
    }

    /// <summary>Adds (sign 1) or removes (sign -1) the quantities from the base's storage; an emptied entry goes.</summary>
    private void ChangeStorage(CampaignState.BaseState owner, IReadOnlyDictionary<string, int> quantities, int sign)
    {
        var items = campaign.Content.RuntimeRules.Items;
        foreach (var (type, quantity) in quantities)
        {
            var handle = items.GetRequired(type);
            var left = checked(owner.Items.GetValueOrDefault(handle) + sign * quantity);
            if (left > 0 || left < 0 && sign > 0) owner.Items[handle] = left;
            else owner.Items.Remove(handle);
        }
    }

    /// <summary>
    /// BriefingState's constructor (the names the saved game keeps) and its page: the target and the craft or base lines the
    /// client composed with its language, a random operation name when the mod has them, and a base defense's retaliation flag.
    /// </summary>
    private CampaignCommandResult BeginBriefing(BeginBriefing command)
    {
        if (_battle is not { Phase: BattlePhase.Briefing } battle) return Blocked(BattleFlowReasons.NotInBriefing);
        if (battle.BriefingOpened) return Blocked(BattleFlowReasons.BriefingAlreadyOpen);
        battle.NameMission(command.TargetName ?? "", command.CraftOrBaseName ?? "");
        if (!battle.BriefingFromCraft && battle.MissionType == BaseDefenseMissionType && battle.BriefingBaseId >= 0)
            campaign.Handlers.Operation<ICampaignDeploymentHandOver>().BriefBaseDefense(battle.BriefingBaseId);
        return new CampaignCommandResult([new BriefingOpened(battle.TargetName, battle.CraftOrBaseName)]);
    }

    private const string BaseDefenseMissionType = BattleSnapshot.BaseDefenseMission;

    /// <summary>
    /// BriefingState::btnOkClick and NextTurnState's turn-0 work. Everything that can refuse is checked first, so a refusal
    /// changes nothing, except that the battlescape's casualty check (which the reference runs first, and which a second run repeats without
    /// change) comes before the refusals that read its result (the trial spawn): a wave at the start that the reference could not deploy, a script or a revive
    /// the first turn cannot do yet, before and after the spawn. With no live alien left after the spawns, only the aliens' crash is recorded and none of those is asked. Then primed spawn items spawn, and bug hunt mode is checked.
    /// </summary>
    private CampaignCommandResult ConfirmBriefing()
    {
        if (_battle is not { Phase: BattlePhase.Briefing } battle) return Blocked(BattleFlowReasons.NotInBriefing);
        var content = campaign.Content;
        // BriefingState::btnOkClick with no live alien after the spawns shows only the aliens' crash: neither the waves nor the first turn's scripts run, so what the port
        // refuses for them is not asked. A trial on a copy tells whether the crash comes.
        if (!battle.SpawnLacksItemLevels() && CrashComes(battle, content))
        {
            // The crash's battle still ends in a debriefing: the port refuses the battle while it can still be saved when the debriefing would refuse (a defended base's hunter).
            // Every input of those checks is fixed at the briefing, so the crash outcome's own refusal (BattleFinish.Refusal) is the one asked now.
            if (BattleDebriefing.Refusal(campaign, battle) is { } returning) return Blocked(returning);
            battle.OpenBattlescape();
            battle.AutoCombatOpens();
            var (crashUnits, crashItems) = battle.SpawnFromPrimedItems(content);
            // The tally of the briefing records the surrender decisions, as the reference's does.
            battle.Tally();
            battle.RecordAliensCrash();
            return new CampaignCommandResult([new BriefingConfirmed(crashUnits, crashItems), .. battle.Events.Drain()]);
        }
        // What the port refuses for its scripts and waves is asked first, before the battle changes.
        if (battle.ReinforcementsRefusal((int)campaign.Difficulty) is { } reinforcements) return Blocked(reinforcements);
        if (battle.SpawnLacksItemLevels()) return Blocked(BattleFlowReasons.SpawnContentInvalid);
        if (battle.FirstTurnRefusal() is { } later) return Blocked(later);
        // The battlescape's constructor runs checkForCasualties before the spawn. It changes nothing a second time, so the trial spawn
        // leaves the battle as the reference has it.
        battle.OpenBattlescape();
        // The tally records the decision of a unit that surrenders (the reference's isSurrendering does, and the decision holds for the turn): a unit
        // that decides now keeps it when this command refuses, as it would have in the reference. That change is idempotent and marks the state changed.
        // The reference spawns first and tallies after: aliens that only the primed items bring count; the trial spawn on a copy shows whether
        // a unit or item they bring is refused.
        if (TrialSpawnRefusal(battle, content) is { } spawned) return Blocked(spawned);
        // (the constructor's too, after its casualties; the step's own events are not told, so these go with its result)
        var switched = battle.AutoCombatOpens();
        var (units, items) = battle.SpawnFromPrimedItems(content);
        battle.CheckBugHuntMode();
        // NextTurnState's constructor at X-COM's turn 0: the waves of the first turn.
        battle.RunReinforcements((int)campaign.Difficulty);
        battle.EnterInventory();
        return new CampaignCommandResult([new BriefingConfirmed(units, items), .. switched]);
    }

    /// <summary>
    /// Whether the briefing ends in the aliens' crash: on a copy of the battle, the casualty check and the primed items' spawns leave no live alien. The campaign's stream is put
    /// back afterwards, and the live battle is untouched.
    /// </summary>
    private bool CrashComes(BattleState battle, RuntimeContent content)
    {
        // Spawns only add aliens: a battle that has one the casualty check will not take out (no unit at 0 health that is not out yet) goes on, with no copy made.
        if (battle.Tally(record: false).LiveAliens > 0 && !battle.Units.Any(static unit => unit.OriginalFaction == BattleFaction.Hostile && !unit.IsOut && unit.Health <= 0))
            return false;
        var crash = false;
        TrialRefusal(battle, scratch =>
        {
            scratch.OpenBattlescape();
            scratch.SpawnFromPrimedItems(content);
            crash = scratch.Tally().LiveAliens == 0;
            return null;
        });
        return crash;
    }

    /// <summary>
    /// The primed items' spawns, run on a copy of the battle with the campaign's stream put back afterwards, so that a refusal
    /// changes nothing: a unit or item they bring that <see cref="BattleState.FirstTurnRefusal"/> refuses.
    /// </summary>
    private CampaignReason? TrialSpawnRefusal(BattleState battle, RuntimeContent content)
    {
        if (battle.PrimedSpawnItems().Count == 0) return null;
        return TrialRefusal(battle, scratch =>
        {
            scratch.SpawnFromPrimedItems(content);
            return scratch.FirstTurnRefusal();
        });
    }

    /// <summary>SavedBattleGame::startFirstTurn when the pre-battle inventory closes.</summary>
    private CampaignCommandResult StartFirstTurn()
    {
        if (_battle is not { Phase: BattlePhase.Inventory } battle) return Blocked(BattleFlowReasons.NotBeforeFirstTurn);
        var content = campaign.Content;
        if (battle.FirstTurnRefusal() is { } refusal) return Blocked(refusal);
        // btnOkClick saves the layout first, unless the alternate craft equipment management keeps it with the base screens.
        var saved = campaign.Options.AlternateCraftEquipmentManagement ? 0 : SaveEquipmentLayout(battle);
        // (The first turn's falls cannot refuse: a fall that knocks a unit out is a rule, not a refusal.)
        battle.StartFirstTurn(content, BattleRestoreCampaign.From(campaign));
        var started = new BattleFirstTurnStarted(battle.SelectedUnitId ?? -1) { LayoutsSaved = saved };
        // NextTurnState::close of the first turn: no live soldier (or no live alien) ends the battle before it begins, as at any other turn's start.
        battle.CloseFirstTurn();
        return new CampaignCommandResult([started, .. battle.Events.Drain()]);
    }

    public BattleBriefing? QueryBriefing() => campaign.Read(() => _battle is { Phase: not BattlePhase.InProgress } battle ? BriefingOf(battle, battle.BriefingFromCraft) : null);

    // A loaded battle no longer knows whether a craft brought it.
    public BattleBriefing? QueryBriefingAgain(bool ofCraft) => campaign.Read(() => _battle is { } battle
        ? BriefingOf(battle, ofCraft && campaign.BaseStates.Any(static owner => owner.Crafts.Any(static craft => craft.Logistics is { InBattlescape: true }))) : null);

    /// <summary>BriefingState's page: which deployment's briefing data shows, and the lines the briefing set.</summary>
    private BattleBriefing BriefingOf(BattleState battle, bool ofCraft)
    {
        var rules = campaign.Content.RuntimeRules;
        var deployments = rules.AlienDeployments;
        RuntimeAlienDeploymentRule? Find(string id) => id.Length != 0 && deployments.TryGet(id, out var handle) ? deployments[handle].Value : null;
        var mission = battle.MissionType;
        var deployment = Find(mission);
        if (mission == BaseDefenseMissionType)
        {
            if (Find(battle.AlienCustomDeploy) is { } custom && custom.Battle.Briefing.Description.Length != 0) deployment = custom;
        }
        else if (deployment is null && ofCraft)
        {
            // The craft's destination is the UFO that is in the battlescape; a fake underwater UFO uses the custom mission's deployment.
            var ufo = campaign.Handlers.Operation<ICampaignDeploymentHandOver>().UfoInBattlescape;
            if (ufo.Length != 0) deployment = Find(battle.AlienCustomMission.Length != 0 ? battle.AlienCustomMission : ufo);
        }
        return battle.BriefingOf(deployment?.Battle.Briefing ?? RuntimeBriefing.Default);
    }

    /// <summary>
    /// InventoryState::saveEquipmentLayout: every soldier of the battle gets the layout of its unit's inventory, in the campaign.
    /// Returns the number of soldiers whose layout was written.
    /// </summary>
    private int SaveEquipmentLayout(BattleState battle)
    {
        var layouts = battle.Inventory.SaveEquipmentLayout();
        var written = 0;
        foreach (var owner in campaign.BaseStates)
            for (var index = 0; index < owner.Soldiers.Count; index++)
            {
                var soldier = owner.Soldiers[index];
                if (!layouts.TryGetValue(soldier.Id, out var layout) || soldier.Personal is not { } personal) continue;
                owner.Soldiers[index] = soldier with { Personal = personal with { EquipmentLayout = layout } };
                written++;
            }
        return written;
    }

    /// <summary>
    /// Runs the briefing's spawn on a copy of the battle and returns what it refused, or null (the only copy left: the commands of the played battle
    /// have no refusal after a change and run on the live battle). Without the attached terrain files there is no copy.
    /// </summary>
    private CampaignReason? TrialRefusal(BattleState battle, Func<BattleState, CampaignReason?> run)
    {
        if (campaign.BattleTerrainFiles is not { } files) return null;
        var scratch = BattleState.Restore(battle.Capture(), campaign.Content, Loader(files),
            campaign.Handlers.Operation<ICampaignDeploymentHandOver>().UfoInBattlescape, BattleRestoreCampaign.From(campaign));
        // Runtime state a save does not keep is the live battle's, so the copy stops where the live walk would.
        foreach (var live in battle.Units)
            if (scratch.UnitById(live.Id) is { } copy)
            {
                // The restore recalculates the visible units; the live lists are kept up to date step by step, and a rule that reads one before a draw (close quarters
                // combat's sneak up) must see the live one. (Added first: adding a visible unit also joins it to the units spotted this turn, which are replaced below.)
                copy.ClearVisibleUnits();
                foreach (var visible in live.VisibleUnits) copy.AddToVisibleUnits(visible);
                copy.UnitsSpottedThisTurn.Clear();
                copy.UnitsSpottedThisTurn.AddRange(live.UnitsSpottedThisTurn);
                foreach (var faction in Enum.GetValues<BattleFaction>()) copy.SetSpottedBy(faction, live.IsSpottedBy(faction));
            }
        // The copy has the live battle's stream, link and hooks; it draws (a fire catching) and puts the stream back, so the live run draws the same numbers.
        (_runtime ?? throw new InvalidOperationException("A trial copy needs the battle's runtime.")).Adopt(scratch);
        var random = campaign.Random.State;
        try
        {
            return run(scratch);
        }
        finally
        {
            campaign.Random.Restore(random);
        }
    }

    public BattleSelectionView? QuerySelection(BattleViewer viewer) =>
        ReadBattle(battle => battle.SelectionView(viewer));

    public BattleLevelView? QueryLevel(BattleViewer viewer, int level) => ReadBattle(battle => battle.LevelView(viewer, level));

    public BattleDarkTerrain? QueryDarkTerrain(BattleViewer viewer) => ReadBattle(battle => battle.DarkTerrain(viewer));

    public BattleScriptValuesView? QueryScriptValues(BattleViewer viewer) => ReadBattle(battle => battle.ScriptValuesView(viewer));

    public IReadOnlyList<BattleItemView>? QueryItems(BattleViewer viewer) => ReadBattle(battle => battle.ItemViews(viewer));

    public BattleUnitInfo? QueryUnitInfo(BattleViewer viewer, int unitId) =>
        ReadBattle(battle => battle.UnitInfo(viewer, unitId));

    public BattleUnitStatsView? QueryUnitStats(BattleViewer viewer, int unitId) => ReadBattle(battle => battle.UnitStats(viewer, unitId));

    public BattleAlienInventoryView? QueryAlienInventory(BattleViewer viewer, int unitId) => ReadBattle(battle => battle.AlienInventory(viewer, unitId));

    public IReadOnlyList<int>? QueryUnitResponses(BattleViewer viewer, int unitId, BattleUnitResponse response) => ReadBattle(battle => battle.UnitResponses(viewer, unitId, response));

    public BattleMedikitAimView? QueryMedikitAim(BattleViewer viewer, int unitId, int itemId) => ReadBattle(battle => battle.MedikitAim(viewer, unitId, itemId));

    public BattleMedikitView? QueryMedikit(BattleViewer viewer, int unitId, int itemId) => ReadBattle(battle => battle.OpenMedikit(viewer, unitId, itemId));

    public BattleLegalActions? QueryLegalActions(BattleViewer viewer, int unitId) =>
        ReadBattle(battle => battle.LegalActions(viewer, unitId));

    public BattlePathView? QueryPath(BattleViewer viewer, int unitId, BattlePosition target, BattleMoveType move) =>
        ReadBattle(battle => battle.PathView(viewer, unitId, target, move));

    public BattleReachableView? QueryReachable(BattleViewer viewer, int unitId) =>
        ReadBattle(battle => battle.ReachableView(viewer, unitId));

    public BattleAimMenuView? QueryAimMenu(BattleViewer viewer, int unitId, int itemId) =>
        ReadBattle(battle => battle.AimMenu(ResearchGate(), viewer, unitId, itemId));

    public BattleSkillMenuView? QuerySkillMenu(BattleViewer viewer, int unitId) =>
        ReadBattle(battle => battle.SkillMenu(viewer, unitId));

    public BattleAimView? QueryAim(BattleViewer viewer, int unitId, int itemId, BattleAimKind kind, BattlePosition target, bool forceFire = false, string skill = "") =>
        ReadBattle(battle => battle.AimView(ResearchGate(), viewer, unitId, itemId, kind, target, forceFire, skill));

    public BattleCursorView? QueryCursor(BattleViewer viewer, BattleCursorAim aim, BattlePosition target, bool ctrl) =>
        ReadBattle(battle => battle.CursorView(ResearchGate(), viewer, aim, target, ctrl));

    public IReadOnlyList<BattleContactMark>? QueryContacts(BattleViewer viewer) => ReadBattle(battle => battle.ContactMarks(viewer));

    public IReadOnlyList<BattleHuntedUnit>? QueryBugHunt(BattleViewer viewer) => ReadBattle(battle => battle.HuntedUnits(viewer));

    public BattleExperienceView? QueryExperience(BattleViewer viewer) => ReadBattle(battle => battle.Experience(viewer));

    public BattleAutoCombatView? QueryAutoCombat(BattleViewer viewer) => ReadBattle(battle => battle.AutoCombatView(viewer));

    public IReadOnlyList<BattleMeleePreview>? QueryMeleePreview(BattleViewer viewer, int unitId) => ReadBattle(battle => battle.MeleePreview(ResearchGate(), viewer, unitId));

    /// <summary>
    /// A view of the battle, or <paramref name="without"/> with none. The views run the rules (the aim's sight runs the visibility scripts):
    /// an exception there is a defect like one in a command, so it faults the battle instead of reaching the client
    /// (audit BA10, ADR 0038), and the answer is <paramref name="failed"/>. As for the campaign's commands, an <see cref="ArgumentException"/> does not fault.
    /// </summary>
    private T? ReadBattle<T>(Func<BattleState, T?> read, T? without = null, T? failed = null) where T : class => campaign.Read(() =>
    {
        if (_battle is not { } battle) return without;
        try { return read(battle); }
        // An ArgumentException is the caller's argument (an unknown viewer), refused before the rules run: it reaches the caller.
        catch (Exception failure) when (failure is not (OutOfMemoryException or ArgumentException) && _runtime is { } runtime)
        {
            runtime.FaultWith(failure);
            return failed;
        }
    });

    /// <summary>What the battle asks of the saved game about research.</summary>
    private BattleResearchGate ResearchGate() => new BattleLink(campaign).Research;

    public BattleInventoryView? QueryInventory(BattleViewer viewer, int unitId) =>
        ReadBattle(battle => battle.InventoryView(ResearchGate(), viewer, unitId));

    public BattleInventoryDamageView? QueryInventoryDamage(BattleViewer viewer, int unitId, int itemId) =>
        ReadBattle(battle => battle.InventoryDamage(ResearchGate(), viewer, unitId, itemId));

    public IReadOnlyList<SoldierLayoutItem>? QueryInventoryLayout(BattleViewer viewer, int unitId) =>
        ReadBattle(battle => battle.Inventory.CopyLayout(viewer, unitId));

    public IReadOnlyList<GlobalInventoryLayoutView>? QueryGlobalInventoryLayouts(BattleViewer viewer) => ReadBattle(_ => viewer.Faction != BattleFaction.Player ? null
        : CampaignSnapshot.ReadOnly(campaign.GlobalEquipmentLayouts.Select(static (layout, index) => new GlobalInventoryLayoutView(index, layout.Name, layout.ArmorId, layout.Items.Count == 0))));

    public PersonalInventoryLayoutView? QueryPersonalInventoryLayout(BattleViewer viewer, int unitId) => ReadBattle(battle =>
        viewer.Faction == BattleFaction.Player && battle.Inventory.Available(unitId, out var unit) is null && unit!.SoldierId is { } id && campaign.BattleSoldier(id) is { Personal: var personal }
            ? new PersonalInventoryLayoutView(personal.PersonalEquipmentLayout, personal.PersonalEquipmentArmor) : null);

    public string? CheckInventoryMove(BattleViewer viewer, int unitId, int itemId, string slot, int slotX, int slotY) => ReadBattle(battle =>
    {
        // The code the move itself would get: a faulted battle refuses every command.
        if (_runtime?.Fault is not null) return BattleHostReasons.Faulted.Code;
        if (viewer.Faction != BattleFaction.Player) return BattleInventoryReasons.UnitUnavailable.Code;
        return battle.Inventory.PlanMove(unitId, itemId, slot ?? "", slotX, slotY, out _)?.Code;
    }, without: BattleInventoryReasons.Unavailable.Code, failed: BattleHostReasons.Faulted.Code);

    private static CampaignCommandResult Blocked(CampaignReason reason) =>
        new([CampaignActionBlocked.From(reason)]);

    /// <summary><c>PromotionsState</c>'s rows: each soldier at a base among <paramref name="promoted"/> (in the bases' and soldiers' order, each base's soldiers on their way to it after those at it), with his rank string and the base's name.</summary>
    internal static IReadOnlyList<ReportPromotion> PromotionRows(CampaignState campaign, IReadOnlySet<int> promoted)
    {
        var link = new BattleLink(campaign);
        List<ReportPromotion> rows = [];
        foreach (var owner in campaign.BaseStates)
        {
            foreach (var soldier in owner.Soldiers)
                if (promoted.Contains(soldier.Id) && link.DescribeSoldier(soldier.Id) is { } description)
                    rows.Add(new(soldier.Id, description.Name, description.Rank, owner.Name));
            // PromotionsState also walks the base's soldier transfers, listed under the destination base.
            foreach (var transfer in owner.Transfers)
                if (transfer is { Kind: CampaignTransferKind.Soldier, Delivered: false, Soldier: { Personal: { } personal } soldier } && promoted.Contains(soldier.Id))
                    rows.Add(new(soldier.Id, personal.Name, link.Rank(new(soldier.RuleId, personal)), owner.Name));
        }
        return rows;
    }

    /// <summary><c>Soldier::getRankString</c>.</summary>
    internal static string RankOf(CampaignState campaign, BattleSoldier soldier) => new BattleLink(campaign).Rank(soldier);

    /// <summary>What the battle asks of the campaign (<see cref="IBattleCampaignLink"/>): the mission count, the difficulty, the soldiers' names, the memorial and the personal light toggle.</summary>
    private sealed class BattleLink(CampaignState campaign) : IBattleCampaignLink
    {
        private static readonly string[] DefaultRanks = ["STR_ROOKIE", "STR_SQUADDIE", "STR_SERGEANT", "STR_CAPTAIN", "STR_COLONEL", "STR_COMMANDER"];

        public CampaignState? Campaign => campaign;

        public int MissionCount => campaign.MissionStatistics.Count;

        public int Difficulty => (int)campaign.Difficulty;

        public BattleResearchGate Research => new(campaign.HasCompletedResearch, campaign.DebugModeEnabled);

        public BattleSoldierDescription? DescribeSoldier(int soldierId)
        {
            if (campaign.BattleSoldier(soldierId) is not { } soldier) return null;
            return new(soldier.Personal.Name, RankString(soldier));
        }

        public string Rank(BattleSoldier soldier) => RankString(soldier);

        public BattleSoldier? SoldierOf(int soldierId) => campaign.BattleSoldier(soldierId);

        public bool ChangeSoldier(int soldierId, Func<SoldierPersonalState, SoldierPersonalState> change) => campaign.ChangeSoldier(soldierId, change);

        public void ChangeCampaign(Action<CampaignState> change) => change(campaign);

        public bool TogglePersonalLight
        {
            get => campaign.TogglePersonalLight;
            set => campaign.TogglePersonalLight = value;
        }

        public BattleMapVision MapVision
        {
            get => campaign.MapVision;
            set => campaign.MapVision = value;
        }

        /// <summary>Soldier::getRankString: the soldier type's own rank names, or the defaults.</summary>
        private string RankString(BattleSoldier soldier)
        {
            var rules = campaign.Content.RuntimeRules;
            if (!rules.Soldiers.TryGet(soldier.SoldierType, out var handle)) return DefaultRanks[0];
            var rule = rules.Soldiers[handle].Value;
            var names = rule.RankStrings;
            if (!rule.AllowPromotion && names.Count == 0) return "STR_RANK_NONE";
            var rank = soldier.Personal.Rank;
            if ((uint)rank >= (uint)DefaultRanks.Length) return "";
            return names.Count > rank ? names[rank] : DefaultRanks[rank];
        }

        public void KillSoldier(int soldierId, BattleUnitKillSnapshot cause) => campaign.KillSoldierInBattle(soldierId, cause);
    }
}
