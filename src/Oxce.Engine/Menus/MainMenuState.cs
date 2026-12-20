using Oxce.Core.Text;
using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary><c>GoToMainMenuState</c>: takes the geoscape's base resolution and opens the main menu in its place.</summary>
public sealed class GoToMainMenuState(ScreenContext context, IGameApplication application) : ScreenState(context)
{
    public override void Init()
    {
        var display = Context.Display ?? throw new InvalidOperationException("The main menu needs the application's display.");
        display.UpdateGeoscapeScale(change: true);
        display.ResetDisplay();
        Context.Screens!.SetState(new MainMenuState(Context, application));
    }
}

/// <summary>
/// <c>MainMenuState</c>. The update check and its button are the updater's (Phase 8 branch 12), so the button stays hidden; the
/// check that the data folders are not too old, which the reference makes while it is, is here. A button whose screen a later
/// slice or branch ports opens a message with its refusal.
/// </summary>
public sealed class MainMenuState : ScreenState
{
    public const string NewBattleCode = "menu.new-battle-unsupported (Phase 8 branch 11, NewBattleState)";
    public const string ModsCode = "menu.mods-unsupported (Phase 8 branch 2 S14, ModListState)";

    private const string Category = "mainMenu";

    /// <summary>The data folders' warning: hardcoded, readable in both games' palettes.</summary>
    private const byte ProblemColor = 81;

    private readonly IGameApplication _application;

    public MainMenuState(ScreenContext context, IGameApplication application)
        : base(context)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        Window = new Window(this, 256, 160, 32, 20, WindowPopup.Both);
        NewGame = new TextButton(92, 20, 64, 90);
        NewBattle = new TextButton(92, 20, 164, 90);
        Load = new TextButton(92, 20, 64, 118);
        Options = new TextButton(92, 20, 164, 118);
        Mods = new TextButton(92, 20, 64, 146);
        Quit = new TextButton(92, 20, 164, 146);
        Update = new TextButton(72, 16, 209, 27);
        UpdateInfo = new Text(320, 17, 0, 11);
        Title = new Text(256, 30, 32, 45);

        SetInterface(Category);

        Add(Window, "window", Category);
        Add(NewGame, "button", Category);
        Add(NewBattle, "button", Category);
        Add(Load, "button", Category);
        Add(Options, "button", Category);
        Add(Mods, "button", Category);
        Add(Quit, "button", Category);
        Add(Update, "button", Category);
        Add(UpdateInfo, "text", Category);
        Add(Title, "text", Category);

        CenterAllSurfaces();

        SetWindowBackground(Window, Category);

        NewGame.SetText(Tr("STR_NEW_GAME").Text);
        NewGame.OnMouseClick(_ => Context.Screens!.Push(new NewGameState(Context, _application)));

        NewBattle.SetText(Tr("STR_NEW_BATTLE").Text);
        NewBattle.OnMouseClick(_ => Refuse(NewBattleCode));

        Load.SetText(Tr("STR_LOAD_SAVED_GAME").Text);
        Load.OnMouseClick(_ => OpenSaves(LoadRequest.None));

        Options.SetText(Tr("STR_OPTIONS").Text);
        Options.OnMouseClick(_ =>
        {
            _application.Options.Begin();
            Context.Screens!.Push(new OptionsVideoState(Context, _application, OptionsOrigin.Menu));
        });

        Mods.SetText(Tr("STR_MODS").Text);
        Mods.OnMouseClick(_ => Refuse(ModsCode));

        Quit.SetText(Tr("STR_QUIT").Text);
        Quit.OnMouseClick(_ => _application.Quit());

        Update.SetText(Tr("STR_UPDATE").Text);
        Update.SetVisible(false);

        UpdateInfo.SetAlign(TextHorizontalAlign.Center);
        UpdateInfo.SetWordWrap(true);
        UpdateInfo.SetText(Tr("STR_LATEST_VERSION_INFO").Text);
        UpdateInfo.SetVisible(false);

        var view = _application.OpenMainMenu();
        if (view.DataProblem is { } problem)
        {
            UpdateInfo.SetText(problem);
            UpdateInfo.SetColor(ProblemColor);
            UpdateInfo.SetVisible(true);
        }

        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetBig();
        Title.SetText(Tr("STR_OPENXCOM").Arg(view.MasterVersion).Text + (char)UnicodeText.SmallLine + view.Program);
    }

    public Window Window { get; }

    public TextButton NewGame { get; }

    public TextButton NewBattle { get; }

    public TextButton Load { get; }

    public TextButton Options { get; }

    public TextButton Mods { get; }

    public TextButton Quit { get; }

    public TextButton Update { get; }

    public Text UpdateInfo { get; }

    public Text Title { get; }

    /// <summary>A save the command line asked for is loaded as the Load button does.</summary>
    public override void Init()
    {
        base.Init();
        if (_application.TakeLoadRequest() is var request and not LoadRequest.None) OpenSaves(request);
    }

    /// <summary>The window's new size gives the geoscape's base a new one, which the menu follows.</summary>
    public override void Resize(ref int deltaX, ref int deltaY)
    {
        var display = Context.Display ?? throw new InvalidOperationException("The main menu needs the application's display.");
        (deltaX, deltaY) = (display.BaseWidth, display.BaseHeight);
        display.UpdateGeoscapeScale(change: true);
        (deltaX, deltaY) = (display.BaseWidth - deltaX, display.BaseHeight - deltaY);
        base.Resize(ref deltaX, ref deltaY);
    }

    private void OpenSaves(LoadRequest request) =>
        Context.Screens!.Push(new ListLoadState(Context, _application, OptionsOrigin.Menu, request: request));

    private void Refuse(string code) => Context.Screens!.Push(ErrorMessageState.ForUnsupported(this, code));
}
