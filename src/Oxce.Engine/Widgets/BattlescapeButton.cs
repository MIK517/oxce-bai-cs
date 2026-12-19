using Oxce.Rendering;

namespace Oxce.Engine.Widgets;

/// <summary>InversionType (BattlescapeButton.h): when a button outside a group shows its pressed image.</summary>
public enum InversionType { None, Click, Toggle }

/// <summary>
/// The reference's <c>BattlescapeButton</c> (BattlescapeButton.cpp): a button cut from its parent's image by
/// <c>State::add</c>, blitting a pressed copy (inverted around its colour plus 3, or TFTD's colour table) while
/// inverted.
/// </summary>
public class BattlescapeButton : InteractiveSurface
{
    // The TFTD pressed state's colour lookup table.
    private static readonly byte[] ColorFrom = [1, 2, 3, 4, 7, 8, 31, 47, 153, 156, 159];
    private static readonly byte[] ColorTo = [2, 3, 4, 5, 11, 10, 2, 2, 96, 9, 97];

    private WidgetGroup<BattlescapeButton>? _group;
    private InversionType _toggleMode;
    private Surface? _altSurface;

    public BattlescapeButton(int width, int height, int x = 0, int y = 0)
        : base(width, height, x, y)
    {
    }

    /// <summary>BattlescapeButton::getColor.</summary>
    public byte Color { get; private set; }

    /// <summary>Whether the pressed copy is blitted.</summary>
    public bool Inverted { get; private set; }

    /// <summary>The pressed copy <see cref="InitSurfaces"/> made.</summary>
    public Surface? AltSurface => _altSurface;

    public override void SetColor(byte color) => Color = color;

    /// <summary>BattlescapeButton::setGroup: the group's selected button is inverted at once.</summary>
    public void SetGroup(WidgetGroup<BattlescapeButton>? group)
    {
        _group = group;
        if (_group is not null && ReferenceEquals(_group.Selected, this)) Inverted = true;
    }

    /// <summary>
    /// BattlescapeButton::mousePress: in a group a left press releases the group's selected button and inverts this one;
    /// outside, in TFTD mode or click inversion, a handled press inverts.
    /// </summary>
    public override void MousePress(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (_group is not null)
        {
            if (action.Button == LeftButton)
            {
                // The reference dereferences the selected button unchecked.
                (_group.Selected ?? throw new InvalidOperationException("A battlescape button's group has no selected button."))
                    .Toggle(false);
                _group.Selected = this;
                Inverted = true;
            }
        }
        else if ((TftdMode || _toggleMode == InversionType.Click) && !Inverted && IsButtonPressed() && IsButtonHandled(action.Button))
        {
            Inverted = true;
        }
        base.MousePress(action);
    }

    /// <summary>BattlescapeButton::mouseRelease: in TFTD mode or click inversion, a handled release restores.</summary>
    public override void MouseRelease(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (Inverted && (TftdMode || _toggleMode == InversionType.Click) && IsButtonHandled(action.Button)) Inverted = false;
        base.MouseRelease(action);
    }

    /// <summary>BattlescapeButton::toggle: in TFTD mode, toggle inversion or while inverted.</summary>
    public void Toggle(bool press)
    {
        if (TftdMode || _toggleMode == InversionType.Toggle || Inverted) Inverted = press;
    }

    public void AllowToggleInversion() => _toggleMode = InversionType.Toggle;

    public void AllowClickInversion() => _toggleMode = InversionType.Click;

    /// <summary>
    /// BattlescapeButton::initSurfaces: the pressed copy at the button's position with its palette, from
    /// <paramref name="custom"/>'s non-zero pixels when given, else the button's pixels through TFTD's colour table or
    /// inverted around the colour plus 3.
    /// </summary>
    public void InitSurfaces(Surface? custom = null)
    {
        var alt = new Surface(Width, Height, X, Y);
        if (Palette is not null) alt.SetPalette(Palette);
        _altSurface = alt;
        if (alt.Buffer is not { } target) return;
        if (custom is not null)
        {
            if (custom.Buffer is { } source) target.BlitShaded(source, 0, 0, 0);
            return;
        }
        if (Buffer is not { } own) return;
        var from = own.Pixels;
        var to = target.Pixels;
        for (var i = 0; i < from.Length; i++)
        {
            var pixel = from[i];
            if (TftdMode)
            {
                var index = Array.IndexOf(ColorFrom, pixel);
                to[i] = index >= 0 ? ColorTo[index] : pixel;
            }
            else
            {
                to[i] = pixel > 0 ? unchecked((byte)(pixel + (2 * (Color + 3 - pixel)))) : (byte)0;
            }
        }
    }

    /// <summary>
    /// BattlescapeButton::blit: the pressed copy while inverted (blitted by its own visibility, so a hidden inverted
    /// button still shows, as in the reference), else the button.
    /// </summary>
    public override void Blit(IndexedSurface target)
    {
        if (!Inverted)
        {
            base.Blit(target);
            return;
        }
        // The reference dereferences the copy unchecked.
        (_altSurface ?? throw new InvalidOperationException("An inverted battlescape button has no pressed copy.")).Blit(target);
    }

    public override void SetX(int x)
    {
        base.SetX(x);
        _altSurface?.SetX(x);
    }

    public override void SetY(int y)
    {
        base.SetY(y);
        _altSurface?.SetY(y);
    }
}
