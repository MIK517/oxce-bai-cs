using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary><c>ConfirmLoadState</c>: whether to load a save that was made with mods that are not active.</summary>
public sealed class ConfirmLoadState : ScreenState
{
    private const string Category = "saveMenus";

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application.</param>
    /// <param name="origin">The section of the game that opened it.</param>
    /// <param name="fileName">The save (<see cref="SaveEntry.FileName"/>).</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    public ConfirmLoadState(ScreenContext context, IGameApplication application, OptionsOrigin origin, string fileName, int? battleDepth = null)
        : base(context)
    {
        ArgumentNullException.ThrowIfNull(application);
        ArgumentNullException.ThrowIfNull(fileName);
        ToggleScreen();

        Window = new Window(this, 216, 100, 52, 50, WindowPopup.Both);
        Yes = new TextButton(50, 20, 70, 120);
        No = new TextButton(50, 20, 200, 120);
        Message = new Text(204, 58, 58, 60);

        SetInterface(Category, battleDepth: battleDepth);

        Add(Window, "confirmLoad", Category);
        Add(Yes, "confirmLoad", Category);
        Add(No, "confirmLoad", Category);
        Add(Message, "confirmLoad", Category);

        CenterAllSurfaces();

        SetWindowBackground(Window, Category);

        Yes.SetText(Tr("STR_YES").Text);
        Yes.OnMouseClick(_ => Load());
        Yes.OnKeyboardPress(_ => Load(), Context.Keys["keyOk"]);

        No.SetText(Tr("STR_NO").Text);
        No.OnMouseClick(_ => PopState());
        No.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);

        Message.SetAlign(TextHorizontalAlign.Center);
        Message.SetBig();
        Message.SetWordWrap(true);
        Message.SetText(Tr("STR_MISSING_CONTENT_PROMPT").Text);

        if (origin == OptionsOrigin.Battlescape) ApplyBattlescapeTheme(Category);

        void Load()
        {
            PopState();
            Context.Screens!.Push(new LoadGameState(Context, application, origin, fileName, Palette));
        }
    }

    public Window Window { get; }

    public TextButton Yes { get; }

    public TextButton No { get; }

    public Text Message { get; }
}
