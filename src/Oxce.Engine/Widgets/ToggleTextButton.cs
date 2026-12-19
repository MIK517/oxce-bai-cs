namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's <c>ToggleTextButton</c> (ToggleTextButton.cpp): a <see cref="TextButton"/> that a left or right
/// press toggles, drawn pressed through a group of its own, or in an inverted colour when one is set.
/// </summary>
public class ToggleTextButton : TextButton
{
    private readonly WidgetGroup<TextButton> _fakeGroup = new();
    private int _originalColor = -1;
    private int _invertedColor = -1;

    public ToggleTextButton(int width, int height, int x = 0, int y = 0)
        : base(width, height, x, y)
    {
        SetGroup(_fakeGroup);
    }

    /// <summary>ToggleTextButton::getPressed.</summary>
    public bool IsPressed { get; private set; }

    /// <summary>ToggleTextButton::mousePress: toggles on a left or right press, skipping TextButton's press.</summary>
    public override void MousePress(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Button is LeftButton or RightButton) SetPressedState(!IsPressed);
        InteractiveMousePress(action);
        Draw();
    }

    /// <summary>ToggleTextButton::setPressed.</summary>
    public void SetPressed(bool pressed)
    {
        SetPressedState(pressed);
        Invalidate();
    }

    /// <summary>ToggleTextButton::setColor: the colour the button returns to when released.</summary>
    public override void SetColor(byte color)
    {
        _originalColor = color;
        SetButtonColor(color);
    }

    /// <summary>ToggleTextButton::setInvertColor: the colour while pressed, inverted around it plus 4.</summary>
    public void SetInvertColor(byte color)
    {
        _invertedColor = color;
        _fakeGroup.Selected = null;
        Invalidate();
    }

    /// <summary>ToggleTextButton::draw.</summary>
    public override void Draw()
    {
        if (_invertedColor > -1) _fakeGroup.Selected = null;
        base.Draw();
        if (_invertedColor > -1 && IsPressed) Invert(unchecked((byte)(_invertedColor + 4)));
    }

    private void SetPressedState(bool pressed)
    {
        IsPressed = pressed;
        _fakeGroup.Selected = pressed ? this : null;
        // A colour never set is the reference's -1 as a Uint8.
        SetButtonColor(unchecked((byte)(pressed && _invertedColor > -1 ? _invertedColor : _originalColor)));
    }
}
