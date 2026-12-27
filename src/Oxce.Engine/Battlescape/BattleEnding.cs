using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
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
    /// Sends <see cref="FinishBattle"/> and puts what follows (the debriefing, the next stage's briefing, the ending) in the place of the screen on top, which asked for it. False with the rules' refusal
    /// in <paramref name="refusal"/>: nothing changed then and the client may try again.
    /// </summary>
    public static bool Finish(BattleUiContext context, out string refusal)
    {
        refusal = "";
        var result = context.Commands.Execute(new FinishBattle());
        if (result.Events.OfType<CampaignActionBlocked>().FirstOrDefault() is { } blocked)
        {
            refusal = blocked.Code;
            return false;
        }
        var next = Next(context, result.Events);
        if (next is null) refusal = UnexpectedCode;
        else context.Screens.Replace(next);
        // The ending's ironman save (finishBattle's SAVE_IRONMAN, pushed above the cutscene) is the host's to make, as the turn's autosave is.
        foreach (var request in result.Events.OfType<CampaignSaveRequested>()) context.SaveRequested?.Invoke(request.Kind, true);
        return next is not null;
    }

    /// <summary>
    /// The screen the events of a finished battle lead to (the debriefing, the next stage's briefing, the ending), or null when they hold none. Another player's finish reaches this client as
    /// the same events (<see cref="MissionDebriefed"/> and <see cref="BattleStarted"/> reach every viewer), so a client that lost the race to send <see cref="FinishBattle"/> shows them too.
    /// </summary>
    public static ScreenState? Next(BattleUiContext context, IReadOnlyList<ICampaignEvent> events)
    {
        // ~BattlescapeState, whose place the screen that follows takes.
        if (IsOver(events)) context.Layer.ResetPalettes();
        if (events.OfType<MissionDebriefed>().FirstOrDefault() is { } debriefed) return Over(context, new BattleDebriefingScreen(context, debriefed.Report));
        if (events.OfType<BattleStarted>().Any())
        {
            // The next stage is another battle: nothing the client held of the last one is its.
            context.Model.Forget();
            return context.CreateBriefing();
        }
        return events.OfType<CampaignEnded>().FirstOrDefault() is { } ended ? Over(context, new BattleEndingScreen(context, ended)) : null;
    }

    /// <summary>Whether the events are those of a finished battle. <see cref="Next"/> has a screen for them, but for a next stage that this player has no part in.</summary>
    private static bool IsOver(IReadOnlyList<ICampaignEvent> events) => events.Any(static raised => raised is MissionDebriefed or BattleStarted or CampaignEnded);

    // DebriefingState's constructor: the geoscape's base resolution, and the battle is gone.
    private static LegacyLoopState Over(BattleUiContext context, IIndexedLoopClient screen)
    {
        context.Screens.UseGeoscapeBase();
        context.Ended?.Invoke();
        return context.Screens.State(screen);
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
            || input.Kind == GameInputEventKind.PointerPressed && input.PointerButton == 1 && Inside(input, WindowX + ButtonX, WindowY + ButtonY, ButtonWidth, ButtonHeight);
        if (!ok) return false;
        FinishBattleOrShowRefusal();
        // Another player's OK came first: what its finish leads to is shown here too.
        if (Message.Length != 0 && BattleEnding.Next(Context, Context.HearOthers()) is { } next) Context.Screens.Replace(next);
        return true;
    }

    protected override void Draw()
    {
        Frame.FillRectangle(WindowX, WindowY, 256, 160, BattleUiContext.Color.Panel);
        Text(Context.Localize("STR_ALL_ALIENS_KILLED_IN_CRASH"), WindowX + 37, WindowY + 80, BattleUiContext.Color.White);
        DrawButton(WindowX + ButtonX, WindowY + ButtonY, ButtonWidth, ButtonHeight, Context.Localize("STR_OK"), 5);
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
        Text(Port(Ended.Ending == 2 ? "PORT_CAMPAIGN_LOST" : "PORT_CAMPAIGN_WON"), 16, 16, BattleUiContext.Color.Green);
        if (Ended.Cutscene is { Length: > 0 } video) Text(Port("PORT_CUTSCENE", video), 16, 40);
        Text(Port("PORT_ANY_KEY_OK"), 16, 372);
    }
}
