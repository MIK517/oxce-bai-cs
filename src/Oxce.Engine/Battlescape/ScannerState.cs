using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary><c>ScannerState</c>: what a motion scanner found around its user when it was used. A click, the right button and <c>keyCancel</c> close it.</summary>
/// <remarks>It is laid out in the base resolution of when it is made: whoever makes it calls <see cref="BattleScreens.OpenInfoScreen"/> first.</remarks>
public sealed class ScannerState : ScreenState
{
    /// <summary>The milliseconds between the two pictures of a blob.</summary>
    public const int AnimationInterval = 125;

    private readonly BattleUiContext _battle;
    private readonly WidgetTimer _animationTimer;
    private readonly Action _animate;
    private bool _closed;

    /// <param name="battle">What the battle's screens share.</param>
    /// <param name="model">The battle as the map shows it, with the unit that used the scanner.</param>
    /// <param name="scan">What the host tells of it.</param>
    public ScannerState(BattleUiContext battle, BattlePresentationModel model, ItemScanned scan)
        : base((battle ?? throw new ArgumentNullException(nameof(battle))).Layer)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(scan);
        _battle = battle;
        var sprites = (battle.Content ?? throw new InvalidOperationException("The scanner needs the content it is drawn with.")).Sprites;
        Border = new InteractiveSurface(ScreenContext.OriginalWidth, ScreenContext.OriginalHeight);
        Background = new Surface(ScreenContext.OriginalWidth, ScreenContext.OriginalHeight);
        Scan = new ScannerView(sprites, scan, model.Units.GetValueOrDefault(scan.UnitId)?.Position, 152, 152, 56, 24);
        if (Context.DY > 50) ToggleScreen();
        SetPaletteByDepth(model.Depth);
        Add(Background);
        Add(Scan);
        Add(Border);
        CenterAllSurfaces();

        Border.Buffer!.BlitShaded(sprites.Panel("DETBORD.PCK"), 0, 0, 0);
        Background.Buffer!.BlitShaded(sprites.Panel("DETBORD2.PCK"), 0, 0, 0);
        Border.OnMouseClick(_ => Close());
        Border.OnKeyboardPress(_ => Close(), Context.Keys["keyCancel"]);
        _animate = Scan.Animate;
        _animationTimer = new WidgetTimer(AnimationInterval, () => Context.Clock());
        _animationTimer.Start();
    }

    public Surface Background { get; }
    public ScannerView Scan { get; }

    /// <summary>What lies around the view and over it, which takes the clicks.</summary>
    public InteractiveSurface Border { get; }

    public override void Think()
    {
        base.Think();
        _animationTimer.Think(_animate);
    }

    public override void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.Handle(action);
        if (action is { Kind: InterfaceActionKind.MouseButtonDown, Button: InteractiveSurface.RightButton }) Close();
    }

    /// <summary>ScannerState::exitClick.</summary>
    private void Close()
    {
        if (_closed) return;
        _closed = true;
        PopState();
        _battle.Screens.CloseInfoScreen();
    }
}
