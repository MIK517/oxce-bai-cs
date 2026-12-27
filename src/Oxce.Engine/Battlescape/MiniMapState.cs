using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary><c>MiniMapState</c>: the battle's map from above (<see cref="MiniMapView"/>), with the buttons and the wheel for the level. The right button on the map, the OK button, <c>keyCancel</c> and <c>keyBattleMap</c> close it.</summary>
/// <remarks>
/// It moves the camera of the battlescape's own map, which stays there when it closes. It is laid out in the base resolution of when it is made: whoever makes it calls <see cref="BattleScreens.OpenInfoScreen"/> first.
/// </remarks>
public sealed class MiniMapState : ScreenState
{
    /// <summary>The milliseconds between two pictures of the units.</summary>
    public const int AnimationInterval = 125;

    private const string Category = "minimap";

    // Not null, which the host answers when the battle is over.
    private const long NoRevision = -1;

    private readonly BattleUiContext _battle;
    private readonly Camera _camera;
    private readonly WidgetTimer _animationTimer;
    private readonly Action _animate;

    /// <summary>The battle's revision that is shown. No revision at first: the battlescape's model, with which it opens, may be older than another player's last action.</summary>
    private long? _revision = NoRevision;
    private bool _closed;

    /// <param name="battle">What the battle's screens share.</param>
    /// <param name="camera">The camera of the battlescape's map.</param>
    /// <param name="model">The battle as the map shows it.</param>
    /// <param name="altHeld">Whether Alt is held, which shows the space outside the map.</param>
    public MiniMapState(BattleUiContext battle, Camera camera, BattlePresentationModel model, Func<bool> altHeld)
        : base((battle ?? throw new ArgumentNullException(nameof(battle))).Layer)
    {
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(altHeld);
        (_battle, _camera) = (battle, camera);
        var sprites = (battle.Content ?? throw new InvalidOperationException("The minimap needs the content it is drawn with.")).Sprites;
        Background = new Surface(ScreenContext.OriginalWidth, ScreenContext.OriginalHeight);
        View = new MiniMapView(Context, sprites, camera, model, battle.Queries.QueryBugHunt(), altHeld, 221, 148, 48, 16) { Dismissed = Close };
        UpButton = new BattlescapeButton(18, 20, 24, 62);
        DownButton = new BattlescapeButton(18, 20, 24, 88);
        OkButton = new BattlescapeButton(32, 32, 275, 145);
        Level = new Text(28, 16, 281, 75);

        SetPaletteByDepth(model.Depth);
        Add(Background);
        // The buttons take their pictures from it.
        Background.Buffer!.BlitShaded(sprites.Panel("SCANBORD.PCK"), 0, 0, 0);
        Add(View);
        Add(UpButton, "buttonUp", Category, Background);
        Add(DownButton, "buttonDown", Category, Background);
        Add(OkButton, "buttonOK", Category, Background);
        Add(Level, "textLevel", Category, Background);
        CenterAllSurfaces();

        if (Context.DY > 50)
        {
            ToggleScreen();
            Background.Buffer!.FillRectangle(46, 14, 223, 151, 255);
        }
        UpButton.OnMouseClick(_ => ChangeLevel(1));
        DownButton.OnMouseClick(_ => ChangeLevel(-1));
        OkButton.OnMouseClick(_ => Close());
        OkButton.OnKeyboardPress(_ => Close(), Context.Keys["keyCancel"]);
        OkButton.OnKeyboardPress(_ => Close(), Context.Keys["keyBattleMap"]);
        Level.SetBig();
        Level.SetHighContrast(true);
        ShowLevel(camera.ViewLevel);
        _animate = View.Animate;
        _animationTimer = new WidgetTimer(AnimationInterval, () => Context.Clock());
        _animationTimer.Start();
    }

    /// <summary>The border, which is also the picture of the buttons.</summary>
    public Surface Background { get; }
    public MiniMapView View { get; }
    public BattlescapeButton UpButton { get; }
    public BattlescapeButton DownButton { get; }
    public BattlescapeButton OkButton { get; }

    /// <summary>The level shown.</summary>
    public Text Level { get; }

    public override void Think()
    {
        base.Think();
        _animationTimer.Think(_animate);
        Follow();
    }

    public override void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.Handle(action);
        if (action.Kind != InterfaceActionKind.MouseButtonDown) return;
        if (action.Button == Text.WheelUp) ChangeLevel(1);
        else if (action.Button == Text.WheelDown) ChangeLevel(-1);
    }

    /// <summary>Another player's action changed the battle, which the battlescape below shows only when it is on top again; or it ended it, or brought its next stage.</summary>
    private void Follow()
    {
        if (_closed || _battle.Queries.Busy || _battle.Queries.QueryBattleRevision() is var revision && revision == _revision) return;
        _revision = revision;
        if (BattlePresentationModel.From(_battle.Queries) is { } now && (now.Width, now.Length, now.Height) == (_camera.MapSizeX, _camera.MapSizeY, _camera.MapSizeZ))
            View.Show(now, _battle.Queries.QueryBugHunt());
        else Close();
    }

    private void ChangeLevel(int by) => ShowLevel(View.ChangeLevel(by));

    private void ShowLevel(int level) => Level.SetText(Tr("STR_LEVEL_SHORT").Arg(level).Text);

    /// <summary>MiniMapState::btnOkClick.</summary>
    private void Close()
    {
        if (_closed) return;
        _closed = true;
        PopState();
        _battle.Screens.CloseInfoScreen();
    }
}
