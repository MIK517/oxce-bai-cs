using System.Diagnostics;
using System.Runtime.InteropServices;
using Oxce.Engine;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Rendering;

namespace Oxce.Platform.Sdl;

/// <summary>
/// The SDL host of a <see cref="ScreenApp"/>: Game::run's loop and Screen::flip with SDL3. The window is opened and
/// changed by <see cref="ScreenApp.WindowMode"/> with the high-pixel-density flag, SDL3's text input on (SDL 1.2's
/// <c>SDL_EnableUNICODE</c>), the system cursor hidden for the game's and the mouse grabbed by
/// <see cref="ScreenApp.MouseCaptured"/>; each cycle begins the app's (with the mouse position for its refresh), hands
/// the events to the app, thinks and draws unless paused, and waits 1 ms, or 100 ms while slowed or paused; the frame goes into a
/// texture of its size, recreated when the size changes (the base resolution or the 640x400 legacy frame), drawn at
/// <see cref="ScreenApp.Placement"/> instead of SDL's letterbox.
/// </summary>
public sealed class SdlScreenHost : IGameHost
{
    private readonly ScreenApp _app;
    private readonly SdlWindowOptions _options;
    private int _presented;
    private int _undrawn;
    private bool _stale;
    private PresentedFrame _shown;
    private TimeSpan _presentation;
    private TimeSpan _longestPresentation;
    private TimeSpan _upload;
    private TimeSpan _longestUpload;

    public SdlScreenHost(ScreenApp app, SdlWindowOptions options)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _app = app;
        _options = options;
    }

    /// <summary>SDL_GetTicks, for <see cref="ScreenApp"/>'s clock; valid once the host has initialised SDL's video.</summary>
    public static uint Ticks() => unchecked((uint)SdlNative.SDL_GetTicks());

    /// <summary>Whether the game asked to quit (Game::quit), read at the start of each cycle.</summary>
    public Func<bool>? ExitRequested { get; init; }

    /// <summary>Called once the window is open and its size is the display's, before the first cycle: a state that takes a base resolution is opened here.</summary>
    public Action? WindowOpened { get; init; }

    /// <summary>What the last <see cref="Run"/> did; null before one ended by itself.</summary>
    public SdlRunDiagnostics? LastRunDiagnostics { get; private set; }

    public int Run(CancellationToken cancellationToken = default)
    {
        LastRunDiagnostics = null;
        (_presented, _undrawn, _stale) = (0, 0, true);
        _presentation = _longestPresentation = _upload = _longestUpload = TimeSpan.Zero;
        var steps = _app.Steps;
        if (cancellationToken.IsCancellationRequested) return 0;
        if (!SdlNative.SDL_InitSubSystem(SdlNative.InitVideo)) throw Error("SDL_InitSubSystem(SDL_INIT_VIDEO)");
        try
        {
            var mode = _app.WindowMode;
            var handle = SdlNative.SDL_CreateWindow(_options.Title, mode.Width, mode.Height, WindowFlags(mode));
            if (handle == IntPtr.Zero) throw Error("SDL_CreateWindow");
            using var window = new SdlWindowHandle(handle);
            SetIcon(window);
            // SDL knows the window's size before it queues the event of a change, so an event of another size is an old one.
            _app.WindowSize = () => WindowSize(window);
            _app.DesktopSize = () => DesktopSize(window);
            _app.DisplayModes = () => DisplayModes(window);
            // CrossPlatform::flashWindow does nothing outside Windows; a system that cannot flash is no fault.
            _app.Context.FlashWindow = OperatingSystem.IsWindows() ? () => SdlNative.SDL_FlashWindow(handle, SdlNative.FlashBriefly) : null;
            _app.Context.WarpMouse = (x, y) => SdlNative.SDL_WarpMouseInWindow(handle, x, y);
            Apply(window, CreationSteps(mode), mode);
            SyncWindowSize(window);
            Require(SdlNative.SDL_StartTextInput(handle), "SDL_StartTextInput");
            // Game::Game's invisible hardware cursor: the game draws its own.
            Require(SdlNative.SDL_HideCursor(), "SDL_HideCursor");
            ApplyMouseCapture(window);
            var rendererHandle = SdlNative.SDL_CreateRenderer(handle, IntPtr.Zero);
            if (rendererHandle == IntPtr.Zero) throw Error("SDL_CreateRenderer");
            using var renderer = new SdlRendererHandle(rendererHandle);
            var driver = SdlRuntimeInfo.CurrentVideoDriver ?? "unknown";
            var rendererName = SdlRuntimeInfo.GetRendererName(rendererHandle) ?? "unknown";
            var texture = new FrameTexture();
            try
            {
                WindowOpened?.Invoke();
                RunLoop(window, renderer, texture, cancellationToken);
                LastRunDiagnostics = new SdlRunDiagnostics(SdlRuntimeInfo.Version, driver, rendererName, _app.Steps - steps, _presented, _undrawn,
                    _presentation, _longestPresentation, _upload, _longestUpload);
            }
            finally
            {
                texture.Dispose();
                SdlNative.SDL_StopTextInput(handle);
            }
            return 0;
        }
        finally
        {
            _app.WindowSize = null;
            _app.DesktopSize = null;
            _app.DisplayModes = null;
            _app.Context.FlashWindow = null;
            _app.Context.WarpMouse = null;
            SdlNative.SDL_QuitSubSystem(SdlNative.InitVideo);
        }
    }

    // CrossPlatform::setWindowIcon: an icon that is missing or no PNG leaves the system's.
    private unsafe void SetIcon(SdlWindowHandle window)
    {
        if (_options.Icon.IsEmpty) return;
        fixed (byte* data = _options.Icon.Span)
        {
            var source = SdlNative.SDL_IOFromConstMem((IntPtr)data, (nuint)_options.Icon.Length);
            if (source == IntPtr.Zero) return;
            var surface = SdlNative.SDL_LoadPNG_IO(source, closeSource: true);
            if (surface == IntPtr.Zero) return;
            SdlNative.SDL_SetWindowIcon(window.DangerousGetHandle(), surface);
            SdlNative.SDL_DestroySurface(surface);
        }
    }

    private static (int Width, int Height) WindowSize(SdlWindowHandle window)
    {
        Require(SdlNative.SDL_GetWindowSize(window.DangerousGetHandle(), out var width, out var height), "SDL_GetWindowSize");
        return (width, height);
    }

    // The desktop's mode of the window's display; null when SDL does not know it.
    private static unsafe (int Width, int Height)? DesktopSize(SdlWindowHandle window)
    {
        var mode = (SdlDisplayMode*)SdlNative.SDL_GetDesktopDisplayMode(SdlNative.SDL_GetDisplayForWindow(window.DangerousGetHandle()));
        return mode is null ? null : (mode->W, mode->H);
    }

    private static unsafe List<(int Width, int Height)> DisplayModes(SdlWindowHandle window)
    {
        var sizes = new List<(int Width, int Height)>();
        var list = SdlNative.SDL_GetFullscreenDisplayModes(SdlNative.SDL_GetDisplayForWindow(window.DangerousGetHandle()), out var count);
        if (list == IntPtr.Zero) return sizes;
        for (var index = 0; index < count; index++)
        {
            var mode = ((SdlDisplayMode**)list)[index];
            sizes.Add((mode->W, mode->H));
        }
        SdlNative.SDL_free(list);
        return EachSizeOnce(sizes);
    }

    /// <summary>SDL_ListModes' sizes: SDL3 has the modes from the largest too, but once for each pixel format and refresh rate.</summary>
    internal static List<(int Width, int Height)> EachSizeOnce(IEnumerable<(int Width, int Height)> modes) => [.. modes.Distinct()];

    /// <summary>Screen::makeVideoFlags in SDL3: high pixel density always, fullscreen, borderless and resizable by the mode.</summary>
    internal static ulong WindowFlags(ScreenWindowMode mode) =>
        SdlNative.WindowHighPixelDensity
        | (mode.Fullscreen ? SdlNative.WindowFullscreen : 0)
        | (mode.Borderless ? SdlNative.WindowBorderless : 0)
        | (mode.Resizable ? SdlNative.WindowResizable : 0);

    /// <summary>
    /// The frame's place in the renderer's pixels: <see cref="DisplayFit.Destination"/> is in the window's size, which
    /// the high pixel density multiplies.
    /// </summary>
    internal static SdlFRect ToPixels(DisplayFit fit, int windowWidth, int windowHeight, int outputWidth, int outputHeight)
    {
        var densityX = windowWidth > 0 ? outputWidth / (float)windowWidth : 1f;
        var densityY = windowHeight > 0 ? outputHeight / (float)windowHeight : 1f;
        var (x, y, width, height) = fit.Destination;
        return new SdlFRect { X = x * densityX, Y = y * densityY, W = width * densityX, H = height * densityY };
    }

    /// <summary>Whether the texture is made again: none yet, or the frame's size changed (the base resolution or the legacy frame).</summary>
    internal static bool NeedsTexture(bool exists, int width, int height, int frameWidth, int frameHeight) =>
        !exists || width != frameWidth || height != frameHeight;

    /// <summary>A call the host makes on its window to give it a mode.</summary>
    internal enum WindowStep
    {
        Fullscreen,
        Bordered,
        Resizable,
        Size,
        MinimumSize,
        Position,
        Centre,
    }

    /// <summary>
    /// After SDL_CreateWindow (which took the flags and the size): a resizable window never under 320x200, as Game::run's
    /// resize clamps the display, then the position (Screen::makeVideoFlags: the saved one, else centred, else the system's).
    /// </summary>
    internal static IReadOnlyList<WindowStep> CreationSteps(ScreenWindowMode mode)
    {
        var steps = new List<WindowStep>();
        if (mode.Resizable) steps.Add(WindowStep.MinimumSize);
        AddPosition(steps, mode);
        return steps;
    }

    /// <summary>
    /// Screen::resetDisplay's SDL_SetVideoMode after Alt+Enter: fullscreen on or off; back in a window, the border, the
    /// resizability, the windowed size and the position.
    /// </summary>
    internal static IReadOnlyList<WindowStep> ModeSteps(ScreenWindowMode mode)
    {
        var steps = new List<WindowStep> { WindowStep.Fullscreen };
        if (mode.Fullscreen) return steps;
        steps.AddRange([WindowStep.Bordered, WindowStep.Resizable, WindowStep.Size]);
        if (mode.Resizable) steps.Add(WindowStep.MinimumSize);
        AddPosition(steps, mode);
        return steps;
    }

    private static void AddPosition(List<WindowStep> steps, ScreenWindowMode mode)
    {
        if (mode.Position is not null) steps.Add(WindowStep.Position);
        else if (mode.Centered) steps.Add(WindowStep.Centre);
    }

    private static void Apply(SdlWindowHandle window, IReadOnlyList<WindowStep> steps, ScreenWindowMode mode)
    {
        var handle = window.DangerousGetHandle();
        foreach (var step in steps)
        {
            switch (step)
            {
                case WindowStep.Fullscreen:
                    Require(SdlNative.SDL_SetWindowFullscreen(handle, mode.Fullscreen), "SDL_SetWindowFullscreen");
                    break;
                case WindowStep.Bordered:
                    Require(SdlNative.SDL_SetWindowBordered(handle, !mode.Borderless), "SDL_SetWindowBordered");
                    break;
                case WindowStep.Resizable:
                    Require(SdlNative.SDL_SetWindowResizable(handle, mode.Resizable), "SDL_SetWindowResizable");
                    break;
                case WindowStep.Size:
                    Require(SdlNative.SDL_SetWindowSize(handle, mode.Width, mode.Height), "SDL_SetWindowSize");
                    break;
                case WindowStep.MinimumSize:
                    Require(SdlNative.SDL_SetWindowMinimumSize(handle, ScreenContext.OriginalWidth, ScreenContext.OriginalHeight),
                        "SDL_SetWindowMinimumSize");
                    break;
                case WindowStep.Position:
                    Require(SdlNative.SDL_SetWindowPosition(handle, mode.Position!.Value.X, mode.Position.Value.Y), "SDL_SetWindowPosition");
                    break;
                case WindowStep.Centre:
                    Require(SdlNative.SDL_SetWindowPosition(handle, SdlNative.WindowPositionCentered, SdlNative.WindowPositionCentered),
                        "SDL_SetWindowPosition");
                    break;
            }
        }
    }

    // resetDisplay's Options::displayWidth = getWidth(): the window's actual size becomes the display's.
    private void SyncWindowSize(SdlWindowHandle window)
    {
        // A timeout (false) is passed on: ScreenApp.WindowSized keeps the size asked for, takes the resize events until it comes as the
        // change's, and after two seconds counts the window's real size with or without an event (ScreenApp.EndSizeWait).
        var settled = SdlNative.SDL_SyncWindow(window.DangerousGetHandle());
        var (width, height) = WindowSize(window);
        _app.WindowSized(width, height, settled);
    }

    private void RunLoop(SdlWindowHandle window, SdlRendererHandle renderer, FrameTexture texture, CancellationToken cancellationToken)
    {
        var started = SdlNative.SDL_GetTicks();
        // Game::run: the top thinks on every pass; a frame is drawn when the FPS option's time has passed; 1 ms between passes.
        while (!cancellationToken.IsCancellationRequested && ExitRequested?.Invoke() != true)
        {
            (float X, float Y)? pointer = null;
            if (!_app.Compositor.Initialized)
            {
                SdlNative.SDL_GetMouseState(out var x, out var y);
                pointer = (x, y);
            }
            Apply(window, _app.BeginCycle(pointer));
            if (PollEvents(window)) break;
            if (_app.RunningState != ScreenRunningState.Paused)
            {
                Apply(window, _app.Think());
                if (!_app.Compositor.Initialized || !_app.FrameDue(Ticks()) || !Present(window, renderer, texture, _app.Compositor.Draw())) _undrawn++;
            }
            if (_options.MaximumRunTime is { } limit && SdlNative.SDL_GetTicks() - started >= (ulong)limit.TotalMilliseconds) break;
            SdlNative.SDL_Delay(_app.RunningState == ScreenRunningState.Running ? 1u : 100u);
        }
    }

    /// <summary>Game::run's <c>SDL_QUIT</c>: the window closed, or the system's quit shortcut, which no screen is handed.</summary>
    internal static bool EndsGame(in GameInputEvent input, DesktopPlatform platform) =>
        input.Kind == GameInputEventKind.QuitRequested || DesktopQuitShortcut.IsMatch(input, platform);

    private bool PollEvents(SdlWindowHandle window)
    {
        var source = default(SdlEvent);
        while (SdlNative.SDL_PollEvent(ref source))
        {
            _stale |= LosesFrame(source.Type);
            if (!SdlEventTranslator.TryTranslate(source, out var input))
            {
                source = default;
                continue;
            }
            if (EndsGame(input, DesktopQuitShortcut.CurrentPlatform)) return true;
            Apply(window, _app.HandleInput(input));
            source = default;
        }
        Apply(window, _app.FlushInput());
        return false;
    }

    private void Apply(SdlWindowHandle window, ScreenHostRequest request)
    {
        if ((request & ScreenHostRequest.WindowModeChanged) != 0) ApplyWindowMode(window);
        if ((request & ScreenHostRequest.MouseCaptureChanged) != 0) ApplyMouseCapture(window);
    }

    // SDL_WM_GrabInput(Options::captureMouse), at start, on Ctrl+G and after a mode change as resetDisplay does.
    private void ApplyMouseCapture(SdlWindowHandle window) =>
        Require(SdlNative.SDL_SetWindowMouseGrab(window.DangerousGetHandle(), _app.MouseCaptured), "SDL_SetWindowMouseGrab");

    // Screen::resetDisplay's SDL_SetVideoMode: the window takes the mode and its actual size becomes the display's.
    private void ApplyWindowMode(SdlWindowHandle window)
    {
        var mode = _app.WindowMode;
        Apply(window, ModeSteps(mode), mode);
        SyncWindowSize(window);
        ApplyMouseCapture(window);
    }

    /// <summary>Whether what the window shows may be gone after the event, so the same frame is presented again: any change of the window, or lost render targets.</summary>
    internal static bool LosesFrame(uint eventType) =>
        eventType is >= SdlNative.EventWindowFirst and <= SdlNative.EventWindowLast or SdlNative.EventRenderTargetsReset or SdlNative.EventRenderDeviceReset;

    // Screen::flip; false when the window already shows this frame, so an idle screen costs a comparison instead of an upload and a present.
    private bool Present(SdlWindowHandle window, SdlRendererHandle renderer, FrameTexture texture, IndexedSurface frame)
    {
        var started = Stopwatch.GetTimestamp();
        var rendererHandle = renderer.DangerousGetHandle();
        var (windowWidth, windowHeight) = WindowSize(window);
        Require(SdlNative.SDL_GetRenderOutputSize(rendererHandle, out var outputWidth, out var outputHeight), "SDL_GetRenderOutputSize");
        var destination = ToPixels(_app.Placement, windowWidth, windowHeight, outputWidth, outputHeight);
        var palette = _app.Compositor.Palette;
        var placed = new PresentedFrame(destination.X, destination.Y, destination.W, destination.H, outputWidth, outputHeight);
        if (!texture.Take(rendererHandle, frame, palette) && !_stale && placed == _shown) return false;
        IndexedFrameConverter.ConvertToRgba32(frame, palette, texture.Rgba);
        Require(SdlNative.SDL_UpdateTexture(texture.Handle, IntPtr.Zero, texture.Address,
            checked(frame.Width * IndexedFrameConverter.RgbaBytesPerPixel)), "SDL_UpdateTexture");
        var uploaded = Stopwatch.GetElapsedTime(started);
        _upload += uploaded;
        if (uploaded > _longestUpload) _longestUpload = uploaded;
        Require(SdlNative.SDL_RenderClear(rendererHandle), "SDL_RenderClear");
        Require(SdlNative.SDL_RenderTexture(rendererHandle, texture.Handle, IntPtr.Zero, in destination), "SDL_RenderTexture");
        Require(SdlNative.SDL_RenderPresent(rendererHandle), "SDL_RenderPresent");
        (_shown, _stale) = (placed, false);
        _presented++;
        var elapsed = Stopwatch.GetElapsedTime(started);
        _presentation += elapsed;
        if (elapsed > _longestPresentation) _longestPresentation = elapsed;
        return true;
    }

    private readonly record struct PresentedFrame(float X, float Y, float Width, float Height, int OutputWidth, int OutputHeight);

    private static void Require(bool success, string operation)
    {
        if (!success) throw Error(operation);
    }

    private static SdlException Error(string operation) => new(operation, SdlNative.GetError());

    /// <summary>The streaming texture and its pinned RGBA buffer, recreated when the frame's size changes.</summary>
    private sealed class FrameTexture : IDisposable
    {
        private GCHandle _pin;
        private int _width;
        private int _height;
        private byte[] _pixels = [];
        private IndexedPalette? _palette;

        public IntPtr Handle { get; private set; }

        public byte[] Rgba { get; private set; } = [];

        public IntPtr Address => _pin.AddrOfPinnedObject();

        /// <summary>Whether the frame is another than the last one taken, which it then is; a texture of its size is made when needed.</summary>
        public bool Take(IntPtr renderer, IndexedSurface frame, IndexedPalette palette)
        {
            if (NeedsTexture(Handle != IntPtr.Zero, _width, _height, frame.Width, frame.Height)) Create(renderer, frame.Width, frame.Height);
            else if (frame.Pixels.SequenceEqual(_pixels) && palette.Colors.SequenceEqual(_palette!.Colors)) return false;
            frame.Pixels.CopyTo(_pixels);
            _palette = palette;
            return true;
        }

        private void Create(IntPtr renderer, int width, int height)
        {
            Dispose();
            var format = BitConverter.IsLittleEndian ? SdlNative.PixelFormatRgba32LittleEndian : SdlNative.PixelFormatRgba32BigEndian;
            Handle = SdlNative.SDL_CreateTexture(renderer, format, SdlNative.TextureAccessStreaming, width, height);
            if (Handle == IntPtr.Zero) throw Error("SDL_CreateTexture");
            Require(SdlNative.SDL_SetTextureScaleMode(Handle, SdlNative.ScaleModeNearest), "SDL_SetTextureScaleMode");
            Rgba = new byte[checked(width * height * IndexedFrameConverter.RgbaBytesPerPixel)];
            _pin = GCHandle.Alloc(Rgba, GCHandleType.Pinned);
            _pixels = new byte[checked(width * height)];
            (_width, _height) = (width, height);
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero) SdlNative.SDL_DestroyTexture(Handle);
            Handle = IntPtr.Zero;
            if (_pin.IsAllocated) _pin.Free();
        }
    }
}
