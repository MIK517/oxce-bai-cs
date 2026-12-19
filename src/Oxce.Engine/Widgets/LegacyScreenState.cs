using Oxce.Rendering;

namespace Oxce.Engine.Widgets;

/// <summary>
/// ADR 0049's transition: a 640x400 battlescape, geoscape or logistics screen kept until its branch rebuilds it on the
/// layer. It is a full screen that draws its own frame with its own palette and no logical widget; while it is the bottom
/// of the drawn stack the <see cref="ScreenCompositor"/> builds a 640x400 frame around it.
/// </summary>
public abstract class LegacyScreenState(ScreenContext context) : ScreenState(context)
{
    /// <summary>The legacy frame's size.</summary>
    public const int FrameWidth = 640;
    public const int FrameHeight = 400;

    /// <summary>
    /// The palette of the indices <see cref="DrawLegacy"/> writes; read at every frame and compared by reference, so it
    /// returns the same instance until the palette changes (a new one rebuilds the compositor's colour table).
    /// </summary>
    public abstract IndexedPalette LegacyPalette { get; }

    /// <summary>Draws the screen into a cleared 640x400 surface in <see cref="LegacyPalette"/>'s indices.</summary>
    public abstract void DrawLegacy(IndexedSurface frame);

    /// <summary>
    /// State::init with the legacy palette as the one palette pushed, so a legacy top keeps its own colours, and the
    /// state's cursor colour; it has no windows to invalidate.
    /// </summary>
    public override void Init()
    {
        Context.ScreenPalette?.Invoke(LegacyPalette);
        Context.CursorColor = CursorColor;
    }

    /// <summary>A client's own frame into the legacy frame: the same size as it is, another one at the top left.</summary>
    protected static void CopyFrame(IIndexedLoopClient client, IndexedSurface frame)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(frame);
        var source = client.Frame;
        if (source.Width == frame.Width && source.Height == frame.Height) source.Pixels.CopyTo(frame.Pixels);
        else frame.Blit(source, 0, 0, transparent: false);
    }

    /// <summary>A legacy screen draws only through the compositor's legacy frame.</summary>
    public override void Blit(IndexedSurface target) => throw new InvalidOperationException(
        "A legacy screen is drawn by the compositor's legacy frame, never into a logical frame.");
}
