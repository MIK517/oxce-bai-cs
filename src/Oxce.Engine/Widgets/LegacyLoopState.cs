using Oxce.Core.Graphics;
using Oxce.Engine.Input;
using Oxce.Rendering;

namespace Oxce.Engine.Widgets;

/// <summary>
/// ADR 0054's active legacy state: a 640x400 client (the geoscape with its own <see cref="ScreenNavigator"/>) as one state
/// of the application's stack. While it is on top <see cref="ScreenApp"/> hands it the host's events as they came, the
/// pointer in the client's frame (<see cref="InterfaceAction.Source"/>), and ticks it on the fixed step; it leaves the stack
/// when the client asks to exit. Its palette is the screen's while it is on top, also when the client changes it, and the game
/// cursor takes the colour of that palette that is nearest to the geoscape's cursor.
/// </summary>
public sealed class LegacyLoopState : LegacyScreenState
{
    private const int CursorShades = 4;
    private IndexedPalette? _taken;

    /// <summary>The state has the client's palette from the start, as a state of the reference has its own before its init.</summary>
    public LegacyLoopState(ScreenContext context, IIndexedLoopClient client)
        : base(context)
    {
        Client = client ?? throw new ArgumentNullException(nameof(client));
        AdoptPalette();
    }

    public IIndexedLoopClient Client { get; }

    /// <summary>Runs once the client asked to exit and the state has left the stack.</summary>
    public Action? Closed { get; init; }

    /// <summary>The base resolution the state takes when the window is resized (its <c>State::resize</c>), null for the one there is; absent for a state that leaves it alone.</summary>
    public Func<Display, (int Width, int Height)?>? ResizedBase { get; init; }

    public override IndexedPalette LegacyPalette => Client.Palette;

    /// <summary>Whether a state above covers this one: the client then neither ticks nor gets input.</summary>
    public bool Covered => !ReferenceEquals(Context.Screens?.Top, this);

    /// <summary>The state is the top, for the first time or again: the client is told as a screen of its own stack would be.</summary>
    public override void Init()
    {
        TakePalette(always: true);
        (Client as IRevealedScreen)?.Revealed(Context.Modifiers);
    }

    public override void DrawLegacy(IndexedSurface frame)
    {
        if (!Covered) TakePalette(always: false);
        CopyFrame(Client, frame);
    }

    /// <summary>One fixed step of the application's loop, while the state is the top.</summary>
    public void Tick(TimeSpan fixedInterval)
    {
        if (Covered) return;
        Client.Tick(fixedInterval);
        LeaveAfterExit();
    }

    /// <summary>
    /// An event the application hands on as it came. Of the actions it makes itself, the client gets the pointer's refresh
    /// after a stack change and the characters left of a text whose first ones closed the state above; the rest of a
    /// wheel notch that closed it is no event of the client's.
    /// </summary>
    public override void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Source is { } source)
        {
            Client.HandleInput(source);
        }
        else if (action.Kind == InterfaceActionKind.MouseMotion)
        {
            var (x, y) = (Context.Screens ?? throw new InvalidOperationException("A legacy state is handed actions by its compositor.")).LegacyOffset;
            Client.HandleInput(GameInputEvent.PointerMotion(0, 0, (float)(action.PointerX * 2 + x), (float)(action.PointerY * 2 + y), 0, 0, action.HeldButtons & 7));
        }
        else if (action.Kind == InterfaceActionKind.KeyDown && action.Unicode != 0)
        {
            Client.HandleInput(GameInputEvent.TextEntry(0, 0, char.ConvertFromUtf32(action.Unicode)));
        }
        LeaveAfterExit();
    }

    // A client that opened a state above and asked to exit leaves once that state is gone.
    private void LeaveAfterExit()
    {
        if (!Client.ExitRequested || Covered) return;
        PopState();
        Closed?.Invoke();
    }

    private void TakePalette(bool always)
    {
        if (!AdoptPalette() && !always) return;
        base.Init();
        Context.InitCursor?.Invoke(_taken!, unchecked((byte)CursorColor));
    }

    // The client's palette as the state's; false when it is already.
    private bool AdoptPalette()
    {
        var palette = Client.Palette;
        if (ReferenceEquals(palette, _taken)) return false;
        _taken = palette;
        var colors = new Rgba32[IndexedPalette.ColorCount];
        for (var index = 0; index < colors.Length; index++) colors[index] = palette[(byte)index];
        SetCustomPalette(colors, CursorColorIn(palette));
        return true;
    }

    /// <summary>
    /// <c>BattlescapeState::resize</c> and <c>GeoscapeState::resize</c> without their surfaces: the state may change the base resolution, and the states above it move by
    /// the difference. The client's frame has its own size.
    /// </summary>
    public override void Resize(ref int deltaX, ref int deltaY)
    {
        if (ResizedBase is not { } resized) return;
        var display = Context.Display ?? throw new InvalidOperationException("A window is resized with the application's display.");
        var (width, height) = resized(display) ?? (display.BaseWidth, display.BaseHeight);
        // A second screen of the battle finds the base changed already: the states above both move by the first one's difference.
        if ((width, height) == (display.BaseWidth, display.BaseHeight)) return;
        (deltaX, deltaY) = (width - display.BaseWidth, height - display.BaseHeight);
        (display.BaseWidth, display.BaseHeight) = (width, height);
    }

    /// <summary>
    /// The first colour whose run of the cursor's four shades is nearest to the geoscape cursor's in <c>PAL_GEOSCAPE</c>
    /// (the legacy battle and base screens have palettes of their own), or to greys from white without that palette. Colour 0
    /// is transparent in the frame.
    /// </summary>
    private int CursorColorIn(IndexedPalette palette)
    {
        Span<Rgba32> wanted = stackalloc Rgba32[CursorShades];
        var game = Context.Content.Palettes.TryGetValue("PAL_GEOSCAPE", out var geoscape) ? geoscape.Colors : default;
        for (var shade = 0; shade < CursorShades; shade++)
        {
            var index = Context.Content.Constants.GeoscapeCursor + shade;
            var grey = (byte)(255 - 48 * shade);
            wanted[shade] = !game.IsDefault && index >= 0 && index < game.Length ? game[index] : new Rgba32(grey, grey, grey);
        }
        var (best, bestDistance) = (1, int.MaxValue);
        for (var first = 1; first <= IndexedPalette.ColorCount - CursorShades; first++)
        {
            var distance = 0;
            for (var shade = 0; shade < CursorShades; shade++)
            {
                var color = palette[(byte)(first + shade)];
                var (dr, dg, db) = (color.Red - wanted[shade].Red, color.Green - wanted[shade].Green, color.Blue - wanted[shade].Blue);
                distance += dr * dr + dg * dg + db * db;
            }
            if (distance < bestDistance) (best, bestDistance) = (first, distance);
        }
        return best;
    }
}
