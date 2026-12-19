namespace Oxce.Gameplay.Campaigns;

public sealed partial class CampaignState
{
    // Production::step can finish only this hour's assigned work, even for an
    // infinite queue. Materials and continuation failures can lower this bound.
    string? ICampaignProductionPreflight.CraftPopulationBound(CampaignTimeTrigger highest,
        ref long work, out long population)
    {
        population = 0;
        const string reason = ForecastLimits.NewUfoRetargetingWork;
        foreach (var owner in _bases)
        {
            population += owner.Crafts.Count;
            work += 1L + owner.Crafts.Count + owner.Transfers.Count;
            if (work > ForecastLimits.Work) return reason;
            if (highest < CampaignTimeTrigger.OneHour) continue;
            foreach (var transfer in owner.Transfers)
                if (!transfer.Delivered && transfer.Hours <= 1 && transfer.Craft is not null) population++;
            if (ForecastProductionAssignments(owner, highest, out var assignments, ref work) is { } staffing) return staffing;
            for (var index = 0; index < owner.Productions.Count; index++)
            {
                var project = owner.Productions[index];
                var rule = _content.RuntimeRules.Manufacture[project.Rule].Value;
                work += 1L + rule.ProducedMaterials.Count;
                if (work > ForecastLimits.Work) return reason;
                // Born craft with a positive transfer delay cannot enter the
                // already-completed hourly arrival pass or this tick's retarget pass.
                if (rule.TransferTimes.Count > 2 && rule.TransferTimes[2] > 0) continue;
                var units = ProductionProgress.Requested(rule.Time, project.Spent, assignments[index], project.Amount, project.Infinite);
                foreach (var material in rule.ProducedMaterials)
                {
                    if (material.Craft is null) continue;
                    // Each product reaches 2^62: compared one at a time, the sum cannot wrap.
                    population += units * (long)material.Quantity;
                    if (population > ForecastLimits.Work) return reason;
                }
            }
        }
        return population > ForecastLimits.Work ? reason : null;
    }
}
