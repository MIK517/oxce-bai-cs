using Oxce.Engine.Widgets;

namespace Oxce.Engine.Battlescape;

/// <summary>What <c>ExtendedInventoryLinksState</c> and <c>ExtendedBattlescapeLinksState</c> have in common: a window with a title and ten buttons that stand for keys, the last of which closes it.</summary>
public abstract class ExtendedLinksWindow : ScreenState
{
    private const string Category = "oxceLinks";
    private const int ButtonCount = 10;

    private readonly TextButton[] _buttons;

    /// <param name="context">The screen context.</param>
    /// <param name="depth">The battle's depth, which picks the palette.</param>
    /// <param name="high">Whether the window has the height for all buttons.</param>
    private protected ExtendedLinksWindow(ScreenContext context, int depth, bool high)
        : base(context)
    {
        ToggleScreen();
        Window = new Window(this, 256, high ? 180 : 166, 32, high ? 10 : 24, WindowPopup.Both);
        Title = new Text(220, 17, 50, high ? 33 : 56);
        // From the top: two columns with oxceFatFingerLinks, else one.
        _buttons = [.. Enumerable.Range(0, ButtonCount).Select(place => Context.Ui.FatFingerLinks
            ? new TextButton(116, 25, place % 2 == 0 ? 44 : 161, 50 + place / 2 * 26) : new TextButton(220, 12, 50, 50 + place * 13))];

        SetInterface(Category, battleDepth: depth);

        Add(Window, "window", Category);
        Add(Title, "text", Category);
        Add(Ok, "button", Category);
        foreach (var button in _buttons.SkipLast(1)) Add(button, "button", Category);

        CenterAllSurfaces();

        Title.SetBig();
        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetText(Tr("STR_EXTENDED_LINKS").Text);

        Ok.SetText(Tr("STR_OK").Text);
        Ok.OnMouseClick(_ => PopState());
        Ok.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);

        // The background too, so the category's own (setWindowBackground) is never seen.
        ApplyBattlescapeTheme(Category);
    }

    public Window Window { get; }
    public Text Title { get; }
    public TextButton Ok => _buttons[^1];

    /// <summary>The button at a place from the top, which closes the window and then does what it stands for.</summary>
    private protected TextButton Link(int place, string text, Action? act, bool shown = true)
    {
        var button = _buttons[place];
        button.SetText(Tr(text).Text);
        button.SetVisible(shown);
        button.OnMouseClick(_ =>
        {
            PopState();
            act?.Invoke();
        });
        return button;
    }
}
