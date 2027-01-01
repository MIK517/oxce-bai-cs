using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

public sealed partial class CampaignState
{
    /// <summary>A kind of room in the finished facilities of a base. It and what is used of it are counted in 64 bits: a sum past the range has no refusal in most places that ask.</summary>
    private static long AvailableRooms(
        BaseState owner, RuntimeRuleCatalog rules, Func<RuntimeFacilityRule, int> capacity) =>
        owner.Facilities.Where(facility => facility.BuildTime == 0)
            .Sum(facility => (long)capacity(rules.Facilities[facility.Rule].Value));

    private static long AvailableLaboratories(BaseState owner, RuntimeRuleCatalog rules) =>
        AvailableRooms(owner, rules, static rule => rule.Laboratories);

    private static long AvailableWorkshops(BaseState owner, RuntimeRuleCatalog rules) =>
        AvailableRooms(owner, rules, static rule => rule.Workshops);

    private static long UsedLaboratories(BaseState owner) =>
        owner.Research.Sum(project => (long)project.Assigned);

    private static long UsedWorkshopSpace(
        BaseState owner, RuntimeRuleCatalog rules, int exclude = -1) =>
        owner.Productions.Where((project, place) => place != exclude && (project.Assigned != 0 || project.Spent != 0))
            .Sum(project => (long)project.Assigned + rules.Manufacture[project.Rule].Value.Space);

    private long FreeLaboratories(BaseState owner) =>
        Math.Max(0, AvailableLaboratories(owner, _content.RuntimeRules) - UsedLaboratories(owner));

    private long AvailableWorkshops(BaseState owner) => AvailableWorkshops(owner, _content.RuntimeRules);

    private long UsedWorkshopSpace(BaseState owner, int exclude = -1) =>
        UsedWorkshopSpace(owner, _content.RuntimeRules, exclude);

    private long AvailableTraining(BaseState owner) => AvailableRooms(owner, _content.RuntimeRules, static rule => rule.TrainingRooms);

    private long AvailablePsiLabs(BaseState owner) => AvailableRooms(owner, _content.RuntimeRules, static rule => rule.PsiLaboratories);

    /// <summary>A number of a view: a sum past the range is shown as its end, as a query has no refusal.</summary>
    private static int Shown(long sum) => (int)Math.Clamp(sum, int.MinValue, int.MaxValue);
}
