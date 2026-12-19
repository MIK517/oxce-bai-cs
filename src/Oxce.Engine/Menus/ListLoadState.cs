using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary>
/// <c>ListLoadState</c>: the saves to load. A save with a mod that is not active is asked about first. Opened for the command
/// line's <c>-load</c> or <c>-continue</c> it hides itself and loads at once; after a failure or a No it shows the list.
/// </summary>
public sealed class ListLoadState : ListGamesState
{
    public const string OriginalCode = "menu.original-saves-unsupported (Phase 8 branch 13, ListLoadOriginalState)";

    private LoadRequest _request;

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application.</param>
    /// <param name="origin">The section of the game that opened it.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    /// <param name="request">What the command line asked the main menu to load.</param>
    public ListLoadState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth = null, LoadRequest request = LoadRequest.None)
        : base(context, application, origin, firstValidRow: 0, automatic: true, battleDepth)
    {
        _request = request;
        Original = new TextButton(80, 16, 60, 172);
        Cancel.SetX(180);

        Add(Original, "button", Category);

        Title.SetText(Tr("STR_SELECT_GAME_TO_LOAD").Text);

        Original.SetText(Tr("STR_ORIGINAL_XCOM").Text);
        Original.OnMouseClick(_ => Context.Screens!.Push(ErrorMessageState.ForUnsupported(this, OriginalCode, Origin)));

        CenterAllSurfaces();
    }

    public TextButton Original { get; }

    public override void Init()
    {
        base.Init();
        var request = _request;
        _request = LoadRequest.None;
        if (request == LoadRequest.CommandLineFile)
        {
            // Without the checks and the question.
            Hide();
            Context.Screens!.Push(new LoadGameState(Context, Application, Origin, fileName: null, Palette));
        }
        else if (request == LoadRequest.Newest && SaveList.Newest(Saves) is { } newest)
        {
            Hide();
            Load(newest);
        }
    }

    protected override void PressRow(InterfaceAction action)
    {
        base.PressRow(action);
        if (action.Button == InteractiveSurface.LeftButton && SaveAt(List.SelectedRow) is { } save) Load(save);
    }

    // The window's popup, which has not begun, shows the surfaces again once this screen is the top.
    private void Hide()
    {
        ToggleScreen();
        HideAll();
    }

    private void Load(SaveEntry save) => Context.Screens!.Push(save.ModIds.All(Application.IsModActive)
        ? new LoadGameState(Context, Application, Origin, save.FileName, Palette)
        : new ConfirmLoadState(Context, Application, Origin, save.FileName, BattleDepth));
}
