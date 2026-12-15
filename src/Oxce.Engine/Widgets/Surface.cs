using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's <c>Surface</c> (Surface.cpp) in the logical coordinates of ADR 0049: an 8-bit indexed buffer at a
/// position, drawn by <see cref="Draw"/> when invalidated and blitted with colour 0 transparent. Widgets derive from it.
/// </summary>
public class Surface
{
    private IndexedSurface? _buffer;

    /// <summary>Surface::Surface: a blank buffer (all colour 0) of the size at the position.</summary>
    public Surface(int width, int height, int x = 0, int y = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        X = x;
        Y = y;
        Width = width;
        Height = height;
        _buffer = Allocate(width, height);
    }

    public int X { get; private set; }

    public int Y { get; private set; }

    public int Width { get; private set; }

    public int Height { get; private set; }

    /// <summary>
    /// The pixels; <see langword="null"/> while the surface has no area, which the reference allocates as an empty
    /// buffer that draws nothing.
    /// </summary>
    public IndexedSurface? Buffer => _buffer;

    /// <summary>The palette <c>State::add</c> gave the surface (the state's when it was added).</summary>
    public IndexedPalette? Palette { get; private set; }

    /// <summary>Surface::getVisible: a hidden surface is neither blitted nor handed events.</summary>
    public bool Visible { get; private set; } = true;

    /// <summary>Surface::setHidden's flag, the separate one for temporary effects such as a window's popup.</summary>
    public bool Hidden { get; set; }

    /// <summary>Whether the next blit draws first (Surface::invalidate's flag, set by a size change).</summary>
    public bool NeedsRedraw { get; private set; }

    /// <summary>
    /// The interface element id <c>State::add</c> was given, or <see langword="null"/>; the reference keeps no such
    /// field, the screen harness's structural dump names the widget by it (ADR 0049's screen tests).
    /// </summary>
    public string? InterfaceId { get; internal set; }

    public virtual void SetX(int x) => X = x;

    public virtual void SetY(int y) => Y = y;

    /// <summary>Surface::setWidth: recreates the buffer, keeping what overlaps, and invalidates.</summary>
    public virtual void SetWidth(int width)
    {
        Resize(width, Height);
        NeedsRedraw = true;
    }

    /// <summary>Surface::setHeight: recreates the buffer, keeping what overlaps, and invalidates.</summary>
    public virtual void SetHeight(int height)
    {
        Resize(Width, height);
        NeedsRedraw = true;
    }

    public virtual void SetVisible(bool visible) => Visible = visible;

    /// <summary>Surface::setPalette, which <c>State::add</c> calls with the state's palette.</summary>
    public virtual void SetPalette(IndexedPalette palette) => Palette = palette;

    /// <summary>Surface::invalidate.</summary>
    public void Invalidate(bool valid = true) => NeedsRedraw = valid;

    /// <summary>Surface::think: per-cycle updates such as animations; nothing by default.</summary>
    public virtual void Think()
    {
    }

    /// <summary>Surface::draw: clears the buffer; a widget draws its graphic over it.</summary>
    public virtual void Draw()
    {
        NeedsRedraw = false;
        _buffer?.Clear();
    }

    /// <summary>Surface::blit: draws first if invalidated, then copies the non-zero pixels at the position.</summary>
    public virtual void Blit(IndexedSurface target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!Visible || Hidden) return;
        if (NeedsRedraw) Draw();
        if (_buffer is not null) target.Blit(_buffer, X, Y);
    }

    /// <summary>
    /// Surface::copy: the part of <paramref name="source"/> under this surface, by both positions, replaces this one's
    /// pixels (colour 0 included); what lies outside the source is kept.
    /// </summary>
    public void Copy(Surface source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (_buffer is null || source._buffer is null) return;
        _buffer.Blit(source._buffer, source.X - X, source.Y - Y, transparent: false);
    }

    /// <summary>
    /// The text resources <c>State::add</c> hands every surface (Surface::initText); a text widget keeps them, and the
    /// live options it reads at draw time (<see cref="ScreenContext.Ui"/>).
    /// </summary>
    public virtual void InitText(RuntimeFont big, RuntimeFont small, RuntimeLanguage language, UiOptions ui)
    {
    }

    /// <summary><see cref="InitText(RuntimeFont, RuntimeFont, RuntimeLanguage, UiOptions)"/> with options of its own.</summary>
    public void InitText(RuntimeFont big, RuntimeFont small, RuntimeLanguage language) =>
        InitText(big, small, language, new UiOptions());

    /// <summary>Surface::setColor: a widget's primary colour; nothing by default.</summary>
    public virtual void SetColor(byte color)
    {
    }

    /// <summary>Surface::setSecondaryColor; nothing by default.</summary>
    public virtual void SetSecondaryColor(byte color)
    {
    }

    /// <summary>Surface::setBorderColor; nothing by default.</summary>
    public virtual void SetBorderColor(byte color)
    {
    }

    /// <summary>Surface::setHighContrast; nothing by default.</summary>
    public virtual void SetHighContrast(bool contrast)
    {
    }

    /// <summary>
    /// What <c>State::applyBattlescapeTheme</c> does past the colour and contrast, by the widget's type: a window takes
    /// <paramref name="background"/> (asked for only then), a text list and a combo box the element's border as their
    /// arrow colour. Nothing by default.
    /// </summary>
    public virtual void ApplyBattlescapeTheme(RuntimeInterfaceElement element, Func<RuntimeImage> background)
    {
    }

    /// <summary>
    /// Surface::drawRect: SDL_FillRect clipped to the buffer; nothing when the width or height is 0. The sizes are
    /// SDL_Rect's Uint16, so a negative one wraps and fills to the edge.
    /// </summary>
    protected internal void DrawRect(int x, int y, int width, int height, byte color)
    {
        width = (ushort)width;
        height = (ushort)height;
        if (width == 0 || height == 0 || _buffer is null) return;
        _buffer.FillRectangle(x, y, width, height, color);
    }

    /// <summary>Surface::invert: each non-zero pixel mirrored around <paramref name="mid"/>, wrapping as a byte.</summary>
    protected void Invert(byte mid) => _buffer?.InvertColors(mid);

    /// <summary>Surface::setPixel: a pixel outside the buffer is ignored.</summary>
    protected internal void SetPixel(int x, int y, byte color)
    {
        if (_buffer is null || x < 0 || y < 0 || x >= Width || y >= Height) return;
        _buffer.SetPixel(x, y, color);
    }

    private void Resize(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        var resized = Allocate(width, height);
        if (resized is not null && _buffer is not null) resized.Blit(_buffer, 0, 0, transparent: false);
        _buffer = resized;
        Width = width;
        Height = height;
    }

    private static IndexedSurface? Allocate(int width, int height) =>
        width == 0 || height == 0 ? null : new IndexedSurface(width, height);
}
