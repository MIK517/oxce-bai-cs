using Oxce.Engine.Input;
using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary><c>OptionsDefaultsState</c>: asks before every option goes back to its default, which is applied as the page's OK does.</summary>
public sealed class OptionsDefaultsState : ScreenState
{
    private const string Category = OptionsBaseState.Category;

    /// <param name="context">The screen context.</param>
    /// <param name="page">The options page below.</param>
    public OptionsDefaultsState(ScreenContext context, OptionsBaseState page)
        : base(context)
    {
        ArgumentNullException.ThrowIfNull(page);
        ToggleScreen();

        Window = new Window(this, 256, 100, 32, 50, WindowPopup.Both);
        Yes = new TextButton(60, 18, 60, 122);
        No = new TextButton(60, 18, 200, 122);
        Title = new Text(246, 32, 37, 70);

        SetInterface(Category, battleDepth: page.BattleDepth);

        Add(Window, "confirmDefaults", Category);
        Add(Yes, "confirmDefaults", Category);
        Add(No, "confirmDefaults", Category);
        Add(Title, "confirmDefaults", Category);

        CenterAllSurfaces();

        SetWindowBackground(Window, Category);

        Yes.SetText(Tr("STR_YES").Text);
        Yes.OnMouseClick(_ => Restore());
        Yes.OnKeyboardPress(_ => Restore(), Context.Keys["keyOk"]);

        No.SetText(Tr("STR_NO").Text);
        No.OnMouseClick(_ => PopState());
        No.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);

        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetBig();
        Title.SetWordWrap(true);
        Title.SetText(Tr("STR_RESTORE_DEFAULTS_QUESTION").Text);

        if (page.Origin == OptionsOrigin.Battlescape) ApplyBattlescapeTheme(Category);

        void Restore()
        {
            page.Application.Options.RestoreDefaults(developer: (Context.Modifiers & InputKeyModifiers.Control) != 0);
            PopState();
            page.Apply();
        }
    }

    public Window Window { get; }

    public TextButton Yes { get; }

    public TextButton No { get; }

    public Text Title { get; }
}
