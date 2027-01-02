using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

/// <summary>SavedGame::handleResearchUnlockedByMissions; never applies daily primary side effects.</summary>
internal interface ICampaignMissionResearch
{
    /// <summary>
    /// Why the grant cannot be proved before it is due, when each of <paramref name="uncertainItems"/> may be in the first base's stores by then
    /// or not, or null. Only those that the grant asks for are tried both ways (ADR 0058); without them the stores are as they stand.
    /// </summary>
    string? GrantReason(string id, IReadOnlyCollection<RuleHandle<ItemRuleFamily>>? uncertainItems = null);

    /// <summary>
    /// Grants the research with its draw, and refuses only what that draw meets (ADR 0058): in a tick on a shadow, or after the
    /// debriefing has asked <see cref="GrantReason"/> for every draw.
    /// </summary>
    bool Grant(string id, string deploymentId);

    /// <summary>
    /// The proof of a grant before it is due, when each of <paramref name="uncertainItems"/> may be in the first base's stores
    /// by then or not; without them the stores as they stand.
    /// </summary>
    CampaignState.MissionResearchForecast CreateForecast(IReadOnlyCollection<RuleHandle<ItemRuleFamily>>? uncertainItems = null);
}

/// <summary>The world owns immediate interruption for the explicit mission-source grants.</summary>
internal interface ICampaignMissionResearchInterruption
{
    string? ValidationReason(ref long work);
    void Interrupt(IReadOnlyList<string> explicitTopics);
}

/// <summary>Native caller order, shared by owned execution and read-only capacity proofs.</summary>
internal static class MissionResearchSequence
{
    public static IReadOnlyList<string> Apply(RuntimeRuleCatalog rules, string initial,
        Action<string, ResearchDiscoverySource> diary, Action<string> grant,
        Func<RuntimeResearchRule, string?> selectReward)
    {
        List<string> topics = [];
        var rule = rules.Research.GetRequiredValue(initial);
        Primary(rules, initial, ApplyTopic);
        if (selectReward(rule) is { } bonus && rules.Research.TryGet(bonus, out var bonusHandle))
            Bonus(rules, rules.Research.GetExternalId(bonusHandle), ApplyTopic);
        return topics.AsReadOnly();

        void ApplyTopic(string id, ResearchDiscoverySource source)
        {
            topics.Add(id);
            diary(id, source);
            grant(id);
        }
    }

    public static void Primary(RuntimeRuleCatalog rules, string id, Action<string, ResearchDiscoverySource> apply)
    {
        apply(id, ResearchDiscoverySource.Mission);
        var lookup = rules.Research.GetRequiredValue(id).Lookup;
        if (lookup.Length != 0) apply(lookup, ResearchDiscoverySource.Mission);
    }

    public static void Bonus(RuntimeRuleCatalog rules, string id, Action<string, ResearchDiscoverySource> apply)
    {
        apply(id, ResearchDiscoverySource.FreeFrom);
        var lookup = rules.Research.GetRequiredValue(id).Lookup;
        if (lookup.Length != 0) apply(lookup, ResearchDiscoverySource.FreeFrom);
    }
}

public sealed partial class CampaignState : ICampaignMissionResearch
{
    internal ICampaignMissionResearch MissionResearch => _handlers.Operation<ICampaignMissionResearch>();

    string? ICampaignMissionResearch.GrantReason(string id, IReadOnlyCollection<RuleHandle<ItemRuleFamily>>? uncertainItems)
    {
        // Native null research/all bases lost is a no-op, even with malformed unused mission links.
        if (_bases.Count == 0 || !_content.RuntimeRules.Research.TryGet(id, out _)) return null;
        // Each round tries the items that the one before asked for; the last one asks for no other, so it saw every outcome.
        HashSet<RuleHandle<ItemRuleFamily>> tried = [];
        while (true)
        {
            var forecast = MissionResearch.CreateForecast(tried);
            if (forecast.Advance(id) is { } reason) return reason;
            var found = forecast.AskedItems.Where(item => uncertainItems?.Contains(item) == true && !tried.Contains(item)).ToArray();
            if (found.Length == 0) return null;
            tried.UnionWith(found);
        }
    }

    MissionResearchForecast ICampaignMissionResearch.CreateForecast(IReadOnlyCollection<RuleHandle<ItemRuleFamily>>? uncertainItems) =>
        new(this, uncertainItems);

    bool ICampaignMissionResearch.Grant(string id, string deploymentId)
    {
        if (_bases.Count == 0 || !_content.RuntimeRules.Research.TryGet(id, out _)) return false;
        var interruption = _handlers.Operation<ICampaignMissionResearchInterruption>();
        var work = 0L;
        if (interruption.ValidationReason(ref work) is { } reason) throw new UnsupportedTickException(reason);
        var discoveries = new List<string>();
        try
        {
            interruption.Interrupt(MissionResearchSequence.Apply(_content.RuntimeRules, id, (topic, source) =>
                RecordResearchDiary(topic, source, source == ResearchDiscoverySource.Mission ? deploymentId : id, considerDebug: false),
                topic => AddFinishedResearch(_bases[0], topic, discoveries), SelectResearchReward));
        }
        catch (OverflowException error) when (error is not SupportedRangeException)
        {
            throw new SupportedRangeException(StrategicLimitReasons.MissionResearchScoreRange);
        }
        return true;
    }
}
