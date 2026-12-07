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

    /// <summary>Test-only: promoted ticks adopted in the current async flow.</summary>
    internal static long PromotedTicks => PromotedTicksInThisFlow.Value;

    /// <summary>
    /// A promoted tick that started an interception is refused: a dogfight is bound to the world that created it, which
    /// here is the shadow's, so it cannot be handed to the campaign (ADR 0035, "Promotion"). The first family that needs
    /// such a tick (S15) rebinds interceptions to the adopting world.
    /// </summary>
    internal const string PromotedInterceptionReason = "A promoted tick that starts an interception cannot be adopted yet.";

    /// <summary>The base-defense window parks its UFO without a destination, which no snapshot can hold (the window is not saved).</summary>
    internal const string PromotedBaseDefenseReason = "A promoted tick that opens the base defense window cannot be adopted yet.";

    /// <summary>
    /// Makes this campaign's state the shadow's after a promoted tick that completed on it (ADR 0035, "Promotion").
    /// The random source is shared, so its state is already the shadow's. Nothing real is undone: the real campaign
    /// never ran the tick.
    /// </summary>
    internal void AdoptFrom(CampaignState shadow)
    {
        // The promoted tick validated the shadow before calling this (the tick is refused, not faulted, if it fails).
        var snapshot = shadow.Capture();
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
        // Each base gets its own craft list: the capabilities' restore below normalizes the craft destinations the way a
        // load does, and the transient copy then puts the shadow's live destinations back from the lists it left alone.
        Replace(_bases, shadow._bases.Select(static owner => owner.Clone()).ToList());
        Replace(_deadSoldiers, shadow._deadSoldiers);
        _scriptValues = shadow._scriptValues;
        _restrictions = shadow._restrictions;
        _debugMode = shadow._debugMode;
        _randomSaleRights = new(shadow._randomSaleRights);
        Warned = shadow.Warned;
        TogglePersonalLight = shadow.TogglePersonalLight;
        MissionStatistics = shadow.MissionStatistics;
        try
        {
            _handlers.Restore(snapshot);
            shadow._handlers.CopyTransientTo(_handlers);
        }
        catch
        {
            // The graph is half taken over: a defect of a capability's restore, not a case to refuse.
            _faulted = "A promoted tick's state could not be adopted.";
            throw;
        }
    }

    private static void Replace<T>(List<T> target, List<T> source)
    {
        target.Clear();
        target.AddRange(source);
    }

    /// <summary>True when a shadow shares state with this campaign that a promoted tick could change (ADR 0035).</summary>
    internal bool SharesStateWithShadow => _handlers.PromotionBlocked();
}
