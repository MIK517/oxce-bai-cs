using Oxce.Core.Graphics;
using Oxce.Core.Random;
using Oxce.Core.Text;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// What the windows after the debriefing need beyond the battle's queries (Phase 7 branch 7 S10b): the pending containment decisions, the open event windows, a base's name, the base screens (the stores' sell
/// screen and the containment's transfer screen are Phase 6's, opened on a base) and the rules the event window reads.
/// </summary>
public sealed record BattleAfterHooks(IContainmentQuery Containment, ICampaignEventWindowQuery EventWindows, Func<int, string> BaseName, Action<int> OpenBase, Oxce.Mods.Rulesets.Runtime.RuntimeRuleCatalog? Rules, Func<int?> FirstBaseId);

/// <summary>What <see cref="BattlescapeState"/> draws with: the battle's sprites, the mods' presentation scripts, the look of the rules, and whether the mod <c>xcom2</c> is active.</summary>
public sealed record BattleScreenContent(BattleSprites Sprites, IBattlePresentationScripts Scripts, RuntimeBattleLook Look, bool Tftd);

/// <summary>
/// What the battle screens share (Phase 7 branch 3 S6): the command target, the queries for one viewer, the font, the language and
/// the stack the screens sit on. Screens lay out what the queries answer and send commands; they decide nothing.
/// </summary>
public sealed class BattleUiContext
{
    /// <param name="commands">The session's commands.</param>
    /// <param name="queries">The queries for one viewer.</param>
    /// <param name="layer">The application's screen context: the language, the options and the stack the battle's screens go on.</param>
    /// <param name="font">The font of the 640x400 screens.</param>
    /// <param name="localize">The strings of the 640x400 screens.</param>
    /// <param name="sprites"><see cref="Sprites"/>.</param>
    public BattleUiContext(ICampaignCommandTarget commands, IBattlePlayerQueries queries, ScreenContext layer,
        IndexedSpriteFont? font = null, Func<string, string>? localize = null, Func<string, int, IndexedSurface?>? sprites = null)
    {
        Commands = commands ?? throw new ArgumentNullException(nameof(commands));
        Queries = queries ?? throw new ArgumentNullException(nameof(queries));
        Screens = new BattleScreens(layer);
        Font = font ?? IndexedInterfaceFont.Create();
        Localize = localize ?? (static key => key);
        Sprites = sprites;
        Model = new BattleViewModel(commands, queries);
    }

    public ICampaignCommandTarget Commands { get; }

    /// <summary>The player's battle queries; the session fixes the viewer, so no screen chooses one.</summary>
    public IBattlePlayerQueries Queries { get; }

    /// <summary>Whose view the queries answer for.</summary>
    public BattleViewer Viewer => Model.Viewer;
    /// <summary>The application's stack, on which the battle's screens are.</summary>
    public BattleScreens Screens { get; }

    /// <summary>The application's context, which the presentation layer's screens (ADR 0049) and the 640x400 ones are shown with.</summary>
    public ScreenContext Layer => Screens.Layer;

    public IndexedSpriteFont Font { get; }
    /// <summary>The strings, which the options screens change over a running battle (<see cref="Geoscape.GeoscapeClient.UseOptions"/>).</summary>
    public Func<string, string> Localize { get; internal set; }

    /// <summary>
    /// The suffix of the plural form for a count (<c>LanguagePlurality::getSuffix</c>): the rules of the <see cref="Layer"/>'s
    /// language, the one the host loaded; English's before one is.
    /// </summary>
    private string PluralSuffix(int count) => LanguagePlurality.GetSuffix(Layer.Language?.Id ?? RuntimeLanguage.DefaultLanguage, unchecked((uint)count));

    /// <summary>The layer's strings with the language's line breaks, which its windows show; null without a language.</summary>
    public Func<string, string>? LayerText => Layer.Language is { } language ? key => language.GetString(key).Text : null;

    /// <summary>A faction's name, by the keys the reference's rules name the factions with.</summary>
    internal string FactionName(BattleFaction faction) => Localize(faction switch
    {
        BattleFaction.Player => "STR_FRIENDLY",
        BattleFaction.Hostile => "STR_HOSTILE",
        _ => "STR_NEUTRAL",
    });

    /// <summary>
    /// A string with a count (<c>tr(id, n)</c>, <c>Language::getString</c>): <c>id_zero</c> for 0, else the form <see cref="PluralSuffix"/> names, else <c>id_other</c>, else the id; <c>{N}</c> (or <c>{0}</c>) is the count.
    /// </summary>
    public string Count(string id, int count)
    {
        // Language::getString: the zero form for 0, then the form of the language's plurality rules, then the default form; a string with none of them is its id.
        var text = id;
        foreach (var form in new[] { count == 0 ? id + "_zero" : null, id + PluralSuffix(count), id + "_other" })
        {
            if (form is null) continue;
            var found = Localize(form);
            if (found == form) continue;
            text = found;
            break;
        }
        var number = count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return text.Replace("{N}", number, StringComparison.Ordinal).Replace("{0}", number, StringComparison.Ordinal);
    }

    /// <summary>The sprite of a terrain object (data set and index), or null when the client has none; a missing one is a diagnostic.</summary>
    public Func<string, int, IndexedSurface?>? Sprites { get; }

    /// <summary>
    /// Called by the pre-battle inventory screen when closing it started the first turn (<c>NextTurnState::close</c> sets the
    /// autosave on turn 1); the host that owns the save hooks it.
    /// </summary>
    public Action? FirstTurnStarted { get; set; }

    /// <summary>
    /// Called by the battlescape when a command's events ask for the turn's autosave (<c>CampaignSaveRequested</c>: <c>autosaveFrequency</c> turns at X-COM's start, which the end
    /// turn command reports); the host that owns the save hooks it, as it does <see cref="FirstTurnStarted"/>.
    /// </summary>
    public Action? AutosaveRequested { get; set; }

    /// <summary>
    /// Called when finishing the battle asks for a save of a kind: the ironman save of a battle that ends the campaign, over the battle
    /// (<c>true</c>), or the save after the debriefing, over the geoscape. The host that owns the save hooks it.
    /// </summary>
    public Action<CampaignSaveKind, bool>? SaveRequested { get; set; }

    /// <summary>The keys of the pause menu, the saves and the quick load, which the host's menus answer; null for a host without menus.</summary>
    public Action<CampaignMenu, BattleMenuState>? Menu { get; set; }

    /// <summary>Called when the rules have finished a battle and the debriefing or the ending follows (<c>SavedGame::setBattleGame(0)</c>), so that what was loaded for it can go.</summary>
    public Action? Ended { get; set; }

    /// <summary>What the windows after the debriefing read and open (<see cref="BattleAfterScreen"/>); null for a host that has none, which then closes the debriefing as before.</summary>
    public BattleAfterHooks? After { get; set; }

    /// <summary>Called for each sound of what the battlescape shows, when it is heard; the audio branch (Phase 8 branch 5) plays them.</summary>
    public Action<BattleSoundCue>? PlaySound { get; set; }

    /// <summary>The events other players' commands caused (the session's client of this one), replayed when the battlescape is idle; null for a host that attached none.</summary>
    public BattleSessionFeed? Feed { get; set; }

    /// <summary>The client's own selection and camera; every screen of this client shares it.</summary>
    public BattleViewModel Model { get; }

    /// <summary>Missing sprites and other things a screen drew a placeholder for, each once.</summary>
    public SortedSet<string> Diagnostics { get; } = [];

    /// <summary>The screen for the battle's phase: the briefing, the pre-battle inventory or the battlescape (a loaded battle opens it directly).</summary>
    public ScreenState? CreateScreen(string targetName = "", string craftOrBaseName = "")
    {
        var overview = Queries.QueryBattle();
        if (overview is null) return null;
        return overview.Phase switch
        {
            BattlePhase.Briefing => CreateBriefing(targetName, craftOrBaseName),
            BattlePhase.Inventory => Screens.State(new BattleInventoryScreen(this, preBattle: true)),
            _ => CreateBattlescape(),
        };
    }

    /// <summary>What the battle's screen draws with; null leaves the battle to the 640x400 <see cref="BattlescapeClient"/>, whose tests go with it in Phase 8 branch 3 S23.</summary>
    public BattleScreenContent? Content { get; init; }

    /// <summary>The battlescape of a battle whose first turn has started, at the base resolution it is laid out in.</summary>
    internal ScreenState CreateBattlescape()
    {
        if (Content is null) return Screens.State(new BattlescapeClient(this));
        Screens.UseBattlescapeBase();
        return new BattlescapeState(this);
    }

    /// <summary>
    /// <c>NextTurnState</c> over the battlescape, at the map's message y, with <c>skipNextTurnScreen</c>; its close is the battlescape's to notice. A wave's "tell me more" opens its
    /// <see cref="BriefingState"/>, information only and custom.
    /// </summary>
    internal void ShowNextTurn(BattleTurnNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        ChangeHiddenMovementBackground(notice);
        var battle = Model.Overview;
        Screens.Push(new NextTurnState(Layer, notice, static () => { }, battle?.TurnLimit ?? 0, MessageY(Layer), HiddenMovementBackground,
            battle?.MapBackgroundColor ?? BattleOverview.DefaultMapBackgroundColor, VersionDisplay, SkipNextTurnScreen,
            () => Screens.Push(new BriefingState(Layer, notice.ReinforcementBriefing!, infoOnly: true, customBriefing: true)), battle?.Depth ?? 0));
    }

    /// <summary>The option <c>skipNextTurnScreen</c>, which the host sets from the user options.</summary>
    public bool SkipNextTurnScreen { get; set; }

    /// <summary>The option <c>noAlienPanicMessages</c>: the panic of a unit the player does not see has no infobox.</summary>
    public bool HideUnseenPanics { get; set; }

    /// <summary>The active master's version (<c>ModInfo::getVersionDisplay</c>), in the next turn screen's title.</summary>
    public string VersionDisplay { get; set; } = "";

    /// <summary>The option <c>oxceHiddenMovementBackgroundChangeFrequency</c>: the hidden movement background changes at X-COM's turns that are multiples of it; 0 or less keeps the battle's first.</summary>
    public int HiddenMovementBackgroundChangeFrequency { get; set; } = 1;

    /// <summary>The client's own draws, of the backgrounds (<c>RNG::seedless</c>: no host stream and no save, ADR 0050).</summary>
    public IRandomSource Seedless { get; set; } = new SplitMix64RandomSource((ulong)System.Diagnostics.Stopwatch.GetTimestamp());

    private string? _hiddenMovementBackground;

    /// <summary><c>SavedBattleGame::getHiddenMovementBackground</c>: drawn when the battle is first shown, and by <see cref="ChangeHiddenMovementBackground"/>.</summary>
    public string HiddenMovementBackground => _hiddenMovementBackground ??= RandomHiddenMovementBackground();

    /// <summary><c>NextTurnState</c>'s change of the background at the start of X-COM's turn.</summary>
    internal void ChangeHiddenMovementBackground(BattleTurnNotice notice)
    {
        if (notice.Side == BattleFaction.Player && HiddenMovementBackgroundChangeFrequency > 0 && notice.Turn % HiddenMovementBackgroundChangeFrequency == 0)
            _hiddenMovementBackground = RandomHiddenMovementBackground();
    }

    /// <summary><c>SavedBattleGame::setRandomHiddenMovementBackground</c>.</summary>
    private string RandomHiddenMovementBackground() =>
        Layer.Content.HiddenMovementBackgrounds is { Count: > 0 } backgrounds ? backgrounds[Seedless.NextExclusive(backgrounds.Count)] : "TAC00.SCR";

    /// <summary>
    /// The first turn's screen (<c>BriefingState::btnOkClick</c> pushes <c>NextTurnState</c> under the inventory): built from
    /// <see cref="ConfirmBriefing"/>'s events and shown by the battlescape the inventory opens; null once shown or without a briefing.
    /// </summary>
    public BattleTurnNotice? FirstTurnNotice { get; set; }

    /// <summary>
    /// Map::getMessageY for the layer's base height: the hidden movement message, at most 200 high, centred in the map above
    /// the icons, whose height is the battlescape interface's <c>icons</c> element's (<c>Map::_iconHeight</c>).
    /// </summary>
    public static int MessageY(ScreenContext layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        var icons = layer.Content.GetInterface("battlescape").GetElement("icons").Height
            ?? throw new InvalidOperationException("The battlescape interface's icons element has no height (Map::_iconHeight).");
        return MessageY(layer.BaseHeight, icons);
    }

    /// <summary>Map::getMessageY for a base height and the icons' height.</summary>
    public static int MessageY(int baseHeight, int iconHeight)
    {
        var visible = baseHeight - iconHeight;
        return (visible - Math.Min(visible, 200)) / 2;
    }

    /// <summary>
    /// <c>BriefingState</c> on the layer: <see cref="BeginBriefing"/> with the client's lines, then the rules' briefing; OK
    /// sends <see cref="ConfirmBriefing"/> (<see cref="Confirmed"/>).
    /// </summary>
    internal ScreenState? CreateBriefing(string targetName = "", string craftOrBaseName = "")
    {
        // The names are the client's composed lines; a second open of the briefing is refused by the rules and ignored.
        Commands.Execute(new BeginBriefing(targetName, craftOrBaseName));
        if (Queries.QueryBriefing() is not { } briefing)
        {
            // Another player confirmed the next stage's briefing before this client heard of the stage: the battle's current phase opens instead.
            if (Queries.QueryBattle()?.Phase == BattlePhase.Briefing) throw new InvalidOperationException("The battle in its briefing phase answers no briefing.");
            return CreateScreen();
        }
        return NewBriefing(briefing);
    }

    private BriefingState NewBriefing(BattleBriefing briefing) => new(Layer, briefing, confirmed: () => Confirmed(briefing));

    /// <summary>
    /// <c>BriefingState::btnOkClick</c> after the pop: <see cref="ConfirmBriefing"/>, then the pre-battle inventory, or the
    /// aliens' crash window when no live alien is left after the spawns. A refusal of the rules (the reference has none)
    /// brings the briefing back with the code in an <see cref="InfoboxState"/>.
    /// </summary>
    private void Confirmed(BattleBriefing briefing)
    {
        var result = Commands.Execute(new ConfirmBriefing());
        if (result.Events.OfType<CampaignActionBlocked>().FirstOrDefault() is { } blocked)
        {
            Screens.Push(NewBriefing(briefing));
            Screens.Push(new InfoboxState(Layer, blocked.Code, Queries.QueryBattle()?.Depth ?? 0));
            return;
        }
        if (result.Events.OfType<BattleOutcomePending>().Any())
        {
            Screens.UseGeoscapeBase();
            Screens.Push(new BattleCrashScreen(this));
            return;
        }
        FirstTurnNotice = BattleTurnNotice.From(Queries.QueryBattle()?.Turn ?? 0, BattleFaction.Player, result.Events);
        var inventory = new BattleInventoryScreen(this, preBattle: true);
        Screens.Push(inventory);
        // InventoryState::init: when no unit has an inventory (a mission with just vehicles) the inventory closes at once.
        if (inventory.Inventory is null) inventory.CloseWhenNoUnitHasInventory();
    }

    /// <summary>
    /// Pushes the screen of the battle's phase on the stack; false while there is no battle. Past the briefing, which has the geoscape's
    /// base resolution, the battle is a loaded one: <c>LoadGameState</c> gives it the battlescape's.
    /// </summary>
    public bool Open(string targetName = "", string craftOrBaseName = "")
    {
        if (CreateScreen(targetName, craftOrBaseName) is not { } screen) return false;
        if (screen is not BriefingState) Screens.UseBattlescapeBase();
        if (screen is LegacyLoopState { Client: BattleInventoryScreen }) Screens.OpenInfoScreen();
        Screens.Push(screen);
        return true;
    }

    internal static IndexedPalette CreatePalette()
    {
        var colors = new Rgba32[256];
        Rgba32[] fixedColors =
        [
            new(0, 0, 0), new(10, 18, 32), new(28, 52, 76), new(70, 90, 60), new(150, 120, 80), new(120, 100, 160), new(110, 110, 110),
            new(150, 150, 170), new(240, 120, 30), new(230, 220, 90), new(60, 200, 90), new(220, 60, 60), new(190, 190, 60), new(255, 255, 255),
            new(0, 220, 220), new(60, 60, 80),
        ];
        for (var index = 0; index < fixedColors.Length; index++) colors[index] = fixedColors[index];
        for (var shade = 0; shade < 16; shade++)
        {
            var brightness = (16 - shade) / 16.0;
            colors[16 + shade] = new((byte)(225 * brightness), (byte)(237 * brightness), (byte)(245 * brightness));
            colors[32 + shade] = new((byte)(125 * brightness), (byte)(215 * brightness), (byte)(165 * brightness));
            colors[48 + shade] = new((byte)(255 * brightness), (byte)(170 * brightness), (byte)(120 * brightness));
            // The terrain shaded by the tile's light (Tile::getShade: 0 full light to 15 dark): floor, west and north walls, objects.
            colors[Color.FloorShade + shade] = new((byte)(70 * brightness), (byte)(90 * brightness), (byte)(60 * brightness));
            colors[Color.WallShade + shade] = new((byte)(150 * brightness), (byte)(120 * brightness), (byte)(80 * brightness));
            colors[Color.ObjectShade + shade] = new((byte)(120 * brightness), (byte)(100 * brightness), (byte)(160 * brightness));
        }
        return new(colors);
    }

    /// <summary>Palette indices of the placeholder drawing.</summary>
    public static class Color
    {
        public const byte Background = 1, Panel = 2, Floor = 3, WestWall = 4, NorthWall = 5, ObjectPart = 6, Smoke = 7, Fire = 8, Item = 9,
            Xcom = 10, Hostile = 11, Neutral = 12, Selected = 13, Camera = 14, Frame = 15;

        /// <summary>First index of the 16 shades of the floor, the walls and the objects; shade 0 is full light.</summary>
        public const byte FloorShade = 64, WallShade = 80, ObjectShade = 96;

        /// <summary>The path preview's marker colours (green, yellow, red) and the reachable tiles'.</summary>
        public const byte PathAffordable = Xcom, PathReserved = Neutral, PathUnaffordable = Hostile, ReachableTile = Camera;

        public const int White = 1, Green = 2, Orange = 3;
    }
}
