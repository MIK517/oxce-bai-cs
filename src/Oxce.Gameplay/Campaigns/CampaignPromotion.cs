namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// Thrown by an execution that meets a case it cannot run while a promoted tick runs on its shadow (ADR 0058, "The shape of a
/// promoted tick"). The tick is refused with <see cref="Reason"/> and the real campaign is untouched.
/// </summary>
internal sealed class UnsupportedTickException(string reason) : InvalidOperationException(reason)
{
    public string Reason { get; } = reason;
}

/// <summary>Test-only: a command left a campaign that no promoted tick can copy. No host expects it, so none hides it.</summary>
internal sealed class CampaignVerificationException(ICampaignCommand command, Exception error)
    : Exception($"After {command} the campaign cannot go on: {error.Message}", error);

/// <summary>An overflow whose sentence says which number is out of range; that of checked arithmetic names nothing.</summary>
internal sealed class SupportedRangeException(string reason) : OverflowException(reason);

public sealed partial class CampaignState
{
    /// <summary>
    /// Why an exception refuses a tick of <paramref name="level"/> that has changed nothing real (ADR 0058, "The shape of a
    /// promoted tick"), or null when it is a defect.
    /// </summary>
    private static string? TickRefusal(Exception error, CampaignTimeTrigger level) => ShadowRefusal(error, level switch
    {
        CampaignTimeTrigger.OneMonth => "the month's tick",
        CampaignTimeTrigger.OneDay => "the day's tick",
        CampaignTimeTrigger.OneHour => "the hour's tick",
        CampaignTimeTrigger.ThirtyMinutes => "the half hour's tick",
        CampaignTimeTrigger.TenMinutes => "the ten minutes' tick",
        _ => "the five seconds' tick",
    });

    private static string? ShadowRefusal(Exception error, string place) => error switch
    {
        UnsupportedTickException unsupported => unsupported.Reason,
        InvalidDataException or OverflowException => InputRefusal(error, place),
        _ => null,
    };

    /// <summary>The refusal of invalid data or of a number out of range, which plain checked arithmetic leaves without a name.</summary>
    internal static string InputRefusal(Exception error, string place) => error is OverflowException and not SupportedRangeException
        ? $"A number computed in {place} exceeds the supported range." : error.Message;

    private static readonly AsyncLocal<long> PromotedTicksInThisFlow = new();

    /// <summary>Test-only: what <see cref="PromotedFrom"/> was set to in the current async flow; null leaves it to the mode.</summary>
    internal static readonly AsyncLocal<CampaignTimeTrigger?> PromotedFromInThisFlow = new();

    /// <summary>
    /// The level from which every tick runs on a shadow that the campaign adopts (ADR 0058, "The level is ten minutes"). A
    /// five-second tick does so when an event is due in it (<see cref="World.IFiveSecondEvents"/>).
    /// </summary>
    internal const CampaignTimeTrigger PromotionLevel = CampaignTimeTrigger.TenMinutes;

    /// <summary>
    /// Test-only, for <see cref="PromotedFrom"/>: the level "none" (ADR 0058), the control of the copy. No tick is promoted;
    /// each runs its levels on the campaign itself. A case that they cannot run stops the campaign, as nothing can be put back.
    /// </summary>
    internal const CampaignTimeTrigger NeverPromoted = CampaignTimeTrigger.OneMonth + 1;

    /// <summary>
    /// Test-only (ADR 0058, "The test switch and the staged mode"): replaces <see cref="PromotionLevel"/> in the current async
    /// flow, by <see cref="CampaignTimeTrigger.FiveSeconds"/> or <see cref="NeverPromoted"/>; a level between them has no meaning,
    /// as a ten-minute tick may refuse, which only a shadow can. It is read once per advance command.
    /// </summary>
    internal static CampaignTimeTrigger PromotedFrom
    {
        get => PromotedFromInThisFlow.Value ?? (StageEveryTick ? CampaignTimeTrigger.FiveSeconds : PromotionLevel);
        set => PromotedFromInThisFlow.Value = value is CampaignTimeTrigger.FiveSeconds or PromotionLevel or NeverPromoted ? value
            : throw new ArgumentOutOfRangeException(nameof(value), "Ticks are promoted from ten minutes, from five seconds or never.");
    }

    /// <summary>
    /// Test-only: promoted from <see cref="CampaignTimeTrigger.FiveSeconds"/>, one in how many ticks that reach no longer level is.
    /// Every one by default, as the fixtures' tests want it. The tests of real mods, whose days cost too much so, set
    /// <see cref="RealModFiveSecondShare"/> for their async flow. It is read once per advance command.
    /// </summary>
    internal static int FiveSecondShare
    {
        get => FiveSecondShareInThisFlow.Value ?? 1;
        set => FiveSecondShareInThisFlow.Value = value;
    }

    private static readonly AsyncLocal<int?> FiveSecondShareInThisFlow = new();

    /// <summary>Test-only: 177 ticks a day, spread over the ten minutes, as the prime number divides neither them nor the day.</summary>
    internal const int RealModFiveSecondShare = 97;

    private static bool InFiveSecondShare(CampaignTime time, int share) =>
        share == 1 || (time.Hour * 3600 + time.Minute * 60 + time.Second) / 5 % share == 0;

    /// <summary>Test-only: promoted ticks adopted in the current async flow.</summary>
    internal static long PromotedTicks => PromotedTicksInThisFlow.Value;

    /// <summary>
    /// Test-only: how many of a campaign's shadows <see cref="VerifyNewShadow"/> compares, all in the staged mode. A test that
    /// measures promoted ticks sets it to 0 for its async flow.
    /// </summary>
    internal static int ComparedShadows
    {
        get => ComparedShadowsInThisFlow.Value ?? (StageEveryTick ? int.MaxValue : 2);
        set => ComparedShadowsInThisFlow.Value = value;
    }

    private static readonly AsyncLocal<int?> ComparedShadowsInThisFlow = new();

    /// <summary>Test-only: new shadows compared with their original in the current async flow.</summary>
    internal static long ShadowComparisons => ShadowComparisonsInThisFlow.Value;

    private static readonly AsyncLocal<long> ShadowComparisonsInThisFlow = new();

    /// <summary>
    /// Test-only: where the current async flow counts the five-second ticks that the test of their events was asked about, by
    /// the event due, those without one included; null counts nothing. It is read once per advance command.
    /// </summary>
    internal static Dictionary<World.FiveSecondEvent, int>? FiveSecondEvents
    {
        get => FiveSecondEventsInThisFlow.Value;
        set => FiveSecondEventsInThisFlow.Value = value;
    }

    private static readonly AsyncLocal<Dictionary<World.FiveSecondEvent, int>?> FiveSecondEventsInThisFlow = new();

    /// <summary>The first event due in the next tick, were it a five-second one.</summary>
    internal World.FiveSecondEvent DueFiveSecondEvent(CampaignTimeSpeed speed) => _handlers.Operation<World.IFiveSecondEvents>().DueEvent(speed);

    private int _comparedShadows;
    private int _triedHours;

    /// <summary>
    /// Verification only (<see cref="CompareNewShadows"/>): a new shadow holds what its original holds. Every longer tick
    /// makes a shadow, so an ordinary run compares the first ones of each campaign and the staged mode compares all.
    /// </summary>
    internal void VerifyNewShadow(CampaignState shadow)
    {
        if (!CompareNewShadows || _comparedShadows >= ComparedShadows) return;
        _comparedShadows++;
        ShadowComparisonsInThisFlow.Value++;
        StagingVerification.AssertSame(Capture(), shadow.Capture(), "a new shadow copy");
    }

    /// <summary>
    /// Verification only (<see cref="CompareNewShadows"/>), after a command that is over. A direct tick, a landing, a debriefing and most
    /// commands change the campaign itself, and what they leave is first judged when the next promoted tick copies it, where a bad state
    /// stops the campaign and is long made. So the tests judge it at once, and where the next tick could run, the copy and its ten
    /// minutes are tried on a shadow with a stream of its own, which changes nothing. A refusal of that tick is an answer and no defect.
    /// The levels of the half hour, the hour and the day are tried too, each by itself, after a command and after the first half hours and longer
    /// steps of a campaign. A state that a level cannot read holds the clock for good, so invalid data is a defect in every one of these trials.
    /// </summary>
    private void VerifyAfter(ICampaignCommand command)
    {
        if (!CompareNewShadows || ComparedShadows == 0 || _handlers.Query<Battles.ICampaignBattleOptions>() is { HasBattle: true }) return;
        try
        {
            ValidateState();
            _handlers.Validate();
            if (_handlers.Operation<World.ICampaignSaveLoad>().DanglingLink() is { } link) throw new InvalidDataException(link);
            if (command is World.AdvanceInterceptions || Ending != 0) return;
            var next = Time.Advance(out _);
            var step = command is AdvanceCampaignTime;
            // The next step of time makes the copy itself, and a dogfight has hundreds of steps.
            if (step && (Time.Minute % 30 != 0 || Time.Second != 0 || _triedHours++ >= ComparedShadows)) return;
            if (_handlers.Preflight(next) is not null) return;
            for (var level = CampaignTimeTrigger.OneDay; level >= CampaignTimeTrigger.ThirtyMinutes; level--) Try(level);
            if (!step) Try([PromotionLevel, CampaignTimeTrigger.FiveSeconds]);

            void Try(params ReadOnlySpan<CampaignTimeTrigger> levels)
            {
                try
                {
                    var effects = new TimeEffects(CreateShadow(ownRandom: true));
                    foreach (var level in levels) effects.Apply(next, level);
                }
                catch (Exception error) when (error is UnsupportedTickException or OverflowException) { }
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException) { throw new CampaignVerificationException(command, error); }
    }

    /// <summary>
    /// Runs <paramref name="run"/> on a shadow that the campaign then adopts: a promoted tick, or a command that runs a longer level
    /// (ADR 0058, "Commands that run a longer level use a shadow too"). Returns why it is refused, with the campaign untouched and
    /// the random source put back, or null. <paramref name="refusal"/> says which exceptions refuse it.
    /// </summary>
    private string? RunOnShadow(Func<CampaignState, string?> run, Func<Exception, string?> refusal)
    {
        var randomState = _random.State;
        var (refusable, adopted) = (false, false);
        try
        {
            var steps = new CampaignTimeProfile.Steps(_timeProfile);
            var shadow = CreateShadow();
            steps.Mark(CampaignTimeProfile.PromotionPrefix + "shadow copy");
            VerifyNewShadow(shadow);
            shadow._timeProfile = _timeProfile;
            refusable = true;
            // Nothing real has changed, so a reason refuses the whole run.
            if (run(shadow) is { } reason) return reason;
            steps.Skip();
            // A shadow that cannot stand as a campaign is refused before anything real changes.
            shadow.ValidateState();
            shadow._handlers.Validate();
            steps.Mark(CampaignTimeProfile.PromotionPrefix + "validation");
            refusable = false;
            AdoptFrom(shadow);
            steps.Mark(CampaignTimeProfile.PromotionPrefix + "adoption");
            adopted = true;
            return null;
        }
        // From the run to the validators these refuse it, as nothing real has changed. Before and after they are defects: a copy
        // that cannot be made of what the campaign holds, and an adoption that stops half way.
        catch (Exception error) when (refusable && refusal(error) is not null) { return refusal(error); }
        finally
        {
            if (!adopted) _random.Restore(randomState);
        }
    }

    /// <summary>
    /// A command that an operation of a shadow runs (<see cref="RunOnShadow"/>). A refusal of the operation, or an exception that
    /// would refuse a tick, blocks the command; <paramref name="place"/> names an overflow of plain checked arithmetic.
    /// </summary>
    internal CampaignCommandResult ExecuteOnShadow<TOperation>(string place, Func<TOperation, CampaignCommandResult> command)
        where TOperation : class
    {
        CampaignCommandResult? result = null;
        var refusal = RunOnShadow(shadow =>
        {
            result = command(shadow._handlers.Operation<TOperation>());
            return result.Events.OfType<CampaignActionBlocked>().FirstOrDefault()?.Reason;
        }, error => ShadowRefusal(error, place));
        return refusal is null ? result! : new([new CampaignActionBlocked(refusal)]);
    }

    /// <summary>
    /// Makes this campaign's state the shadow's after a promoted tick or a command that completed on it (ADR 0035, "Promotion").
    /// The random source is shared, so its state is already the shadow's. Nothing real is undone: the real campaign
    /// never ran it.
    /// </summary>
    internal void AdoptFrom(CampaignState shadow)
    {
        // RunOnShadow validated the shadow before calling this (the tick or the command is refused, not faulted, if that fails). Nobody
        // uses the shadow afterwards, so its state is moved: no snapshot, and no repair that only a load makes.
        Time = shadow.Time;
        Ending = shadow.Ending;
        MonthsPassed = shadow.MonthsPassed;
        DaysPassed = shadow.DaysPassed;
        Replace(_funds, shadow._funds);
        Replace(_maintenance, shadow._maintenance);
        Replace(_incomes, shadow._incomes);
        Replace(_expenditures, shadow._expenditures);
        Replace(_researchScores, shadow._researchScores);
        _nextIds.Clear();
        foreach (var pair in shadow._nextIds) _nextIds.Add(pair.Key, pair.Value);
        _countersAboveAll.Clear();
        foreach (var pair in shadow._countersAboveAll) _countersAboveAll.Add(pair.Key, pair.Value);
        Replace(_countries, shadow._countries);
        Replace(_regions, shadow._regions);
        // Each base gets its own lists.
        Replace(_bases, shadow._bases.Select(static owner => owner.Clone()).ToList());
        Replace(_deadSoldiers, shadow._deadSoldiers);
        _scriptValues = shadow._scriptValues;
        _debugMode = shadow._debugMode;
        Warned = shadow.Warned;
        TogglePersonalLight = shadow.TogglePersonalLight;
        MapVision = shadow.MapVision;
        MissionStatistics = shadow.MissionStatistics;
        try
        {
            _handlers.AdoptFrom(shadow._handlers);
        }
        catch
        {
            // The graph is half taken over: a defect of a capability's adoption, not a case to refuse.
            _faulted = "The state of a promoted tick or a command could not be adopted.";
            throw;
        }
    }

    private static void Replace<T>(List<T> target, List<T> source)
    {
        target.Clear();
        target.AddRange(source);
    }
}
