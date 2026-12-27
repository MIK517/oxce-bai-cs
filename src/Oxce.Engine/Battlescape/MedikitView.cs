using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Engine.Battlescape;

/// <summary><c>MedikitView</c>: the body of a unit, whose parts are red where they are wounded and are chosen by a click.</summary>
public sealed class MedikitView : InteractiveSurface
{
    /// <summary>PARTS_STRING, in the order of the frames of <c>MEDIBITS.DAT</c>.</summary>
    private static readonly string[] Parts = ["STR_HEAD", "STR_TORSO", "STR_RIGHT_ARM", "STR_LEFT_ARM", "STR_RIGHT_LEG", "STR_LEFT_LEG"];

    private readonly BattleSpriteSet _sprites;

    /// <summary>The colour groups, counted from 1; 0 keeps the sprite's own.</summary>
    private readonly int _whole, _wounded = 3;
    private IReadOnlyList<int> _wounds = [];

    /// <param name="sprites">The battle's sprites.</param>
    /// <param name="content">The interface's colours.</param>
    /// <param name="width">The size.</param>
    /// <param name="height">The size.</param>
    /// <param name="x">The place.</param>
    /// <param name="y">The place.</param>
    internal MedikitView(BattleSprites sprites, RuntimePresentationContent content, int width, int height, int x, int y)
        : base(width, height, x, y)
    {
        _sprites = sprites.Set("MEDIBITS.DAT");
        if (content.Interfaces.TryGetValue("medikit", out var look) && look.TryGetElement("body") is { } body) (_whole, _wounded) = (body.Color ?? int.MaxValue, body.Color2 ?? int.MaxValue);
    }

    /// <summary>The body part that is chosen (<c>getSelectedPart</c>).</summary>
    public int Part { get; private set; }

    /// <summary>Told the chosen part's name and its wounds.</summary>
    internal Action<string, int>? PartShown { get; init; }

    internal void Show(IReadOnlyList<int> wounds)
    {
        _wounds = wounds;
        Invalidate();
        PartShown?.Invoke(Parts[Part], WoundsOf(Part));
    }

    /// <summary>MedikitView::updateSelectedPart: the first part with a wound; without any the choice stays.</summary>
    internal void SelectWounded(IReadOnlyList<int> wounds)
    {
        for (var part = 0; part < Parts.Length; part++)
        {
            if (part >= wounds.Count || wounds[part] == 0) continue;
            Part = part;
            break;
        }
        Show(wounds);
    }

    /// <summary>MedikitView::mouseClick, which any button makes.</summary>
    public override void MouseClick(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var (x, y) = ((int)action.RelativeXMouse, (int)action.RelativeYMouse);
        for (var part = 0; part < Parts.Length; part++)
        {
            if (_sprites.Frame(part) is not { } picture || x >= picture.Width || y >= picture.Height || picture.GetPixel(x, y) == 0) continue;
            Part = part;
            Show(_wounds);
            break;
        }
    }

    public override void Draw()
    {
        base.Draw();
        if (Buffer is not { } buffer) return;
        for (var part = 0; part < Parts.Length; part++)
        {
            var color = WoundsOf(part) != 0 ? _wounded : _whole;
            if (_sprites.Frame(part) is { } picture) buffer.BlitShaded(picture, 0, 0, 0, replacementColorGroup: color == 0 ? -1 : (color - 1) & 0xF);
        }
    }

    private int WoundsOf(int part) => part < _wounds.Count ? _wounds[part] : 0;
}
