using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>Isolated monthly mission phase; the future campaign caller supplies score/funds after arcs.</summary>
internal interface ICampaignWorldMissionScripts
{
    CampaignCommandResult Schedule(int score, long funds);
}

/// <summary>Internal fixture entry point; campaign month rollover remains guarded.</summary>
internal sealed record ScheduleMonthlyWorldMissions(int Score, long Funds) : ICampaignCommand;

internal sealed partial class CampaignWorld : ICampaignWorldMissionScripts
{
    private const string MissionScriptBoundary =
        "A mission script reaches a mission, region or race the content does not define or cannot start.";
    private const string MissionSpawnTimerBound = "A mission script's first wave spawn timer exceeds the supported range of the saved timer.";

    private void RegisterMissionScripts(CampaignCapabilityRegistry registry)
    {
        registry.Operation<ICampaignWorldMissionScripts>(this);
        registry.Command<ScheduleMonthlyWorldMissions>(command =>
            ((ICampaignWorldMissionScripts)this).Schedule(command.Score, command.Funds));
    }

    CampaignCommandResult ICampaignWorldMissionScripts.Schedule(int score, long funds)
    {
        var state = campaign.WorldScriptContext(score, funds, _strategy.MissionRuns);
        var available = campaign.Content.RuntimeRules.MissionScripts.Rules.Where(entry =>
            WorldScriptEligibility.Matches(entry.Value.Criteria, state) &&
            (entry.Value.MaximumRuns == -1 ||
             entry.Value.MaximumRuns > _strategy.MissionsRun(entry.Value.VariableName))).ToArray();
        return ScheduleMissionScriptCommands(available, state.Month);
    }

    private CampaignCommandResult ScheduleMissionScriptCommands(
        RuntimeRule<RuntimeMissionScriptRule>[] available, int month)
    {
        if (available.Length > ForecastLimits.ScriptCountBudget) return Blocked(ForecastLimits.MissionScriptsWork);
        if (MissionScriptReason(available, month) is { } reason) return Blocked(reason);

        return RunMissionScriptCommands(available, month);
    }

    private CampaignCommandResult RunMissionScriptCommands(RuntimeRule<RuntimeMissionScriptRule>[] available, int month)
    {
        // GeoscapeState gathers the available list once, then evaluates labels and odds in order.
        var conditions = new Dictionary<int, bool>();
        foreach (var entry in available)
        {
            var script = entry.Value;
            var process = true;
            foreach (var condition in script.Conditionals)
            {
                if (!process) break;
                process = !conditions.TryGetValue(Math.Abs(condition), out var prior) ||
                          (prior && condition > 0) || (!prior && condition < 0);
            }
            var success = false;
            if (process && Percent(script.Criteria.ExecutionOdds))
            {
                var selectionMonth = unchecked((ulong)month);
                string region, mission;
                var area = -1;
                if (script.SiteType)
                {
                    if (SelectSiteTargetMission(script, month) is not { } selection)
                    {
                        if (script.Label > 0) conditions.Add(script.Label, false);
                        continue;
                    }
                    (region, mission, area) = selection;
                }
                else if (Percent(script.TargetBaseOdds))
                {
                    if (SelectBaseTargetMission(script, month) is not { } selection)
                    {
                        if (script.Label > 0) conditions.Add(script.Label, false);
                        continue;
                    }
                    (region, mission) = selection;
                }
                else
                {
                    // Weights that total zero choose nothing and draw nothing, and the reference fails the script at the
                    // empty region and at the empty mission (GeoscapeState.cpp:4752-4790) without a race or a mission.
                    region = script.Regions.Count == 0
                        ? _strategy.ChooseRandomRegion(campaign.Random, StrategyRegions())
                        : WorldScriptSelection.Generate(script.Regions, selectionMonth, campaign.Random)?.Id ?? "";
                    mission = region.Length == 0 ? "" : script.Missions.Count == 0
                        ? _strategy.ChooseRandomMission(region, campaign.Random)
                        : WorldScriptSelection.Generate(script.Missions, selectionMonth, campaign.Random)?.Id ?? "";
                    if (mission.Length == 0)
                    {
                        if (script.Label > 0) conditions.Add(script.Label, false);
                        continue;
                    }
                }
                var rule = campaign.Content.RuntimeRules.AlienMissions[
                    campaign.Content.RuntimeRules.AlienMissions.GetRequired(mission)].Value;
                var race = script.Races.Count == 0
                    ? WorldAlienMissionGeneration.Choose(WorldAlienMissionGeneration.WeightsAt(rule.RaceWeights,
                        selectionMonth, race: true), campaign.Random)
                    : WorldScriptSelection.Generate(script.Races, selectionMonth, campaign.Random)!.Id;
                var delay = WorldMissionScriptSelection.Delay(script, campaign.Random);
                // AlienMission::start reads the first wave's timer only without a delay; a mission without waves then
                // reads past its wave list, which the port takes as a zero timer (ADR 0036).
                var countdown = delay == 0
                    ? WorldTrajectory.SpawnCountdown(rule.Waves.Count == 0 ? 0 : checked((int)rule.Waves[0].SpawnTimer), campaign.Random)
                    : delay;
                var id = AllocateMissionId();
                _strategy.AddMissionRun(script.VariableName);
                var regionRule = campaign.Content.RuntimeRules.Regions[
                    campaign.Content.RuntimeRules.Regions.GetRequired(region)].Value;
                var missionRegion = regionRule.MissionRegionId.Length == 0 ? region : regionRule.MissionRegionId;
                _missions.Add(InitializeMissionOperation(
                    new AlienMissionSnapshot(id, mission, missionRegion, race, 0, 0, countdown, 0, area), rule));
                if (script.UseTable) _strategy.RemoveMission(region, mission);
                success = true;
            }
            if (script.Label > 0) conditions.Add(script.Label, success);
        }
        return new CampaignCommandResult([]);
    }

    private string? MissionScriptReason(
        RuntimeRule<RuntimeMissionScriptRule>[] available, int month,
        Dictionary<string, long>? maximumRuns = null, Dictionary<string, long>? maximumMarkers = null,
        HashSet<MonthlyBaseBirthChoice>? prospectiveBases = null, bool numbersAreDrawn = false)
    {
        string? missionFailureReason = null;
        var labels = new HashSet<int>();
        var runs = new Dictionary<string, int>(StringComparer.Ordinal);
        var possible = 0;
        RuntimeMissionScriptRule? activeScript = null;
        var executableCount = available.Count(entry => entry.Value.Criteria.ExecutionOdds > 0);
        long work = 0;
        var hasSiteScripts = available.Any(entry => entry.Value.SiteType);
        var locationCount = hasSiteScripts ? _strategy.MissionLocations.Sum(pair => (long)pair.Value.Count) : 0;
        var newLocationKeys = new HashSet<string>(StringComparer.Ordinal);
        work += locationCount + (hasSiteScripts ? _strategy.MissionLocations.Count : 0);
        var possibleRemoved = new HashSet<(string Region, string Mission)>();
        var removalCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var creationChoices = new HashSet<(RuleHandle<AlienMissionRuleFamily> Mission, string Region)>();
        Dictionary<string, int>? baseMarkers = null;
        ActivityRange[]? baseRegionScores = null, baseCountryScores = null;
        var basePopulation = _alienBases.Count;
        foreach (var entry in available)
        {
            var script = entry.Value;
            activeScript = script;
            creationChoices.Clear();
            var creditedRegions = new HashSet<string>(StringComparer.Ordinal);
            if (script.Label > 0 && !labels.Add(script.Label))
                return $"Mission scripts share label {script.Label}.";
            if (script.Conditionals.Contains(int.MinValue))
                return "Mission script condition is outside the supported range.";
            if (script.Criteria.ExecutionOdds <= 0) continue;
            possible++;
            if (script.SiteType && script.Missions.Count != 0 &&
                WorldScriptSelection.Available(script.Missions, month).All(choice => choice.Weight == 0))
            {
                // processCommand still generates a mission and draws target-base
                // odds, but returns false before region, race, delay or history.
                work += WorldScriptSelection.ForMonth(script.Missions, unchecked((ulong)month), false).Count;
                if (work > MaximumMissionScriptChecks) return MissionScriptWorkReason;
                _ = Choices(script.Missions, month, static _ => true);
                possible--;
                continue;
            }
            if (script.StartDelay < 0 || script.RandomDelay < 0 ||
                (long)script.StartDelay + script.RandomDelay > int.MaxValue)
                return "Mission script delay exceeds the supported range.";
            if (script.SiteType)
            {
                if (script.AvoidRepeats > 0)
                {
                    if (!_strategy.MissionLocations.ContainsKey(script.VariableName)) newLocationKeys.Add(script.VariableName);
                    if (++locationCount > 100_000 || (long)_strategy.MissionLocations.Count + newLocationKeys.Count > 100_000)
                        return "Site mission location history exceeds the supported limit.";
                }
                if (SiteScriptReason(script, month, executableCount, ref work, out var siteRegions) is { } siteReason) return siteReason;
                foreach (var siteRegion in siteRegions)
                    foreach (var type in WorldScriptSelection.Available(script.Missions, month).Where(choice => choice.Weight != 0))
                    {
                        if (type.Rule.Handle is not { } handle || !ValidMission(handle, script.Races.Count == 0, siteRegion))
                            return missionFailureReason ?? MissionScriptBoundary;
                        if (script.UseTable) RecordRemoval(siteRegion, type.Rule.Id, creditedRegions);
                    }
            }
            else if (script.TargetBaseOdds > 0)
            {
                var types = script.Missions.Count == 0 ? [] : WorldScriptSelection.Available(script.Missions, month);
                work += Math.Max(1L, types.Count) * campaign.BaseStates.Count * (1L + _missions.Count + available.Length);
                work += (long)campaign.BaseStates.Count * campaign.RegionStates.Count;
                if (work > MaximumMissionScriptChecks) return MissionScriptWorkReason;
                if (script.Missions.Count != 0 && types.Any(choice => choice.Rule.Handle is not { } handle ||
                        !ValidMission(handle, script.Races.Count == 0))) return missionFailureReason ?? MissionScriptBoundary;
                foreach (var owner in campaign.BaseStates)
                {
                    if (LocateGenerationRegion(new(owner.Longitude, owner.Latitude)) is not { } region ||
                        !ValidRegion(campaign.Content.RuntimeRules.Regions.GetRequired(region)))
                        return "Mission script cannot locate a valid player base region.";
                    if (script.Missions.Count == 0)
                    {
                        // validMissionRegion prunes missing tables before choosing a base region.
                        if (!_strategy.RegionMissions.TryGetValue(region, out var options)) continue;
                        if (StrategyMissionReason(region, options, script, creditedRegions, explicitRegion: false) is { } reason)
                            return reason;
                    }
                    else
                    {
                        foreach (var type in types)
                            if (!ValidMission(type.Rule.Handle!.Value, script.Races.Count == 0, region)) return missionFailureReason ?? MissionScriptBoundary;
                        if (script.UseTable)
                            foreach (var type in types) RecordRemoval(region, type.Rule.Id, creditedRegions);
                    }
                }
            }
            // A region or mission list whose weights total zero fails the script where it chooses (a played case, see
            // RunMissionScriptCommands), so what follows the choice is not checked.
            var noRegion = !script.SiteType && script.TargetBaseOdds < 100 && script.Regions.Count != 0 &&
                           NoWeight(WorldScriptSelection.ForMonth(script.Regions, unchecked((ulong)month), false));
            // The base branch reads getMissionTypes, which falls back to the first entry before it (Available); the
            // ordinary branch generates, which has no entry before the first month (the reference crashes, ForMonth throws).
            var missionsTotalZero = !script.SiteType && script.TargetBaseOdds > 0 && script.Missions.Count != 0 &&
                                    NoWeight(WorldScriptSelection.Available(script.Missions, month));
            var noMission = !noRegion && !script.SiteType && script.TargetBaseOdds < 100 && script.Missions.Count != 0 &&
                            NoWeight(WorldScriptSelection.ForMonth(script.Missions, unchecked((ulong)month), false));
            if (!script.SiteType && script.TargetBaseOdds < 100 && !noRegion)
            {
                if (script.Missions.Count != 0 && !noMission && Choices(script.Missions, month, choice =>
                        choice.Handle is { } handle && ValidMission(handle, script.Races.Count == 0)) is { } missionReason)
                    return missionFailureReason ?? missionReason;
                var regions = new List<string>();
                var resetOptions = new Dictionary<string, WorldWeightedOptions>(StringComparer.Ordinal);
                if (script.Regions.Count == 0)
                {
                    regions.AddRange(_strategy.RegionChances.Names);
                    var initialChances = new WorldWeightedOptions();
                    foreach (var (region, weight, missions) in StrategyRegions())
                    {
                        work++;
                        if (work > MaximumMissionScriptChecks) return MissionScriptWorkReason;
                        initialChances.Set(region, weight);
                        var initialMissions = new WorldWeightedOptions(missions);
                        work += initialMissions.Names.Count;
                        if (work > MaximumMissionScriptChecks) return MissionScriptWorkReason;
                        // A reset rebuilds every table, including zero-weight regions.
                        resetOptions.Add(region, initialMissions);
                        if (weight != 0) regions.Add(region);
                    }
                    if (initialChances.IsEmpty) return "Mission script strategy cannot refresh an empty region distribution.";
                }
                else
                {
                    if (Choices(script.Regions, month, choice => choice.Handle is { } handle && ValidRegion(handle)) is { } regionReason)
                        return regionReason;
                    regions.AddRange(WorldScriptSelection.ForMonth(script.Regions, unchecked((ulong)month), false)
                        .Select(choice => choice.Rule.Id));
                }
                foreach (var region in regions.Distinct(StringComparer.Ordinal))
                {
                    if (!campaign.Content.RuntimeRules.Regions.TryGet(region, out var regionHandle) || !ValidRegion(regionHandle))
                        return "Mission script strategy references an unavailable region.";
                    if (script.Missions.Count != 0 && !noMission)
                        foreach (var choice in WorldScriptSelection.ForMonth(script.Missions, unchecked((ulong)month), false))
                            if (choice.Weight != 0 && !ValidMission(choice.Rule.Handle!.Value, script.Races.Count == 0, region))
                                return missionFailureReason ?? MissionScriptBoundary;
                    if (script.Missions.Count == 0)
                    {
                        if (_strategy.RegionMissions.TryGetValue(region, out var options))
                        {
                            if (StrategyMissionReason(region, options, script, creditedRegions,
                                    explicitRegion: script.Regions.Count != 0) is { } reason) return reason;
                        }
                        else if (script.Regions.Count != 0 || _strategy.RegionChances[region] != 0)
                            return "Mission script strategy has no table for its selected region.";
                        if (resetOptions.TryGetValue(region, out var initialOptions) &&
                            StrategyMissionReason(region, initialOptions, script, creditedRegions, explicitRegion: false) is { } resetReason)
                            return resetReason;
                    }
                    else if (script.UseTable && !noMission)
                    {
                        var choices = WorldScriptSelection.ForMonth(script.Missions, unchecked((ulong)month), false);
                        work += choices.Count;
                        if (work > MaximumMissionScriptChecks) return MissionScriptWorkReason;
                        foreach (var choice in choices) RecordRemoval(region, choice.Rule.Id, creditedRegions);
                    }
                }
            }
            // Every branch the odds can take fails the script before a race, a mission or a run is made (the base branch
            // at its empty mission list, GeoscapeState.cpp:4667-4689, :4772-4776), so the script counts for none of them.
            var baseFails = script.TargetBaseOdds > 0 && missionsTotalZero;
            var ordinaryFails = script.TargetBaseOdds < 100 && (noRegion || noMission);
            if (!script.SiteType && (script.TargetBaseOdds == 0 ? ordinaryFails :
                    script.TargetBaseOdds >= 100 ? baseFails : baseFails && ordinaryFails))
            {
                possible--;
                continue;
            }
            if (creationChoices.Count != 0)
            {
                baseMarkers ??= new(StringComparer.Ordinal);
                baseRegionScores ??= campaign.RegionStates.Select(state => new ActivityRange(state.ActivityAlien[^1])).ToArray();
                baseCountryScores ??= campaign.CountryStates.Select(state => new ActivityRange(state.ActivityAlien[^1])).ToArray();
                if (ReserveOperationBaseCreation(creationChoices, baseMarkers, baseRegionScores, baseCountryScores,
                        ref basePopulation, ref work, numbersAreDrawn) is { } baseReason) return baseReason;
            }
            if (script.Races.Count != 0 && Choices(script.Races, month, choice => choice.IsResolved) is { } raceReason)
                return raceReason;
            if (script.VariableName.Length != 0)
            {
                var count = runs.GetValueOrDefault(script.VariableName) + 1;
                runs[script.VariableName] = count;
                if ((long)_strategy.MissionsRun(script.VariableName) + count > int.MaxValue)
                    return "Mission script run counter is exhausted.";
            }
        }
        if (maximumRuns is not null)
            foreach (var pair in runs)
                maximumRuns[pair.Key] = (long)_strategy.MissionsRun(pair.Key) + pair.Value;
        if (maximumMarkers is not null && baseMarkers is not null)
            foreach (var pair in baseMarkers)
                maximumMarkers[pair.Key] = (long)campaign.PeekNextId(pair.Key) + pair.Value - 1;
        // An operation base whose marker is ALIEN_MISSIONS draws its id from the missions' counter (S16b): the missions' ids
        // and the bases' share one window, in whatever order the scripts run. It is as large as the scripts can make it, and a
        // script that fails draws nothing, so only a command, which runs on the campaign itself, is refused for a number in it.
        var sharedBases = baseMarkers?.GetValueOrDefault("ALIEN_MISSIONS") ?? 0;
        if (possible == 0) return null;
        var next = campaign.PeekNextId("ALIEN_MISSIONS");
        var window = (long)possible + sharedBases;
        if ((long)_missions.Count + possible > 100_000 || !numbersAreDrawn && (next <= 0 ||
            (long)next + window > int.MaxValue ||
            _missions.Any(mission => mission.Id >= next && mission.Id < (long)next + window) ||
            sharedBases != 0 && TargetIdentityHeld("ALIEN_MISSIONS", next, (long)next + window)))
            return ForecastLimits.AlienMissionIdsOrPopulationLimit;
        if (maximumMarkers is not null) maximumMarkers["ALIEN_MISSIONS"] = (long)next + window - 1;
        return null;

        string? StrategyMissionReason(string region, WorldWeightedOptions options, RuntimeMissionScriptRule script,
            HashSet<string> credited, bool explicitRegion)
        {
            work += options.Names.Count;
            if (work > MaximumMissionScriptChecks) return MissionScriptWorkReason;
            var priorRemovals = removalCounts.GetValueOrDefault(region) - (credited.Contains(region) ? 1 : 0);
            if (explicitRegion && (options.IsEmpty ? priorRemovals > 0 :
                    priorRemovals >= options.Names.Count && options.Names.All(name => possibleRemoved.Contains((region, name)))))
                return "Earlier mission scripts can exhaust a required strategy region table.";
            foreach (var choice in options.Entries)
                if (!campaign.Content.RuntimeRules.AlienMissions.TryGet(choice.Key, out var handle) ||
                    !ValidMission(handle, script.Races.Count == 0, region)) return missionFailureReason ?? MissionScriptBoundary;
            if (script.UseTable)
                foreach (var name in options.Names) RecordRemoval(region, name, credited);
            return null;
        }

        void RecordRemoval(string region, string mission, HashSet<string> credited)
        {
            possibleRemoved.Add((region, mission));
            if (credited.Add(region)) removalCounts[region] = removalCounts.GetValueOrDefault(region) + 1;
        }

        bool ValidRegion(RuleHandle<RegionRuleFamily> handle)
        {
            var region = campaign.Content.RuntimeRules.Regions[handle].Value;
            return region.MissionRegionId.Length == 0 || region.MissionRegion is not null;
        }

        IEnumerable<string> ScriptBirthRaces(RuntimeAlienMissionRule rule)
        {
            if (activeScript!.Races.Count == 0)
            {
                var weights = WorldAlienMissionGeneration.WeightsAt(rule.RaceWeights, unchecked((ulong)month), race: true);
                work += weights.Count;
                return weights.Where(choice => choice.Value != 0).Select(choice => choice.Key);
            }
            var choices = WorldScriptSelection.Available(activeScript.Races, month);
            work += choices.Count;
            return choices.Where(choice => choice.Weight != 0).Select(choice => choice.Rule.Id);
        }

        bool ValidMission(RuleHandle<AlienMissionRuleFamily> handle, bool useMissionRace, string? regionId = null)
        {
            var rule = campaign.Content.RuntimeRules.AlienMissions[handle].Value;
            // A mission without waves is valid: AlienMission::think has nothing to spawn and the mission ends on its
            // next pass, after its start has placed or chosen any operation base (Rosigma starts bases this way).
            if (!Enum.IsDefined(rule.Objective) || !Enum.IsDefined(rule.OperationType))
                return false;
            if (regionId is not null)
            {
                work++;
                if (rule.OperationType is not (RuntimeMissionOperationType.Space or RuntimeMissionOperationType.RegionNewBase))
                {
                    var region = campaign.Content.RuntimeRules.Regions[
                        campaign.Content.RuntimeRules.Regions.GetRequired(regionId)].Value;
                    if (region.MissionRegion is { } remap) region = campaign.Content.RuntimeRules.Regions[remap].Value;
                    var regional = rule.OperationType is RuntimeMissionOperationType.RegionExistingBase or
                        RuntimeMissionOperationType.RegionNewBaseIfNecessary;
                    // Bound candidate collection, identity checks, the new fallback
                    // predicate and live selection after earlier possible births.
                    work += 6L * (_alienBases.Count + executableCount) * (1L + (regional ? region.Areas.Count : 0));
                }
                if (work > MaximumMissionScriptChecks)
                {
                    missionFailureReason = MissionScriptWorkReason;
                    return false;
                }
                if (MissionOperationReason(rule, regionId) is not null) return false;
                if (RequiresOperationBaseCreation(rule, regionId))
                {
                    creationChoices.Add((handle, regionId));
                    if (prospectiveBases is not null && rule.OperationBaseType is { } deployment)
                    {
                        var deploymentId = campaign.Content.RuntimeRules.AlienDeployments[deployment].Id;
                        var races = ScriptBirthRaces(rule);
                        if (work > MaximumMissionScriptChecks)
                        {
                            missionFailureReason = MissionScriptWorkReason;
                            return false;
                        }
                        foreach (var race in races)
                        {
                            if (++work > MaximumMissionScriptChecks)
                            {
                                missionFailureReason = MissionScriptWorkReason;
                                return false;
                            }
                            prospectiveBases.Add(new(deploymentId, race));
                        }
                    }
                }
            }
            if (useMissionRace)
            {
                var weights = WorldAlienMissionGeneration.WeightsAt(rule.RaceWeights, unchecked((ulong)month), race: true);
                if (WorldAlienMissionGeneration.Total(weights) == 0) return false;
                foreach (var choice in weights)
                    if (choice.Value != 0 && !campaign.Content.RuntimeRules.AlienRaces.TryGet(choice.Key, out _))
                        return false;
            }
            if (rule.Waves.Count == 0) return true;
            var timer = rule.Waves[0].SpawnTimer;
            var steps = timer / 30;
            if (timer <= int.MaxValue && (steps / 2 + steps) * 30 <= int.MaxValue) return true;
            // The reference's unsigned delay; the port's saved timer is an int (branch audit X-M2: a bound, not invalid input).
            missionFailureReason = MissionSpawnTimerBound;
            return false;
        }
    }

    private static bool NoWeight<TFamily>(IReadOnlyList<RuntimeScriptWeight<TFamily>> choices)
    {
        ulong total = 0;
        foreach (var choice in choices)
        {
            if (choice.Weight > (ulong)int.MaxValue - total)
                throw new InvalidDataException(ForecastLimits.StrategicScriptWeightsRange);
            total += choice.Weight;
        }
        return total == 0;
    }

    private static string? Choices<TFamily>(IReadOnlyList<RuntimeScriptTimeline<TFamily>> timeline,
        int month, Func<RuntimeRuleReference<TFamily>, bool> valid)
    {
        var choices = WorldScriptSelection.ForMonth(timeline, unchecked((ulong)month), allowEmptyTimeline: false);
        ulong total = 0;
        foreach (var choice in choices)
        {
            if (choice.Weight > (ulong)int.MaxValue - total)
                throw new InvalidDataException(ForecastLimits.StrategicScriptWeightsRange);
            total += choice.Weight;
            if (choice.Weight != 0 && !valid(choice.Rule)) return MissionScriptBoundary;
        }
        return total == 0 ? MissionScriptBoundary : null;
    }
}
