using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

public sealed partial class CampaignState
{
    /// <summary>
    /// The proof that a mission's research can be granted, asked before anything changes (ADR 0058, "The debriefing keeps its
    /// proof of a research grant"): every bonus topic the grant may draw, with each uncertain item in the stores or not. It
    /// never consumes RNG. A mission site's grant in a tick does not ask it, as that tick runs on a shadow.
    /// </summary>
    internal sealed class MissionResearchForecast
    {
        /// <summary>The steps one proof may take, past which the grant is refused; a literal bound to end.</summary>
        internal const long MaximumWork = 1_000_000_000;

        private const string WorkReason = StrategicLimitReasons.MissionResearchDiscoveryWork;
        private readonly CampaignState _campaign;
        private readonly RuntimeRuleCatalog _rules;
        private readonly HashSet<RuleHandle<ItemRuleFamily>>? _uncertainItems;
        private readonly HashSet<RuleHandle<ItemRuleFamily>> _askedItems = [];
        private readonly long _functionWork;
        private List<Outcome> _outcomes;
        private long _work;
        private string? _reason;

        internal MissionResearchForecast(CampaignState campaign, IReadOnlyCollection<RuleHandle<ItemRuleFamily>>? uncertainItems)
        {
            _campaign = campaign;
            _rules = campaign.Content.RuntimeRules;
            _uncertainItems = uncertainItems is null ? null : [.. uncertainItems];
            _work = campaign._completedResearch.Count + (long)campaign._researchRuleStatus.Count;
            _outcomes = [new(new(campaign._completedResearch, StringComparer.Ordinal),
                new(campaign._researchRuleStatus, StringComparer.Ordinal), campaign._researchScores[^1], 0)];
            if (campaign._bases.Count == 0) return;
            if (_uncertainItems is not null) PrepareItemAlternatives(_uncertainItems);
            var owner = campaign._bases[0];
            _functionWork = owner.Facilities.Count + campaign._countries.Count + (long)campaign._regions.Count;
            foreach (var facility in owner.Facilities) _functionWork += _rules.Facilities[facility.Rule].Value.ProvidedBaseFunctions.Count;
            foreach (var country in campaign._countries)
            {
                var rule = _rules.Countries[country.Rule].Value;
                _functionWork += rule.Areas.Count + (long)rule.ProvidedBaseFunctions.Count;
            }
            foreach (var region in campaign._regions)
            {
                var rule = _rules.Regions[region.Rule].Value;
                _functionWork += rule.Areas.Count + (long)rule.ProvidedBaseFunctions.Count;
            }
            _work += owner.Facilities.Count + campaign._countries.Count + (long)campaign._regions.Count;
        }

        /// <summary>The items whose stock decided a topic, as far as the proof went.</summary>
        public IReadOnlySet<RuleHandle<ItemRuleFamily>> AskedItems => _askedItems;

        /// <summary>The steps taken so far; only tests set it, to come near <see cref="MaximumWork"/>.</summary>
        public long Work { get => _work; internal set => _work = value; }

        private void PrepareItemAlternatives(IReadOnlyCollection<RuleHandle<ItemRuleFamily>> items)
        {
            foreach (var item in items)
            {
                if (_outcomes.Count > 128) { _reason = StrategicLimitReasons.MissionResearchOutcomes; return; }
                List<Outcome> next = [];
                foreach (var prior in _outcomes)
                {
                    _work += 1L + (prior.AbsentItems?.Count ?? 0);
                    // The research sets are shared until a grant, which always clones them; the absent items never change.
                    HashSet<RuleHandle<ItemRuleFamily>> absent = prior.AbsentItems is { } earlier ? new(earlier) : [];
                    absent.Add(item);
                    next.Add(prior);
                    next.Add(new(prior.Completed, prior.Statuses, prior.Score, prior.DiaryEntries, absent));
                }
                _outcomes = next;
            }
        }

        public string? Advance(string id)
        {
            if (_campaign._bases.Count == 0 || !_rules.Research.TryGet(id, out var handle)) return null;
            if (_reason is not null) return _reason;
            if (_campaign._handlers.Operation<ICampaignMissionResearchInterruption>().ValidationReason(ref _work) is { } invalid)
                return _reason = invalid;
            List<Outcome> next = [];
            foreach (var prior in _outcomes)
            {
                var primary = Clone(prior);
                if (_reason is not null) break;
                MissionResearchSequence.Primary(_rules, id, (topic, _) => Grant(primary, topic));
                if (_reason is not null) break;
                var rule = _rules.Research[handle].Value;
                _work += rule.GetOneFree.Count;
                foreach (var group in rule.GetOneFreeProtected) _work += 1L + group.Topics.Count;
                if (_work > MaximumWork) { _reason = WorkReason; break; }
                var candidates = Progress(primary).RewardCandidates(rule);
                _work += candidates.Count;
                if (_work > MaximumWork) { _reason = WorkReason; break; }
                var choices = rule.SequentialGetOneFree ? candidates.Take(1) : candidates.Distinct(StringComparer.Ordinal);
                var found = false;
                foreach (var bonus in choices)
                {
                    found = true;
                    if (next.Count == 256) { _reason = StrategicLimitReasons.MissionResearchOutcomes; break; }
                    var outcome = Clone(primary);
                    if (_reason is not null) break;
                    if (_rules.Research.TryGet(bonus, out _))
                        MissionResearchSequence.Bonus(_rules, bonus, (topic, _) => Grant(outcome, topic));
                    if (_reason is not null) break;
                    next.Add(outcome);
                }
                if (_reason is not null) break;
                if (!found)
                {
                    if (next.Count == 256) { _reason = StrategicLimitReasons.MissionResearchOutcomes; break; }
                    next.Add(primary);
                }
            }
            if (_reason is null) _outcomes = next;
            return _reason;
        }

        private Outcome Clone(Outcome outcome)
        {
            _work += outcome.Completed.Count + (long)outcome.Statuses.Count + 1;
            if (_work > MaximumWork) _reason = WorkReason;
            return _reason is not null ? outcome : new(new(outcome.Completed, StringComparer.Ordinal),
                new(outcome.Statuses, StringComparer.Ordinal), outcome.Score, outcome.DiaryEntries, outcome.AbsentItems);
        }

        private ResearchDiscoveryProgress Progress(Outcome outcome) => new(_rules, outcome.Completed, outcome.Statuses);

        private void Grant(Outcome outcome, string topic)
        {
            if (_reason is not null) return;
            if (!outcome.Completed.Contains(topic) && outcome.Statuses.GetValueOrDefault(topic) != 2) outcome.DiaryEntries++;
            var owner = _campaign._bases[0];
            var supported = Progress(outcome).Advance(topic, (candidateId, candidate) =>
            {
                var eligibilityWork = owner.Research.Count + (long)candidate.RequiredBaseFunctions.Count +
                    (candidate.RequiredBaseFunctions.Count == 0 ? 0 : _functionWork) + 1;
                if (eligibilityWork > MaximumWork - _work) return (false, eligibilityWork);
                var candidateHandle = _rules.Research.GetRequired(candidateId);
                // The stock is asked for last, so that AskedItems holds only what decides.
                return (!owner.Research.Any(project => project.Rule == candidateHandle) &&
                    _campaign.HasFunctions(owner, candidate.RequiredBaseFunctions) &&
                    (!candidate.NeedItem || candidate.NeededItem is { } needed && _rules.Items.TryGet(needed, out var item) &&
                        MayBeInStores(owner, outcome, item)), eligibilityWork);
            }, (discovered, points, _) =>
            {
                outcome.Score += points;
                if (discovered != topic) outcome.DiaryEntries++;
                if (outcome.Score is < int.MinValue or > int.MaxValue) _reason = StrategicLimitReasons.MissionResearchScoreRange;
            }, ref _work, MaximumWork);
            if (!supported) _reason = WorkReason;
            if (!_campaign.ResearchDiaryCapacityFits(outcome.DiaryEntries))
                _reason ??= ResearchDiaryCapacityReason;
        }

        private bool MayBeInStores(BaseState owner, Outcome outcome, RuleHandle<ItemRuleFamily> item)
        {
            _askedItems.Add(item);
            return _uncertainItems?.Contains(item) == true ? outcome.AbsentItems?.Contains(item) != true
                : owner.Items.GetValueOrDefault(item) != 0;
        }

        private sealed class Outcome(HashSet<string> completed, Dictionary<string, int> statuses, long score,
            long diaryEntries, IReadOnlySet<RuleHandle<ItemRuleFamily>>? absentItems = null)
        {
            public HashSet<string> Completed { get; } = completed;
            public Dictionary<string, int> Statuses { get; } = statuses;
            public IReadOnlySet<RuleHandle<ItemRuleFamily>>? AbsentItems { get; } = absentItems;
            public long Score { get; set; } = score;
            public long DiaryEntries { get; set; } = diaryEntries;
        }
    }
}
