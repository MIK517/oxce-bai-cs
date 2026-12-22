using System.Globalization;
using Oxce.Core.Graphics;
using Oxce.Core.Options;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Platform.Sdl;

/// <summary>Shows one frame in the game's own host, without the game's content: a screen as large as the frame.</summary>
public static class SdlIndexedFramePresenter
{
    /// <summary>Shows the frame until Esc, the window's close or the time.</summary>
    /// <param name="scale">The window's pixels for one of the frame's.</param>
    public static SdlRunDiagnostics ShowFrame(
        IndexedSurface surface,
        IndexedPalette palette,
        string title,
        int scale,
        TimeSpan duration)
    {
        var app = CreateApp(surface, palette, scale, SdlScreenHost.Ticks);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero);
        var host = new SdlScreenHost(app, new SdlWindowOptions(title) { MaximumRunTime = duration })
        {
            ExitRequested = () => app.Compositor.States.Count == 0,
        };
        host.Run();
        return host.LastRunDiagnostics ??
            throw new InvalidOperationException("The SDL indexed-frame run did not produce diagnostics.");
    }

    internal static ScreenApp CreateApp(IndexedSurface surface, IndexedPalette palette, int scale, Func<uint> ticks)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scale);
        var options = UserOptions.Defaults
            .With("displayWidth", checked(surface.Width * scale).ToString(CultureInfo.InvariantCulture))
            .With("displayHeight", checked(surface.Height * scale).ToString(CultureInfo.InvariantCulture));
        var app = new ScreenApp(RuntimePresentationContent.Empty, options, ticks);
        (app.Display.BaseWidth, app.Display.BaseHeight) = (surface.Width, surface.Height);
        app.Display.ResetDisplay();
        app.Compositor.MouseActive = false;
        app.Compositor.Push(new FrameState(app.Context, surface, palette));
        return app;
    }

    private sealed class FrameState : ScreenState
    {
        private readonly IndexedSurface _frame;

        internal FrameState(ScreenContext context, IndexedSurface frame, IndexedPalette palette)
            : base(context)
        {
            _frame = frame;
            var colors = new Rgba32[IndexedPalette.ColorCount];
            for (var index = 0; index < colors.Length; index++) colors[index] = palette[(byte)index];
            SetCustomPalette(colors, 0);
        }

        public override void Blit(IndexedSurface target) => target.Blit(_frame, 0, 0, transparent: false);

        public override void Handle(InterfaceAction action)
        {
            ArgumentNullException.ThrowIfNull(action);
            if (action is { Kind: InterfaceActionKind.KeyDown, Key: (int)DesktopQuitShortcut.EscapeKey }) PopState();
        }
    }
}
