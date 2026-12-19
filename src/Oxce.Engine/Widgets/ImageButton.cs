namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's <c>ImageButton</c> (ImageButton.cpp): a button over an image the screen draws into it, inverted
/// around its colour plus 3 while pressed or, in a group, while it is the group's selected button.
/// </summary>
public class ImageButton : InteractiveSurface
{
    private WidgetGroup<ImageButton>? _group;
    private bool _inverted;

    public ImageButton(int width, int height, int x = 0, int y = 0)
        : base(width, height, x, y)
    {
    }

    /// <summary>ImageButton::getColor.</summary>
    public byte Color { get; private set; }

    public override void SetColor(byte color) => Color = color;

    /// <summary>ImageButton::setGroup: the group's selected button is inverted at once.</summary>
    public void SetGroup(WidgetGroup<ImageButton>? group)
    {
        _group = group;
        if (_group is not null && ReferenceEquals(_group.Selected, this)) Invert(unchecked((byte)(Color + 3)));
    }

    /// <summary>
    /// ImageButton::mousePress: in a group a left press inverts the group's selected button back and this one; outside,
    /// a handled press inverts once. A grouped press selects this button.
    /// </summary>
    public override void MousePress(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (_group is not null)
        {
            if (action.Button == LeftButton)
            {
                // The reference dereferences the selected button unchecked.
                var selected = _group.Selected
                    ?? throw new InvalidOperationException("An image button's group has no selected button.");
                selected.Invert(unchecked((byte)(selected.Color + 3)));
                _group.Selected = this;
                Invert(unchecked((byte)(Color + 3)));
            }
        }
        else if (!_inverted && IsButtonPressed() && IsButtonHandled(action.Button))
        {
            _inverted = true;
            Invert(unchecked((byte)(Color + 3)));
        }
        base.MousePress(action);
    }

    /// <summary>ImageButton::mouseRelease: a handled release inverts back what a press inverted.</summary>
    public override void MouseRelease(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (_inverted && IsButtonHandled(action.Button))
        {
            _inverted = false;
            Invert(unchecked((byte)(Color + 3)));
        }
        base.MouseRelease(action);
    }

    /// <summary>ImageButton::toggle: inverts when the state changes.</summary>
    public void Toggle(bool press)
    {
        if (_inverted == press) return;
        _inverted = !_inverted;
        Invert(unchecked((byte)(Color + 3)));
    }
}
