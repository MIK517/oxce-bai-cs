using System.Collections.ObjectModel;
using Oxce.Core.Random;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Globals;

namespace Oxce.Gameplay.Campaigns;

public sealed partial class CampaignState : Contracts.IActorCommandTarget, ICampaignQuery
{
    public const int BaseGridSize = 6;
    public const int MaximumCommandTicks = 1_000_000;

    private readonly RuntimeContent _content;
    private readonly IStatefulRandomSource _random;
    private readonly List<CountryState> _countries;
    private readonly List<RegionState> _regions;
    private readonly List<BaseState> _bases;
    private readonly SortedDictionary<string, int> _nextIds;
    private readonly List<long> _funds;
    private readonly List<long> _maintenance;
    private readonly List<long> _incomes;
    private readonly List<long> _expenditures;
    private readonly List<int> _researchScores;
    private readonly object _transactionGate = new();
    private readonly CampaignHandlerTable _handlers;
    private ScriptValueState? _scriptValues;
    private HashSet<string> _completedResearch = new(StringComparer.Ordinal);
    private Dictionary<string, int> _researchRuleStatus = new(StringComparer.Ordinal);
    private Dictionary<string, int> _manufactureRuleStatus = new(StringComparer.Ordinal);
    private Dictionary<string, int> _monthlyPurchaseLog = new(StringComparer.Ordinal);
    private bool _debugMode;

    /// <summary>SavedGame::getWarned/setWarned, read and changed by the monthly report.</summary>
    internal bool Warned { get; set; }

    /// <summary>
    /// SavedGame::_togglePersonalLight (on): the soldiers' personal light as the player last left it, which a battle starts with and its toggle writes when a mod fixes
    /// <c>oxceTogglePersonalLightType</c> at 2 (kept per campaign, <see cref="Battles.BattleOptions.TogglePersonalLightType"/>).
    /// </summary>
    internal bool TogglePersonalLight { get; set; } = true;

    /// <summary>SavedGame::_toggleNightVision and _toggleBrightness (off): how the player's map was last seen, where the options keep it per campaign (<see cref="Battles.BattleOptions.ToggleNightVisionType"/>).</summary>
    internal BattleMapVision MapVision { get; set; }

    /// <summary>
    /// The user's options the host gave this campaign, after the mods' recommended and fixed options were applied to them (<see cref="Oxce.Core.Options.ModUserOptions.Apply"/>):
    /// every battle plays with them (<see cref="Battles.BattleOptions.For(Oxce.Mods.Rulesets.Runtime.RuntimeRuleCatalog, Oxce.Core.Options.UserOptions?, CampaignOptions?)"/>, set again by <see cref="SetOptions"/>). Null until the host sets it: the battle then reads the defaults with the content's fixed options over
    /// them. Host state, not campaign state: a save does not hold it (ADR 0046).
    /// </summary>
    public Oxce.Core.Options.UserOptions? UserOptions { get; set; }

    /// <summary>
    /// The host's set-options action (ADR 0054, "One options factory and the set-options action"; the reference's options screens write <c>Options</c>, which the campaign and
    /// the battle read at once): between commands, the campaign takes the new user options, its options read from them again (<see cref="CampaignOptions.WithUserOptions"/>),
    /// and a running battle the options the one factory builds from them, which change no player's <c>autoCombat</c> switch (ADR 0056). It is no player's command; the battle's
    /// revision moves once when it changes, and the host moves the session's (<c>CampaignSession.NoteHostChange</c>).
    /// </summary>
    /// <param name="options">The user options, with the mods' recommended and fixed options applied (<see cref="Oxce.Core.Options.ModUserOptions.Apply"/>).</param>
    public void SetOptions(Oxce.Core.Options.UserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        lock (_transactionGate)
        {
            var campaignOptions = Options.WithUserOptions(options);
            var battle = _handlers.Query<Battles.ICampaignBattleOptions>();
            var battleOptions = Battles.BattleOptions.For(_content.RuntimeRules, options, campaignOptions);
            (UserOptions, Options) = (options, campaignOptions);
            battle?.UseOptions(battleOptions);
        }
    }

    /// <summary>SavedGame::_missionStatistics, which commendations read; the debriefing adds an entry for each battle.</summary>
    internal IReadOnlyList<MissionStatisticSnapshot> MissionStatistics { get; private set; } = [];
    private readonly List<DeadSoldierSnapshot> _deadSoldiers = [];
    private CampaignTimeProfile? _timeProfile;

    internal CampaignState(
        RuntimeContent content,
        IStatefulRandomSource random,
        CampaignIdentity identity,
        CampaignDifficulty difficulty,
        CampaignTime time,
        int ending,
        int monthsPassed,
        int daysPassed,
        IEnumerable<long> funds,
        IEnumerable<long> maintenance,
        IEnumerable<long> incomes,
        IEnumerable<long> expenditures,
        IEnumerable<int> researchScores,
        IEnumerable<KeyValuePair<string, int>> nextIds,
        IEnumerable<CountryState> countries,
        IEnumerable<RegionState> regions,
        IEnumerable<BaseState> bases,
        ScriptValueState? scriptValues,
        ScriptTagTable? scriptTags)
    {
        if (scriptTags is not null && !ReferenceEquals(scriptTags.Content, content))
            throw new ArgumentException("The script tag table was made for other content.", nameof(scriptTags));
        _content = content;
        _scriptTags = scriptTags;
        _random = random;
        Identity = ValidateIdentity(identity);
        Difficulty = ValidateDifficulty(difficulty);
        Time = time.Validate();
        Ending = ending;
        MonthsPassed = monthsPassed;
        DaysPassed = daysPassed;
        _funds = funds.ToList();
        _maintenance = maintenance.ToList();
        _incomes = incomes.ToList();
        _expenditures = expenditures.ToList();
        _researchScores = researchScores.ToList();
        _nextIds = new SortedDictionary<string, int>(nextIds.ToDictionary(), StringComparer.Ordinal);
        _countries = countries.ToList();
        _regions = regions.ToList();
        _bases = bases.ToList();
        _scriptValues = scriptValues;
        _handlers = BuildHandlers();
        ValidateState();
    }

    private ScriptTagTable? _scriptTags;

    /// <summary>The tag table the campaign's scripts read and write: the host's, or the campaign's own when the host gave none.</summary>
    internal ScriptTagTable ScriptTags => _scriptTags ??= new ScriptTagTable(_content);

    public CampaignIdentity Identity { get; private set; }

    /// <summary>
    /// <c>SavedGame::setName</c>: the host names the campaign as the save it is about to write. It is no command: the name is the
    /// save's, and no rule reads it.
    /// </summary>
    public void Rename(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        lock (_transactionGate) Identity = Identity with { Name = name };
    }

    public CampaignOptions Options { get; internal set; } = new();

    /// <summary>SavedGame::_debug: every research counts as done for what a battle asks (<c>isResearched</c>).</summary>
    internal bool DebugModeEnabled => _debugMode;

    /// <summary>Optional time-advance diagnostics (<see cref="CampaignTimeProfile"/>); null by default. It
    /// never changes gameplay and is not saved.</summary>
    public CampaignTimeProfile? TimeProfile
    {
        get { lock (_transactionGate) return _timeProfile; }
        set { lock (_transactionGate) _timeProfile = value; }
    }

    /// <summary>
    /// The installation's terrain files, which battle generation reads (ADR 0038). The host attaches them; they are
    /// not campaign state, are not saved and are not copied to shadows. Null means battles cannot be generated.
    /// </summary>
    public Battles.Terrain.IBattleTerrainFiles? BattleTerrainFiles
    {
        get { lock (_transactionGate) return _battleTerrainFiles; }
        set { lock (_transactionGate) _battleTerrainFiles = value; }
    }

    private Battles.Terrain.IBattleTerrainFiles? _battleTerrainFiles;
    public CampaignDifficulty Difficulty { get; }
    public CampaignTime Time { get; private set; }
    public int Ending { get; private set; }

    /// <summary>SavedGame::setEnding: 1 is END_WIN, 2 is END_LOSE.</summary>
    internal void EndCampaign(int ending) => Ending = ending;

    /// <summary>Removes a destroyed base with everything it holds (Base's destructor).</summary>
    internal void RemoveBase(BaseState owner) => _bases.Remove(owner);
    public int MonthsPassed { get; private set; }
    public int DaysPassed { get; private set; }

    public CampaignCommandResult Execute(ICampaignCommand command) => Execute(Contracts.PlayerId.Local, command);

    /// <summary>Runs <paramref name="command"/> for <paramref name="actor"/>, whose per-player state (quotes) it may use.</summary>
    public CampaignCommandResult Execute(Contracts.PlayerId actor, ICampaignCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        lock (_transactionGate)
        {
            var previous = _actor;
            _actor = actor;
            try { return ExecuteCore(command); }
            finally { _actor = previous; }
        }
    }

    private Contracts.PlayerId _actor = Contracts.PlayerId.Local;

    private CampaignCommandResult ExecuteCore(ICampaignCommand command)
    {
        if (_faulted is { } faulted) return new CampaignCommandResult([new CampaignActionBlocked(faulted)]);
        if (Ending != 0) return new CampaignCommandResult([new CampaignActionBlocked("This campaign has ended.")]);
        if (!_handlers.TryGetCommand(command.GetType(), out var handler))
        {
            // A battle command no handler takes is a refusal, as the battle's own registry answers it (ADR 0037 rule 2, ADR 0038).
            if (command is Contracts.IBattleCommand)
                return new CampaignCommandResult([CampaignActionBlocked.From(Contracts.BattleHostReasons.UnknownCommand)]);
            throw new ArgumentException($"Unsupported campaign command '{command.GetType().Name}'.",
                nameof(command));
        }
        CampaignCommandResult result;
        try
        {
            result = _handlers.CommandGate(command) ?? handler(command);
            // A command that makes the prison type fit (the containment screen's Transfer) closes its decision.
            if (_containmentDecisions.Count != 0) result = CloseContainmentAfter(result);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException && !(failure is ArgumentException && MayBeCallersArgument(command)))
        {
            // The battle's fault model for the campaign (audit ST7, ADR 0038): a command that throws may have changed some
            // of the campaign (a dogfight step that wrote one window's damage), so every later command and the save are
            // refused until a load. An ArgumentException is the caller's argument, refused before anything changes.
            _faulted ??= $"The campaign stopped after an internal error ({failure.GetType().Name}: {failure.Message}) and refuses further commands; load the last save.";
            throw;
        }
        VerifyAfter(command);
        return result;
    }

    /// <summary>
    /// Whether an <see cref="ArgumentException"/> of the command can be about what the caller gave it. A step of time or of the dogfights
    /// whose own arguments are good has handlers that change the campaign and nothing left for the caller to correct.
    /// </summary>
    private static bool MayBeCallersArgument(ICampaignCommand command) => command switch
    {
        AdvanceCampaignTime { FiveSecondTicks: > 0 and <= MaximumCommandTicks } advance => !Enum.IsDefined(advance.SelectedSpeed),
        World.AdvanceInterceptions => false,
        _ => true,
    };

    /// <summary>Why the campaign refuses every command until a load (a command threw, audit ST7), or null.</summary>
    public string? QueryFault()
    {
        lock (_transactionGate) return _faulted;
    }

    /// <summary>
    /// Why the campaign cannot be saved now, or null. The reference cannot save under a modal window whose OK has
    /// gameplay effects (D2); a save made there would lose them on reload.
    /// </summary>
    public string? QuerySaveRefusal()
    {
        lock (_transactionGate) return SaveRefusal();
    }

    // An ended campaign's open windows are moot: the reference's game-over video drops its queued popups (ADR 0036).
    // A faulted campaign may hold a half-applied command: it is never saved (audit ST7).
    private string? SaveRefusal() => _faulted ?? (Ending != 0 ? null : _handlers.SaveGate());

    /// <summary>The snapshot to save, taken under the same lock as the refusal check; null with the reason when refused.</summary>
    public CampaignSnapshot? CaptureForSave(out string? refusal)
    {
        lock (_transactionGate)
        {
            refusal = SaveRefusal();
            return refusal is null ? CaptureCore() : null;
        }
    }

    public CampaignSnapshot Capture()
    {
        lock (_transactionGate) return CaptureCore();
    }

    /// <summary>Returns a capability query; implementations take the transaction gate themselves.</summary>
    public TQuery? GetQuery<TQuery>() where TQuery : class => _handlers.Query<TQuery>();

    internal RuntimeContent Content => _content;

    internal IStatefulRandomSource Random => _random;

    // Concrete lists keep per-tick world loops on struct enumerators.
    internal List<BaseState> BaseStates => _bases;

    /// <summary>
    /// SavedGame::getSoldier for a battle unit: the soldier of that ID at a base, else among the dead, as its type and
    /// personal state; null when no soldier has the ID or it has no personal state.
    /// </summary>
    internal Battles.BattleSoldier? BattleSoldier(int id)
    {
        foreach (var owner in _bases)
            foreach (var soldier in owner.Soldiers)
                if (soldier.Id == id)
                    return soldier.Personal is { } personal ? new(_content.RuntimeRules.Soldiers.GetExternalId(soldier.Rule), personal) : null;
        foreach (var dead in _deadSoldiers)
            if (dead.Soldier.Id == id)
                return dead.Soldier.Personal is { } personal ? new(dead.Soldier.RuleId, personal) : null;
        return null;
    }

    /// <summary><c>Craft::getMaxUnitsClamped</c> of the craft that a living soldier is on, or null for one without a craft.</summary>
    internal int? CrewSpaceOfSoldiersCraft(int soldierId)
    {
        var rules = _content.RuntimeRules;
        foreach (var owner in _bases)
            foreach (var soldier in owner.Soldiers)
                if (soldier.Id == soldierId)
                    return soldier.Personal is { CraftType.Length: > 0 } personal && owner.Crafts.Find(craft => craft.Id == personal.CraftId && rules.Crafts.GetExternalId(craft.Rule) == personal.CraftType) is { } craft
                        ? CraftLogistics.EffectiveSoldierCapacity(rules.Crafts[craft.Rule].Value, craft.Logistics.Weapons, rules) : null;
        return null;
    }

    /// <summary>The base with the ID, or null.</summary>
    internal BaseState? BaseById(int id) => _bases.Find(candidate => candidate.Id == id);

    /// <summary>The index in the base's crafts of the craft with the ID and type (crafts are numbered per type), or -1.</summary>
    internal int CraftIndex(BaseState owner, int craftId, string craftType) =>
        owner.Crafts.FindIndex(craft => craft.Id == craftId && _content.RuntimeRules.Crafts.GetExternalId(craft.Rule) == craftType);

    /// <summary>The base's craft with the ID and type, or null.</summary>
    internal CraftState? CraftById(BaseState owner, int craftId, string craftType) =>
        CraftIndex(owner, craftId, craftType) is var index and >= 0 ? owner.Crafts[index] : null;

    internal List<CountryState> CountryStates => _countries;

    internal List<RegionState> RegionStates => _regions;

    internal T Read<T>(Func<T> query)
    {
        lock (_transactionGate) return query();
    }

    /// <summary><see cref="Read{T}(Func{T})"/> without a closure, for what is asked at each pass.</summary>
    internal T Read<TState, T>(Func<TState, T> query, TState state)
    {
        lock (_transactionGate) return query(state);
    }

    public CampaignOverview QueryOverview()
    {
        lock (_transactionGate)
        {
            return new CampaignOverview(
                Identity.Id,
                Identity.Name,
                Time,
                DaysPassed,
                _funds[^1],
                _countries.Count,
                _regions.Count,
                CampaignSnapshot.ReadOnly(_bases.Select(QueryBase)));
        }
    }

    public CampaignStores QueryStores(int baseId)
    {
        lock (_transactionGate)
        {
            var state = FindBase(baseId);
            var incoming = state.Transfers.Where(t => !t.Delivered && t.Kind == CampaignTransferKind.Item)
                .GroupBy(t => t.RuleId, StringComparer.Ordinal).ToDictionary(g => g.Key,
                    g => Shown(g.Sum(t => (long)t.Quantity)), StringComparer.Ordinal);
            var items = _content.RuntimeRules.Items.Rules.Select(r => new CampaignStoreItem(r.Id,
                r.Value.Name.Length == 0 ? r.Id : r.Value.Name,
                state.Items.GetValueOrDefault(_content.RuntimeRules.Items.GetRequired(r.Id)),
                incoming.GetValueOrDefault(r.Id), r.Value.Size)).Where(i => i.Stored != 0 || i.Incoming != 0);
            var transfers = state.Transfers.Where(t => !t.Delivered).Select(t => new CampaignIncomingTransfer(
                t.Id, t.Kind, t.Soldier?.Personal?.Name ?? (t.Kind switch
                {
                    CampaignTransferKind.Scientist => "STR_SCIENTIST",
                    CampaignTransferKind.Engineer => "STR_ENGINEER",
                    _ => t.RuleId,
                }), t.Quantity, t.Hours));
            return new(baseId, UsedStores(state), Shown(AvailableStores(state)), Shown(UsedQuarters(state)), Shown(AvailableQuarters(state)),
                CampaignSnapshot.ReadOnly(items), CampaignSnapshot.ReadOnly(transfers));
        }
    }

    private CampaignSnapshot CaptureCore() => _handlers.Capture(new(
            Identity with { ActiveMods = CampaignSnapshot.ReadOnly(Identity.ActiveMods) },
            Difficulty,
            Time,
            Ending,
            MonthsPassed,
            DaysPassed,
            _random.State,
            CampaignSnapshot.ReadOnly(_funds),
            CampaignSnapshot.ReadOnly(_maintenance),
            CampaignSnapshot.ReadOnly(_incomes),
            CampaignSnapshot.ReadOnly(_expenditures),
            CampaignSnapshot.ReadOnly(_researchScores),
            CampaignSnapshot.ReadOnlyIds(_nextIds),
            CampaignSnapshot.ReadOnly(_countries.Select(CaptureCountry)),
            CampaignSnapshot.ReadOnly(_regions.Select(CaptureRegion)),
            CampaignSnapshot.ReadOnly(_bases.Select(CaptureBase)),
            CampaignSnapshot.ReadOnly(_scriptValues?.Capture() ?? []))
    {
        DeadSoldiers = CampaignSnapshot.ReadOnly(_deadSoldiers),
        DebugMode = _debugMode,
        Warned = Warned,
        TogglePersonalLight = TogglePersonalLight,
        MapVision = MapVision,
        MissionStatistics = MissionStatistics,
        Options = Options,
    });

    /// <summary>
    /// SavedGame::killSoldier with resetArmor and Soldier::die: the soldier leaves its base for the memorial in
    /// its rule's default armor, without craft, training, wounds, recovery or equipment layout (the save writes none for him), dated now.
    /// </summary>
    internal void KillSoldier(BaseState owner, SoldierState soldier, bool resetArmor = true, Battles.BattleUnitKillSnapshot? cause = null)
    {
        if (!owner.Soldiers.Remove(soldier)) throw new InvalidOperationException("The soldier is not at that base.");
        var rules = _content.RuntimeRules;
        var rule = rules.Soldiers[soldier.Rule].Value;
        // killSoldier(resetArmor: false), a death in battle, leaves the geoscape armor alone: the battle's armor would reset to it on a reload.
        var personal = soldier.Personal is not { } alive ? null : alive with
        {
            Armor = resetArmor ? rules.Armors.GetExternalId(rule.Armor) : alive.Armor,
            ReplacedArmor = resetArmor ? "" : alive.ReplacedArmor,
            TransformedArmor = resetArmor ? "" : alive.TransformedArmor,
            CraftType = "",
            CraftId = 0,
            PsiTraining = false,
            Training = false,
            ReturnToTrainingWhenHealed = false,
            ManaMissing = 0,
            HealthMissing = 0,
            Recovery = 0,
            EquipmentLayout = [],
            PersonalEquipmentLayout = [],
            Death = null,
        };
        _deadSoldiers.Add(new DeadSoldierSnapshot(
            new SoldierSnapshot(rules.Soldiers.GetExternalId(soldier.Rule), soldier.Id) { PreservationKey = soldier.PreservationKey, Personal = personal },
            Time)
        { Cause = cause });
    }

    /// <summary>
    /// SavedGame::killSoldier(false, soldier, cause) for a soldier who died in battle: the soldier leaves its base for the memorial
    /// with the cause of death and keeps the armor it wore. Returns false for a soldier no base holds.
    /// </summary>
    internal bool KillSoldierInBattle(int soldierId, Battles.BattleUnitKillSnapshot cause)
    {
        foreach (var owner in _bases)
            foreach (var soldier in owner.Soldiers)
                if (soldier.Id == soldierId)
                {
                    KillSoldier(owner, soldier, resetArmor: false, cause);
                    return true;
                }
        return false;
    }

    /// <summary>
    /// Restores a captured campaign. <paramref name="battleTerrainFiles"/> are the installation's terrain files (attached
    /// as <see cref="BattleTerrainFiles"/>); a snapshot with a battle needs them, since the battle's map loads its data sets.
    /// <paramref name="scriptTags"/> is the host's tag table of the content, whose writes a load keeps; without one the campaign has its own.
    /// <paramref name="fromSave"/> is for a saved game: its crafts are given their destinations anew, as <c>Craft::load</c> does.
    /// </summary>
    public static CampaignState Restore(
        CampaignSnapshot snapshot,
        RuntimeContent content,
        IStatefulRandomSource random,
        Battles.Terrain.IBattleTerrainFiles? battleTerrainFiles = null,
        Oxce.Core.Options.UserOptions? userOptions = null,
        ScriptTagTable? scriptTags = null,
        bool fromSave = false) =>
        Restore(snapshot, content, random, battleTerrainFiles, userOptions, scriptTags, fromSave, copy: false);

    /// <summary>
    /// True for a copy of another campaign (<see cref="CreateShadow"/>): it takes the state as it is, without what a load makes of a save
    /// whose rules or links are gone, as such a change would come into the campaign with the next promoted tick.
    /// </summary>
    internal bool IsCopy { get; private init; }

    private static CampaignState Restore(
        CampaignSnapshot snapshot,
        RuntimeContent content,
        IStatefulRandomSource random,
        Battles.Terrain.IBattleTerrainFiles? battleTerrainFiles,
        Oxce.Core.Options.UserOptions? userOptions,
        ScriptTagTable? scriptTags,
        bool fromSave,
        bool copy)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(snapshot.Options);
        if (snapshot.Options.MaximumBases <= 0) throw new InvalidDataException("Maximum base count must be positive.");
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(random);
        if (!content.Capabilities.Has(ContentLoadStage.RuntimeLinked))
            throw new InvalidOperationException("Campaign restoration requires runtime-linked content.");

        var rules = content.RuntimeRules;
        var countries = snapshot.Countries.Select(country => new CountryState(
            rules.Countries.GetRequired(country.RuleId),
            [.. country.Funding],
            [.. country.ActivityXcom],
            [.. country.ActivityAlien],
            country.Pact,
            country.NewPact,
            country.CancelPact,
            RestoreScriptValues(content, "Country", country.ScriptValues))).ToArray();
        var regions = snapshot.Regions.Select(region => new RegionState(
            rules.Regions.GetRequired(region.RuleId),
            [.. region.ActivityXcom],
            [.. region.ActivityAlien])).ToArray();
        // A vehicle that this port made without rounds (ADR 0045) gets them by a load, and by no copy.
        var madeHere = copy ? null : FormattableString.Invariant($"created:{snapshot.Identity.Id}:vehicle:");
        var bases = snapshot.Bases.Select(source => RestoreBase(source, content, madeHere)).ToArray();
        EnsureUnique(snapshot.CompletedResearch, "completed research IDs");
        foreach (var research in snapshot.CompletedResearch) ArgumentException.ThrowIfNullOrWhiteSpace(research);
        foreach (var purchase in snapshot.MonthlyPurchaseLog)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(purchase.Key);
            if (purchase.Value < 0) throw new InvalidDataException("Monthly purchase counts cannot be negative.");
        }
        if (snapshot.CustomRuleCraftDeployments.Sum(static pair => pair.Value.Count) > MaximumLogisticsLines)
            throw new InvalidDataException("Custom craft deployments exceed their supported size.");

        var previousRandomState = random.State;
        try
        {
            random.Restore(snapshot.RandomState);
            var campaign = new CampaignState(
                content,
                random,
                snapshot.Identity,
                snapshot.Difficulty,
                snapshot.Time,
                snapshot.Ending,
                snapshot.MonthsPassed,
                snapshot.DaysPassed,
                snapshot.Funds,
                snapshot.Maintenance,
                snapshot.Incomes,
                snapshot.Expenditures,
                snapshot.ResearchScores,
                snapshot.NextIds,
                countries,
                regions,
                bases,
                RestoreScriptValues(content, "GeoscapeGame", snapshot.ScriptValues),
                scriptTags)
            {
                _battleTerrainFiles = battleTerrainFiles,
                IsCopy = copy,
                // Set before the handlers restore the saved battle, which plays with them (BattleOptions.For).
                UserOptions = userOptions,
                _debugMode = snapshot.DebugMode,
                Warned = snapshot.Warned,
                TogglePersonalLight = snapshot.TogglePersonalLight,
                MapVision = snapshot.MapVision,
                MissionStatistics = CampaignSnapshot.ReadOnly(snapshot.MissionStatistics),
                // Mods that fix user options override the options a save was made with.
                Options = copy ? snapshot.Options : snapshot.Options.WithFixedUserOptions(content.RuntimeRules.Campaign.FixedUserOptions),
            };
            foreach (var dead in snapshot.DeadSoldiers)
            {
                ArgumentNullException.ThrowIfNull(dead?.Soldier);
                campaign._deadSoldiers.Add(dead);
            }
            campaign._handlers.Restore(snapshot);
            if (fromSave) campaign._handlers.Operation<World.ICampaignSaveLoad>().SetLoadedDestinations();
            // A copy is judged when it has the live state too (CreateShadow).
            if (!copy) campaign._handlers.Validate();
            return campaign;
        }
        catch
        {
            random.Restore(previousRandomState);
            throw;
        }
    }

    /// <summary>Initializes capability state of a campaign created by <see cref="CampaignFactory"/>.</summary>
    internal CampaignState InitializeNew()
    {
        _handlers.Initialize();
        _handlers.Validate();
        return this;
    }

    // SavedGame::getId keys are external names: whitespace is significant and the empty name is a key like another
    // (a deployment with an empty markerName draws from it).
    internal int NextId(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!_nextIds.TryGetValue(name, out var next)) next = 1;
        _nextIds[name] = checked(next + 1);
        return next;
    }

    internal int PeekNextId(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _nextIds.GetValueOrDefault(name, 1);
    }

    private CampaignCommandResult Advance(AdvanceCampaignTime command)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(command.FiveSecondTicks);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(command.FiveSecondTicks, MaximumCommandTicks);
        if (!Enum.IsDefined(command.SelectedSpeed)) throw new ArgumentOutOfRangeException(nameof(command), "Selected speed is invalid.");
        var previous = Time;
        // The summaries of productions that ended earlier were closed before time moved on.
        _randomSaleRights.Clear();
        var effects = new TimeEffects(this, command.SelectedSpeed);
        var result = CampaignTimeDispatcher.Advance(Time, command.FiveSecondTicks, effects);
        var advanced = new CampaignTimeAdvanced(previous, Time, result.Summary) { SelectedSpeed = command.SelectedSpeed };
        if (effects.Events is { } notifications)
        {
            notifications.Insert(0, advanced);
            if (result.BlockedReason is { } blocked) notifications.Add(new CampaignActionBlocked(blocked));
            return new CampaignCommandResult(CampaignSnapshot.ReadOnly(notifications));
        }
        return new CampaignCommandResult(result.BlockedReason is { } reason
            ? [advanced, new CampaignActionBlocked(reason)] : [advanced]);
    }

    internal sealed class TimeEffects(CampaignState campaign,
        CampaignTimeSpeed selectedSpeed = CampaignTimeSpeed.FiveSeconds) : ICampaignTimeEffects
    {
        public List<ICampaignEvent>? Events { get; private set; }
        /// <summary>Craft identified by base, rule type and ID; a craft list can grow within a tick.</summary>
        internal List<(int BaseId, string CraftTypeId, int CraftId)> AutoPatrolCandidates { get; } = [];
        public CampaignTime Current => campaign.Time;
        public CampaignTimeSpeed SelectedSpeed { get; } = selectedSpeed;
        public void Notify(ICampaignEvent notification)
        {
            (Events ??= []).Add(notification);
            _paused |= notification is not IPassingCampaignEvent;
        }

        // GeoscapeState::popup's _pause.
        private bool _paused;

        /// <summary>The level from which ticks are promoted, five seconds only in tests.</summary>
        private readonly CampaignTimeTrigger _promotedFrom = PromotedFrom;
        private readonly int _fiveSecondShare = FiveSecondShare;
        private readonly Dictionary<World.FiveSecondEvent, int>? _countedEvents = FiveSecondEvents;

        // ADR 0058, "The shape of a promoted tick": the campaign checks only what holds the clock. A tick that is not promoted needs
        // no other check ("Why a direct five-second tick needs no proof"), and a promoted one is checked by what it does on its shadow.
        public string? Preflight(CampaignTime nextTime, CampaignTimeTrigger highestTrigger)
        {
            HasPromotion = false;
            if (campaign._handlers.Preflight(nextTime, campaign._timeProfile) is { } held) return held;
            HasPromotion = _promotedFrom != NeverPromoted && (highestTrigger >= PromotionLevel ||
                _promotedFrom == CampaignTimeTrigger.FiveSeconds && InFiveSecondShare(nextTime, _fiveSecondShare) || HasDueEvent());
            return null;
        }

        private bool HasDueEvent()
        {
            var steps = new CampaignTimeProfile.Steps(campaign._timeProfile);
            var due = campaign.DueFiveSecondEvent(SelectedSpeed);
            steps.Mark(CampaignTimeProfile.FiveSecondEvents);
            if (_countedEvents is not null) _countedEvents[due] = _countedEvents.GetValueOrDefault(due) + 1;
            return due != World.FiveSecondEvent.None;
        }

        public bool HasPromotion { get; private set; }

        // ADR 0058: a ten-minute or longer tick, and a five-second one in which an event is due, runs on a shadow with every level.
        // If the shadow's handlers complete, the campaign adopts its state, the random source's state (shared, so already
        // advanced) and its notifications; otherwise the tick is refused with the reason and the real campaign is untouched.
        public string? Promote(CampaignTime nextTime, CampaignTimeTrigger highestTrigger, out bool paused)
        {
            TimeEffects? effects = null;
            var shadowPaused = false;
            paused = false;
            var refused = campaign.RunOnShadow(shadow =>
            {
                var steps = new CampaignTimeProfile.Steps(campaign._timeProfile);
                effects = new TimeEffects(shadow, SelectedSpeed);
                for (var trigger = (int)highestTrigger; trigger >= 0; trigger--) shadowPaused |= effects.Apply(nextTime, (CampaignTimeTrigger)trigger);
                steps.Mark(CampaignTimeProfile.PromotionPrefix + "handlers");
                return null;
            }, error => TickRefusal(error, highestTrigger));
            if (refused is not null) return refused;
            if (effects!.Events is { } notifications)
                foreach (var notification in notifications) Notify(notification);
            paused = shadowPaused;
            PromotedTicksInThisFlow.Value++;
            return null;
        }

        /// <summary>
        /// True in the trial of a debriefing's event (<see cref="InstantEventReason"/>): its payload proves the ad hoc mission scripts
        /// for every draw before it runs them, as the real run may draw others (ADR 0058).
        /// </summary>
        internal bool ProvesAdhocMissions { get; init; }

        public bool Apply(CampaignTime current, CampaignTimeTrigger trigger)
        {
            campaign.Time = current;
            campaign._handlers.Apply(trigger, this, campaign._timeProfile);
            return _paused;
        }
    }

    private static readonly AsyncLocal<bool?> StageEveryTickOnThisFlow = new();

    /// <summary>
    /// Test-only, the staged mode (ADR 0058, "The test switch and the staged mode"): five-second ticks without an event are
    /// promoted too (<see cref="PromotedFrom"/>, <see cref="FiveSecondShare"/>) and every new shadow is compared
    /// (<see cref="ComparedShadows"/>). It never changes a state; a difference is a defect in the copy, in the adoption or in
    /// the test of the events. Setting it applies to the current async flow, ahead of
    /// <see cref="StageEveryTickEverywhere"/>, so a test of what a five-second tick does on the campaign itself can turn it off.
    /// </summary>
    internal static bool StageEveryTick
    {
        get => StageEveryTickOnThisFlow.Value ?? StageEveryTickEverywhere;
        set => StageEveryTickOnThisFlow.Value = value;
    }

    /// <summary>Test-only: <see cref="StageEveryTick"/> for every campaign in the process (verification runs).</summary>
    internal static bool StageEveryTickEverywhere { get; set; }

    /// <summary>
    /// Test-only: compare a new shadow's snapshot with the original's (<see cref="VerifyNewShadow"/>). The test assemblies
    /// enable it for every test; it never changes a result. It also has the campaign judged after every command (<see cref="VerifyAfter"/>).
    /// </summary>
    internal static bool CompareNewShadows { get; set; }

    /// <summary>
    /// Set when a command threw (an adoption that failed half way, any other defect); every later command and the save refuse.
    /// </summary>
    private string? _faulted;

    /// <summary>A copy for a promoted tick, a command that runs a longer level or the trial of a debriefing's event: the save-neutral state, this random source and transient state.</summary>
    /// <param name="ownRandom">The stream and a tag table of its own, for a copy whose run must leave no trace (<see cref="VerifyAfter"/>).</param>
    internal CampaignState CreateShadow(bool withoutBattle = false, bool ownRandom = false)
    {
        var previous = TestCapabilities.Value;
        TestCapabilities.Value = _testCapabilities;
        try
        {
            var shadow = Restore(withoutBattle ? Capture() with { Battle = null } : Capture(), _content, ownRandom ? new SplitMix64RandomSource(_random.State) : _random,
                _battleTerrainFiles, UserOptions, ownRandom ? null : ScriptTags, fromSave: false, copy: true);
            _handlers.CopyTransientTo(shadow._handlers);
            shadow._handlers.Validate();
            return shadow;
        }
        finally { TestCapabilities.Value = previous; }
    }

    private void RegisterCalendar(CampaignCapabilityRegistry registry)
    {
        registry.Operation<ICampaignInitialWorldCalendar>(this);
        registry.Command<AdvanceCampaignTime>(Advance);
        registry.Command<PlaceStartingBase>(Place);
        registry.Timed(CampaignTimeTrigger.OneMonth, CampaignTimeOrder.MonthCalendar, "months passed",
            _ => MonthsPassed = checked(MonthsPassed + 1));
        registry.Timed(CampaignTimeTrigger.OneDay, CampaignTimeOrder.DayCalendar, "days passed",
            _ => DaysPassed = checked(DaysPassed + 1));
    }

    private CampaignCommandResult Place(PlaceStartingBase command)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(command.BaseIndex);
        if ((uint)command.BaseIndex >= (uint)_bases.Count) throw new ArgumentOutOfRangeException(nameof(command));
        ArgumentException.ThrowIfNullOrWhiteSpace(command.Name);
        if (!double.IsFinite(command.Longitude) || command.Longitude < 0 || command.Longitude >= 2 * Math.PI)
            throw new ArgumentOutOfRangeException(nameof(command), "Longitude must be in [0, 2π).");
        if (!double.IsFinite(command.Latitude) || command.Latitude < -Math.PI / 2 || command.Latitude > Math.PI / 2)
            throw new ArgumentOutOfRangeException(nameof(command), "Latitude must be in [-π/2, π/2].");
        var target = _bases[command.BaseIndex];
        if (target.IsPlaced) throw new InvalidOperationException("The starting base is already placed.");
        if (target.IsLocated)
        {
            // BaseNameState with a fixed location: the rules' site is taken as it is, land or not.
            target.Name = command.Name;
            _quotes.Clear();
            return new CampaignCommandResult([new StartingBasePlaced(command.BaseIndex, command.Name, target.Longitude, target.Latitude)]);
        }
        if (BaseSiteRestriction(command.Longitude, command.Latitude, true) is { } siteReason) return Blocked(siteReason);
        target.Name = command.Name;
        target.Longitude = command.Longitude;
        target.Latitude = command.Latitude;
        for (var index = 0; index < target.Crafts.Count; index++)
            target.Crafts[index] = target.Crafts[index] with
            { Logistics = target.Crafts[index].Logistics with { Longitude = command.Longitude, Latitude = command.Latitude } };
        _quotes.Clear();
        return new CampaignCommandResult(
            [new StartingBasePlaced(command.BaseIndex, command.Name, command.Longitude, command.Latitude)]);
    }

    /// <summary><c>Base::getMarker</c>'s test (<c>AreSame</c>): a base at 0, 0 has not been placed yet.</summary>
    internal static bool HasSite(double longitude, double latitude) =>
        Math.Abs(longitude) > DoubleEpsilon || Math.Abs(latitude) > DoubleEpsilon;

    /// <summary>C's <c>DBL_EPSILON</c>.</summary>
    private const double DoubleEpsilon = 2.2204460492503131e-16;

    /// <summary>
    /// What a campaign of any origin must hold: a load, a new campaign, a copy for a promoted tick and that copy before it is adopted are
    /// all judged here, so that nothing is adopted which the next copy refuses. A refusal is an <see cref="InvalidDataException"/>.
    /// </summary>
    private void ValidateState()
    {
        if (Options.MaximumBases <= 0) throw new InvalidDataException("Maximum base count must be positive.");
        RequiredHistory(_funds, "funds");
        RequiredHistory(_maintenance, "maintenance");
        RequiredHistory(_incomes, "incomes");
        RequiredHistory(_expenditures, "expenditures");
        RequiredHistory(_researchScores, "research scores");
        if (MonthsPassed < -1) throw new InvalidDataException("The months passed cannot be less than -1.");
        if (DaysPassed < 0) throw new InvalidDataException("The days passed cannot be negative.");
        foreach (var country in _countries)
        {
            RequiredHistory(country.Funding, "country funding");
            RequiredHistory(country.ActivityXcom, "country XCOM activity");
            RequiredHistory(country.ActivityAlien, "country alien activity");
        }
        foreach (var region in _regions)
        {
            RequiredHistory(region.ActivityXcom, "region XCOM activity");
            RequiredHistory(region.ActivityAlien, "region alien activity");
        }
        EnsureUnique(_countries.Select(static country => country.Rule), "country rule IDs");
        EnsureUnique(_regions.Select(static region => region.Rule), "region rule IDs");
        // A started campaign may have lost its last base; the next five-second tick ends it.
        if (_bases.Count == 0 && MonthsPassed < 0) throw new InvalidDataException("A campaign must contain at least one base.");
        EnsureUnique(_bases.Select(static item => item.Id), "base IDs");
        foreach (var pair in _nextIds)
        {
            // Native custom counters skip empty names, but SavedGame::getId("") is a valid key (an empty markerName).
            if (pair.Value <= 0) throw new InvalidDataException($"The counter '{pair.Key}' must be positive.");
        }
        foreach (var item in _bases) ValidateBase(item, _content.RuntimeRules);
        // What is on its way has its number already; what arrived is counted where it is.
        var craftIds = new HashSet<(string Type, int Id)>();
        var soldierIds = new HashSet<int>();
        var transferIds = new HashSet<int>();
        foreach (var baseState in _bases)
        {
            foreach (var craft in baseState.Crafts) AddCraft(_content.RuntimeRules.Crafts.GetExternalId(craft.Rule), craft.Id);
            foreach (var soldier in baseState.Soldiers) AddSoldier(soldier.Id);
            foreach (var transfer in baseState.Transfers)
            {
                if (!transferIds.Add(transfer.Id)) throw new InvalidDataException("Duplicate transfer IDs were found.");
                if (transfer.Delivered) continue;
                if (transfer.Craft is { } craft) AddCraft(craft.RuleId, craft.Id);
                if (transfer.Soldier is { } soldier) AddSoldier(soldier.Id);
            }
        }

        void AddCraft(string type, int id)
        {
            if (!craftIds.Add((type, id))) throw new InvalidDataException("Duplicate craft identity was found.");
        }

        void AddSoldier(int id)
        {
            if (!soldierIds.Add(id)) throw new InvalidDataException("Duplicate soldier ID was found.");
        }
    }

    private CountrySnapshot CaptureCountry(CountryState state) => new(
        _content.RuntimeRules.Countries.GetExternalId(state.Rule),
        CampaignSnapshot.ReadOnly(state.Funding),
        CampaignSnapshot.ReadOnly(state.ActivityXcom),
        CampaignSnapshot.ReadOnly(state.ActivityAlien),
        state.Pact,
        state.NewPact,
        state.CancelPact,
        CampaignSnapshot.ReadOnly(state.ScriptValues?.Capture() ?? []));

    private RegionSnapshot CaptureRegion(RegionState state) => new(
        _content.RuntimeRules.Regions.GetExternalId(state.Rule),
        CampaignSnapshot.ReadOnly(state.ActivityXcom),
        CampaignSnapshot.ReadOnly(state.ActivityAlien));

    private BaseSnapshot CaptureBase(BaseState state) => new(
        state.Id,
        state.Name,
        state.Longitude,
        state.Latitude,
        CampaignSnapshot.ReadOnly(state.Facilities.Select(facility => new FacilitySnapshot(
            _content.RuntimeRules.Facilities.GetExternalId(facility.Rule), facility.X, facility.Y,
            facility.BuildTime, facility.Ammo, facility.AmmoMissingReported, facility.Disabled,
            facility.HadPreviousFacility)
        { PreservationKey = facility.PreservationKey })),
        CampaignSnapshot.ReadOnly(state.Crafts.Select(craft =>
            new CraftSnapshot(_content.RuntimeRules.Crafts.GetExternalId(craft.Rule), craft.Id) { PreservationKey = craft.PreservationKey, Logistics = craft.Logistics, ScriptValues = craft.ScriptValues?.Capture() ?? [] })),
        CampaignSnapshot.ReadOnly(state.Soldiers.Select(soldier =>
            new SoldierSnapshot(_content.RuntimeRules.Soldiers.GetExternalId(soldier.Rule), soldier.Id) { PreservationKey = soldier.PreservationKey, Personal = soldier.Personal })),
        new ReadOnlyDictionary<string, int>(state.Items.ToDictionary(
            item => _content.RuntimeRules.Items.GetExternalId(item.Key), static item => item.Value,
            StringComparer.Ordinal)),
        state.Scientists,
        state.Engineers)
    {
        Transfers = CampaignSnapshot.ReadOnly(state.Transfers),
        FakeUnderwater = state.FakeUnderwater,
        RetaliationTarget = state.RetaliationTarget,
        RetaliationMissionId = state.RetaliationMissionId,
        InBattlescape = state.InBattlescape,
        Research = CampaignSnapshot.ReadOnly(state.Research.Select(project => new ResearchProjectSnapshot(
            _content.RuntimeRules.Research.GetExternalId(project.Rule), project.Assigned, project.Spent, project.Cost))),
        Productions = CampaignSnapshot.ReadOnly(state.Productions.Select(production => new ProductionSnapshot(
            _content.RuntimeRules.Manufacture.GetExternalId(production.Rule), production.Assigned,
            production.Spent, production.Amount, production.Infinite, production.Sell, production.IsFallback,
            new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(production.RandomProductionInfo, StringComparer.Ordinal))))),
    };

    private CampaignBaseOverview QueryBase(BaseState state) => new(
        state.Id,
        state.Name,
        state.Longitude,
        state.Latitude,
        CampaignSnapshot.ReadOnly(state.Facilities.Select(facility =>
        {
            var rule = _content.RuntimeRules.Facilities[facility.Rule].Value;
            return new CampaignFacilityOverview(
                facility.X, facility.Y, rule.SizeX, rule.SizeY, facility.BuildTime);
        })),
        state.Crafts.Count,
        state.Soldiers.Count,
        state.Items.Count,
        state.Scientists,
        state.Engineers);

    private static BaseState RestoreBase(BaseSnapshot source, RuntimeContent content, string? vehiclesMadeHere)
    {
        var rules = content.RuntimeRules;
        var facilities = source.Facilities.Select(facility => new FacilityState(
            rules.Facilities.GetRequired(facility.RuleId), facility.X, facility.Y, facility.BuildTime,
            facility.Ammo, facility.AmmoMissingReported, facility.Disabled, facility.HadPreviousFacility)
        { PreservationKey = facility.PreservationKey }).ToArray();
        var crafts = source.Crafts.Select(craft => new CraftState(
            rules.Crafts.GetRequired(craft.RuleId), craft.Id)
        {
            PreservationKey = craft.PreservationKey,
            Logistics = RestoreCraftLogistics(craft.Logistics, craft.RuleId, rules, vehiclesMadeHere),
            ScriptValues = RestoreScriptValues(content, "Craft", craft.ScriptValues)
        }).ToArray();
        var soldiers = source.Soldiers.Select(soldier => new SoldierState(
            rules.Soldiers.GetRequired(soldier.RuleId), soldier.Id)
        { PreservationKey = soldier.PreservationKey, Personal = RestorePersonal(soldier.Personal) }).ToArray();
        var items = new Dictionary<RuleHandle<ItemRuleFamily>, int>();
        foreach (var pair in source.Items) items.Add(rules.Items.GetRequired(pair.Key), pair.Value);
        var result = new BaseState(source.Id, source.Name, source.Longitude, source.Latitude, facilities, crafts,
            soldiers, items, source.Scientists, source.Engineers);
        result.Research.AddRange(source.Research.Select(project => new ResearchProjectState(
            rules.Research.GetRequired(project.RuleId), project.Assigned, project.Spent, project.Cost)));
        result.Productions.AddRange(source.Productions.Select(production => new ProductionState(
            rules.Manufacture.GetRequired(production.RuleId), production.Assigned, production.Spent,
            production.Amount, production.Infinite, production.Sell, production.IsFallback,
            new Dictionary<string, int>(production.RandomProductionInfo, StringComparer.Ordinal))));
        result.FakeUnderwater = source.FakeUnderwater;
        result.RetaliationTarget = source.RetaliationTarget;
        result.RetaliationMissionId = source.RetaliationMissionId;
        result.InBattlescape = source.InBattlescape;
        foreach (var transfer in source.Transfers)
        {
            result.Transfers.Add(transfer with
            {
                Soldier = transfer.Soldier is { } soldier ? soldier with { Personal = RestorePersonal(soldier.Personal) } : null,
                Craft = transfer.Craft is { } craft ? craft with
                {
                    Logistics = RestoreCraftLogistics(craft.Logistics, craft.RuleId, rules, vehiclesMadeHere),
                    ScriptValues = RestoreScriptValues(content, "Craft", craft.ScriptValues)?.Capture() ?? [],
                } : null,
            });
        }
        return result;
    }

    private static void ValidateTransfer(TransferSnapshot transfer, RuntimeRuleCatalog rules)
    {
        EnsurePositive(transfer.Id, "transfer");
        // The reference sends an item with any number, also below 0, and adds it on its arrival.
        if (!Enum.IsDefined(transfer.Kind) || transfer.Quantity <= 0 && transfer.Kind != CampaignTransferKind.Item)
            throw new InvalidDataException("Transfer kind or quantity is invalid.");
        if (transfer.Hours == int.MinValue) throw new InvalidDataException("Transfer hours would overflow.");
        if ((transfer.Soldier is not null) != (transfer.Kind == CampaignTransferKind.Soldier) ||
            (transfer.Craft is not null) != (transfer.Kind == CampaignTransferKind.Craft))
            throw new InvalidDataException("Transfer payload does not match its kind.");
        if (transfer.Soldier is { } soldier)
        {
            EnsureKnown(rules.Soldiers.TryGet(soldier.RuleId, out _), "soldier type", soldier.RuleId);
            EnsurePositive(soldier.Id, "soldier");
            ValidatePersonal(soldier.Personal, rules);
            if (transfer.Quantity != 1 || transfer.RuleId != soldier.RuleId)
                throw new InvalidDataException("Soldier transfer payload is inconsistent.");
        }
        if (transfer.Craft is { } craft)
        {
            EnsureKnown(rules.Crafts.TryGet(craft.RuleId, out _), "craft type", craft.RuleId);
            EnsurePositive(craft.Id, "craft");
            ValidateCraft(craft.Logistics, craft.RuleId, rules);
            if (transfer.Quantity != 1 || transfer.RuleId != craft.RuleId)
                throw new InvalidDataException("Craft transfer payload is inconsistent.");
        }
        if (transfer.Kind == CampaignTransferKind.Item) EnsureKnown(rules.Items.TryGet(transfer.RuleId, out _), "item", transfer.RuleId);
    }

    private static void ValidateBase(BaseState state, RuntimeRuleCatalog rules)
    {
        if (state.Id < 0) throw new InvalidDataException("Base IDs cannot be negative.");
        if (state.Scientists < 0 || state.Engineers < 0)
            throw new InvalidDataException("Base personnel counts cannot be negative.");
        // How many of a thing a base holds or awaits has no limit of its own: what shows or compares such a sum takes it in 64 bits, and an
        // arrival that a stock cannot take refuses its tick.
        foreach (var pair in state.Items)
            if (pair.Value == 0) throw new InvalidDataException($"The stores hold an entry of 0 of '{rules.Items.GetExternalId(pair.Key)}'.");
        foreach (var craft in state.Crafts)
        {
            EnsurePositive(craft.Id, "craft");
            ValidateCraft(craft.Logistics, rules.Crafts.GetExternalId(craft.Rule), rules);
        }
        foreach (var soldier in state.Soldiers)
        {
            EnsurePositive(soldier.Id, "soldier");
            ValidatePersonal(soldier.Personal, rules);
        }
        foreach (var transfer in state.Transfers) ValidateTransfer(transfer, rules);
        ValidateAssignments(state, rules);
        foreach (var project in state.Research)
        {
            rules.Research.Validate(project.Rule);
            if (project.Assigned < 0 || project.Spent < 0 || project.Cost < 0)
                throw new InvalidDataException("Research project values cannot be negative.");
        }
        foreach (var production in state.Productions)
        {
            rules.Manufacture.Validate(production.Rule);
            if (production.Assigned < 0 || production.Spent < 0 || production.Amount < 0 ||
                production.RandomProductionInfo.Any(pair => pair.Key.Length == 0 || pair.Value < 0))
                throw new InvalidDataException("Production values cannot be negative.");
        }
        if (state.Research.DistinctBy(project => project.Rule).Count() != state.Research.Count)
            throw new InvalidDataException("A base cannot contain duplicate research projects.");
        // Staff beyond the laboratories or workshops is no error: Base::load keeps it when a mod's facility is gone, and no more can be assigned.
        if (!double.IsFinite(state.Longitude) || state.Longitude < 0 || state.Longitude >= 2 * Math.PI)
            throw new InvalidDataException("Base longitude must be in [0, 2π).");
        if (!double.IsFinite(state.Latitude) || state.Latitude < -Math.PI / 2 || state.Latitude > Math.PI / 2)
            throw new InvalidDataException("Base latitude must be in [-π/2, π/2].");
        // Facilities that overlap (a mod changed a size) stay, as Base::load only logs them. Outside the grid the reference's base screen writes past its array.
        foreach (var facility in state.Facilities)
        {
            var definition = rules.Facilities[facility.Rule].Value;
            if (facility.X < 0 || facility.Y < 0 || facility.X + definition.SizeX > BaseGridSize ||
                facility.Y + definition.SizeY > BaseGridSize)
                throw new InvalidDataException("A base facility is outside the 6x6 base grid.");
        }
    }

    private static ScriptValueState? RestoreScriptValues(
        RuntimeContent content,
        string ownerName,
        IReadOnlyList<ScriptValueEntry> entries)
    {
        var type = content.Tags.Types.FirstOrDefault(candidate => candidate.Name == ownerName);
        if (type is null)
        {
            if (entries.Count != 0) throw new InvalidDataException($"Script owner type '{ownerName}' is unavailable.");
            return null;
        }
        if (!ScriptValueState.TryRestore(content.Tags, type.Id, entries, out var state, out var diagnostics))
            throw new InvalidDataException(string.Join(Environment.NewLine, diagnostics.Select(static item => item.Message)));
        return state;
    }

    private static void RequiredHistory<T>(List<T> history, string name)
    {
        if (history.Count is 0 or > 12) throw new InvalidDataException($"Campaign {name} must contain between 1 and 12 entries.");
    }

    private static CampaignIdentity ValidateIdentity(CampaignIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        // SavedGame::_name is empty until the first save names the campaign.
        ArgumentNullException.ThrowIfNull(identity.Name);
        ArgumentException.ThrowIfNullOrWhiteSpace(identity.MasterId);
        if (identity.ActiveMods.Count == 0 || !identity.ActiveMods.Contains(identity.MasterId, StringComparer.Ordinal))
            throw new InvalidDataException("The campaign mod list must contain its master.");
        if (identity.ActiveMods.Any(string.IsNullOrWhiteSpace) ||
            identity.ActiveMods.Distinct(StringComparer.Ordinal).Count() != identity.ActiveMods.Count)
            throw new InvalidDataException("The campaign mod list must contain distinct non-empty IDs.");
        return identity with { ActiveMods = CampaignSnapshot.ReadOnly(identity.ActiveMods) };
    }

    private static CampaignDifficulty ValidateDifficulty(CampaignDifficulty difficulty) =>
        Enum.IsDefined(difficulty) ? difficulty : throw new ArgumentOutOfRangeException(nameof(difficulty));

    private static void EnsurePositive(int id, string kind)
    {
        if (id <= 0) throw new InvalidDataException($"{kind} IDs must be positive.");
    }

    private static void EnsureUnique<T>(IEnumerable<T> values, string name) where T : notnull
    {
        var seen = new HashSet<T>();
        if (values.Any(value => !seen.Add(value))) throw new InvalidDataException($"Duplicate {name} were found.");
    }

    internal sealed class CountryState(
        RuleHandle<CountryRuleFamily> rule,
        List<int> funding,
        List<int> activityXcom,
        List<int> activityAlien,
        bool pact,
        bool newPact,
        bool cancelPact,
        ScriptValueState? scriptValues)
    {
        public RuleHandle<CountryRuleFamily> Rule { get; } = rule;
        public List<int> Funding { get; } = funding;
        public List<int> ActivityXcom { get; } = activityXcom;
        public List<int> ActivityAlien { get; } = activityAlien;
        public bool Pact { get; set; } = pact;
        public bool NewPact { get; set; } = newPact;
        public bool CancelPact { get; set; } = cancelPact;
        public ScriptValueState? ScriptValues { get; set; } = scriptValues;
    }

    internal sealed class RegionState(
        RuleHandle<RegionRuleFamily> rule,
        List<int> activityXcom,
        List<int> activityAlien)
    {
        public RuleHandle<RegionRuleFamily> Rule { get; } = rule;
        public List<int> ActivityXcom { get; } = activityXcom;
        public List<int> ActivityAlien { get; } = activityAlien;
    }

    internal sealed class BaseState(
        int id,
        string name,
        double longitude,
        double latitude,
        IEnumerable<FacilityState> facilities,
        IEnumerable<CraftState> crafts,
        IEnumerable<SoldierState> soldiers,
        Dictionary<RuleHandle<ItemRuleFamily>, int> items,
        int scientists,
        int engineers)
    {
        public int Id { get; } = id;
        public string Name { get; set; } = name;
        public double Longitude { get; set; } = longitude;
        public double Latitude { get; set; } = latitude;
        public List<FacilityState> Facilities { get; } = facilities.ToList();
        public List<CraftState> Crafts { get; } = crafts.ToList();
        public List<SoldierState> Soldiers { get; } = soldiers.ToList();
        public Dictionary<RuleHandle<ItemRuleFamily>, int> Items { get; } = items;
        public int Scientists { get; set; } = scientists;
        public int Engineers { get; set; } = engineers;
        public List<TransferSnapshot> Transfers { get; } = [];
        public List<ResearchProjectState> Research { get; } = [];
        public List<ProductionState> Productions { get; } = [];
        public bool IsPlaced => Name.Length != 0;
        public bool IsLocated => HasSite(Longitude, Latitude);

        /// <summary>A copy with its own lists; the records inside, the item map and the production maps are shared.</summary>
        public BaseState Clone()
        {
            var copy = new BaseState(Id, Name, Longitude, Latitude, Facilities, Crafts, Soldiers, Items, Scientists, Engineers)
            {
                FakeUnderwater = FakeUnderwater,
                RetaliationTarget = RetaliationTarget,
                RetaliationMissionId = RetaliationMissionId,
                InBattlescape = InBattlescape,
            };
            copy.Transfers.AddRange(Transfers);
            copy.Research.AddRange(Research);
            copy.Productions.AddRange(Productions);
            return copy;
        }

        public bool FakeUnderwater { get; set; }
        public bool RetaliationTarget { get; set; }
        public int? RetaliationMissionId { get; set; }
        /// <summary>Base::_inBattlescape.</summary>
        public bool InBattlescape { get; set; }
    }

    internal sealed record ResearchProjectState(
        RuleHandle<ResearchRuleFamily> Rule, int Assigned, int Spent, int Cost);

    internal sealed record ProductionState(
        RuleHandle<ManufactureRuleFamily> Rule, int Assigned, int Spent, int Amount,
        bool Infinite, bool Sell, bool IsFallback, Dictionary<string, int> RandomProductionInfo);

    internal sealed record FacilityState(
        RuleHandle<FacilityRuleFamily> Rule,
        int X,
        int Y,
        int BuildTime,
        int Ammo,
        bool AmmoMissingReported,
        bool Disabled,
        bool HadPreviousFacility)
    {
        public string PreservationKey { get; init; } = string.Empty;

        /// <summary><c>BaseFacility::isBuiltOrHadPreviousFacility</c>: others can be built next to it, and its rooms are in use.</summary>
        public bool IsBuiltOrUpgrading => BuildTime == 0 || HadPreviousFacility;
    }

    internal sealed record CraftState(RuleHandle<CraftRuleFamily> Rule, int Id)
    {
        public ScriptValueState? ScriptValues { get; init; }
        public string PreservationKey { get; init; } = string.Empty;
        public required CraftLogisticsState Logistics { get; init; }
    }

    internal sealed record SoldierState(RuleHandle<SoldierRuleFamily> Rule, int Id)
    {
        public string PreservationKey { get; init; } = string.Empty;
        public SoldierPersonalState? Personal { get; init; }
    }
}
