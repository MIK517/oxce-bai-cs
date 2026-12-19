using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Engine.Widgets;

/// <summary>Window.h's WindowPopup: which way a window grows when it opens.</summary>
public enum WindowPopup { None, Horizontal, Vertical, Both }

/// <summary>
/// The reference's <c>Window</c> (Window.cpp): a shaded border around a background image that stays aligned to the
/// screen's top-left corner, and the popup animation that hides the state's other surfaces while the window grows.
/// </summary>
public class Window : Surface
{
    /// <summary>Window::POPUP_SPEED: the share of the size the window grows by each timer step.</summary>
    public const double PopupSpeed = 0.05;

    private readonly ScreenState? _state;
    private readonly WidgetTimer _timer;
    private readonly bool _screen;
    private RuntimeImage? _background;
    private int _dx;
    private int _dy;
    private bool _contrast;
    private bool _thinBorder;
    private byte _innerColor;
    private bool _mute;

    /// <summary>
    /// Window::Window. A popup hides the window, starts its timer and takes the state's full-screen flag away until it
    /// ends; it needs <paramref name="state"/>, which the reference dereferences then.
    /// </summary>
    public Window(ScreenState? state, int width, int height, int x = 0, int y = 0, WindowPopup popup = WindowPopup.None)
        : base(width, height, x, y)
    {
        _state = state;
        _dx = -x;
        _dy = -y;
        Popup = popup;
        _timer = new WidgetTimer(10, state is null ? static () => Environment.TickCount64 : () => state.Context.Clock());
        if (popup == WindowPopup.None)
        {
            PopupStep = 1.0;
            return;
        }
        ArgumentNullException.ThrowIfNull(state);
        Hidden = true;
        _timer.Start();
        _screen = state.IsScreen;
        if (_screen) state.ToggleScreen();
    }

    public WindowPopup Popup { get; }

    /// <summary>How far the popup has grown, 0 to 1.</summary>
    public double PopupStep { get; private set; }

    public RuntimeImage? Background => _background;

    /// <summary>Window::getColor: the border's middle colour.</summary>
    public byte Color { get; private set; }

    public void SetBackground(RuntimeImage? background)
    {
        _background = background;
        Invalidate();
    }

    public override void SetColor(byte color)
    {
        Color = color;
        Invalidate();
    }

    public override void SetHighContrast(bool contrast)
    {
        _contrast = contrast;
        Invalidate();
    }

    /// <summary>State::applyBattlescapeTheme: a window takes the theme's background.</summary>
    public override void ApplyBattlescapeTheme(RuntimeInterfaceElement element, Func<RuntimeImage> background)
    {
        ArgumentNullException.ThrowIfNull(background);
        SetBackground(background());
    }

    /// <summary>Window::setDX: the background's horizontal offset (minus the window's first position).</summary>
    public void SetDX(int dx) => _dx = dx;

    public void SetDY(int dy) => _dy = dy;

    public void SetThinBorder() => _thinBorder = true;

    public void SetInnerColor(byte innerColor) => _innerColor = innerColor;

    /// <summary>The inner fill's colour (0 for none).</summary>
    public byte InnerColor => _innerColor;

    /// <summary>Window::mute: no popup sound, as when the state plays its own.</summary>
    public void Mute() => _mute = true;

    /// <summary>Window::think: a hidden popup hides the state's surfaces and shows itself, then the timer runs.</summary>
    public override void Think()
    {
        if (Hidden && PopupStep < 1.0)
        {
            _state!.HideAll();
            Hidden = false;
        }
        _timer.Think(Step);
    }

    /// <summary>Window::popup: one step of the animation; the last shows the state's surfaces again.</summary>
    private void Step()
    {
        if (!_mute && PopupStep == 0.0) _state?.Context.WindowPopupSound?.Invoke();
        if (PopupStep < 1.0)
        {
            PopupStep += PopupSpeed;
        }
        else
        {
            if (_screen) _state!.ToggleScreen();
            _state!.ShowAll();
            PopupStep = 1.0;
            _timer.Stop();
        }
        Invalidate();
    }

    /// <summary>
    /// Window::draw: five rectangles shading the border inward (a thin border's own pattern), the inner colour, and
    /// the background cropped to the inside at the window's place on the screen.
    /// </summary>
    public override void Draw()
    {
        base.Draw();
        int x, y, w, h;
        if (Popup is WindowPopup.Horizontal or WindowPopup.Both)
        {
            x = (int)((Width - Width * PopupStep) / 2);
            w = (int)(Width * PopupStep);
        }
        else
        {
            x = 0;
            w = Width;
        }
        if (Popup is WindowPopup.Vertical or WindowPopup.Both)
        {
            y = (int)((Height - Height * PopupStep) / 2);
            h = (int)(Height * PopupStep);
        }
        else
        {
            y = 0;
            h = Height;
        }

        var mul = _contrast ? 2 : 1;
        var color = unchecked((byte)(Color + 3 * mul));
        if (_thinBorder)
        {
            color = unchecked((byte)(Color + 1 * mul));
            for (var i = 0; i < 5; i++)
            {
                DrawRect(x, y, w, h, color);
                if (i % 2 == 0)
                {
                    x++;
                    y++;
                }
                // SDL_Rect's Uint16 sizes: a window too small for the thin border wraps and fills to the edge.
                w = (ushort)(w - 1);
                h = (ushort)(h - 1);
                switch (i)
                {
                    case 0:
                        color = unchecked((byte)(Color + 5 * mul));
                        SetPixel(w, 0, color);
                        break;
                    case 1:
                        color = unchecked((byte)(Color + 2 * mul));
                        break;
                    case 2:
                        color = unchecked((byte)(Color + 4 * mul));
                        SetPixel(w + 1, 1, color);
                        break;
                    case 3:
                        color = unchecked((byte)(Color + 3 * mul));
                        break;
                }
            }
        }
        else
        {
            for (var i = 0; i < 5; i++)
            {
                DrawRect(x, y, w, h, color);
                color = unchecked((byte)(i < 2 ? color - mul : color + mul));
                x++;
                y++;
                w = w >= 2 ? w - 2 : 1;
                h = h >= 2 ? h - 2 : 1;
            }
            if (_innerColor != 0) DrawRect(x, y, w, h, _innerColor);
        }

        if (_background is not null) BlitCrop(_background, x - _dx, y - _dy, w, h, x, y);
    }

    /// <summary>
    /// SurfaceCrop::blit: the image's rectangle (the whole image when both sizes are 0), clipped to the image, drawn
    /// at the position with colour 0 transparent.
    /// </summary>
    private void BlitCrop(RuntimeImage image, int cropX, int cropY, int cropWidth, int cropHeight, int x, int y)
    {
        var buffer = Buffer;
        if (buffer is null) return;
        if (cropWidth == 0 && cropHeight == 0)
        {
            (cropX, cropY, cropWidth, cropHeight) = (0, 0, image.Width, image.Height);
        }
        var left = Math.Max(cropX, 0);
        var top = Math.Max(cropY, 0);
        var right = Math.Min(cropX + cropWidth, image.Width);
        var bottom = Math.Min(cropY + cropHeight, image.Height);
        for (var sy = top; sy < bottom; sy++)
        {
            var ty = y + sy - cropY;
            if ((uint)ty >= (uint)Height) continue;
            for (var sx = left; sx < right; sx++)
            {
                var tx = x + sx - cropX;
                var pixel = image.GetPixel(sx, sy);
                if (pixel != 0 && (uint)tx < (uint)Width) buffer.SetPixel(tx, ty, pixel);
            }
        }
    }
}
