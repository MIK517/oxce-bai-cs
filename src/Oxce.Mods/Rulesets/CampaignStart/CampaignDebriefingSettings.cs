namespace Oxce.Mods.Rulesets.CampaignStart;

/// <summary>One condition of a <c>statStrings</c> entry (<c>StatStringCondition</c>): the stat's name and the inclusive range it must be in.</summary>
public sealed record CampaignStatStringCondition(string Stat, int Minimum, int Maximum);

/// <summary>One <c>statStrings</c> entry (<c>StatString</c>): the text added to a soldier's name when every condition holds.</summary>
public sealed record CampaignStatString(string Text, IReadOnlyList<CampaignStatStringCondition> Conditions);

/// <summary>
/// Global rules the debriefing reads (<c>Mod::loadFile</c>), with the <c>Mod::Mod</c> defaults: <c>missionRatings</c> (a map replaced by each mod
/// that has one), <c>giveScoreAlsoForResearchedArtifacts</c>, the <c>mana</c> and <c>health</c> sections' <c>replenishAfterMission</c> (both on),
/// the mana training modes and <c>statStrings</c> (appended in load order). The alien fuel, the statistical bullet conservation and the
/// retaliation odds are in <see cref="CampaignStartSettings"/>, <see cref="CampaignCombatSettings"/> and <see cref="CampaignInterceptionSettings"/>.
/// </summary>
public sealed record CampaignDebriefingSettings
{
    public static CampaignDebriefingSettings Default { get; } = new();

    /// <summary>Mod::getMissionRatings: the rating text shown from each score upwards, by score. Empty for the defaults. (Read-only collections, as the compiled cache restores them.)</summary>
    public IReadOnlyList<CampaignMonthlyRating> MissionRatings { get; init; } = Array.AsReadOnly(Array.Empty<CampaignMonthlyRating>());

    /// <summary>Mod::getGiveScoreAlsoForResearchedArtifacts.</summary>
    public bool GiveScoreAlsoForResearchedArtifacts { get; init; }

    /// <summary>Mod::getReplenishManaAfterMission and getReplenishHealthAfterMission.</summary>
    public bool ReplenishManaAfterMission { get; init; } = true;

    public bool ReplenishHealthAfterMission { get; init; } = true;

    /// <summary>Mod::isManaTrainingPrimary and isManaTrainingSecondary.</summary>
    public bool ManaTrainingPrimary { get; init; }

    public bool ManaTrainingSecondary { get; init; }

    /// <summary>Mod::getSoldiersPerRank for the sergeant, captain, colonel and commander ranks (<c>soldiersPerSergeant</c> and the others): how many soldiers one promotion needs.</summary>
    public int SoldiersPerSergeant { get; init; } = 5;

    public int SoldiersPerCaptain { get; init; } = 11;

    public int SoldiersPerColonel { get; init; } = 23;

    public int SoldiersPerCommander { get; init; } = 30;

    /// <summary>
    /// Mod::getPsiRequirements: refreshed by <c>Mod::loadFile</c> after each ruleset file, from the first facility with psi laboratories in
    /// the facilities as that file leaves them (kept when a later file has none), or the psi unlock research alone while one is set.
    /// </summary>
    public IReadOnlyList<string> PsiRequirements { get; init; } = Array.AsReadOnly(Array.Empty<string>());

    /// <summary>Mod::getStatStrings, in load order.</summary>
    public IReadOnlyList<CampaignStatString> StatStrings { get; init; } = Array.AsReadOnly(Array.Empty<CampaignStatString>());
}
