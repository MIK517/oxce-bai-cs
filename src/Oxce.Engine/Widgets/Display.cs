using Oxce.Core.Options;

namespace Oxce.Engine.Widgets;

/// <summary>Options.h's <c>ScaleType</c>: the <c>geoscapeScale</c> and <c>battlescapeScale</c> option values.</summary>
public enum DisplayScaleType
{
    Original = 0,
    Scale15X = 1,
    Scale2X = 2,
    ScreenDiv3 = 3,
    ScreenDiv2 = 4,
    Screen = 5,
    ScreenDiv4 = 6,
    ScreenDiv5 = 7,
    ScreenDiv6 = 8,
    ScreenDiv8 = 9,
    ScreenDiv10 = 10,
}

/// <summary>The display options <c>Screen</c> reads (Options.cpp), taken from the user options.</summary>
public sealed record DisplaySettings
{
    public int DisplayWidth { get; init; } = 640;

    public int DisplayHeight { get; init; } = 400;

    public bool Fullscreen { get; init; }

    public bool Borderless { get; init; }

    public bool AllowResize { get; init; }

    public bool KeepAspectRatio { get; init; } = true;

    public bool NonSquarePixelRatio { get; init; }

    public bool CursorInBlackBandsInFullscreen { get; init; }

    public bool CursorInBlackBandsInWindow { get; init; } = true;

    public bool CursorInBlackBandsInBorderlessWindow { get; init; }

    public int GeoscapeScale { get; init; }

    public int BattlescapeScale { get; init; }

    public static DisplaySettings FromOptions(UserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new DisplaySettings
        {
            DisplayWidth = options.GetInt("displayWidth"),
            DisplayHeight = options.GetInt("displayHeight"),
            Fullscreen = options.GetBool("fullscreen"),
            Borderless = options.GetBool("borderless"),
            AllowResize = options.GetBool("allowResize"),
            KeepAspectRatio = options.GetBool("keepAspectRatio"),
            NonSquarePixelRatio = options.GetBool("nonSquarePixelRatio"),
            CursorInBlackBandsInFullscreen = options.GetBool("cursorInBlackBandsInFullscreen"),
            CursorInBlackBandsInWindow = options.GetBool("cursorInBlackBandsInWindow"),
            CursorInBlackBandsInBorderlessWindow = options.GetBool("cursorInBlackBandsInBorderlessWindow"),
            GeoscapeScale = options.GetInt("geoscapeScale"),
            BattlescapeScale = options.GetInt("battlescapeScale"),
        };
    }
}

/// <summary>
/// The reference's <c>Screen</c> without its SDL surfaces: the base resolution (<c>Options::baseXResolution</c> and
/// <c>baseYResolution</c>, which <see cref="ScreenContext.BaseWidth"/> and <see cref="ScreenContext.BaseHeight"/> follow
/// on every <see cref="ResetDisplay"/>), the geoscape's and battlescape's bases (<c>updateScale</c>), and the scale of the
/// base frame to the window with its black bands (<c>resetDisplay</c>), which the host draws by and maps the mouse with.
/// </summary>
public sealed class Display
{
    private readonly ScreenContext _context;

    /// <summary>main.cpp: the base resolution starts as the display's size. The display becomes the context's.</summary>
    public Display(ScreenContext context, DisplaySettings settings)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _context.Display = this;
        Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        BaseWidth = settings.DisplayWidth;
        BaseHeight = settings.DisplayHeight;
        ResetDisplay();
    }

    /// <summary>The options; <c>displayWidth</c> and <c>displayHeight</c> are the window's size after a reset.</summary>
    public DisplaySettings Settings { get; set; }

    /// <summary>Options::baseXResolution.</summary>
    public int BaseWidth { get; set; }

    /// <summary>Options::baseYResolution.</summary>
    public int BaseHeight { get; set; }

    /// <summary>
    /// Options::baseXGeoscape and baseYGeoscape. The reference's are zero until StartState applies the scale; the port starts
    /// them at 320x200, which no state reads before that.
    /// </summary>
    public (int Width, int Height) GeoscapeBase { get; set; } = (ScreenContext.OriginalWidth, ScreenContext.OriginalHeight);

    /// <summary>Options::baseXBattlescape and baseYBattlescape.</summary>
    public (int Width, int Height) BattlescapeBase { get; set; } = (ScreenContext.OriginalWidth, ScreenContext.OriginalHeight);

    /// <summary>The frame's size the last reset took from the base resolution (<c>Screen::_baseWidth</c>, <c>_baseHeight</c>).</summary>
    public int FrameWidth { get; private set; }

    public int FrameHeight { get; private set; }

    public double ScaleX { get; private set; } = 1;

    public double ScaleY { get; private set; } = 1;

    public int TopBlackBand { get; private set; }

    public int BottomBlackBand { get; private set; }

    public int LeftBlackBand { get; private set; }

    public int RightBlackBand { get; private set; }

    /// <summary>Screen::getCursorTopBlackBand: the band the mouse position is taken from, 0 unless the cursor may enter the bands.</summary>
    public int CursorTopBlackBand { get; private set; }

    public int CursorLeftBlackBand { get; private set; }

    /// <summary>
    /// Screen::updateScale: the base size a scale option gives for the display, never under 320x200; with
    /// <paramref name="change"/> the base resolution takes it.
    /// </summary>
    public (int Width, int Height) UpdateScale(int type, bool change)
    {
        var size = ScaleSize(type, Settings.DisplayWidth, Settings.DisplayHeight, Settings.NonSquarePixelRatio);
        if (change && (BaseWidth != size.Width || BaseHeight != size.Height))
        {
            BaseWidth = size.Width;
            BaseHeight = size.Height;
        }
        return size;
    }

    /// <summary><see cref="UpdateScale"/> of the geoscape's scale into <see cref="GeoscapeBase"/>.</summary>
    public void UpdateGeoscapeScale(bool change) => GeoscapeBase = UpdateScale(Settings.GeoscapeScale, change);

    /// <summary><see cref="UpdateScale"/> of the battlescape's scale into <see cref="BattlescapeBase"/>.</summary>
    public void UpdateBattlescapeScale(bool change) => BattlescapeBase = UpdateScale(Settings.BattlescapeScale, change);

    /// <summary>Screen::updateScale's size, without the options.</summary>
    public static (int Width, int Height) ScaleSize(int type, int displayWidth, int displayHeight, bool nonSquarePixelRatio)
    {
        var pixelRatioY = nonSquarePixelRatio ? 1.2 : 1.0;
        // The reference assigns the doubles to ints, truncating.
        var (width, height) = (DisplayScaleType)type switch
        {
            DisplayScaleType.Scale15X => ((int)(ScreenContext.OriginalWidth * 1.5), (int)(ScreenContext.OriginalHeight * 1.5)),
            DisplayScaleType.Scale2X => (ScreenContext.OriginalWidth * 2, ScreenContext.OriginalHeight * 2),
            DisplayScaleType.ScreenDiv10 => Divided(10.0),
            DisplayScaleType.ScreenDiv8 => Divided(8.0),
            DisplayScaleType.ScreenDiv6 => Divided(6.0),
            DisplayScaleType.ScreenDiv5 => Divided(5.0),
            DisplayScaleType.ScreenDiv4 => Divided(4.0),
            DisplayScaleType.ScreenDiv3 => Divided(3.0),
            DisplayScaleType.ScreenDiv2 => Divided(2.0),
            DisplayScaleType.Screen => (displayWidth, (int)(displayHeight / pixelRatioY)),
            _ => (ScreenContext.OriginalWidth, ScreenContext.OriginalHeight),
        };
        return (Math.Max(width, ScreenContext.OriginalWidth), Math.Max(height, ScreenContext.OriginalHeight));

        (int, int) Divided(double divisor) => ((int)(displayWidth / divisor), (int)(displayHeight / pixelRatioY / divisor));
    }

    /// <summary>
    /// Screen::resetDisplay without the video mode: the frame takes the base resolution (and the screen context with it),
    /// the scale is the window's size over it, and with <c>keepAspectRatio</c> the wider side gets black bands, which the
    /// cursor enters when the window mode's option allows it (the scale of that side then the other's).
    /// </summary>
    public void ResetDisplay()
    {
        var settings = Settings;
        FrameWidth = BaseWidth;
        FrameHeight = BaseHeight;
        _context.BaseWidth = BaseWidth;
        _context.BaseHeight = BaseHeight;
        var width = settings.DisplayWidth;
        var height = settings.DisplayHeight;
        ScaleX = width / (double)FrameWidth;
        ScaleY = height / (double)FrameHeight;
        var pixelRatioY = settings.NonSquarePixelRatio && !settings.AllowResize ? 1.2 : 1.0;
        var cursorInBlackBands = !settings.KeepAspectRatio ? false
            : settings.Fullscreen ? settings.CursorInBlackBandsInFullscreen
            : !settings.Borderless ? settings.CursorInBlackBandsInWindow
            : settings.CursorInBlackBandsInBorderlessWindow;

        if (ScaleX > ScaleY && settings.KeepAspectRatio)
        {
            var targetWidth = (int)Math.Floor(ScaleY * FrameWidth);
            TopBlackBand = BottomBlackBand = 0;
            LeftBlackBand = Math.Max((width - targetWidth) / 2, 0);
            RightBlackBand = width - targetWidth - LeftBlackBand;
            CursorTopBlackBand = 0;
            if (cursorInBlackBands)
            {
                ScaleX = ScaleY;
                CursorLeftBlackBand = LeftBlackBand;
            }
            else
            {
                CursorLeftBlackBand = 0;
            }
        }
        else if (ScaleY > ScaleX && settings.KeepAspectRatio)
        {
            var targetHeight = (int)Math.Floor(ScaleX * FrameHeight * pixelRatioY);
            TopBlackBand = Math.Max((height - targetHeight) / 2, 0);
            BottomBlackBand = Math.Max(height - targetHeight - TopBlackBand, 0);
            LeftBlackBand = RightBlackBand = 0;
            CursorLeftBlackBand = 0;
            if (cursorInBlackBands)
            {
                ScaleY = ScaleX;
                CursorTopBlackBand = TopBlackBand;
            }
            else
            {
                CursorTopBlackBand = 0;
            }
        }
        else
        {
            TopBlackBand = BottomBlackBand = LeftBlackBand = RightBlackBand = CursorTopBlackBand = CursorLeftBlackBand = 0;
        }
    }

    /// <summary>
    /// Where the host draws the frame in the window (Screen::flip's blit between the bands): the left and top bands, and
    /// the window's size less the bands. The host draws by this instead of its own letterbox.
    /// </summary>
    public (int X, int Y, int Width, int Height) Destination => (
        LeftBlackBand,
        TopBlackBand,
        Settings.DisplayWidth - LeftBlackBand - RightBlackBand,
        Settings.DisplayHeight - TopBlackBand - BottomBlackBand);

    /// <summary>
    /// Action's <c>setMouseAction</c> and <c>getAbsoluteXMouse</c>/<c>getAbsoluteYMouse</c>: a window position less the
    /// cursor's band, over the scale, in the frame's logical coordinates.
    /// </summary>
    public (double X, double Y) ToLogical(int windowX, int windowY) =>
        ((windowX - CursorLeftBlackBand) / ScaleX, (windowY - CursorTopBlackBand) / ScaleY);

    /// <summary>
    /// Game::run's <c>SDL_VIDEORESIZE</c> with <c>allowResize</c>: the display takes the new size (never under 320x200),
    /// the battlescape's and geoscape's bases are recomputed without changing the base resolution, each state from the
    /// bottom is resized (a state may change the base resolution and the deltas for those above it), and the display reset.
    /// The host skips the first resize event at start, as the reference's <c>startupEvent</c> does.
    /// </summary>
    public void Resize(int windowWidth, int windowHeight, IEnumerable<ScreenState> statesFromBottom)
    {
        ArgumentNullException.ThrowIfNull(statesFromBottom);
        if (!Settings.AllowResize) return;
        Settings = Settings with
        {
            DisplayWidth = Math.Max(ScreenContext.OriginalWidth, windowWidth),
            DisplayHeight = Math.Max(ScreenContext.OriginalHeight, windowHeight),
        };
        int deltaX = 0, deltaY = 0;
        UpdateBattlescapeScale(change: false);
        UpdateGeoscapeScale(change: false);
        foreach (var state in statesFromBottom) state.Resize(ref deltaX, ref deltaY);
        ResetDisplay();
    }
}
