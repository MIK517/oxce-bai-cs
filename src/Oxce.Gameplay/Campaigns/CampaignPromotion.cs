namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// Thrown by an execution that meets a case it cannot run while a promoted tick runs on its shadow (ADR 0035,
/// "Promotion"). The tick is refused with <see cref="Reason"/> and the real campaign is untouched.
/// </summary>
internal sealed class UnsupportedTickException(string reason) : InvalidOperationException(reason)
{
    public string Reason { get; } = reason;
}

/// <summary>An overflow whose sentence says which number is out of range; that of checked arithmetic names nothing.</summary>
internal sealed class SupportedRangeException(string reason) : OverflowException(reason);

public sealed partial class CampaignState
{
    /// <summary>
    /// Why an exception refuses a tick of <paramref name="level"/> that has changed nothing real (ADR 0058, "The shape of a
    /// promoted tick"), or null when it is a defect.
    /// </summary>
    private static string? TickRefusal(Exception error, CampaignTimeTrigger level) => error switch
    {
        UnsupportedTickException unsupported => unsupported.Reason,
        InvalidDataException or OverflowException => InputRefusal(error, level switch
        {
            CampaignTimeTrigger.OneMonth => "the month's tick",
            CampaignTimeTrigger.OneDay => "the day's tick",
            CampaignTimeTrigger.OneHour => "the hour's tick",
            CampaignTimeTrigger.ThirtyMinutes => "the half hour's tick",
            CampaignTimeTrigger.TenMinutes => "the ten minutes' tick",
            _ => "the five seconds' tick",
        }),
        _ => null,
    };

    /// <summary>The refusal of invalid data or of a number out of range, which plain checked arithmetic leaves without a name.</summary>
    internal static string InputRefusal(Exception error, string place) => error is OverflowException and not SupportedRangeException
        ? $"A number computed in {place} exceeds the supported range." : error.Message;

    private static readonly AsyncLocal<long> PromotedTicksInThisFlow = new();

    /// <summary>Test-only: what <see cref="PromotedFrom"/> was set to in the current async flow; null leaves it to the mode.</summary>
    internal static readonly AsyncLocal<CampaignTimeTrigger?> PromotedFromInThisFlow = new();

    /// <summary>
    /// The level from which every tick runs on a shadow that the campaign adopts, marked or not (ADR 0058, "The level is the
    /// half hour"). A shorter tick is preflighted on the campaign and promoted only by a mark.
    /// </summary>
    internal const CampaignTimeTrigger PromotionLevel = CampaignTimeTrigger.ThirtyMinutes;

    /// <summary>
    /// Test-only, for <see cref="PromotedFrom"/>: the level "none" (ADR 0058), the control of the copy. No tick is promoted;
    /// each runs a promoted tick's steps on the campaign itself, with marks ignored and the forecast budgets lifted. A refusal
    /// after the longer levels ran stops the campaign, as nothing can be put back.
    /// </summary>
    internal const CampaignTimeTrigger NeverPromoted = CampaignTimeTrigger.OneMonth + 1;

    /// <summary>
    /// Test-only (ADR 0058, "The test switch and the staged mode"): replaces <see cref="PromotionLevel"/> in the current async
    /// flow. It is read once per advance command.
    /// </summary>
    internal static CampaignTimeTrigger PromotedFrom
    {
        get => PromotedFromInThisFlow.Value ?? (StageEveryTick ? CampaignTimeTrigger.FiveSeconds : PromotionLevel);
        set => PromotedFromInThisFlow.Value = value;
    }

    /// <summary>
    /// Test-only: promoted from <see cref="CampaignTimeTrigger.FiveSeconds"/>, one in how many ticks that reach no longer level is.
    /// Every one in the fixtures' tests; on a real mod (<see cref="World.CampaignWorld.ProductionWorkBounds"/>), whose days cost too
    /// much so, 177 a day, spread over the ten minutes as the prime number divides neither them nor the day.
    /// </summary>
    internal static int FiveSecondShare => World.CampaignWorld.ProductionWorkBounds ? 97 : 1;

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
    /// Test-only: what the test of the events says of the five-second ticks that the campaign preflights, beside what the
    /// preflight says (ADR 0058, "The test switch and the staged mode"). It never changes a result.
    /// </summary>
    internal sealed class FiveSecondEventRecord
    {
        /// <summary>The ticks by the event that is due in them, those without one included.</summary>
        internal Dictionary<World.FiveSecondEvent, int> Ticks { get; } = [];
        /// <summary>The refusals and the marks, budgets excepted, of ticks in which the test finds no event.</summary>
        internal SortedSet<string> Missed { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>Test-only: where the current async flow records them; null records nothing. It is read once per advance command.</summary>
    internal static FiveSecondEventRecord? FiveSecondEvents
    {
        get => FiveSecondEventsInThisFlow.Value;
        set => FiveSecondEventsInThisFlow.Value = value;
    }

    private static readonly AsyncLocal<FiveSecondEventRecord?> FiveSecondEventsInThisFlow = new();

    /// <summary>Test-only: the first event due in the next tick, were it a five-second one.</summary>
    internal World.FiveSecondEvent DueFiveSecondEvent(CampaignTimeSpeed speed) => _handlers.Operation<World.IFiveSecondEvents>().DueEvent(speed);

    private void RecordFiveSecondEvent(FiveSecondEventRecord record, CampaignTime next, CampaignTimeSpeed speed, string? refusal, List<string>? marks)
    {
        // The test is asked only once nothing holds the clock.
        if (_handlers.ClockPreflight(next, CampaignTimeTrigger.FiveSeconds, speed, profile: null) is not null) return;
        var due = DueFiveSecondEvent(speed);
        record.Ticks[due] = record.Ticks.GetValueOrDefault(due) + 1;
        if (due != World.FiveSecondEvent.None) return;
        if (refusal is not null) record.Missed.Add(refusal);
        foreach (var mark in marks ?? [])
            if (!ForecastLimits.IsBudgetMark(mark)) record.Missed.Add(mark);
    }

    private int _comparedShadows;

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
    /// Makes this campaign's state the shadow's after a promoted tick that completed on it (ADR 0035, "Promotion").
    /// The random source is shared, so its state is already the shadow's. Nothing real is undone: the real campaign
    /// never ran the tick.
    /// </summary>
    internal void AdoptFrom(CampaignState shadow)
    {
        // The promoted tick validated the shadow before calling this (the tick is refused, not faulted, if it fails). Nobody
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
            _faulted = "A promoted tick's state could not be adopted.";
            throw;
        }
    }

    private static void Replace<T>(List<T> target, List<T> source)
    {
        target.Clear();
        target.AddRange(source);
    }
}
