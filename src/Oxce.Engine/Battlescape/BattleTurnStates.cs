using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// <c>BriefingState</c>: the mission's title, target and craft lines and description on the deployment's background
/// and palette, at the geoscape's base resolution. The rules' <see cref="BattleBriefing"/> holds what the reference
/// reads from the deployment (the custom deployment of a base defense and a UFO's deployment included), the target and
/// craft lines the briefing set and whether the rules have operation names. OK (the button, <c>keyOk</c> or
/// <c>keyCancel</c>) closes it at the battlescape's base resolution and, unless it only shows information, hands over to
/// the battlescape (<c>btnOkClick</c>'s next states, the client's). The cutscene and music are the client's presentation:
/// <see cref="Init"/> hands them to it. The preview's description suffixes are the craft deployment preview's, which
/// opens no battle in the port.
/// </summary>
public sealed class BriefingState : ScreenState
{
    private readonly bool _infoOnly;
    private readonly Action? _confirmed;
    private readonly Action<string>? _playCutscene;
    private readonly Action<string>? _playMusic;
    private string _cutscene;

    /// <param name="context">The screen context, with its <see cref="ScreenContext.Display"/>.</param>
    /// <param name="briefing">The rules' briefing (<see cref="IBattleBriefingQuery.QueryBriefing"/>), or a reinforcement wave's.</param>
    /// <param name="confirmed">The battlescape's start after OK (the pre-battle inventory or the aliens' crash); not called when <paramref name="infoOnly"/>.</param>
    /// <param name="infoOnly">The briefing reopened in the battle, or a reinforcement wave's: OK only closes it.</param>
    /// <param name="customBriefing">A reinforcement wave's briefing, which plays its cutscene and music even when <paramref name="infoOnly"/>.</param>
    /// <param name="playCutscene">The client's <c>CutsceneState</c> for the briefing's cutscene.</param>
    /// <param name="playMusic">The client's <c>Mod::playMusic</c> for the briefing's music.</param>
    public BriefingState(ScreenContext context, BattleBriefing briefing, Action? confirmed = null, bool infoOnly = false,
        bool customBriefing = false, Action<string>? playCutscene = null, Action<string>? playMusic = null)
        : base(context)
    {
        Briefing = briefing ?? throw new ArgumentNullException(nameof(briefing));
        _infoOnly = infoOnly;
        _confirmed = confirmed;
        _playCutscene = playCutscene;
        _playMusic = playMusic;
        SetBaseResolution(static display => display.GeoscapeBase);

        Window = new Window(this, 320, 200);
        Ok = new TextButton(120, 18, 100, 164);
        Title = new Text(300, 32, 16, 24);
        Target = new Text(300, 17, 16, 40);
        Craft = new Text(300, 17, 16, 56);
        Description = new Text(274, 94, 16, 72);

        // A missing deployment is the rules' RuntimeBriefing.Default: PAL_GEOSCAPE with block 0, BACK16.SCR and GMDEFEND.
        SetStandardPalette("PAL_GEOSCAPE", briefing.Palette);
        SetWindowBackgroundImage(Window, briefing.Background);
        Craft.SetY(56 + briefing.TextOffset);
        Description.SetY(72 + briefing.TextOffset);
        Target.SetVisible(briefing.ShowTarget);
        Craft.SetVisible(briefing.ShowCraft);
        _cutscene = briefing.Cutscene;
        DisablesCutsceneAndMusic = infoOnly && !customBriefing;

        Add(Window, "window", "briefing");
        Add(Ok, "button", "briefing");
        Add(Title, "text", "briefing");
        Add(Target, "text", "briefing");
        Add(Craft, "text", "briefing");
        Add(Description, "text", "briefing");

        CenterAllSurfaces();

        Ok.SetText(Tr("STR_OK").Text);
        Ok.OnMouseClick(_ => OkClick());
        Ok.OnKeyboardPress(_ => OkClick(), Context.Keys["keyOk"]);
        Ok.OnKeyboardPress(_ => OkClick(), Context.Keys["keyCancel"]);

        Title.SetBig();
        Target.SetBig();
        Craft.SetBig();

        Target.SetText(briefing.OperationName ? Tr("STR_OPERATION_UC").Arg(briefing.TargetName).Text : briefing.TargetName);
        Craft.SetText(briefing.CraftOrBaseName);
        Title.SetText(Tr(briefing.Title).Text);
        Description.SetWordWrap(true);
        Description.SetText(Tr(briefing.Description).Text);
    }

    public BattleBriefing Briefing { get; }

    /// <summary>The briefing reopened without a custom briefing plays neither its cutscene nor its music.</summary>
    public bool DisablesCutsceneAndMusic { get; }

    public Window Window { get; }

    public TextButton Ok { get; }

    public Text Title { get; }

    public Text Target { get; }

    public Text Craft { get; }

    public Text Description { get; }

    /// <summary>BriefingState::init: the cutscene once (not again on the return to the briefing), else the music.</summary>
    public override void Init()
    {
        base.Init();
        if (DisablesCutsceneAndMusic) return;
        if (_cutscene.Length != 0)
        {
            var cutscene = _cutscene;
            _cutscene = "";
            _playCutscene?.Invoke(cutscene);
        }
        else
        {
            _playMusic?.Invoke(Briefing.Music);
        }
    }

    private void OkClick()
    {
        PopState();
        SetBaseResolution(static display => display.BattlescapeBase);
        if (_infoOnly) return;
        _confirmed?.Invoke();
    }

    /// <summary>Options::baseX/YResolution and Screen::resetDisplay(false).</summary>
    private void SetBaseResolution(Func<Display, (int Width, int Height)> resolution)
    {
        var display = Context.Display ?? throw new InvalidOperationException(
            "BriefingState changes the base resolution, which needs the screen context's display (ScreenApp's).");
        (display.BaseWidth, display.BaseHeight) = resolution(display);
        display.ResetDisplay();
    }
}

/// <summary>
/// <c>NextTurnState</c>: the screen that hides the map when a side's turn starts, lined up with the hidden movement
/// screen at <c>Map::getMessageY</c>, over a background of the map's colour: the reinforcement alert in the inventory's
/// over-weight colour, its "tell me more" button, the title, the turn (and limit, in that colour within 3 turns of it),
/// the side, the prompt and the environmental messages in their colours. A key or button press closes it, except a press
/// on the visible button, whose click shows the wave's briefing; with <c>skipNextTurnScreen</c> and nothing to read it
/// closes after <see cref="Delay"/> ms. The rules ran the turn's conditions and reinforcements
/// (<see cref="BattleTurnNotice"/>); the close's end check, centring and autosave are the battlescape's
/// (<paramref name="closed"/>). The craft deployment preview's variant opens no battle in the port.
/// </summary>
public sealed class NextTurnState : ScreenState
{
    /// <summary>NextTurnState::NEXT_TURN_DELAY.</summary>
    public const int Delay = 500;

    private readonly Action _closed;
    private readonly Action? _showBriefing;
    private readonly WidgetTimer? _timer;

    /// <param name="context">The screen context.</param>
    /// <param name="notice">The turn, side, environmental lines and reinforcements the rules raised.</param>
    /// <param name="closed">The battlescape's <c>close</c> after the pop (the end check, the centring, the autosave).</param>
    /// <param name="turnLimit">The battle's turn limit, 0 for none.</param>
    /// <param name="messageY">The hidden movement message's y (<c>Map::getMessageY</c>).</param>
    /// <param name="hiddenMovementBackground">The battle's hidden movement background surface.</param>
    /// <param name="mapBackgroundColor">The enviro effects' <c>mapBackgroundColor</c>, 15 without them.</param>
    /// <param name="versionDisplay">The active master's version, the title's argument.</param>
    /// <param name="skipScreen">The option <c>skipNextTurnScreen</c>.</param>
    /// <param name="showBriefing">The wave's <see cref="BriefingState"/> (info only, custom) for the "tell me more" button.</param>
    /// <param name="depth">The battle's depth, which picks the palette.</param>
    public NextTurnState(ScreenContext context, BattleTurnNotice notice, Action closed, int turnLimit = 0, int messageY = 0,
        string hiddenMovementBackground = "TAC00.SCR", int mapBackgroundColor = 15, string versionDisplay = "",
        bool skipScreen = false, Action? showBriefing = null, int depth = 0)
        : base(context)
    {
        Notice = notice ?? throw new ArgumentNullException(nameof(notice));
        _closed = closed ?? throw new ArgumentNullException(nameof(closed));
        _showBriefing = showBriefing;
        CurrentTurn = notice.Turn < 1 ? 1 : notice.Turn;
        var y = messageY;

        Window = new Window(this, 320, 200);
        Reinforcements = new Text(320, 33, 0, 8);
        BriefingButton = new TextButton(120, 16, 100, 45);
        Title = new Text(320, 17, 0, 68);
        Turn = new Text(320, 17, 0, 92);
        Side = new Text(320, 17, 0, 108);
        Message = new Text(320, 17, 0, 132);
        Message2 = new Text(320, 33, 0, 156);
        Message3 = new Text(320, 17, 0, 172);
        // The reference's background is a square of the window surface's physical width; the port's is of the base
        // width, which covers the logical frame whenever the base is not taller than wide (the rest is clipped).
        Background = new Surface(Context.BaseWidth, Context.BaseWidth);

        BattleStatePalette.SetByDepth(this, depth);

        Add(Background);
        Add(Window);
        Add(Reinforcements, "messageWindows", "battlescape");
        Add(BriefingButton, "messageWindowButtons", "battlescape");
        Add(Title, "messageWindows", "battlescape");
        Add(Turn, "messageWindows", "battlescape");
        Add(Side, "messageWindows", "battlescape");
        Add(Message, "messageWindows", "battlescape");
        Add(Message2, "messageWindows", "battlescape");
        Add(Message3, "messageWindows", "battlescape");

        CenterAllSurfaces();

        Background.SetX(0);
        Background.SetY(0);
        // Palette::blockOffset(0) + bgColor, as a byte.
        Background.DrawRect(0, 0, Background.Width, Background.Height, unchecked((byte)mapBackgroundColor));
        Window.SetY(y);
        Reinforcements.SetY(y + 8);
        BriefingButton.SetY(y + 45);
        Title.SetY(y + 68);
        Turn.SetY(y + 92);
        Side.SetY(y + 108);
        Message.SetY(y + 132);
        Message2.SetY(y + 156);
        Message3.SetY(y + 172);

        // Palette::blockOffset(0) - 1.
        Window.SetColor(unchecked((byte)-1));
        Window.SetHighContrast(true);
        SetWindowBackgroundImage(Window, hiddenMovementBackground);

        // The inventory's "weight" color2, as Element's unset INT_MAX truncates to a byte.
        var warning = unchecked((byte)(Context.Content.GetInterface("inventory").GetElement("weight").Color2 ?? int.MaxValue));

        Reinforcements.SetBig();
        Reinforcements.SetAlign(TextHorizontalAlign.Center);
        Reinforcements.SetVerticalAlign(TextVerticalAlign.Bottom);
        Reinforcements.SetWordWrap(true);
        Reinforcements.SetHighContrast(true);
        Reinforcements.SetColor(warning);

        BriefingButton.SetText(Tr("STR_TELL_ME_MORE").Text);
        BriefingButton.SetHighContrast(true);
        BriefingButton.OnMouseClick(_ => BriefingClick());
        BriefingButton.SetVisible(false);

        Title.SetBig();
        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetHighContrast(true);
        Title.SetText(Tr("STR_OPENXCOM").Arg(versionDisplay).Text);

        Turn.SetBig();
        Turn.SetAlign(TextHorizontalAlign.Center);
        Turn.SetHighContrast(true);
        var turn = Tr("STR_TURN").Arg(CurrentTurn).Text;
        if (turnLimit > 0)
        {
            turn += "/" + turnLimit.ToString(System.Globalization.CultureInfo.InvariantCulture);
            // The inventory's over-weight colour in the last three turns.
            if (turnLimit - CurrentTurn <= 3) Turn.SetColor(warning);
        }
        Turn.SetText(turn);

        Side.SetBig();
        Side.SetAlign(TextHorizontalAlign.Center);
        Side.SetHighContrast(true);
        Side.SetText(Tr("STR_SIDE").Arg(Tr(notice.Side == BattleFaction.Player ? "STR_XCOM" : "STR_ALIENS").Text).Text);

        Message.SetBig();
        Message.SetAlign(TextHorizontalAlign.Center);
        Message.SetHighContrast(true);
        Message.SetText(Tr("STR_PRESS_BUTTON_TO_CONTINUE").Text);

        foreach (var line in new[] { Message2, Message3 })
        {
            line.SetBig();
            line.SetAlign(TextHorizontalAlign.Center);
            line.SetHighContrast(true);
            line.SetText("");
        }

        // The rules' environmental lines: the player's or the hostiles' condition in the second line, the neutrals' in the third.
        // The hit log's message: the player's condition's text; for the others' turn the reference appends their texts
        // to the turn line's reused stream (ss.clear() resets only its flags), so it is never empty.
        var hasMessage = false;
        foreach (var condition in notice.Environment)
        {
            var text = Tr(condition.Message).Text;
            var target = condition.Faction == BattleFaction.Neutral ? Message3 : Message2;
            target.SetColor(unchecked((byte)condition.Color));
            target.SetText(text);
            hasMessage |= condition.Faction != BattleFaction.Player || text.Length != 0;
        }

        if (notice.Reinforcements) Reinforcements.SetText(Tr("STR_REINFORCEMENTS_ALERT").Text);
        if (notice.ReinforcementBriefing is not null) BriefingButton.SetVisible(true);

        if (skipScreen && !hasMessage && !notice.Reinforcements)
        {
            _timer = new WidgetTimer(Delay, Context.Clock);
            _timer.Start();
        }
    }

    public BattleTurnNotice Notice { get; }

    /// <summary>The turn shown, 1 for turn 0.</summary>
    public int CurrentTurn { get; }

    public Surface Background { get; }

    public Window Window { get; }

    public Text Reinforcements { get; }

    public TextButton BriefingButton { get; }

    public Text Title { get; }

    public Text Turn { get; }

    public Text Side { get; }

    public Text Message { get; }

    public Text Message2 { get; }

    public Text Message3 { get; }

    /// <summary>NextTurnState::handle: a key or button press closes the screen, except a press on the visible briefing button.</summary>
    public override void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.Handle(action);
        if (BriefingButton.Visible && action.Kind == InterfaceActionKind.MouseButtonDown)
        {
            var (x, y) = (action.AbsoluteXMouse, action.AbsoluteYMouse);
            if (x >= BriefingButton.X && x < BriefingButton.X + BriefingButton.Width &&
                y >= BriefingButton.Y && y < BriefingButton.Y + BriefingButton.Height)
                return;
        }
        if (action.Kind is InterfaceActionKind.KeyDown or InterfaceActionKind.MouseButtonDown) Close();
    }

    /// <summary>The <c>skipNextTurnScreen</c> timer.</summary>
    public override void Think() => _timer?.Think(Close);

    private void Close()
    {
        _timer?.Stop();
        PopState();
        _closed();
    }

    private void BriefingClick() => _showBriefing?.Invoke();

    /// <summary>NextTurnState::resize: the background stays at the corner.</summary>
    public override void Resize(ref int deltaX, ref int deltaY)
    {
        base.Resize(ref deltaX, ref deltaY);
        Background.SetX(0);
        Background.SetY(0);
    }
}
