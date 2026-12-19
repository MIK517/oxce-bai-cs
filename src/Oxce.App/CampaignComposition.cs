using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Mods.Files;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;

/// <summary>The local player's side of a hosted campaign: the host session, the player's handle and what the clients read and command through it.</summary>
internal sealed record LocalCampaignSession(CampaignSession Host, SessionHandle Handle, CampaignUiSession Ui);

/// <summary>What the game and its unattended smoke run compose alike, so the smoke run proves the game's own wiring.</summary>
internal static class CampaignComposition
{
    /// <summary>
    /// Attaches the local player to <paramref name="host"/> over the campaign: every command and every query of the clients
    /// goes through the handle (ADR 0053), whose allow-list a query has to be on.
    /// </summary>
    public static LocalCampaignSession AttachLocal(CampaignSession host, CampaignState campaign)
    {
        ArgumentNullException.ThrowIfNull(host);
        var local = host.Attach(PlayerId.Local);
        // The battle screens replay the turns other players end from the player's event stream on the port (ADR 0053).
        var feed = new BattleSessionFeed(local);
        // Every battle unit is the local player's to command until a second player attaches.
        host.UseCampaign(campaign);
        return new(host, local, CampaignUiSession.ForCampaign(local, local, local) with { BattleFeed = feed });
    }

    /// <summary>
    /// The UI's assets with the language of the options (Game::loadLanguages), and the options with the loaded language's id
    /// written back to <c>language</c>.
    /// </summary>
    public static (CampaignUiAssets Assets, UserOptions Options) LoadAssets(VirtualFileCatalog files, RuntimePresentationContent presentation,
        UserOptions options, string systemLocale, IDiagnosticSink? diagnostics = null, LanguageWarnings? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        var assets = CampaignUiAssets.Load(files, presentation, options, systemLocale, diagnostics, warnings);
        return (assets, options.With("language", assets.Language.Id));
    }

    /// <summary>The language's warnings for the log; the port's own keys have their English in <see cref="PortStrings"/> and are no fault of a language.</summary>
    public static LanguageWarnings CreateLanguageWarnings(IDiagnosticSink log) => new(log, PortStrings.English.ContainsKey);

    /// <summary>The geoscape client's setup from the loaded content, its UI assets and the user options; persistence is the caller's.</summary>
    /// <param name="warn">Told once of each key option whose key this port cannot bind (ADR 0051).</param>
    public static GeoscapeClientSetup CreateSetup(CampaignUiSession session, RuntimeContent content, GeoscapeAssets geoscape,
        CampaignUiAssets assets, UserOptions options, string versionDisplay, Action<string> warn)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(warn);
        // ADR 0049's transition: the battle's briefing, next turn and message windows are the layer's, over its 640x400 screens.
        var layer = LayerScreenClient.CreateContext(content.Presentation, assets.Language, options);
        foreach (var untranslated in layer.Keys.Untranslated) warn(KeyBindings.Warning(untranslated));
        return new(session, content.RuntimeRules, geoscape, assets.Font, assets.Localize)
        {
            Layer = layer,
            SkipNextTurnScreen = options.GetBool("skipNextTurnScreen"),
            HideUnseenPanics = options.GetBool("noAlienPanicMessages"),
            HiddenMovementBackgroundChangeFrequency = options.GetInt("oxceHiddenMovementBackgroundChangeFrequency"),
            VersionDisplay = versionDisplay,
            CurrencySymbol = content.Presentation.Constants.CurrencySymbol,
        };
    }
}
