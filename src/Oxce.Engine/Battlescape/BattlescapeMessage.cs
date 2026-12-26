using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The reference's <c>BattlescapeMessage</c>: what the map shows instead of the terrain while the other side moves out of sight, a window over the hidden movement's background with its text, and the bar that tells how far
/// the AI is. It lies in the middle above the panel.
/// </summary>
public sealed class BattlescapeMessage : Surface
{
    private const int BarX = 200, BarY = 20, BarWidth = 102, ThinkingAbove = 10;

    /// <summary>The height that the window has where there is room for it.</summary>
    private const int FullHeight = 200;

    private readonly ScreenContext _context;
    private readonly byte _hostile, _neutral;
    private readonly Surface[] _surfaces;
    private object? _language;
    private string? _background;

    internal BattlescapeMessage(ScreenContext context)
        : base(ScreenContext.OriginalWidth, FullHeight)
    {
        _context = context;
        var colors = context.Content.GetInterface("battlescape");
        // (Palette::blockOffset(0) - 1.)
        const byte border = byte.MaxValue;
        Window = new Window(null, Width, Height);
        Window.SetColor(border);
        Window.SetHighContrast(true);
        Text = new Text(Width, Height);
        Text.SetAlign(TextHorizontalAlign.Center);
        Text.SetVerticalAlign(TextVerticalAlign.Middle);
        Thinking = new Text(BarWidth, 9, BarX, BarY - ThinkingAbove);
        Thinking.SetAlign(TextHorizontalAlign.Center);
        Bar = new ProgressBar(BarWidth, 5, BarX, BarY);
        var color = unchecked((byte)(colors.GetElement("messageWindows").Color ?? 0));
        foreach (var text in new[] { Text, Thinking })
        {
            text.SetHighContrast(true);
            text.SetColor(color);
        }
        var bar = colors.GetElement("thinkingProgressBar");
        (_hostile, _neutral) = (unchecked((byte)(bar.Color ?? 0)), unchecked((byte)(bar.Color2 ?? 0)));
        Bar.SetBorderColor(unchecked((byte)(bar.Border ?? 0)));
        _surfaces = [Window, Text, Thinking, Bar];
    }

    public Window Window { get; }
    public Text Text { get; }
    public Text Thinking { get; }
    public ProgressBar Bar { get; }

    /// <summary>The window's place, for a base resolution and the panel's height (Map::setWidth and setHeight).</summary>
    public void Place(int width, int height, int panelHeight)
    {
        var visible = height - panelHeight;
        if (Math.Min(visible, FullHeight) is var fits && fits != Height)
        {
            SetHeight(fits);
            Window.SetHeight(fits);
            Text.SetHeight(fits);
        }
        SetX((width - Width) / 2);
        SetY(BattleUiContext.MessageY(height, panelHeight));
        Window.SetX(X);
        Window.SetY(Y);
        Text.SetX(X);
        Text.SetY(Y);
        Thinking.SetX(X + BarX);
        Thinking.SetY(Y + BarY - ThinkingAbove);
        Bar.SetX(X + BarX);
        Bar.SetY(Y + BarY);
    }

    /// <summary>Map::refreshAIProgress and refreshHiddenMovementBackground, with the texts in the language of now.</summary>
    public void Show(BattleFaction side, int progress, string background)
    {
        if (!ReferenceEquals(_language, _context.Language))
        {
            var language = _context.Language ?? throw new InvalidOperationException("The hidden movement's message needs a language.");
            _language = language;
            foreach (var text in new[] { Text, Thinking }) text.InitText(_context.Content.GetFont("FONT_BIG"), _context.Content.GetFont("FONT_SMALL"), language, _context.Ui);
            Text.SetBig();
            Text.SetText(language.GetString("STR_HIDDEN_MOVEMENT").Text);
            Thinking.SetText(language.GetString("STR_THINKING").Text);
        }
        if (_background != background)
        {
            Window.SetBackground(_context.Content.GetSurface(background));
            _background = background;
        }
        Bar.SetColor(side == BattleFaction.Neutral ? _neutral : _hostile);
        Bar.SetValue(progress);
        Thinking.SetVisible(!_context.Ui.HidesAiProgress);
        Bar.SetVisible(!_context.Ui.HidesAiProgress);
    }

    public override void Blit(IndexedSurface target)
    {
        foreach (var surface in _surfaces) surface.Blit(target);
    }
}
