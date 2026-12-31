namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// Thrown by an execution that meets a case it cannot run while a promoted tick runs on its shadow (ADR 0035,
/// "Promotion"). The tick is refused with <see cref="Reason"/> and the real campaign is untouched.
/// </summary>
internal sealed class UnsupportedTickException(string reason) : InvalidOperationException(reason)
{
    public string Reason { get; } = reason;
}

public sealed partial class CampaignState
{
    private static readonly AsyncLocal<long> PromotedTicksInThisFlow = new();
    private static readonly AsyncLocal<CampaignTimeTrigger?> PromotedFromInThisFlow = new();

    /// <summary>
    /// Test-only (ADR 0058, "The test switch and the staged mode"): every tick whose highest level is this one or longer is
    /// promoted, marked or not. Null, as in the game, promotes marked ticks only. It is read once per advance command.
    /// </summary>
    internal static CampaignTimeTrigger? PromotedFrom
    {
        get => PromotedFromInThisFlow.Value;
        set => PromotedFromInThisFlow.Value = value;
    }

    /// <summary>Test-only: promoted ticks adopted in the current async flow.</summary>
    internal static long PromotedTicks => PromotedTicksInThisFlow.Value;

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
