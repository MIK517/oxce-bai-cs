using System.Globalization;
using Microsoft.Extensions.Logging;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles.Terrain;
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
    /// The application over this content, with the language that is loaded already; another one is read when the options change.
    /// Its diagnostics, the keys this port cannot bind among them, go to the log.
    /// </summary>
    public ScreenApp CreateApp(Func<uint> ticks, IDiagnosticSink log)
    {
        ArgumentNullException.ThrowIfNull(log);
        return new ScreenApp(Content.Presentation, Options, ticks, Language, log);

        RuntimeLanguage Language(UserOptions options) =>
            options.GetString("language") == Options.GetString("language") && options.GetInt("wordwrap") == Options.GetInt("wordwrap")
                ? Assets.Language
                : Content.Presentation.LoadLanguage(options, CultureInfo.CurrentCulture.Name, log, LanguageWarnings);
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
    public static void SaveOptions(ScreenApp app, IUserOptionsStore store, GameLog log)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(log);
        try
        {
            store.Save(app.Options);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            log.Write(LogLevel.Warning, $"Failed to save the options: {error.Message}");
        }
    }
}
