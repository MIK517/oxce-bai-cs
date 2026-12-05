using Oxce.Engine.Input;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The client's end of a battle (Phase 7 branch 7 S9): once the battle records its outcome (<see cref="BattleOutcomePending"/>) the client sends <see cref="FinishBattle"/>, which runs the debriefing
/// (<c>finishBattle</c>, then <c>DebriefingState</c>) and answers with what comes next: the debriefing's report, a next stage in its briefing, or the end of the campaign by a cutscene. The reports
/// are the rules'; the screens only lay them out.
/// </summary>
internal static class BattleEnding
{
    /// <summary>A finished battle whose answer holds neither a report, a next stage nor an ending (it cannot happen while the rules hold their contract).</summary>
    public const string UnexpectedCode = "battle.finish-unexpected";

    /// <summary>
    /// Sends <see cref="FinishBattle"/> and returns the screen that follows (the debriefing, the next stage's briefing, the ending), or null with the rules' refusal in <paramref name="refusal"/>;
    /// nothing changed then and the client may try again.
    /// </summary>
    public static IIndexedLoopClient? Finish(BattleUiContext context, out string refusal)
    {
        refusal = "";
        var result = context.Commands.Execute(new FinishBattle());
        if (result.Events.OfType<CampaignActionBlocked>().FirstOrDefault() is { } blocked)
        {
            refusal = blocked.Code;
            return null;
        }
        // The ending's ironman save (SavedGame's SAVE_IRONMAN, pushed above the cutscene) is the host's to make, as the turn's autosave is.
        foreach (var request in result.Events.OfType<CampaignSaveRequested>()) context.SaveRequested?.Invoke(request.Kind);
        if (Next(context, result.Events) is { } next) return next;
        refusal = UnexpectedCode;
        return null;
    }

    /// <summary>
    /// The screen the events of a finished battle lead to (the debriefing, the next stage's briefing, the ending), or null when they hold none. Another player's finish reaches this client as
    /// the same events (<see cref="MissionDebriefed"/> and <see cref="BattleStarted"/> reach every viewer), so a client that lost the race to send <see cref="FinishBattle"/> shows them too.
    /// </summary>
    public static IIndexedLoopClient? Next(BattleUiContext context, IReadOnlyList<ICampaignEvent> events)
    {
        if (events.OfType<MissionDebriefed>().FirstOrDefault() is { } debriefed) return new BattleDebriefingScreen(context, debriefed.Report);
        if (events.OfType<BattleStarted>().Any())
        {
            // The next stage is another battle: nothing the client held of the last one is its.
            context.Model.Forget();
            return new BattleBriefingScreen(context);
        }
        return events.OfType<CampaignEnded>().FirstOrDefault() is { } ended ? new BattleEndingScreen(context, ended) : null;
    }
}

/// <summary>
/// <c>AbortMissionState</c>: the units in the craft or the entrance, in the exit and outside (<see cref="BattleAbortView"/>), and the question. OK (Enter, or the button) sends <see cref="AbortMission"/>
/// and the battlescape finishes the battle; Cancel (Esc, the abort key or the button) closes the window. A refusal of the rules stays on the window as its code.
/// </summary>
public sealed class BattleAbortScreen : BattleScreenBase
{
    private const int WindowX = 160, WindowY = 128, ButtonY = 110, ButtonWidth = 120, ButtonHeight = 16, OkX = 16, CancelX = 184;

    private readonly BattlescapeClient _client;
    private readonly int _unitId;

    public BattleAbortScreen(BattleUiContext context, BattlescapeClient client, BattleAbortView view, int unitId) : base(context)
    {
        (_client, _unitId) = (client ?? throw new ArgumentNullException(nameof(client)), unitId);
        View = view ?? throw new ArgumentNullException(nameof(view));
        Changed();
    }

    public BattleAbortView View { get; }

    /// <summary>The lines the window shows, in order: the entrance line (the craft's or the entrance's), the exit line when it shows, and the outside line; none for a base defense.</summary>
    public IReadOnlyList<string> Lines
    {
        get
        {
            if (!View.LinesShown) return [];
            var entrance = Context.Count(View.InCraft ? "STR_UNITS_IN_CRAFT" : "STR_UNITS_IN_ENTRANCE", View.InEntrance);
            var outside = Context.Count("STR_UNITS_OUTSIDE", View.Outside);
            return View.ExitShown ? [entrance, Context.Count("STR_UNITS_IN_EXIT", View.InExit), outside] : [entrance, outside];
        }
    }

    protected override bool Handle(in GameInputEvent input)
    {
        if (input.Kind == GameInputEventKind.PointerPressed)
        {
            if (input.PointerButton != 1) return false;
            if (OnButton(input, OkX)) Confirm();
            else if (OnButton(input, CancelX)) ExitRequested = true;
            else return false;
            return true;
        }
        if (input.Kind != GameInputEventKind.KeyPressed || input.IsRepeat) return false;
        if (input.KeyCode == KeyEnter) Confirm();
        else if (input.KeyCode == KeyEscape || input.KeyCode == BattlescapeClient.AbortKey) ExitRequested = true;
        else return false;
        return true;
    }

    private static bool OnButton(in GameInputEvent input, int x) =>
        input.X >= WindowX + x && input.X < WindowX + x + ButtonWidth && input.Y >= WindowY + ButtonY && input.Y < WindowY + ButtonY + ButtonHeight;

    /// <summary><c>AbortMissionState::btnOkClick</c>: the abort is sent, and the battlescape below finishes the battle when the window closes.</summary>
    private void Confirm()
    {
        var result = Context.Commands.Execute(new AbortMission(_unitId));
        Message = Code(result);
        if (Message.Length != 0) return;
        if (result.Events.OfType<BattleOutcomePending>().LastOrDefault() is { } outcome) _client.Aborted(outcome);
        ExitRequested = true;
    }

    protected override void Draw()
    {
        Frame.FillRectangle(WindowX, WindowY, 320, 144, BattleUiContext.Color.Panel);
        var lines = Lines;
        for (var index = 0; index < lines.Count; index++)
        {
            // Without the exit line the entrance and outside lines sit at 26 and 54.
            Text(lines[index], WindowX + 16, WindowY + (View.ExitShown ? 20 + 20 * index : index == 0 ? 26 : 54), BattleUiContext.Color.Green);
        }
        Text(Context.Localize("STR_ABORT_MISSION_QUESTION"), WindowX + 16, WindowY + 80, BattleUiContext.Color.White);
        Frame.FillRectangle(WindowX + OkX, WindowY + ButtonY, ButtonWidth, ButtonHeight, BattleUiContext.Color.Frame);
        Text(Context.Localize("STR_OK"), WindowX + OkX + 4, WindowY + ButtonY + 4);
        Frame.FillRectangle(WindowX + CancelX, WindowY + ButtonY, ButtonWidth, ButtonHeight, BattleUiContext.Color.Frame);
        Text(Context.Localize("STR_CANCEL_UC"), WindowX + CancelX + 4, WindowY + ButtonY + 4);
        if (Message.Length != 0) Text(Message, WindowX + 16, WindowY + 130, BattleUiContext.Color.Orange);
    }
}

/// <summary>
/// <c>AliensCrashState</c>: the briefing found every alien dead in the crash. OK (Enter, Esc or the button) runs the debriefing (<see cref="FinishBattle"/>, which for this outcome runs the debriefing alone)
/// and the debriefing screen takes its place.
/// </summary>
public sealed class BattleCrashScreen : BattleScreenBase
{
    private const int WindowX = 192, WindowY = 120, ButtonX = 100, ButtonY = 154, ButtonWidth = 120, ButtonHeight = 18;

    public BattleCrashScreen(BattleUiContext context) : base(context) => Changed();

    protected override bool Handle(in GameInputEvent input)
    {
        var ok = input.Kind == GameInputEventKind.KeyPressed && !input.IsRepeat && input.KeyCode is KeyEnter or KeyEscape
            || input.Kind == GameInputEventKind.PointerPressed && input.PointerButton == 1 && input.X >= WindowX + ButtonX && input.X < WindowX + ButtonX + ButtonWidth &&
                input.Y >= WindowY + ButtonY && input.Y < WindowY + ButtonY + ButtonHeight;
        if (!ok) return false;
        if (BattleEnding.Finish(Context, out var refusal) is { } next) Context.Screens.Replace(next);
        else Message = refusal;
        return true;
    }

    protected override void Draw()
    {
        Frame.FillRectangle(WindowX, WindowY, 256, 160, BattleUiContext.Color.Panel);
        Text(Context.Localize("STR_ALL_ALIENS_KILLED_IN_CRASH"), WindowX + 37, WindowY + 80, BattleUiContext.Color.White);
        Frame.FillRectangle(WindowX + ButtonX, WindowY + ButtonY, ButtonWidth, ButtonHeight, BattleUiContext.Color.Frame);
        Text(Context.Localize("STR_OK"), WindowX + ButtonX + 4, WindowY + ButtonY + 5);
        if (Message.Length != 0) Text(Message, 16, 388, BattleUiContext.Color.Orange);
    }
}

/// <summary>
/// A battle whose finish ended the campaign (the win or lose cutscene of <c>finishBattle</c>): the reference plays the video and shows the statistics; the port shows which ending it was and the
/// video's name (the video is the presentation work that follows). OK closes it.
/// </summary>
public sealed class BattleEndingScreen : BattleScreenBase
{
    public BattleEndingScreen(BattleUiContext context, CampaignEnded ended) : base(context)
    {
        Ended = ended ?? throw new ArgumentNullException(nameof(ended));
        Changed();
    }

    public CampaignEnded Ended { get; }

    protected override bool Handle(in GameInputEvent input)
    {
        if (input.Kind is not (GameInputEventKind.KeyPressed or GameInputEventKind.PointerPressed) || input.IsRepeat) return false;
        ExitRequested = true;
        return true;
    }

    protected override void Draw()
    {
        Text(Ended.Ending == 2 ? "The campaign is lost" : "The campaign is won", 16, 16, BattleUiContext.Color.Green);
        if (Ended.Cutscene is { Length: > 0 } video) Text("Cutscene: " + video, 16, 40);
        Text("Any key: OK", 16, 372);
    }
}
