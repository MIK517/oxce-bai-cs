using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary><c>DeleteGameState</c>: the question before a save is deleted, the only way a screen deletes one.</summary>
public sealed class DeleteGameState : ScreenState
{
    private const string Category = "saveMenus";

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application.</param>
    /// <param name="origin">The section of the game that opened it.</param>
    /// <param name="fileName">The save (<see cref="SaveEntry.FileName"/>).</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    public DeleteGameState(ScreenContext context, IGameApplication application, OptionsOrigin origin, string fileName, int? battleDepth = null)
        : base(context)
    {
        ArgumentNullException.ThrowIfNull(application);
        ArgumentNullException.ThrowIfNull(fileName);
        ToggleScreen();

        Window = new Window(this, 256, 100, 32, 50, WindowPopup.Both);
        Yes = new TextButton(60, 18, 60, 122);
        No = new TextButton(60, 18, 200, 122);
        Message = new Text(246, 32, 37, 70);

        SetInterface(Category, battleDepth: battleDepth);

        Add(Window, "confirmDelete", Category);
        Add(Yes, "confirmDelete", Category);
        Add(No, "confirmDelete", Category);
        Add(Message, "confirmDelete", Category);

        CenterAllSurfaces();

        SetWindowBackground(Window, Category);

        Yes.SetText(Tr("STR_YES").Text);
        Yes.OnMouseClick(_ => Delete());
        Yes.OnKeyboardPress(_ => Delete(), Context.Keys["keyOk"]);

        No.SetText(Tr("STR_NO").Text);
        No.OnMouseClick(_ => PopState());
        No.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);

        Message.SetAlign(TextHorizontalAlign.Center);
        Message.SetBig();
        Message.SetWordWrap(true);
        Message.SetText(Tr("STR_IS_IT_OK_TO_DELETE_THE_SAVED_GAME").Text);

        if (origin == OptionsOrigin.Battlescape) ApplyBattlescapeTheme(Category);

        void Delete()
        {
            PopState();
            if (!application.Saves.Delete(fileName))
                Context.Screens!.Push(ErrorMessageState.ForMenu(Context, Tr("STR_DELETE_UNSUCCESSFUL").Text, Palette, origin));
        }
    }

    public Window Window { get; }

    public TextButton Yes { get; }

    public TextButton No { get; }

    public Text Message { get; }
}
