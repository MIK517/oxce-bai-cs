using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>determineAlienMissions' final monthly phase, after arc, mission and event scheduling.</summary>
internal interface ICampaignWorldAlienBaseMonthly
{
    CampaignCommandResult Advance(bool isNewMonth);
}

/// <summary>Isolated subsystem seam, on a shadow; the month rollover runs the same phase through world scheduling.</summary>
internal sealed record AdvanceMonthlyWorldAlienBases(bool IsNewMonth = true) : ICampaignCommand;

internal sealed partial class CampaignWorld : ICampaignWorldAlienBaseMonthly
{
    private const string BaseEvolutionLoopReason = "Alien race evolution reaches the reference 100-transition limit.";
    private const string BaseUpgradeIdentityReason = "Alien base upgrades can collide with another world target's marker identity.";

    private void RegisterAlienBaseMonthly(CampaignCapabilityRegistry registry)
    {
        registry.Operation<ICampaignWorldAlienBaseMonthly>(this);
        registry.Command<AdvanceMonthlyWorldAlienBases>(command =>
            campaign.ExecuteOnShadow<ICampaignWorldAlienBaseMonthly>(MonthlySchedulingPlace, world => world.Advance(command.IsNewMonth)));
        registry.Timed(CampaignTimeTrigger.OneMonth, CampaignTimeOrder.MonthWorldAlienBaseDetection, "monthly alien base detection",
            DetectAlienBaseMonthly);
    }

    /// <summary>
    /// GeoscapeState::time1Month, after the report: X-COM operatives find the first undiscovered alien base with
    /// <c>chanceToDetectAlienBaseEachMonth</c>. The roll is made only while an alien base exists.
    /// </summary>
    private void DetectAlienBaseMonthly(CampaignState.TimeEffects effects)
    {
        if (_alienBases.Count == 0 || !Percent(campaign.Content.RuntimeRules.Campaign.Monthly.ChanceToDetectAlienBaseEachMonth)) return;
        var index = _alienBases.FindIndex(static alienBase => !alienBase.Discovered);
        if (index < 0) return;
        var discovered = _alienBases[index] with { Discovered = true };
        _alienBases[index] = discovered;
        effects.Notify(new AlienBaseDiscovered(discovered.Id, discovered.DeploymentId));
    }

    CampaignCommandResult ICampaignWorldAlienBaseMonthly.Advance(bool isNewMonth)
    {
        var month = campaign.MonthsPassed;
        if (!isNewMonth || month <= 0) return new([]);
        return RunAlienBaseMonthly(month);
    }

    private CampaignCommandResult RunAlienBaseMonthly(int month)
    {
        var rules = campaign.Content.RuntimeRules;
        // The reference upgrades ALL bases before running evolution on any base.
        for (var index = 0; index < _alienBases.Count; index++)
        {
            var current = _alienBases[index];
            var source = AlienBaseRule(current);
            var weights = UpgradeWeights(source, month, current.StartMonth);
            if (weights is null) continue;
            var choice = WorldAlienMissionGeneration.Choose(weights, campaign.Random);
            if (!rules.AlienDeployments.TryGet(choice, out var handle) || choice == current.DeploymentId) continue;
            var destination = rules.AlienDeployments[handle].Value;
            if (destination.HuntMissionMaxFrequency < 0)
                throw new UnsupportedTickException("Alien base upgrade hunting timer cannot be negative.");
            // A target names the base by marker and id, and Craft::load reads some markers as another kind of target (ADR 0045).
            if (destination.MarkerName != source.MarkerName &&
                (IsTargetKindMarker(destination.MarkerName) || TargetIdentityHeld(destination.MarkerName, current.Id)))
                throw new UnsupportedTickException(BaseUpgradeIdentityReason);
            var updated = UpgradeBase(current, source, choice, destination, month);
            // What names a marker and id that two bases share means the first, as a load takes the first match.
            var named = _alienBases.FindIndex(other => other.Id == current.Id && MarkerName(other.DeploymentId) == source.MarkerName) == index;
            _alienBases[index] = updated;
            if (named) RepairUpgradedBaseReferences(current, updated);
        }
        for (var index = 0; index < _alienBases.Count; index++)
        {
            var current = _alienBases[index];
            var race = EvolvedRace(AlienBaseRule(current), current.Race, month);
            if (race != current.Race) _alienBases[index] = current with { Race = race };
        }
        return new([]);
    }

    private static IReadOnlyDictionary<string, ulong>? UpgradeWeights(RuntimeAlienDeploymentRule deployment,
        int month, int startMonth)
    {
        if (deployment.AlienBaseUpgrades.Count == 0) return null;
        // C++ subtracts signed ints, then passes the result as size_t (including future start months).
        var age = unchecked((ulong)(month - startMonth));
        for (var index = deployment.AlienBaseUpgrades.Count - 1; index >= 0; index--)
            if (age >= deployment.AlienBaseUpgrades[index].FirstMonth) return deployment.AlienBaseUpgrades[index].Weights;
        throw new InvalidDataException("Alien base upgrade timeline has no entry for its current age.");
    }

    private AlienBaseSnapshot UpgradeBase(AlienBaseSnapshot current, RuntimeAlienDeploymentRule source,
        string id, RuntimeAlienDeploymentRule destination, int month) => current with
        {
            DeploymentId = id,
            StartMonth = source.ResetAlienBaseAgeAfterUpgrade || destination.ResetAlienBaseAge ? month : current.StartMonth,
            MinutesSinceLastHuntMissionGeneration = destination.HuntMissionMaxFrequency,
            Race = campaign.Content.RuntimeRules.AlienRaces.TryGet(destination.UpgradeRace, out _)
            ? destination.UpgradeRace : current.Race,
        };

    private string EvolvedRace(RuntimeAlienDeploymentRule deployment, string race, int month)
    {
        for (var transitions = 0; ;)
        {
            var changed = false;
            foreach (var step in deployment.AlienRaceEvolution)
            {
                if (step.Month > month || step.FromRace != race ||
                    !campaign.Content.RuntimeRules.AlienRaces.TryGet(step.ToRace, out _)) continue;
                race = step.ToRace;
                changed = true;
                break;
            }
            if (!changed) return race;
            if (++transitions >= 100) throw new UnsupportedTickException(BaseEvolutionLoopReason);
        }
    }

    private void RepairUpgradedBaseReferences(AlienBaseSnapshot oldBase, AlienBaseSnapshot newBase)
    {
        var oldMarker = MarkerName(oldBase.DeploymentId);
        var newMarker = MarkerName(newBase.DeploymentId);
        if (oldMarker == newMarker) return;
        WorldTargetReference? Repair(WorldTargetReference? target) =>
            target is { Kind: WorldTargetKind.AlienBase } && target.Id == oldBase.Id && target.TypeId == oldMarker
                ? target with { TypeId = newMarker, Longitude = newBase.Longitude, Latitude = newBase.Latitude } : target;
        for (var index = 0; index < _missions.Count; index++)
            if (_missions[index].AlienBase is { } link && Repair(link) is { } repaired && repaired != link)
                _missions[index] = _missions[index] with { AlienBase = repaired };
        for (var index = 0; index < _ufos.Count; index++)
            if (_ufos[index].Destination is { } target && Repair(target) is { } repaired && repaired != target)
                _ufos[index] = _ufos[index] with { Destination = repaired };
        foreach (var owner in campaign.BaseStates)
            for (var index = 0; index < owner.Crafts.Count; index++)
                if (owner.Crafts[index].Logistics is { Destination: { } target } state &&
                    Repair(target) is { } repaired && repaired != target)
                    owner.Crafts[index] = owner.Crafts[index] with { Logistics = state with { Destination = repaired } };
    }
}
