using System.Globalization;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Input;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The windows <c>DebriefingState::btnOkClick</c> pushes under the debriefing (Phase 7 branch 7 S10b), shown in the order the reference displays them (the reverse of its pushes): the storage error and the
/// stores, for each prison type from the highest its containment error and screen or the no-containment message, the missing items (<c>CannotReequipState</c>), the promotions (<c>PromotionsState</c>), the event;
/// then the autosave the report asks for. The first four need the base to stand (<c>!_destroyBase</c>). One screen shows each window in turn: OK (Enter, Esc or the button) goes to the next, and the containment
/// window stays until the rules close its decision. The commendations are Phase 8's screens; the stores' sell screen and the containment's transfer screen are Phase 6's, opened on the base.
/// </summary>
public sealed class BattleAfterScreen : BattleScreenBase
{
    public const string GlobalCode = "containment.global-unsupported (Phase 8, GlobalAlienContainmentState)";
    public const string FollowUpCode = "event.follow-ups-unsupported (Phase 8, the event's cutscene and Ufopaedia articles)";
    public const char CancelKey = '\u001b', SellKey = 'v', TransferKey = 't', CleanupKey = 'c', GlobalKey = 'g', KillKey = 'k';

    private const int WindowX = 160, WindowY = 100, ButtonsY = 180, ButtonHeight = 12, FirstRow = 56;

    /// <summary>A window of the sequence.</summary>
    public enum Window { Notice, Stores, Containment, MissingItems, Promotions, Event }

    private sealed record Step(Window Kind, string Text = "", int DecisionId = 0, int BaseId = 0);

    private readonly MissionDebriefReport _report;
    private readonly List<Step> _steps = [];
    private readonly Dictionary<string, int> _selected = new(StringComparer.Ordinal);
    private int _index = -1, _row;
    private CampaignEventWindow? _event;
    private bool _waitingForBase;

    private BattleAfterScreen(BattleUiContext context, MissionDebriefReport report) : base(context)
    {
        _report = report;
        var hooks = context.After!;
        if (!report.DestroyBase)
        {
            if (report.StoresOverfull) _steps.Add(new(Window.Stores, Format(Context.Localize("STR_STORAGE_EXCEEDED"), hooks.BaseName(report.BaseId)), BaseId: report.BaseId));
            var decisions = hooks.Containment.QueryContainmentDecisions();
            foreach (var (type, state) in report.ContainmentStates.OrderByDescending(static pair => pair.Key).Select(static pair => (pair.Key, pair.Value)))
            {
                // A state of 2 has a decision exactly when the rules list one; the screen the reference opens for one that fits has nothing to answer.
                if (state == 2 && decisions.FirstOrDefault(decision => decision.BaseId == report.BaseId && decision.PrisonType == type) is { } pending)
                {
                    _steps.Add(new(Window.Notice, Format(Alternative("STR_CONTAINMENT_EXCEEDED", type), pending.BaseName)));
                    _steps.Add(new(Window.Containment, DecisionId: pending.Id));
                }
                else if (state == 1) _steps.Add(new(Window.Notice, Alternative("STR_ALIEN_DIES_NO_ALIEN_CONTAINMENT_FACILITY", type)));
            }
            if (report.MissingItems.Any(static item => item.Quantity > 0)) _steps.Add(new(Window.MissingItems));
            if (report.Promotions) _steps.Add(new(Window.Promotions));
        }
        if (report.EventOpened) _steps.Add(new(Window.Event));
        Advance();
        Changed();
    }

    /// <summary>
    /// The screen of the first window the report opens, or null when it opens none (the debriefing then requests the autosave as it closes) or the host gave the context no hooks.
    /// </summary>
    public static IIndexedLoopClient? Begin(BattleUiContext context, MissionDebriefReport report)
    {
        if (context.After is null) return null;
        var screen = new BattleAfterScreen(context, report);
        return screen.ExitRequested ? null : screen;
    }

    /// <summary>The window being shown, or null when the sequence is over.</summary>
    public Window? Current => _index >= 0 && _index < _steps.Count ? _steps[_index].Kind : null;

    /// <summary>The window's heading and its lines; the containment window's rows follow <see cref="Containment"/>.</summary>
    public string Title { get; private set; } = "";

    public IReadOnlyList<string> Lines { get; private set; } = [];

    /// <summary>The containment decision as the rules show it now, or null outside that window.</summary>
    public ContainmentDecisionView? Containment { get; private set; }

    /// <summary>How many of each alien item the player selected, by item.</summary>
    public IReadOnlyDictionary<string, int> Selected => _selected;

    private string Alternative(string id, int alternative) => Context.Localize(alternative > 0 ? id + "_" + alternative.ToString(CultureInfo.InvariantCulture) : id);

    private static string Format(string text, string argument) => PortStrings.Format(text, argument);

    private int Taken => _selected.Values.Sum();

    /// <summary><c>updateStrings</c>: the buttons show while the prison type holds what remains after the selection.</summary>
    public bool Overcrowded => Containment is { } view && view.Overcrowded && view.Available - (view.Used - Taken) < 0;

    /// <summary>Moves to the next window that has something to show; the end of the sequence closes the screen, which requests the autosave (<see cref="LeftStack"/>).</summary>
    private void Advance()
    {
        while (++_index < _steps.Count)
        {
            if (Open(_steps[_index])) return;
        }
        ExitRequested = true;
    }

    /// <summary><c>btnOkClick</c> pushes the save right above the geoscape, below every window: it opens when the last of them is gone.</summary>
    internal override void LeftStack() => RequestSave(Context, _report);

    internal static void RequestSave(BattleUiContext context, MissionDebriefReport report)
    {
        if (report.Save is { } kind) context.SaveRequested?.Invoke(kind, false);
    }

    private bool Open(Step step)
    {
        var tr = Context.Localize;
        _selected.Clear();
        _row = 0;
        Containment = null;
        Message = "";
        switch (step.Kind)
        {
            case Window.Notice or Window.Stores:
                (Title, Lines) = ("", [step.Text]);
                return true;
            case Window.Containment:
                return RefreshContainment(step);
            case Window.MissingItems:
                Title = tr("STR_NOT_ENOUGH_EQUIPMENT_TO_FULLY_RE_EQUIP_SQUAD");
                Lines = [.. _report.MissingItems.Where(static item => item.Quantity > 0).Select(item =>
                    tr(item.Item) + "  " + item.Quantity.ToString(CultureInfo.InvariantCulture) + "  " + (item.CraftName.Length != 0 ? item.CraftName : GeoscapeScreens.DefaultCraftName(item.CraftType, item.CraftId, tr)))];
                return true;
            case Window.Promotions:
                Title = tr("STR_PROMOTIONS");
                Lines = [.. (_report.PromotedSoldiers ?? []).Select(soldier => soldier.Name + "  " + tr(soldier.Rank) + "  " + soldier.BaseName)];
                return true;
            default:
                var windows = Context.After!.EventWindows.QueryEventWindows();
                _event = windows.Count == 0 ? null : windows[0];
                if (_event is null) return false;
                var popup = GeoscapeNotifications.EventWindow(_event, tr, Context.After.Rules);
                (Title, Lines) = (popup.Title, popup.Lines);
                return true;
        }
    }

    /// <summary>Shows the decision as the rules list it; false when it is gone (a transfer or another command made the prison type fit), which closes the window.</summary>
    private bool RefreshContainment(Step step)
    {
        var view = Context.After!.Containment.QueryContainmentDecisions().FirstOrDefault(decision => decision.Id == step.DecisionId);
        Containment = view;
        if (view is null) return false;
        var tr = Context.Localize;
        Title = Alternative("STR_MANAGE_CONTAINMENT", view.PrisonType);
        Lines = [Format(tr("STR_SPACE_AVAILABLE"), (view.Available - (view.Used - Taken)).ToString(CultureInfo.InvariantCulture)),
            Format(tr("STR_SPACE_USED"), (view.Used - Taken).ToString(CultureInfo.InvariantCulture))];
        return true;
    }

    /// <summary>The buttons of the window as the reference shows them, with the key and the action of each.</summary>
    private List<(string Label, int X, int Width, char Key, Action Act)> Buttons()
    {
        var tr = Context.Localize;
        List<(string, int, int, char, Action)> buttons = [];
        var step = _steps[_index];
        switch (step.Kind)
        {
            case Window.Containment when Containment is { } view:
                // OK and Sell follow the selection (updateStrings); Cancel, Transfer and Cleanup are set by the decision when the window opens and the selection leaves them (resetListAndTotals).
                if (!Overcrowded)
                {
                    buttons.Add((Alternative(view.KillAllowed && view.SellAllowed ? "STR_KILL_SELECTED" : "STR_REMOVE_SELECTED", view.PrisonType), 8, 90, KillKey, () => Manage(!view.KillAllowed)));
                    if (view.KillAllowed && view.SellAllowed) buttons.Add((Alternative("STR_SELL_SELECTED", view.PrisonType), 102, 90, SellKey, () => Manage(true)));
                }
                if (!view.Overcrowded) buttons.Add((tr("STR_CANCEL"), 196, 56, CancelKey, Advance));
                else
                {
                    if (view.TransferShown) buttons.Add((tr("STR_GO_TO_TRANSFERS"), 8, 90, TransferKey, () => Context.After!.OpenBase(view.BaseId)));
                    if (view.CleanupShown) buttons.Add((tr("STR_PRISON_CLEANUP"), 102, 90, CleanupKey, () => Run(new CleanupPrisons(view.Id))));
                }
                break;
            case Window.Stores:
                buttons.Add((tr("STR_OK"), 8, 40, (char)0, () =>
                {
                    // The sell screen is Phase 6's base screen on this base; it returns here when closed.
                    Context.After!.OpenBase(step.BaseId);
                    _waitingForBase = true;
                }
                ));
                break;
            case Window.Event:
                buttons.Add((tr("STR_OK"), 8, 40, (char)0, AcknowledgeEvent));
                break;
            default:
                buttons.Add((tr("STR_OK"), 8, 40, (char)0, Advance));
                break;
        }
        return buttons;
    }

    private void Manage(bool sell)
    {
        var selections = _selected.Where(static pair => pair.Value > 0).Select(static pair => new ContainmentSelection(pair.Key, pair.Value)).ToArray();
        Run(new ManageContainment(_steps[_index].DecisionId, selections, sell));
    }

    /// <summary>Sends a containment command and refreshes the window: the rules close the decision once the prison type fits, which moves on; a refusal stays as its code.</summary>
    private void Run(ICampaignCommand command)
    {
        Message = Code(Context.Commands.Execute(command));
        if (Message.Length == 0) _selected.Clear();
        if (!RefreshContainment(_steps[_index])) Advance();
    }

    private void AcknowledgeEvent()
    {
        var result = Context.Commands.Execute(new AcknowledgeCampaignEvent());
        Message = Code(result);
        if (Message.Length != 0)
        {
            // Another client answered the window first: its answer is the one that counts, and the sequence goes on.
            if (EventGone())
            {
                Message = "";
                Advance();
            }
            return;
        }
        // An event whose cutscene ends the game replaces the sequence by the ending, as the reference's pushed cutscene does.
        if (result.Events.OfType<CampaignEnded>().FirstOrDefault() is { } ended)
        {
            Context.Screens.Replace(new BattleEndingScreen(Context, ended));
            return;
        }
        // GeoscapeEventState::btnOkClick pushes the cutscene, then the sell screen with its storage warning for the first base, then the bonus and research articles; the last pushed shows first. The cutscene and
        // the articles are not ported (Phase 8): a named window stands in for each, in the same place, so the sequence is the articles' notice, the stores window and the cutscene's notice.
        if (result.Events.OfType<CampaignEventAcknowledged>().FirstOrDefault() is { } acknowledged)
        {
            if (acknowledged.Cutscene is not null) _steps.Insert(_index + 1, new(Window.Notice, FollowUpCode + ": " + Port("PORT_FOLLOW_UP_CUTSCENE", acknowledged.Cutscene)));
            if (acknowledged.StorageExceeded && Context.After!.FirstBaseId() is { } first)
                _steps.Insert(_index + 1, new(Window.Stores, Format(Context.Localize("STR_STORAGE_EXCEEDED"), Context.After.BaseName(first)), BaseId: first));
            if (acknowledged.BonusResearchName.Length != 0 || acknowledged.ResearchName.Length != 0) _steps.Insert(_index + 1, new(Window.Notice, FollowUpCode + ": " + Port("PORT_FOLLOW_UP_ARTICLES")));
        }
        Advance();
    }

    private bool EventGone() => Context.After!.EventWindows.QueryEventWindows().Count == 0;

    protected override bool Handle(in GameInputEvent input)
    {
        if (_index < 0 || _index >= _steps.Count) return false;
        if (Context.Queries.Busy)
        {
            // Every answer asks the host for more: it is given again when the command that runs is done.
            if (input.Kind is not (GameInputEventKind.PointerPressed or GameInputEventKind.KeyPressed) || input.IsRepeat) return false;
            Message = SessionReasons.CommandRunning;
            return true;
        }
        var buttons = Buttons();
        var (x, key) = (input.X, input.KeyCode);
        if (input.Kind == GameInputEventKind.PointerPressed)
        {
            if (input.PointerButton != 1 || input.Y < WindowY + ButtonsY || input.Y >= WindowY + ButtonsY + ButtonHeight) return false;
            foreach (var button in buttons.Where(button => x >= WindowX + button.X && x < WindowX + button.X + button.Width))
            {
                button.Act();
                return true;
            }
            return false;
        }
        if (input.Kind != GameInputEventKind.KeyPressed || input.IsRepeat) return false;
        if (Containment is { } view)
        {
            var rows = view.Aliens.Count;
            switch (input.KeyCode)
            {
                case KeyUp when rows != 0: _row = (_row + rows - 1) % rows; return true;
                case KeyDown when rows != 0: _row = (_row + 1) % rows; return true;
                case KeyRight when rows != 0: Select(view.Aliens[_row], 1); return true;
                case KeyLeft when rows != 0: Select(view.Aliens[_row], -1); return true;
                case GlobalKey when !Overcrowded: Message = GlobalCode; return true;
            }
            if (input.KeyCode == KeyEnter && !Overcrowded) return Act(buttons, 0);
            foreach (var button in buttons.Where(button => button.Key != 0 && button.Key == key)) return Act(buttons, buttons.IndexOf(button));
            return false;
        }
        return input.KeyCode is KeyEnter or KeyEscape && Act(buttons, 0);
    }

    private static bool Act(List<(string Label, int X, int Width, char Key, Action Act)> buttons, int index)
    {
        if (index < 0 || index >= buttons.Count) return false;
        buttons[index].Act();
        return true;
    }

    /// <summary>The arrows of a row: more or fewer of the alien selected, within what the stores hold.</summary>
    private void Select(ContainmentAlienRow row, int direction)
    {
        var count = Math.Clamp(_selected.GetValueOrDefault(row.Item) + direction, 0, row.Stored);
        if (count == 0) _selected.Remove(row.Item);
        else _selected[row.Item] = count;
        Message = "";
        if (Containment is { } view) Lines = [Format(Context.Localize("STR_SPACE_AVAILABLE"), (view.Available - (view.Used - Taken)).ToString(CultureInfo.InvariantCulture)),
            Format(Context.Localize("STR_SPACE_USED"), (view.Used - Taken).ToString(CultureInfo.InvariantCulture))];
    }

    protected override bool Poll()
    {
        // Nothing is asked of a host that runs a command, which another player may have sent in a battle that followed.
        if (Context.Queries.Busy) return false;
        // The sell screen of the stores window was closed: the sequence goes on, and its autosave waits for it.
        if (_waitingForBase && Context.Screens.Top == this)
        {
            _waitingForBase = false;
            Advance();
            return true;
        }
        // Another client answered the event window since it was drawn.
        if (Current == Window.Event && EventGone())
        {
            Advance();
            return true;
        }
        // A transfer (or another client's command) may have closed the decision since the window was drawn.
        if (Containment is null || _index < 0 || _index >= _steps.Count) return false;
        var step = _steps[_index];
        // The cheap question every frame: is the decision still open. The view (the item rules, the prices) is rebuilt now and then, for what another client or a transfer changed.
        var due = ++_polls % ContainmentRefreshFrames == 0;
        if (!Context.After!.Containment.IsPending(step.DecisionId) || due && !RefreshContainment(step))
        {
            Advance();
            return true;
        }
        return false;
    }

    private const int ContainmentRefreshFrames = 30;
    private int _polls;

    protected override void Draw()
    {
        if (_index < 0 || _index >= _steps.Count) return;
        Frame.FillRectangle(WindowX, WindowY, 320, 200, BattleUiContext.Color.Panel);
        if (Title.Length != 0) Text(Title, WindowX + 16, WindowY + 8, BattleUiContext.Color.Green);
        var y = 24;
        foreach (var line in Lines)
        {
            Text(line, WindowX + 16, WindowY + y);
            y += 8;
        }
        if (Containment is { } view)
        {
            for (var index = 0; index < view.Aliens.Count; index++)
            {
                var row = view.Aliens[index];
                var picked = _selected.GetValueOrDefault(row.Item);
                var text = (index == _row ? "> " : "  ") + Context.Localize(row.Item) + "  " + (row.Stored - picked).ToString(CultureInfo.InvariantCulture) + "/" +
                    row.Stored.ToString(CultureInfo.InvariantCulture) + "  " + row.Interrogated.ToString(CultureInfo.InvariantCulture) + (picked == 0 ? "" : "  -" + picked.ToString(CultureInfo.InvariantCulture));
                Text(text, WindowX + 16, WindowY + FirstRow + 8 * index, picked == 0 ? BattleUiContext.Color.White : BattleUiContext.Color.Orange);
            }
        }
        foreach (var button in Buttons())
        {
            DrawButton(WindowX + button.X, WindowY + ButtonsY, button.Width, ButtonHeight, button.Label, 2);
        }
        if (Message.Length != 0) Text(Message, WindowX + 16, WindowY + 164, BattleUiContext.Color.Orange);
    }
}
