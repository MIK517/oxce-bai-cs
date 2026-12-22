using Oxce.Core.Diagnostics;
using Oxce.Formats.Yaml;
using Oxce.Gameplay.Campaigns;

namespace Oxce.Savegames.Oxce;

public sealed record OxceSaveLoadOptions(
    string MasterId,
    IReadOnlySet<string> ActiveMods,
    YamlReadOptions? Yaml = null,
    IDiagnosticSink? Diagnostics = null)
{
    /// <summary>
    /// The installation's terrain files, which a save holding a battle (<c>battleGame</c>) needs to restore the battle's
    /// map; they become the loaded campaign's <see cref="CampaignState.BattleTerrainFiles"/>.
    /// </summary>
    public Gameplay.Battles.Terrain.IBattleTerrainFiles? BattleTerrainFiles { get; init; }

    /// <summary>
    /// The user's options the host applied (<see cref="global::Oxce.Core.Options.ModUserOptions.Apply"/>): they become the loaded campaign's <see cref="CampaignState.UserOptions"/> before a saved battle
    /// is restored, as the reference's battle reads the options in use and not the save's.
    /// </summary>
    public global::Oxce.Core.Options.UserOptions? UserOptions { get; init; }

    /// <summary>
    /// The host's tag table of the content, which becomes the loaded campaign's: the scripts' writes to the mod's and the skills' tags are in no save and outlive a load.
    /// Without one the campaign has its own.
    /// </summary>
    public ScriptTagTable? ScriptTags { get; init; }

    /// <summary>
    /// The campaign's mods from now on, in the list's order, as <c>SavedGame::save</c> writes the active ones. With them a save whose
    /// mods are not all active is loaded with a warning, as the reference does (the menu has asked the player); without them it is
    /// refused, and a loaded campaign keeps the save's list.
    /// </summary>
    public IReadOnlyList<string>? CampaignMods { get; init; }

    public void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(MasterId);
        ArgumentNullException.ThrowIfNull(ActiveMods);
        if (!ActiveMods.Contains(MasterId))
            throw new ArgumentException("The active mod set must contain its master.", nameof(ActiveMods));
    }
}

public sealed record OxceSaveWriteOptions(
    string Version = "OXCE .NET compatibility slice",
    string Engine = "Extended",
    string Build = "",
    YamlWriteOptions? Yaml = null)
{
    /// <summary>
    /// SavedGame globeLon/globeLat/globeZoom to write. A new save writes the reference defaults
    /// (0, 0, 0) without it; a rewritten save keeps the loaded values.
    /// </summary>
    public OxceGlobeView? GlobeView { get; init; }
}

/// <summary>SavedGame::_globeLon, _globeLat (radians) and _globeZoom: where the geoscape globe looks.</summary>
public sealed record OxceGlobeView(double Longitude, double Latitude, int Zoom);

public sealed class OxceSaveDocument
{
    internal OxceSaveDocument(YamlMappingNode header, YamlMappingNode body, IReadOnlyList<string> modLabels,
        OxceGlobeView globeView)
    {
        Header = header;
        Body = body;
        ModLabels = modLabels;
        GlobeView = globeView;
    }

    /// <summary>The loaded globe view (SavedGame::load tryRead; absent keys are 0).</summary>
    public OxceGlobeView GlobeView { get; }

    internal YamlMappingNode Header { get; }
    internal YamlMappingNode Body { get; }
    internal IReadOnlyList<string> ModLabels { get; }
}

public sealed record LoadedOxceCampaign(CampaignState Campaign, OxceSaveDocument Source);
