using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;

namespace Oxce.Engine.Menus;

/// <summary>
/// <c>NewGameState</c>: the difficulty of a new campaign. What <c>btnOkClick</c> does with the first base's site and name is the
/// geoscape's (its client) and the campaign's. The ironman button opens a message with its refusal until the campaign can be saved.
/// </summary>
public sealed class NewGameState : ScreenState
{
    public const string IronmanCode = "menu.ironman-unsupported (Phase 8 branch 2 S8, ListSaveState)";

    private const string Category = "newGameMenu";

    private readonly IGameApplication _application;
    private readonly WidgetGroup<TextButton> _difficulty = new();

    public NewGameState(ScreenContext context, IGameApplication application)
        : base(context)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        Window = new Window(this, 192, 180, 64, 10, WindowPopup.Vertical);
        Difficulties =
        [
            new TextButton(160, 18, 80, 32),
            new TextButton(160, 18, 80, 52),
            new TextButton(160, 18, 80, 72),
            new TextButton(160, 18, 80, 92),
            new TextButton(160, 18, 80, 112),
        ];
        Ironman = new ToggleTextButton(78, 18, 80, 138);
        Ok = new TextButton(78, 16, 80, 164);
        Cancel = new TextButton(78, 16, 162, 164);
        Title = new Text(192, 9, 64, 20);
        IronmanText = new Text(90, 24, 162, 135);

        var start = _application.StartingDifficulty;
        _difficulty.Selected = Difficulties[start >= 0 && start < Difficulties.Count ? start : 0];

        SetInterface(Category);

        Add(Window, "window", Category);
        foreach (var button in Difficulties) Add(button, "button", Category);
        Add(Ironman, "ironman", Category);
        Add(Ok, "button", Category);
        Add(Cancel, "button", Category);
        Add(Title, "text", Category);
        Add(IronmanText, "ironman", Category);

        CenterAllSurfaces();

        SetWindowBackground(Window, Category);

        string[] names = ["STR_1_BEGINNER", "STR_2_EXPERIENCED", "STR_3_VETERAN", "STR_4_GENIUS", "STR_5_SUPERHUMAN"];
        for (var index = 0; index < names.Length; index++)
        {
            Difficulties[index].SetText(Tr(names[index]).Text);
            Difficulties[index].SetGroup(_difficulty);
        }

        Ironman.SetText(Tr("STR_IRONMAN").Text);
        // Any button toggles it, so any is refused.
        Ironman.OnMouseClick(_ =>
        {
            Ironman.SetPressed(false);
            Context.Screens!.Push(ErrorMessageState.ForUnsupported(this, IronmanCode));
        }, 0);

        Ok.SetText(Tr("STR_OK").Text);
        Ok.OnMouseClick(_ => Start());
        Ok.OnKeyboardPress(_ => Start(), Context.Keys["keyOk"]);

        Cancel.SetText(Tr("STR_CANCEL").Text);
        Cancel.OnMouseClick(_ => PopState());
        Cancel.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);

        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetText(Tr("STR_SELECT_DIFFICULTY_LEVEL").Text);

        IronmanText.SetWordWrap(true);
        IronmanText.SetVerticalAlign(TextVerticalAlign.Middle);
        IronmanText.SetText(Tr("STR_IRONMAN_DESC").Text);
    }

    public Window Window { get; }

    /// <summary>The five difficulty buttons, beginner first.</summary>
    public IReadOnlyList<TextButton> Difficulties { get; }

    public ToggleTextButton Ironman { get; }

    public TextButton Ok { get; }

    public TextButton Cancel { get; }

    public Text Title { get; }

    public Text IronmanText { get; }

    /// <summary>The chosen difficulty.</summary>
    public CampaignDifficulty Difficulty
    {
        get
        {
            for (var index = 0; index < Difficulties.Count; index++)
                if (ReferenceEquals(_difficulty.Selected, Difficulties[index])) return (CampaignDifficulty)index;
            return CampaignDifficulty.Beginner;
        }
    }

    private void Start()
    {
        if (_application.StartCampaign(Difficulty) is { } failure)
            Context.Screens!.Push(ErrorMessageState.ForMenu(Context, failure, Palette));
    }
}
