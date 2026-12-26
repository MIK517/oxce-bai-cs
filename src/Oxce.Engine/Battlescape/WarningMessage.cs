using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>The reference's <c>WarningMessage</c>: a line over the battle's panel, on a background that darkens until the line goes.</summary>
public sealed class WarningMessage : Surface
{
    private const int FadeInterval = 50;
    private const int StepsPerTime = 12;

    private readonly Text _text;
    private readonly WidgetTimer _timer;
    private readonly Action _fadeStep;
    private byte _color;
    private int _fade;

    /// <param name="width">The size.</param>
    /// <param name="height">The size.</param>
    /// <param name="x">The position.</param>
    /// <param name="y">The position.</param>
    /// <param name="clock">The clock that the fading is timed by (<see cref="ScreenContext.Clock"/>).</param>
    public WarningMessage(int width, int height, int x, int y, Func<long> clock)
        : base(width, height, x, y)
    {
        _text = new Text(width, height);
        _text.SetHighContrast(true);
        _text.SetAlign(TextHorizontalAlign.Center);
        _text.SetVerticalAlign(TextVerticalAlign.Middle);
        _text.SetWordWrap(true);
        _timer = new WidgetTimer(FadeInterval, clock);
        _fadeStep = Fade;
        SetVisible(false);
    }

    /// <summary>What it says.</summary>
    public string Content => _text.Content;

    /// <summary>WarningMessage::setColor: the background's.</summary>
    public override void SetColor(byte color) => _color = color;

    public void SetTextColor(byte color) => _text.SetColor(color);

    public override void InitText(RuntimeFont big, RuntimeFont small, RuntimeLanguage language, UiOptions ui) => _text.InitText(big, small, language, ui);

    public override void SetPalette(IndexedPalette palette)
    {
        base.SetPalette(palette);
        _text.SetPalette(palette);
    }

    /// <summary>WarningMessage::showMessage; it goes after 0.6 seconds for each of <paramref name="time"/>.</summary>
    public void ShowMessage(string message, int time = 2)
    {
        _text.SetText(message);
        _fade = time * StepsPerTime;
        Invalidate();
        SetVisible(true);
        _timer.Start();
    }

    public override void Think() => _timer.Think(_fadeStep);

    public override void Draw()
    {
        base.Draw();
        DrawRect(0, 0, Width, Height, unchecked((byte)(_color + Math.Clamp(24 - _fade, 0, 12))));
        if (Buffer is { } buffer) _text.Blit(buffer);
    }

    private void Fade()
    {
        _fade--;
        Invalidate();
        if (_fade != 0) return;
        SetVisible(false);
        _timer.Stop();
    }
}
