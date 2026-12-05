namespace Oxce.Gameplay.Campaigns;

public sealed partial class CampaignState
{
    internal int ScriptValue(string name) => _scriptValues?.Get(name) ?? 0;

    /// <summary><c>SavedGame::isResearched(rule, false)</c>: the topic is finished, whatever the debug mode.</summary>
    internal bool IsResearchFinished(string id) => _completedResearch.Contains(id);
}
