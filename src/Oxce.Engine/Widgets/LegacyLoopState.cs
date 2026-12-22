using Oxce.Core.Graphics;
using Oxce.Engine.Input;
using Oxce.Rendering;

namespace Oxce.Engine.Widgets;

/// <summary>
/// ADR 0054's active legacy state: a 640x400 client (the geoscape with its own <see cref="ScreenNavigator"/>) as one state
/// of the application's stack. While it is on top <see cref="ScreenApp"/> hands it the host's events as they came, the
/// pointer in the client's frame (<see cref="InterfaceAction.Source"/>), and ticks it on the fixed step; it leaves the stack
/// when the client asks to exit. Its palette is the screen's while it is on top, also when the client changes it, and the game
/// cursor takes the colour of that palette that is nearest to the geoscape's cursor. The battle's bridge
/// <see cref="LegacyClientState"/>, which takes no input and does not think, is another state.
/// </summary>
public sealed class LegacyLoopState(ScreenContext context, IIndexedLoopClient client) : LegacyScreenState(context)
{
    private const int CursorShades = 4;
    private IndexedPalette? _taken;

    public IIndexedLoopClient Client { get; } = client ?? throw new ArgumentNullException(nameof(client));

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
        if (Client.ExitRequested && !Covered) PopState();
    }

    private void TakePalette(bool always)
    {
        var palette = Client.Palette;
        if (!ReferenceEquals(palette, _taken))
        {
            _taken = palette;
            var colors = new Rgba32[IndexedPalette.ColorCount];
            for (var index = 0; index < colors.Length; index++) colors[index] = palette[(byte)index];
            SetCustomPalette(colors, CursorColorIn(palette));
        }
        else if (!always)
        {
            return;
        }
        base.Init();
        Context.InitCursor?.Invoke(palette, unchecked((byte)CursorColor));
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
