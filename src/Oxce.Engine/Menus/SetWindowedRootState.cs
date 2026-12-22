using System.Globalization;
using Oxce.Core.Options;
using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary><c>SetWindowedRootState</c>: asks for the fixed position of the window, which the video page's button turns on.</summary>
public sealed class SetWindowedRootState : ScreenState
{
    private const string Category = OptionsBaseState.Category;

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application, whose options are being edited.</param>
    /// <param name="origin">The section of the game the options were opened from.</param>
    /// <param name="page">The video page, whose button is released by Cancel.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    public SetWindowedRootState(ScreenContext context, IGameApplication application, OptionsOrigin origin, OptionsVideoState page, int? battleDepth = null)
        : base(context)
    {
        ArgumentNullException.ThrowIfNull(application);
        ArgumentNullException.ThrowIfNull(page);
        ToggleScreen();

        Window = new Window(this, 216, 100, 52, 50, WindowPopup.Both);
        var title = new Text(206, 20, 57, 70);
        var titleX = new Text(160, 10, 25, 90);
        var titleY = new Text(160, 10, 25, 100);
        Ok = new TextButton(50, 20, 70, 120);
        Cancel = new TextButton(50, 20, 200, 120);
        PositionX = new TextEdit(this, 40, 10, 190, 90);
        PositionY = new TextEdit(this, 40, 10, 190, 100);

        SetInterface(Category, battleDepth: battleDepth);

        Add(Window, "confirmVideo", Category);
        Add(Ok, "confirmVideo", Category);
        Add(Cancel, "confirmVideo", Category);
        Add(title, "confirmVideo", Category);
        Add(titleX, "confirmVideo", Category);
        Add(titleY, "confirmVideo", Category);
        Add(PositionX, "confirmVideo", Category);
        Add(PositionY, "confirmVideo", Category);

        title.SetAlign(TextHorizontalAlign.Center);
        title.SetWordWrap(true);
        title.SetText(Tr("STR_DISPLAY_SET_WINDOW_POSITION").Text);

        titleX.SetAlign(TextHorizontalAlign.Right);
        titleX.SetWordWrap(true);
        titleX.SetText(Tr("STR_DISPLAY_WINDOW_POSITION_NEW_X").Text);

        titleY.SetAlign(TextHorizontalAlign.Right);
        titleY.SetWordWrap(true);
        titleY.SetText(Tr("STR_DISPLAY_WINDOW_POSITION_NEW_Y").Text);

        var options = application.Options;
        PositionX.SetText(options.Draft.GetInt("windowedModePositionX").ToString(CultureInfo.InvariantCulture));
        PositionX.Constraint = TextEditConstraint.Numeric;
        PositionY.SetText(options.Draft.GetInt("windowedModePositionY").ToString(CultureInfo.InvariantCulture));
        PositionY.Constraint = TextEditConstraint.Numeric;

        CenterAllSurfaces();

        SetWindowBackground(Window, Category);

        Ok.SetText(Tr("STR_OK").Text);
        Ok.OnMouseClick(_ => Apply());
        Ok.OnKeyboardPress(_ => Apply(), Context.Keys["keyOk"]);

        Cancel.SetText(Tr("STR_CANCEL").Text);
        Cancel.OnMouseClick(_ => Leave());
        Cancel.OnKeyboardPress(_ => Leave(), Context.Keys["keyCancel"]);

        if (origin == OptionsOrigin.Battlescape) ApplyBattlescapeTheme(Category);

        void Apply()
        {
            options.Set("rootWindowedMode", "true");
            SetPosition("windowedModePositionX", PositionX);
            SetPosition("windowedModePositionY", PositionY);
            PopState();
        }

        void SetPosition(string id, TextEdit edit) =>
            options.Set(id, ModUserOptions.ReadInteger(edit.Content).ToString(CultureInfo.InvariantCulture));

        void Leave()
        {
            page.RootWindowedMode.SetPressed(false);
            PopState();
        }
    }

    public Window Window { get; }

    public TextButton Ok { get; }

    public TextButton Cancel { get; }

    public TextEdit PositionX { get; }

    public TextEdit PositionY { get; }
}
