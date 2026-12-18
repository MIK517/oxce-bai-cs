using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// <c>SavedBattleGame::setPaletteByDepth</c> for the battle's states on the layer: <c>PAL_BATTLESCAPE</c> at depth 0,
/// <c>PAL_BATTLESCAPE_&lt;depth&gt;</c> below the surface.
/// </summary>
internal static class BattleStatePalette
{
    public static void SetByDepth(ScreenState state, int depth) =>
        state.SetStandardPalette(depth == 0 ? Mods.Rulesets.Runtime.RuntimePalettes.Battlescape : $"{Mods.Rulesets.Runtime.RuntimePalettes.Battlescape}_{depth}");
}

/// <summary>
/// <c>InfoboxState</c>: the battlescape's message in a high-contrast frame (a panic, a berserk unit, a death, a mind
/// control), closed by any key or button press or after <see cref="Delay"/> ms; an empty message shows nothing and
/// closes after <see cref="EmptyDelay"/> ms.
/// </summary>
public sealed class InfoboxState : ScreenState
{
    /// <summary>InfoboxState::INFOBOX_DELAY.</summary>
    public const int Delay = 2000;

    /// <summary>The delay of an empty message.</summary>
    public const int EmptyDelay = 500;

    private readonly WidgetTimer _timer;

    /// <param name="context">The screen context.</param>
    /// <param name="message">The translated message.</param>
    /// <param name="depth">The battle's depth (<c>SavedBattleGame::getDepth</c>), which picks the palette.</param>
    public InfoboxState(ScreenContext context, string message, int depth = 0)
        : base(context)
    {
        ArgumentNullException.ThrowIfNull(message);
        ToggleScreen();
        Frame = new Frame(261, 122, 34, 10);
        Text = new Text(251, 112, 39, 15);

        BattleStatePalette.SetByDepth(this, depth);

        Add(Frame, "infoBox", "battlescape");
        Add(Text, "infoBoxText", "battlescape");

        CenterAllSurfaces();

        Frame.SetHighContrast(true);
        Frame.SetThickness(9);

        Text.SetAlign(TextHorizontalAlign.Center);
        Text.SetVerticalAlign(TextVerticalAlign.Middle);
        Text.SetBig();
        Text.SetWordWrap(true);
        Text.SetText(message);
        Text.SetHighContrast(true);

        var delay = Delay;
        if (message.Length == 0)
        {
            delay = EmptyDelay;
            Frame.SetVisible(false);
            Text.SetVisible(false);
        }

        _timer = new WidgetTimer(delay, Context.Clock);
        _timer.Start();
    }

    public Frame Frame { get; }

    public Text Text { get; }

    /// <summary>A key or button press closes the box.</summary>
    public override void Handle(InterfaceAction action)
    {
        base.Handle(action);
        if (action.Kind is InterfaceActionKind.KeyDown or InterfaceActionKind.MouseButtonDown) Close();
    }

    /// <summary>The timer closes the box once its delay has passed.</summary>
    public override void Think() => _timer.Think(Close);

    private void Close()
    {
        // The timer stops with the state, which the reference deletes on its pop.
        _timer.Stop();
        PopState();
    }
}

/// <summary>
/// <c>InfoboxOKState</c>: the battlescape's message with an OK button (a soldier that died of a fatal wound or fell
/// unconscious), closed by the button, <c>keyOk</c> or <c>keyCancel</c> alone.
/// </summary>
public sealed class InfoboxOKState : ScreenState
{
    /// <param name="context">The screen context.</param>
    /// <param name="message">The translated message.</param>
    /// <param name="depth">The battle's depth, which picks the palette.</param>
    public InfoboxOKState(ScreenContext context, string message, int depth = 0)
        : base(context)
    {
        ArgumentNullException.ThrowIfNull(message);
        ToggleScreen();
        Frame = new Frame(261, 89, 30, 48);
        Ok = new TextButton(120, 18, 100, 112);
        Title = new Text(255, 61, 33, 51);

        BattleStatePalette.SetByDepth(this, depth);

        Add(Frame, "infoBoxOK", "battlescape");
        Add(Ok, "infoBoxOKButton", "battlescape");
        Add(Title, "infoBoxOK", "battlescape");

        CenterAllSurfaces();

        Frame.SetThickness(3);
        Frame.SetHighContrast(true);

        Ok.SetText(Tr("STR_OK").Text);
        Ok.OnMouseClick(_ => PopState());
        Ok.OnKeyboardPress(_ => PopState(), Context.Keys["keyOk"]);
        Ok.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);
        Ok.SetHighContrast(true);

        Title.SetBig();
        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetVerticalAlign(TextVerticalAlign.Middle);
        Title.SetHighContrast(true);
        Title.SetWordWrap(true);
        Title.SetText(message);

        // The battlescape may have hidden the game cursor. In a legacy host this runs before the state's own compositor is built, which keeps the cursor off for the system's.
        Context.Screens?.Cursor.SetVisible(true);
    }

    public Frame Frame { get; }

    public TextButton Ok { get; }

    public Text Title { get; }
}

/// <summary>
/// <c>ConfirmEndMissionState</c>: ending the turn with soldiers whose wounds are fatal (the rules'
/// <see cref="EndMissionConfirmationAsked"/>). OK (the button or <c>keyOk</c>) closes the window and ends the turn
/// (<c>requestEndTurn(false)</c>, the battlescape's); Cancel (the button, <c>keyCancel</c> or <c>keyBattleAbort</c>)
/// closes it.
/// </summary>
public sealed class ConfirmEndMissionState : ScreenState
{
    private readonly Action _endTurn;

    /// <param name="context">The screen context.</param>
    /// <param name="wounded">The soldiers with fatal wounds.</param>
    /// <param name="endTurn">The battlescape's end of the turn without a confirmation.</param>
    /// <param name="depth">The battle's depth, which picks the palette.</param>
    public ConfirmEndMissionState(ScreenContext context, int wounded, Action endTurn, int depth = 0)
        : base(context)
    {
        _endTurn = endTurn ?? throw new ArgumentNullException(nameof(endTurn));
        ToggleScreen();
        Window = new Window(this, 320, 144);
        Title = new Text(304, 17, 16, 26);
        Wounded = new Text(304, 17, 16, 54);
        Confirm = new Text(320, 17, 0, 80);
        Ok = new TextButton(120, 16, 16, 110);
        Cancel = new TextButton(120, 16, 184, 110);

        BattleStatePalette.SetByDepth(this, depth);

        Add(Window, "messageWindowBorder", "battlescape");
        Add(Title, "messageWindows", "battlescape");
        Add(Wounded, "messageWindows", "battlescape");
        Add(Confirm, "messageWindows", "battlescape");
        Add(Ok, "messageWindowButtons", "battlescape");
        Add(Cancel, "messageWindowButtons", "battlescape");

        Window.SetHighContrast(true);
        SetWindowBackgroundImage(Window, "TAC00.SCR");

        Title.SetBig();
        Title.SetHighContrast(true);
        Title.SetText(Tr("STR_MISSION_OVER").Text);

        Wounded.SetBig();
        Wounded.SetHighContrast(true);
        // tr(id, int) takes the count as the reference's unsigned.
        Wounded.SetText(Tr("STR_UNITS_WITH_FATAL_WOUNDS", unchecked((uint)wounded)).Text);

        Confirm.SetBig();
        Confirm.SetAlign(TextHorizontalAlign.Center);
        Confirm.SetHighContrast(true);
        Confirm.SetText(Tr("STR_END_MISSION_QUESTION").Text);

        Ok.SetText(Tr("STR_OK").Text);
        Ok.SetHighContrast(true);
        Ok.OnMouseClick(_ => OkClick());
        Ok.OnKeyboardPress(_ => OkClick(), Context.Keys["keyOk"]);

        Cancel.SetText(Tr("STR_CANCEL_UC").Text);
        Cancel.SetHighContrast(true);
        Cancel.OnMouseClick(_ => PopState());
        Cancel.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);
        Cancel.OnKeyboardPress(_ => PopState(), Context.Keys["keyBattleAbort"]);

        CenterAllSurfaces();
    }

    public Window Window { get; }

    public Text Title { get; }

    public Text Wounded { get; }

    public Text Confirm { get; }

    public TextButton Ok { get; }

    public TextButton Cancel { get; }

    private void OkClick()
    {
        PopState();
        _endTurn();
    }
}

/// <summary>
/// <c>AbortMissionState</c>: the units in the craft or the entrance, in the exit and outside, as the rules count them
/// (<see cref="BattleAbortView"/>), and the question. OK (the button or <c>keyOk</c>) sends <see cref="AbortMission"/>,
/// closes the window and hands the recorded outcome to the battlescape, which finishes the battle
/// (<c>finishBattle(true, inExit)</c>); a refusal of the rules leaves the window open with its code in
/// <see cref="Refusal"/>. Cancel (the button, <c>keyCancel</c> or <c>keyBattleAbort</c>) closes it. The craft deployment
/// preview's variant (<c>isPreview</c>) is the craft equipment's, which opens no battle in the port.
/// </summary>
public sealed class AbortMissionState : ScreenState
{
    private readonly ICampaignCommandTarget _commands;
    private readonly int _unitId;
    private readonly Action<BattleOutcomePending> _aborted;

    /// <param name="context">The screen context.</param>
    /// <param name="view">The rules' counts and lines (<see cref="IBattlePlayerQueries.QueryAbort"/>).</param>
    /// <param name="commands">The session's commands, which <see cref="AbortMission"/> goes to.</param>
    /// <param name="unitId">The selected unit the abort is sent for.</param>
    /// <param name="aborted">The battlescape's <c>finishBattle</c> with the recorded outcome.</param>
    /// <param name="depth">The battle's depth, which picks the palette.</param>
    public AbortMissionState(ScreenContext context, BattleAbortView view, ICampaignCommandTarget commands, int unitId,
        Action<BattleOutcomePending> aborted, int depth = 0)
        : base(context)
    {
        View = view ?? throw new ArgumentNullException(nameof(view));
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        _aborted = aborted ?? throw new ArgumentNullException(nameof(aborted));
        _unitId = unitId;
        ToggleScreen();
        Window = new Window(this, 320, 144);
        InEntrance = new Text(304, 17, 16, 20);
        InExit = new Text(304, 17, 16, 40);
        Outside = new Text(304, 17, 16, 60);
        Abort = new Text(320, 17, 0, 80);
        Ok = new TextButton(120, 16, 16, 110);
        Cancel = new TextButton(120, 16, 184, 110);

        BattleStatePalette.SetByDepth(this, depth);

        Add(Window, "messageWindowBorder", "battlescape");
        Add(InEntrance, "messageWindows", "battlescape");
        Add(InExit, "messageWindows", "battlescape");
        Add(Outside, "messageWindows", "battlescape");
        Add(Abort, "messageWindows", "battlescape");
        Add(Ok, "messageWindowButtons", "battlescape");
        Add(Cancel, "messageWindowButtons", "battlescape");

        Window.SetHighContrast(true);
        SetWindowBackgroundImage(Window, "TAC00.SCR");

        // The counts are the rules' (the tally's VIPs included).
        InEntrance.SetBig();
        InEntrance.SetHighContrast(true);
        InEntrance.SetText(Tr(view.InCraft ? "STR_UNITS_IN_CRAFT" : "STR_UNITS_IN_ENTRANCE", unchecked((uint)view.InEntrance)).Text);

        InExit.SetBig();
        InExit.SetHighContrast(true);
        InExit.SetText(Tr("STR_UNITS_IN_EXIT", unchecked((uint)view.InExit)).Text);

        Outside.SetBig();
        Outside.SetHighContrast(true);
        Outside.SetText(Tr("STR_UNITS_OUTSIDE", unchecked((uint)view.Outside)).Text);

        if (!view.LinesShown)
        {
            // A base defense.
            InEntrance.SetVisible(false);
            InExit.SetVisible(false);
            Outside.SetVisible(false);
        }
        else if (!view.ExitShown)
        {
            InEntrance.SetY(26);
            Outside.SetY(54);
            InExit.SetVisible(false);
        }

        Abort.SetBig();
        Abort.SetAlign(TextHorizontalAlign.Center);
        Abort.SetHighContrast(true);
        Abort.SetText(Tr("STR_ABORT_MISSION_QUESTION").Text);

        Ok.SetText(Tr("STR_OK").Text);
        Ok.SetHighContrast(true);
        Ok.OnMouseClick(_ => OkClick());
        Ok.OnKeyboardPress(_ => OkClick(), Context.Keys["keyOk"]);

        Cancel.SetText(Tr("STR_CANCEL_UC").Text);
        Cancel.SetHighContrast(true);
        Cancel.OnMouseClick(_ => PopState());
        Cancel.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);
        Cancel.OnKeyboardPress(_ => PopState(), Context.Keys["keyBattleAbort"]);

        CenterAllSurfaces();
    }

    public BattleAbortView View { get; }

    /// <summary>The code of the rules' refusal of the last OK, empty without one.</summary>
    public string Refusal { get; private set; } = "";

    public Window Window { get; }

    public Text InEntrance { get; }

    public Text InExit { get; }

    public Text Outside { get; }

    public Text Abort { get; }

    public TextButton Ok { get; }

    public TextButton Cancel { get; }

    private void OkClick()
    {
        var result = _commands.Execute(new AbortMission(_unitId));
        Refusal = result.Events.OfType<CampaignActionBlocked>().FirstOrDefault()?.Code ?? "";
        if (Refusal.Length != 0) return;
        PopState();
        if (result.Events.OfType<BattleOutcomePending>().LastOrDefault() is { } outcome) _aborted(outcome);
    }
}
