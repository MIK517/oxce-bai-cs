using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary>What a key of the geoscape or the battlescape asks the application's menus for.</summary>
public enum CampaignMenu
{
    /// <summary><c>PauseState</c>.</summary>
    Pause,

    /// <summary><c>keyQuickSave</c>.</summary>
    QuickSave,

    /// <summary><c>keyInstaSave</c>.</summary>
    InstantSave,

    /// <summary><c>keyQuickLoad</c>.</summary>
    QuickLoad,
}

/// <summary>What the menus need of the battle they are opened over.</summary>
/// <param name="Depth"><c>SavedBattleGame::getDepth</c>, whose palette the menus take.</param>
/// <param name="PlayerTurn">Whether X-COM's side is on turn.</param>
/// <param name="Busy">Whether something still runs (the AI's turn), so that nothing can be saved.</param>
public sealed record BattleMenuState(int Depth, bool PlayerTurn, bool Busy);

/// <summary>
/// <c>PauseState</c>: load, save, abandon and options over the game. Its options buttons open a message with their refusal until
/// those pages are ported.
/// </summary>
public sealed class PauseState : ScreenState
{
    public const string OptionsCode = "menu.pause-options-unsupported (Phase 8 branch 2 S11, OptionsGeoscapeState and OptionsBattlescapeState)";

    private const string Category = "pauseMenu";

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application.</param>
    /// <param name="battle">The battle it is opened over; null on the geoscape.</param>
    public PauseState(ScreenContext context, IGameApplication application, BattleMenuState? battle = null)
        : base(context)
    {
        ArgumentNullException.ThrowIfNull(application);
        ToggleScreen();

        var origin = battle is null ? OptionsOrigin.Geoscape : OptionsOrigin.Battlescape;
        var depth = battle?.Depth;
        var x = battle is null ? 20 : 52;
        Window = new Window(this, 216, 160, x, 20, WindowPopup.Both);
        Load = new TextButton(180, 18, x + 18, 52);
        Save = new TextButton(180, 18, x + 18, 74);
        Abandon = new TextButton(180, 18, x + 18, 96);
        Options = new TextButton(180, 18, x + 18, 122);
        Cancel = new TextButton(180, 18, x + 18, 150);
        Title = new Text(206, 17, x + 5, 32);
        Version = new Text(216, 9, x, 11);

        SetInterface(Category, battleDepth: depth);

        Add(Window, "window", Category);
        Add(Load, "button", Category);
        Add(Save, "button", Category);
        Add(Abandon, "button", Category);
        Add(Options, "button", Category);
        Add(Cancel, "button", Category);
        Add(Title, "text", Category);
        Add(Version, "text", Category);

        CenterAllSurfaces();

        SetWindowBackground(Window, Category);

        Load.SetText(Tr("STR_LOAD_GAME").Text);
        Load.OnMouseClick(_ => Context.Screens!.Push(new ListLoadState(Context, application, origin, depth)));

        Save.SetText(Tr("STR_SAVE_GAME").Text);
        Save.OnMouseClick(_ => Context.Screens!.Push(new ListSaveState(Context, application, origin, depth)));

        Abandon.SetText(Tr("STR_ABANDON_GAME").Text);
        Abandon.OnMouseClick(_ => Context.Screens!.Push(new AbandonGameState(Context, application, origin, depth)));

        Options.SetText(Tr("STR_GAME_OPTIONS").Text);
        Options.OnMouseClick(_ => Context.Screens!.Push(ErrorMessageState.ForUnsupported(this, OptionsCode, origin)));

        Cancel.SetText(Tr("STR_CANCEL_UC").Text);
        Cancel.OnMouseClick(_ => PopState());
        Cancel.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);
        Cancel.OnKeyboardPress(_ => PopState(), Context.Keys[battle is null ? "keyGeoOptions" : "keyBattleOptions"]);

        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetBig();
        Title.SetText(Tr("STR_OPTIONS_UC").Text);

        Version.SetText(application.Program);
        Version.SetAlign(TextHorizontalAlign.Center);

        if (battle is not null) ApplyBattlescapeTheme(Category);

        if (application.Ironman)
        {
            Load.SetVisible(false);
            Save.SetVisible(false);
            Abandon.SetText(Tr("STR_SAVE_AND_ABANDON_GAME").Text);
        }

        if (battle is null) return;
        if (battle.Busy) Options.SetVisible(false);
        // The reference's debug mode, which could save in the aliens' turn, is not ported.
        if (battle.PlayerTurn && !battle.Busy) return;
        Save.SetVisible(false);
        if (application.Ironman) Abandon.SetVisible(false);
    }

    public Window Window { get; }

    public TextButton Load { get; }

    public TextButton Save { get; }

    public TextButton Abandon { get; }

    public TextButton Options { get; }

    public TextButton Cancel { get; }

    public Text Title { get; }

    public Text Version { get; }
}
