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

    /// <summary>The battle's information screens (the inventory, the medikit) are shown at 320x200.</summary>
    public bool MaximizeInfoScreens { get; init; }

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
            MaximizeInfoScreens = options.GetBool("maximizeInfoScreens"),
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

    /// <summary><c>Options::baseXResolution</c> and <c>baseYResolution</c> set to one of the bases, then <c>resetDisplay(false)</c>.</summary>
    public void UseBase(Func<Display, (int Width, int Height)> resolution)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        (BaseWidth, BaseHeight) = resolution(this);
        ResetDisplay();
    }

    /// <summary>
    /// <c>BattlescapeState::resize</c>'s base resolution, taken while the window is resized: the battlescape's when its scale divides
    /// the screen; null for the fixed scales, which keep the base they have.
    /// </summary>
    public (int Width, int Height)? ResizedBattlescapeBase => DividesScreen(Settings.BattlescapeScale) ? BattlescapeBase : null;

    /// <summary><c>BattlescapeState::resize</c>: the base resolution is <see cref="ResizedBattlescapeBase"/>, if there is one.</summary>
    /// <returns>How much wider and higher it is than before.</returns>
    internal (int X, int Y) ResizeBattlescape()
    {
        if (ResizedBattlescapeBase is not { } size) return (0, 0);
        var delta = (size.Width - BaseWidth, size.Height - BaseHeight);
        (BaseWidth, BaseHeight) = size;
        return delta;
    }

    /// <summary><c>GeoscapeState::resize</c>'s, by the same rule with the geoscape's scale; the state leaves the base alone while there is a battle.</summary>
    public (int Width, int Height)? ResizedGeoscapeBase => DividesScreen(Settings.GeoscapeScale) ? GeoscapeBase : null;

    private static bool DividesScreen(int scale) => (DisplayScaleType)scale is >= DisplayScaleType.ScreenDiv3 and <= DisplayScaleType.ScreenDiv10;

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
        FrameWidth = BaseWidth;
        FrameHeight = BaseHeight;
        _context.BaseWidth = BaseWidth;
        _context.BaseHeight = BaseHeight;
        var fit = Fit(Settings, FrameWidth, FrameHeight);
        (ScaleX, ScaleY) = (fit.ScaleX, fit.ScaleY);
        (TopBlackBand, BottomBlackBand, LeftBlackBand, RightBlackBand) = (fit.Top, fit.Bottom, fit.Left, fit.Right);
        (CursorTopBlackBand, CursorLeftBlackBand) = (fit.CursorTop, fit.CursorLeft);
    }

    /// <summary>
    /// Screen::resetDisplay's scale and bands for a frame of the given size in the window of <paramref name="settings"/>:
    /// the scale is the window's size over the frame, and with <c>keepAspectRatio</c> the wider side gets black bands,
    /// which the cursor enters when the window mode's option allows it (the scale of that side then the other's). The
    /// host fits ADR 0049's 640x400 legacy frame by the same rule.
    /// </summary>
    public static DisplayFit Fit(DisplaySettings settings, int frameWidth, int frameHeight)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameHeight);
        var width = settings.DisplayWidth;
        var height = settings.DisplayHeight;
        var scaleX = width / (double)frameWidth;
        var scaleY = height / (double)frameHeight;
        var pixelRatioY = settings.NonSquarePixelRatio && !settings.AllowResize ? 1.2 : 1.0;
        var cursorInBlackBands = !settings.KeepAspectRatio ? false
            : settings.Fullscreen ? settings.CursorInBlackBandsInFullscreen
            : !settings.Borderless ? settings.CursorInBlackBandsInWindow
            : settings.CursorInBlackBandsInBorderlessWindow;

        if (scaleX > scaleY && settings.KeepAspectRatio)
        {
            var targetWidth = (int)Math.Floor(scaleY * frameWidth);
            var left = Math.Max((width - targetWidth) / 2, 0);
            return cursorInBlackBands
                ? new DisplayFit(width, height, scaleY, scaleY, 0, 0, left, width - targetWidth - left, 0, left)
                : new DisplayFit(width, height, scaleX, scaleY, 0, 0, left, width - targetWidth - left, 0, 0);
        }
        if (scaleY > scaleX && settings.KeepAspectRatio)
        {
            var targetHeight = (int)Math.Floor(scaleX * frameHeight * pixelRatioY);
            var top = Math.Max((height - targetHeight) / 2, 0);
            var bottom = Math.Max(height - targetHeight - top, 0);
            return cursorInBlackBands
                ? new DisplayFit(width, height, scaleX, scaleX, top, bottom, 0, 0, top, 0)
                : new DisplayFit(width, height, scaleX, scaleY, top, bottom, 0, 0, 0, 0);
        }
        return new DisplayFit(width, height, scaleX, scaleY, 0, 0, 0, 0, 0, 0);
    }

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
    /// The reference skips the first resize event at start (<c>startupEvent</c>); SDL3 sends none, so nothing is skipped.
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

/// <summary>
/// A frame's scale and black bands in a window of <see cref="WindowWidth"/> x <see cref="WindowHeight"/>
/// (<see cref="Display.Fit"/>).
/// </summary>
public readonly record struct DisplayFit(
    int WindowWidth,
    int WindowHeight,
    double ScaleX,
    double ScaleY,
    int Top,
    int Bottom,
    int Left,
    int Right,
    int CursorTop,
    int CursorLeft)
{
    /// <summary>Where the host draws the frame in the window (Screen::flip's blit): between the bands.</summary>
    public (int X, int Y, int Width, int Height) Destination => (Left, Top, WindowWidth - Left - Right, WindowHeight - Top - Bottom);

    /// <summary>A window position less the cursor's band, over the scale, in the frame's coordinates.</summary>
    public (double X, double Y) ToFrame(int windowX, int windowY) => ((windowX - CursorLeft) / ScaleX, (windowY - CursorTop) / ScaleY);
}
