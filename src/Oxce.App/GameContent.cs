using System.Globalization;
using Microsoft.Extensions.Logging;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Bootstrap;
using Oxce.Mods.Files;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;

/// <summary>The loaded game without a campaign: what stays while campaigns are opened and closed, until a restart loads other mods.</summary>
/// <param name="Content">The rules and the presentation.</param>
/// <param name="Assets">The 640x400 screens' font and strings.</param>
/// <param name="Options">The user options with the mods' values and the loaded language.</param>
/// <param name="MasterId">The active master.</param>
/// <param name="ActiveMods">Every active mod, as a save records them.</param>
internal sealed record GameContent(RuntimeContent Content, CampaignUiAssets Assets, UserOptions Options, string MasterId, IReadOnlyList<string> ActiveMods)
{
    private GeoscapeAssets? _geoscape;

    /// <summary>The active master's version, which the battle's next turn screen shows.</summary>
    public string VersionDisplay { get; init; } = "";

    public VirtualBattleTerrainFiles? BattleFiles { get; init; }

    /// <summary>The scripts' tag table, given to every campaign opened over this content, so that a script's write to a rule's tag outlives the campaign (ADR 0055).</summary>
    public ScriptTagTable ScriptTags { get; init; } = new(Content);

    /// <summary>The scripts that choose the battle's sprites, colours, steps' sounds and vapour (ADR 0055); null for a content made without its log.</summary>
    public IBattlePresentationScripts? BattleScripts { get; init; }

    /// <summary>The layered files, for what is read of them after the load.</summary>
    public VirtualFileCatalog? Files { get; init; }

    /// <summary>One for the process, so a missing string is logged once whichever screen asks for it.</summary>
    public required LanguageWarnings LanguageWarnings { get; init; }

    /// <summary>The window's icon, a PNG file; empty when the data folder has none.</summary>
    public ReadOnlyMemory<byte> Icon { get; init; }

    /// <summary>What the globe draws with, read when the first campaign opens.</summary>
    public GeoscapeAssets Geoscape
    {
        get => _geoscape ??= GeoscapeAssets.Load(Content.Presentation, Content.RuntimeRules.Campaign.Globe);
        init => _geoscape = value;
    }

    /// <summary>
    /// The battle sprite service (ADR 0050): what the battlescape draws with, read as it is asked for. It keeps the option
    /// <c>battleHairBleach</c> as it was when the game loaded, as the reference changes the sprites while loading.
    /// </summary>
    public BattleSprites BattleSprites { get; init; } = new(Content.Presentation, Content.BattleLook, Options.GetBool("battleHairBleach"));

    /// <summary>
    /// The application over this content, with the language that is loaded already; another one is read when the options change.
    /// Its diagnostics, the keys this port cannot bind among them, go to the log.
    /// </summary>
    public ScreenApp CreateApp(Func<uint> ticks, IDiagnosticSink log)
    {
        ArgumentNullException.ThrowIfNull(log);
        return new ScreenApp(Content.Presentation, Options, ticks, options => LoadLanguage(options, log), log);
    }

    /// <summary>Game::loadLanguages for the application: the language that is loaded already, unless the options ask for another.</summary>
    public RuntimeLanguage LoadLanguage(UserOptions options, IDiagnosticSink log)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.GetString("language") == Options.GetString("language") && options.GetInt("wordwrap") == Options.GetInt("wordwrap")
            ? Assets.Language
            : Content.Presentation.LoadLanguage(options, CultureInfo.CurrentCulture.Name, log, LanguageWarnings);
    }

    /// <summary>
    /// The game of a successful load: the mods' values in the options, each change saved to the store (Mod::loadAll's pass over the
    /// user's options, ADR 0046), then the language, the 640x400 screens' assets and the icon.
    /// </summary>
    /// <param name="loaded">The loader's result.</param>
    /// <param name="request">What was loaded.</param>
    /// <param name="store">The user's options.</param>
    /// <param name="diagnostics">Told what is wrong with the language's files.</param>
    /// <param name="log">The game's log, which a missing string is reported to.</param>
    /// <param name="warnings">The process's missing strings, kept over a restart; a new set when null.</param>
    public static GameContent Create(InstallationContentLoadResult loaded, InstallationLoadRequest request, IUserOptionsStore store, IDiagnosticSink diagnostics, GameLog log,
        LanguageWarnings? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(log);
        var (content, files) = (loaded.Content!, loaded.VirtualFiles!);
        var campaign = content.RuntimeRules.Campaign;
        content.Presentation.ImageWarning = message => log.Write(LogLevel.Warning, message);
        warnings ??= CampaignComposition.CreateLanguageWarnings(log.Diagnostics);
        var (assets, options) = CampaignComposition.LoadAssets(files, content.Presentation,
            ModUserOptions.Apply(store, campaign.RecommendedUserOptions, campaign.FixedUserOptions), CultureInfo.CurrentCulture.Name, diagnostics, warnings);
        var tags = new ScriptTagTable(content);
        return new GameContent(content, assets, options, request.MasterId, request.ActiveMods)
        {
            ScriptTags = tags,
            BattleScripts = new BattlePresentationScripts(tags, message => log.Write(LogLevel.Warning, message)),
            VersionDisplay = loaded.MasterVersionDisplay,
            BattleFiles = new VirtualBattleTerrainFiles(files),
            Files = files,
            LanguageWarnings = warnings,
            Icon = ReadIcon(files),
        };
    }

    /// <summary>
    /// CrossPlatform::setWindowIcon's <c>openxcom.png</c> from the layered files, so from the data folder's <c>common</c> or a
    /// mod. The reference uses it outside Windows, where its executable has an icon of its own; this port's has none (ADR 0054).
    /// </summary>
    public static ReadOnlyMemory<byte> ReadIcon(VirtualFileCatalog files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (!files.TryGet("openxcom.png", out var file)) return default;
        using var input = file!.OpenRead();
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>
    /// <c>Options::save</c> at the end of Game::run: the options with the changes made from inside the game (the window's size,
    /// fullscreen, the mouse capture, the language). A file that cannot be written is logged, as there.
    /// </summary>
    public static void SaveOptions(UserOptions options, IUserOptionsStore store, GameLog log)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(log);
        try
        {
            store.Save(options);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            log.Write(LogLevel.Warning, $"Failed to save the options: {error.Message}");
        }
    }
}
