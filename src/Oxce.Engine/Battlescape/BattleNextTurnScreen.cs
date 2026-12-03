using Oxce.Engine.Input;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// <c>NextTurnState</c>: the screen that hides the map when a side's turn starts, with the turn (and the limit), the side, the environmental messages of the turn and the
/// reinforcement alert. Any key or click closes it (<c>NextTurnState::handle</c>); the battlescape then goes on with what followed it. The lines are built with the client's
/// localizer, which a template fills at its <c>{0}</c>.
/// </summary>
public sealed class BattleNextTurnScreen : BattleScreenBase
{
    private readonly int _turnLimit;

    public BattleNextTurnScreen(BattleUiContext context, BattleTurnNotice notice) : base(context)
    {
        Notice = notice ?? throw new ArgumentNullException(nameof(notice));
        _turnLimit = context.Model.Overview?.TurnLimit ?? 0;
        Lines = BuildLines();
        Changed();
    }

    public BattleTurnNotice Notice { get; }

    /// <summary>The text the screen shows, top to bottom: the alert (when there is one), the title, the turn, the side, the prompt and the environmental messages.</summary>
    public IReadOnlyList<string> Lines { get; }

    /// <summary>The refusal the "tell me more" button shows: the wave's custom briefing is <c>BriefingState</c>, Phase 8's.</summary>
    public const string ReinforcementBriefingCode = "battle.reinforcement-briefing-unsupported (Phase 8, BriefingState)";

    private const int LinesY = 40, LineHeight = 24, BriefingButtonX = 16, BriefingButtonWidth = 120, BriefingButtonHeight = 16;

    /// <summary>
    /// The turn line turns the inventory's over-weight colour when the limit is 3 turns away or less (<c>NextTurnState</c>'s <c>_txtTurn</c>); the placeholder palette's orange stands
    /// for it (the interface rules' colour is Phase 8's, with the other themed colours).
    /// </summary>
    public bool TurnLineWarning => _turnLimit > 0 && _turnLimit - Notice.Turn <= 3;

    /// <summary>The palette colour each line is drawn in when the rules gave one (an environmental message's <c>color</c>), else -1 for the placeholder groups.</summary>
    public IReadOnlyList<int> PaletteColors => _paletteColors;

    private readonly List<int> _paletteColors = [];

    /// <summary>Whether the "tell me more" button of a wave with a custom briefing is shown (<c>_btnBriefingReinforcements</c>); it sits under the last line.</summary>
    public bool HasBriefingButton => Notice.ReinforcementBriefing;

    private string[] BuildLines()
    {
        var lines = new List<string>();
        void Add(string line, int color = -1)
        {
            lines.Add(line);
            _paletteColors.Add(color);
        }
        if (Notice.Reinforcements) Add(Context.Localize("STR_REINFORCEMENTS_ALERT"));
        Add(Context.Localize("STR_OPENXCOM"));
        // tr("STR_TURN").arg(turn), then "/limit" when the mission has one.
        Add(Fill(Context.Localize("STR_TURN"), Notice.Turn.ToString(System.Globalization.CultureInfo.InvariantCulture)) +
            (_turnLimit > 0 ? $"/{_turnLimit}" : ""));
        Add(Fill(Context.Localize("STR_SIDE"), Context.Localize(Notice.Side == BattleFaction.Player ? "STR_XCOM" : "STR_ALIENS")));
        Add(Context.Localize("STR_PRESS_BUTTON_TO_CONTINUE"));
        foreach (var line in Notice.Environment)
            if (line.Message.Length != 0) Add(Context.Localize(line.Message), line.Color);
        return [.. lines];
    }

    private static string Fill(string template, string value) =>
        template.Contains("{0}", StringComparison.Ordinal) ? template.Replace("{0}", value, StringComparison.Ordinal) : $"{template} {value}";

    protected override bool Handle(in GameInputEvent input)
    {
        // A key (not a repeat) or a button press closes it; the release of the click that ended the last turn does not.
        var pressed = input.Kind == GameInputEventKind.PointerPressed || input.Kind == GameInputEventKind.KeyPressed && !input.IsRepeat;
        if (!pressed) return false;
        // The "tell me more" button does not close the screen (the reference's handle returns before the close).
        if (input.Kind == GameInputEventKind.PointerPressed && HasBriefingButton && OnBriefingButton(input))
        {
            Message = ReinforcementBriefingCode;
            return true;
        }
        ExitRequested = true;
        return true;
    }

    private bool OnBriefingButton(in GameInputEvent input)
    {
        var top = LinesY + LineHeight * Lines.Count;
        return input.X >= BriefingButtonX && input.X < BriefingButtonX + BriefingButtonWidth && input.Y >= top && input.Y < top + BriefingButtonHeight;
    }

    protected override void Draw()
    {
        var y = LinesY;
        for (var index = 0; index < Lines.Count; index++)
        {
            if (PaletteColors[index] >= 0) ShiftedText(Lines[index], 16, y, (byte)PaletteColors[index]);
            else
            {
                // The alert is the orange of the alert colour, the turn line the warning colour near the limit.
                var warn = index == 0 && Notice.Reinforcements || index == (Notice.Reinforcements ? 2 : 1) && TurnLineWarning;
                Text(Lines[index], 16, y, warn ? BattleUiContext.Color.Orange : BattleUiContext.Color.Green);
            }
            y += LineHeight;
        }
        if (HasBriefingButton)
        {
            Frame.FillRectangle(BriefingButtonX, y, BriefingButtonWidth, BriefingButtonHeight, BattleUiContext.Color.Frame);
            Text(Context.Localize("STR_TELL_ME_MORE"), BriefingButtonX + 4, y + 4);
        }
        if (Message.Length != 0) Text(Message, 16, y + BriefingButtonHeight + 8, BattleUiContext.Color.Orange);
    }
}
