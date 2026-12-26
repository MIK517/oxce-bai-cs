using Oxce.Rendering;

namespace Oxce.Platform.Sdl;

/// <summary>Where a frame is drawn: its rectangle in the renderer's pixels, and their size, which the bands around it fill.</summary>
internal readonly record struct FramePlace(float X, float Y, float Width, float Height, int OutputWidth, int OutputHeight);

/// <summary>
/// The frame that the window shows, by which an idle screen is not uploaded and presented again. The screens draw into one surface
/// again and again, so the pixels are a copy; a palette is never changed after it is made.
/// </summary>
internal sealed class ShownFrame
{
    private byte[] _pixels = [];
    private int _width;
    private int _height;
    private IndexedPalette? _palette;
    private FramePlace _place;
    private bool _lost;

    /// <summary>The window may no longer show the frame, so the next one is another even if it is the same.</summary>
    public void Lose() => _lost = true;

    /// <summary>Whether the frame must be presented: it is not what the window shows. It then counts as shown.</summary>
    public bool Take(IndexedSurface frame, IndexedPalette palette, FramePlace place)
    {
        var resized = frame.Width != _width || frame.Height != _height;
        if (!resized && !_lost && place == _place && frame.Pixels.SequenceEqual(_pixels) && palette.Colors.SequenceEqual(_palette!.Colors)) return false;
        if (resized) (_pixels, _width, _height) = (new byte[frame.Pixels.Length], frame.Width, frame.Height);
        frame.Pixels.CopyTo(_pixels);
        (_palette, _place, _lost) = (palette, place, false);
        return true;
    }
}
