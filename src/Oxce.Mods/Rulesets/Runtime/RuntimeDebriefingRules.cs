namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>
/// What <c>DebriefingState</c> and <c>BattlescapeState::finishBattle</c> read from an alien deployment (<c>Mod/AlienDeployment.cpp</c>): the objective
/// lines, the penalty for an abort, the research, bounty and events of a won or lost mission, the counters of a won mission, the cutscenes, the flags
/// of the recovery and the next stage. The counters of the other outcomes are in <see cref="RuntimeAlienDeploymentRule"/>. The research, the bounty
/// item and the events are optional references (none when the name is unknown, as <c>getResearch</c>, <c>getItem</c> and <c>getEvent</c> are called
/// without an error); the cutscenes and the next stage fail at link (<see cref="RuntimeRuleLinker"/>).
/// </summary>
public sealed record RuntimeDeploymentDebriefing
{
    public static RuntimeDeploymentDebriefing Default { get; } = new();

    /// <summary>AlienDeployment::getObjectiveCompleteInfo and getObjectiveFailedInfo: the objective line, shown only with a text, and the mission text.</summary>
    public RuntimeObjectiveLine ObjectiveComplete { get; init; } = RuntimeObjectiveLine.None;

    public RuntimeObjectiveLine ObjectiveFailed { get; init; } = RuntimeObjectiveLine.None;

    /// <summary>AlienDeployment::getAbortPenalty.</summary>
    public int AbortPenalty { get; init; }

    /// <summary>AlienDeployment::getUnlockedResearchOnSuccess and getUnlockedResearchOnFailure.</summary>
    public RuntimeRuleReference<ResearchRuleFamily> UnlockedResearch { get; init; } = new("", null);

    public RuntimeRuleReference<ResearchRuleFamily> UnlockedResearchOnFailure { get; init; } = new("", null);

    /// <summary>AlienDeployment::getMissionBountyItem and getMissionBountyItemCount.</summary>
    public RuntimeRuleReference<ItemRuleFamily> MissionBountyItem { get; init; } = new("", null);

    public int MissionBountyItemCount { get; init; } = 1;

    /// <summary>AlienDeployment::chooseSuccessEvent and chooseFailureEvent: the weights in the order of the events' names, zero weights left out.</summary>
    public IReadOnlyList<RuntimeScriptWeight<EventRuleFamily>> SuccessEvents { get; init; } = [];

    public IReadOnlyList<RuntimeScriptWeight<EventRuleFamily>> FailureEvents { get; init; } = [];

    /// <summary>AlienDeployment::getCounterSuccess and getDecreaseCounterSuccess.</summary>
    public string CounterSuccess { get; init; } = "";

    public string DecreaseCounterSuccess { get; init; } = "";

    /// <summary>AlienDeployment::getWinCutscene, getLoseCutscene and getAbortCutscene ("" for none).</summary>
    public string WinCutscene { get; init; } = "";

    public string LoseCutscene { get; init; } = "";

    public string AbortCutscene { get; init; } = "";

    /// <summary>AlienDeployment::keepCraftAfterFailedMission, allowObjectiveRecovery and getIgnoreLivingCivilians.</summary>
    public bool KeepCraftAfterFailedMission { get; init; }

    public bool AllowObjectiveRecovery { get; init; }

    public bool IgnoreLivingCivilians { get; init; }

    /// <summary>AlienDeployment::getNextStage: the deployment of the next stage, or none.</summary>
    public RuntimeRuleReference<AlienDeploymentRuleFamily> NextStage { get; init; } = new("", null);
}

/// <summary>An objective line of the debriefing: its text and score (<c>objectiveComplete</c> or <c>objectiveFailed</c>) and the mission's own text.</summary>
public sealed record RuntimeObjectiveLine(string Text, int Score, string MissionText)
{
    public static RuntimeObjectiveLine None { get; } = new("", 0, "");

    /// <summary>The return value of getObjectiveCompleteInfo: whether there is anything to process.</summary>
    public bool Present => Text.Length != 0;
}

/// <summary>
/// What the debriefing reads of an item rule (<c>Mod/RuleItem.cpp</c>) beyond the strategic and battle projections: the recovery points and
/// dividers, the special type of a tile's recovered item, and the weighted transformations of a recovered item.
/// </summary>
public sealed record RuntimeItemRecovery(
    int RecoveryPoints,
    int SpecialType,
    IReadOnlyDictionary<string, int> RecoveryDividers,
    IReadOnlyList<RuntimeRecoveryTransformation> RecoveryTransformations)
{
    public static RuntimeItemRecovery Default { get; } = new(0, -1, new Dictionary<string, int>(), []);
}

/// <summary>RuleItem::getRecoveryTransformations: the item a recovered item may become, and the weights of the outcomes (DebriefingState: outcome i adds i items of the target, so index 0 adds none; a one-element list adds quantity times its weight; the source item is not kept).</summary>
public sealed record RuntimeRecoveryTransformation(RuntimeRuleReference<ItemRuleFamily> Item, IReadOnlyList<int> Weights);
