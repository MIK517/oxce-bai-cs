using Oxce.Scripting.Globals;

namespace Oxce.Gameplay.Campaigns;

public sealed partial class CampaignState
{
    internal int ScriptValue(string name) => _scriptValues?.Get(name) ?? 0;

    /// <summary><c>GeoscapeGame.setTag</c>: the game's own tag, created by its first write when the campaign kept no values.</summary>
    internal void SetScriptValue(ScriptTagCatalog catalog, ushort ownerType, string qualified, int value) =>
        (_scriptValues ??= new ScriptValueState(catalog, catalog.Types.First(type => type.Id.Value == ownerType).Id)).Set(qualified, value);

    /// <summary><c>SavedGame::isResearched(rule, false)</c>: the topic is finished, whatever the debug mode.</summary>
    internal bool IsResearchFinished(string id) => _completedResearch.Contains(id);
}
