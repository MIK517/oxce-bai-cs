using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary><c>OptionsOrigin</c>: the part of the game a menu screen was opened from.</summary>
public enum OptionsOrigin
{
    Menu,
    Geoscape,
    Battlescape,
}

/// <summary>
/// <c>AbandonGameState</c>: asks before the campaign is left for the main menu. The battle's ambient sound, which Yes stops, is
/// the audio branch's; an ironman campaign, which Yes saves, opens a message with its refusal until then.
/// </summary>
public sealed class AbandonGameState : ScreenState
{
    public const string IronmanCode = "menu.ironman-end-unsupported (Phase 8 branch 2 S8, SaveGameState)";

    private const string Category = "geoscape";

    private readonly IGameApplication _application;

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application.</param>
    /// <param name="origin">The section of the game that opened it.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    public AbandonGameState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth = null)
        : base(context)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        ToggleScreen();

        var x = origin == OptionsOrigin.Geoscape ? 20 : 52;
        Window = new Window(this, 216, 160, x, 20, WindowPopup.Both);
        Yes = new TextButton(50, 20, x + 18, 140);
        No = new TextButton(50, 20, x + 148, 140);
        Title = new Text(206, 17, x + 5, 70);

        SetInterface(Category, battleDepth: battleDepth);

        Add(Window, "genericWindow", Category);
        Add(Yes, "genericButton2", Category);
        Add(No, "genericButton2", Category);
        Add(Title, "genericText", Category);

        CenterAllSurfaces();

        SetWindowBackground(Window, Category);

        Yes.SetText(Tr("STR_YES").Text);
        Yes.OnMouseClick(_ => Abandon());
        Yes.OnKeyboardPress(_ => Abandon(), Context.Keys["keyOk"]);

        No.SetText(Tr("STR_NO").Text);
        No.OnMouseClick(_ => PopState());
        No.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);

        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetBig();
        Title.SetText(Tr("STR_ABANDON_GAME_QUESTION").Text);

        if (origin == OptionsOrigin.Battlescape) ApplyBattlescapeTheme(Category);
    }

    public Window Window { get; }

    public TextButton Yes { get; }

    public TextButton No { get; }

    public Text Title { get; }

    private void Abandon()
    {
        if (_application.Ironman)
        {
            Context.Screens!.Push(ErrorMessageState.ForUnsupported(this, IronmanCode));
            return;
        }
        var display = Context.Display ?? throw new InvalidOperationException("Leaving a campaign needs the application's display.");
        display.UpdateGeoscapeScale(change: true);
        display.ResetDisplay();
        Context.Screens!.SetState(new MainMenuState(Context, _application));
        _application.CloseCampaign();
    }
}
