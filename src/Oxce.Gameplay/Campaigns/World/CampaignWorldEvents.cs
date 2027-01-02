using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>Gameplay-only seam: callers already hold the campaign transaction gate.</summary>
internal interface ICampaignEventScheduling
{
    bool Schedule(string ruleId);

    /// <summary>Why <see cref="Schedule"/> cannot take the event, or the campaign not hold one more; null for an event that no rule defines. For a command, which asks before its first change.</summary>
    string? ScheduleReason(string ruleId);

    /// <summary>SavedGame::canSpawnInstantEvent and the popup (the debriefing's <c>btnOkClick</c>): runs the event's payload now unless research interrupted it; false for an interrupted or unknown event.</summary>
    bool SpawnInstant(string ruleId, CampaignState.TimeEffects effects);
}

internal sealed partial class CampaignWorld : ICampaignEventScheduling
{
    private const int MaximumScheduledEvents = 100_000;
    private const string EventTimerReason = "Strategic event timer exceeds the supported range.";
    private const string EventCapacityReason = "Strategic event population or generation count exceeds the supported range.";
    private readonly Dictionary<string, int> _generatedEvents = new(StringComparer.Ordinal);

    private void RegisterEventScheduling(CampaignCapabilityRegistry registry)
    {
        registry.Operation<ICampaignEventScheduling>(this);
        registry.Timed(CampaignTimeTrigger.ThirtyMinutes, CampaignTimeOrder.ThirtyMinutesWorldEvents,
            "strategic event countdowns", AdvanceEvents);
    }

    /// <summary>
    /// SavedGame::canSpawnInstantEvent and the popup: an instant event that research has not interrupted counts in the
    /// generated history and runs its payload now.
    /// </summary>
    private bool SpawnInstantEvent(string ruleId, CampaignState.TimeEffects effects)
    {
        var events = campaign.Content.RuntimeRules.Events;
        if (!events.TryGet(ruleId, out var handle) || IsEventInterrupted(events[handle].Value)) return false;
        if (_generatedEvents.GetValueOrDefault(ruleId) == int.MaxValue ||
            !_generatedEvents.ContainsKey(ruleId) && _generatedEvents.Count >= MaximumScheduledEvents)
            throw new InvalidDataException(EventCapacityReason);
        _generatedEvents[ruleId] = _generatedEvents.GetValueOrDefault(ruleId) + 1;
        campaign.RunEventPayload(ruleId, effects);
        return true;
    }

    bool ICampaignEventScheduling.SpawnInstant(string ruleId, CampaignState.TimeEffects effects) => SpawnInstantEvent(ruleId, effects);

    // SavedGame::spawnEvent records history immediately, even for events later interrupted.
    bool ICampaignEventScheduling.Schedule(string ruleId)
    {
        if (!campaign.Content.RuntimeRules.Events.TryGet(ruleId, out var handle)) return false;
        var rule = campaign.Content.RuntimeRules.Events[handle].Value;
        if (RangeReason(ruleId, rule) is { } reason) throw new UnsupportedTickException(reason);
        var countdown = WorldEventTiming.SpawnCountdown(rule.Timer, rule.TimerRandom, campaign.Random);
        var generation = _generatedEvents.GetValueOrDefault(ruleId) + 1;
        _events.Add(new GeoscapeEventSnapshot(ruleId, countdown)
        {
            PreservationKey = $"event:generated:{ruleId}:{generation}",
        });
        _generatedEvents[ruleId] = generation;
        return true;
    }

    // A tick asks for the population at its end, when the events that are over are gone.
    string? ICampaignEventScheduling.ScheduleReason(string ruleId) =>
        !campaign.Content.RuntimeRules.Events.TryGet(ruleId, out var handle) ? null
        : RangeReason(ruleId, campaign.Content.RuntimeRules.Events[handle].Value) ??
            (_events.Count >= MaximumScheduledEvents || _generatedEvents.Count >= MaximumScheduledEvents && !_generatedEvents.ContainsKey(ruleId) ? EventCapacityReason : null);

    private string? RangeReason(string ruleId, RuntimeEventRule rule) =>
        !WorldEventTiming.IsValid(rule.Timer, rule.TimerRandom) ? EventTimerReason
        : _generatedEvents.GetValueOrDefault(ruleId) == int.MaxValue ? EventCapacityReason : null;

    private void ValidateEventHistory()
    {
        if (_events.Count > MaximumScheduledEvents || _generatedEvents.Count > MaximumScheduledEvents)
            throw new InvalidDataException(EventCapacityReason);
        foreach (var pair in _generatedEvents)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value < 0)
                throw new InvalidDataException("Generated event history contains an invalid name or count.");
        }
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var scheduled in _events)
        {
            var key = scheduled.PreservationKey;
            if (key.Length == 0) continue;
            if (!keys.Add(key)) throw new InvalidDataException("Duplicate scheduled event preservation keys.");
            var prefix = $"event:generated:{scheduled.RuleId}:";
            if (key.StartsWith(prefix, StringComparison.Ordinal) &&
                (!int.TryParse(key.AsSpan(prefix.Length), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var generation) ||
                    generation <= 0 || generation > _generatedEvents.GetValueOrDefault(scheduled.RuleId)))
                throw new InvalidDataException("Scheduled event identity exceeds its generation history.");
        }
    }

    private bool IsEventInterrupted(RuntimeEventRule rule) =>
        rule.InterruptResearch.Length != 0 && campaign.HasCompletedResearch(rule.InterruptResearch);

    /// <summary>
    /// GeoscapeState::time30Minutes: every event counts down in order, and one whose time has come pops (its payload
    /// runs at once) unless research has interrupted it; then the finished events are removed. Events that payloads
    /// schedule meanwhile join after the countdown (ADR 0036).
    /// </summary>
    private void AdvanceEvents(CampaignState.TimeEffects effects)
    {
        var rules = campaign.Content.RuntimeRules.Events;
        var count = _events.Count;
        for (var index = 0; index < count; index++)
        {
            var scheduled = WorldEventTiming.Think(_events[index]);
            _events[index] = scheduled;
            if (scheduled.Over && !IsEventInterrupted(rules.GetRequiredValue(scheduled.RuleId)))
                campaign.RunEventPayload(scheduled.RuleId, effects);
        }
        _events.RemoveAll(static scheduled => scheduled.Over);
    }
}
