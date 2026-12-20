using System.Globalization;
using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary>
/// <c>OptionsConfirmState</c>: asks whether the new display stays, and brings the old one back after fifteen seconds. It has no keys, so
/// that the player sees the message.
/// </summary>
public sealed class OptionsConfirmState : ScreenState
{
    private const string Category = OptionsBaseState.Category;

    private readonly IGameApplication _application;
    private readonly OptionsOrigin _origin;
    private readonly WidgetTimer _timer;
    private int _countdown = 15;

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application.</param>
    /// <param name="origin">The section of the game the options were opened from.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    public OptionsConfirmState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth = null)
        : base(context)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        _origin = origin;
        ToggleScreen();

        Window = new Window(this, 216, 100, 52, 50, WindowPopup.Both);
        Yes = new TextButton(50, 20, 70, 120);
        No = new TextButton(50, 20, 200, 120);
        Title = new Text(206, 20, 57, 70);
        Timer = new Text(206, 20, 57, 100);
        _timer = new WidgetTimer(1000, Context.Clock);

        SetInterface(Category, battleDepth: battleDepth);

        Add(Window, "confirmVideo", Category);
        Add(Yes, "confirmVideo", Category);
        Add(No, "confirmVideo", Category);
        Add(Title, "confirmVideo", Category);
        Add(Timer, "confirmVideo", Category);

        CenterAllSurfaces();

        SetWindowBackground(Window, Category);

        Yes.SetText(Tr("STR_YES").Text);
        Yes.OnMouseClick(_ => Leave());

        No.SetText(Tr("STR_NO").Text);
        No.OnMouseClick(_ => Revert());

        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetWordWrap(true);
        Title.SetText(Tr("STR_DISPLAY_OPTIONS_CONFIRM").Text);

        Timer.SetAlign(TextHorizontalAlign.Center);
        Timer.SetWordWrap(true);
        ShowCountdown();

        if (origin == OptionsOrigin.Battlescape) ApplyBattlescapeTheme(Category);

        _timer.Start();
    }

    public Window Window { get; }

    public TextButton Yes { get; }

    public TextButton No { get; }

    public Text Title { get; }

    public Text Timer { get; }

    public override void Think()
    {
        base.Think();
        _timer.Think(Countdown);
    }

    private void Countdown()
    {
        _countdown--;
        ShowCountdown();
        if (_countdown == 0) Revert();
    }

    private void ShowCountdown() =>
        Timer.SetText(Tr("STR_DISPLAY_OPTIONS_REVERT").Arg(_countdown.ToString("00", CultureInfo.InvariantCulture)).Text);

    private void Revert()
    {
        _application.Options.RevertDisplay(_origin);
        Leave();
    }

    private void Leave()
    {
        PopState();
        OptionsBaseState.Reopen(Context, _application, _origin);
    }
}
