using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>Map.h's <c>CursorType</c>: what the cursor on the map is drawn as; <see cref="None"/> also keeps the map from scrolling by the edge and the keys.</summary>
public enum CursorType
{
    None,
    Normal,
    Aim,
    Psi,
    Waypoint,
    Throw,
}

/// <summary>
/// The reference's <c>Map</c> (Map.cpp): the battle's map as a widget of the whole screen, drawn from the client's model
/// (<see cref="BattlePresentationModel"/>), with its <see cref="Camera"/> and the tile under the pointer. The panel covers its bottom.
/// </summary>
/// <remarks>It draws the terrain, what lies on it, the units, projectiles, explosions, the smoke, the cursor, the path's preview, the waypoints and the arrows over units, and in the turn that the AI plays the message of the hidden movement in their place.</remarks>
public sealed partial class Map : InteractiveSurface
{
    /// <summary>Map::SCROLL_INTERVAL: the milliseconds between two steps of the edge's or the keys' scroll.</summary>
    public const int ScrollInterval = 15;

    private const int ArrowSize = 9;

    // Map::init's tiny arrow: o is Palette::blockOffset(1), yellow, and # is 15, black.
    private const string ArrowPixels =
        "  #####  " +
        "  #ooo#  " +
        "  #ooo#  " +
        "###ooo###" +
        "#ooooooo#" +
        " #ooooo# " +
        "  #ooo#  " +
        "   #o#   " +
        "    #    ";

    private readonly BattleSprites _sprites;
    private readonly WidgetTimer _scrollMouseTimer;
    private readonly WidgetTimer _scrollKeyTimer;
    private readonly Action _scrollMouse;
    private readonly Action _scrollKey;
    private readonly int _spriteWidth;
    private readonly int _spriteHeight;
    private int _selectorX;
    private int _selectorY;
    private int _mouseX;
    private int _mouseY;

    /// <param name="context">The application's context: the options, the keys and the interface rules.</param>
    /// <param name="sprites">The battle's sprites; <c>BLANKS.PCK</c>'s first has the size of a tile's.</param>
    /// <param name="scripts">The content's presentation scripts.</param>
    /// <param name="model">The battle as the player is shown it.</param>
    /// <param name="tftd">Whether the mod <c>xcom2</c> is active (Map's <c>_isTFTD</c>), whose arrows have other colours.</param>
    /// <param name="width">The base resolution's width.</param>
    /// <param name="height">The base resolution's height, the panel's included.</param>
    /// <param name="x">The position.</param>
    /// <param name="y">The position.</param>
    public Map(ScreenContext context, BattleSprites sprites, IBattlePresentationScripts scripts, BattlePresentationModel model, bool tftd, int width, int height, int x = 0, int y = 0)
        : base(width, height, x, y)
    {
        Context = context ?? throw new ArgumentNullException(nameof(context));
        _sprites = sprites ?? throw new ArgumentNullException(nameof(sprites));
        Model = model ?? throw new ArgumentNullException(nameof(model));
        var icons = context.Content.GetInterface("battlescape").GetElement("icons");
        if (icons is not { Width: { } iconWidth, Height: { } iconHeight })
            throw new InvalidOperationException("The battlescape interface's icons element has no size (Map::_iconWidth, _iconHeight).");
        (IconWidth, IconHeight) = (iconWidth, iconHeight);
        var blank = sprites.Set("BLANKS.PCK").Frame(0) ?? throw new InvalidOperationException("BLANKS.PCK has no first frame, whose size is a map sprite's.");
        (_spriteWidth, _spriteHeight) = (blank.Width, blank.Height);
        _terrain = new MapTerrain(model, sprites);
        _vapor = new VaporClouds(model.Width, model.Length, () => _sprites.Transparencies(Model.Depth)?.Tints ?? 0);
        _leaveVapor = projectile => projectile.AddVapor(_vapor, Scripts!, Seedless);
        ArgumentNullException.ThrowIfNull(scripts);
        Scripts = scripts.Over(model);
        (_itemSprite, _unitSprite) = (new ItemSprite(sprites, Scripts), new UnitSprite(sprites, Scripts, model.Depth != 0, tftd));
        _breath = new UnitBreath(model);
        (_aimText, _outOfRangeText) = (NewAimText(context), NewAimText(context));
        _outOfRangeText.SetText("0%");
        var path = context.Content.GetInterface("battlescape").TryGetElement("pathfinding");
        _pathColors = (path?.Color ?? Green, path?.Color2 ?? Yellow, path?.Border ?? Red);
        SetAimColor(_outOfRangeText, BattleCursorColor.Red, false);
        _messageColor = context.Content.GetInterface("battlescape").GetElement("messageWindows").Color ?? 0;
        _animationFrame = model.AnimationFrame;
        _obstacleTimer = new WidgetTimer(ObstacleInterval, () => Context.Clock());
        _disableObstacles = DisableObstacles;
        _scrollMouseTimer = new WidgetTimer(ScrollInterval, () => Context.Clock());
        _scrollKeyTimer = new WidgetTimer(ScrollInterval, () => Context.Clock());
        Camera = new Camera(blank.Width, blank.Height, model.Width, model.Length, model.Height, this, _scrollMouseTimer, _scrollKeyTimer);
        (_fadeTimer, _fade) = (new WidgetTimer(FadeInterval, () => Context.Clock()), FadeShade);
        (_scrollMouse, _scrollKey) = (Camera.ScrollMouse, Camera.ScrollKey);
    }

    internal ScreenContext Context { get; }

    /// <summary>The battle that is drawn. The map goes with it: the next stage of a mission has another.</summary>
    public BattlePresentationModel Model { get; }

    public Camera Camera { get; }

    /// <summary>The content's scripts over the battle that is drawn.</summary>
    internal IBattleSceneScripts Scripts { get; }

    /// <summary>A UFO's door on the way of a unit's step is opening, whatever opened it (<c>TileEngine::unitOpensDoor</c>'s 3): the walk waits for it.</summary>
    public bool IsDoorOpening(BattlePosition from, int direction, int size)
    {
        _terrain.Sync();
        // A unit on stairs goes through the doors of the level above.
        var level = IndexOf(from) is >= 0 and var stands && TerrainLevel(stands) < -12 ? from.Z + 1 : from.Z;
        for (var x = 0; x < size; x++)
            for (var y = 0; y < size; y++)
                foreach (var (dx, dy, part) in BattleDoorChecks.Of(direction, x, y, rightClick: false))
                    if (IndexOf(new BattlePosition(from.X + x + dx, from.Y + y + dy, level)) is >= 0 and var tile && _terrain.IsDoorOpening(tile, (int)part)) return true;
        return false;
    }

    /// <summary>Map::getIconWidth: the panel's width.</summary>
    public int IconWidth { get; }

    /// <summary>Map::getIconHeight.</summary>
    public int IconHeight { get; }

    /// <summary>Map::getCursorType.</summary>
    public CursorType CursorType { get; private set; } = CursorType.Normal;

    /// <summary>Map's <c>_cursorSize</c>: 2 for the box around a unit of 2x2.</summary>
    public int CursorSize { get; private set; } = 1;

    /// <summary>Map's <c>_arrow</c>, which stands over the selected unit; null before <see cref="Init"/>.</summary>
    public IndexedSurface? Arrow { get; private set; }

    /// <summary>Map's <c>_projectileSet</c>: the bullets of the surface or of the depths; null before <see cref="Init"/>.</summary>
    public BattleSpriteSet? Projectiles { get; private set; }

    /// <summary>Map::getSelectorPosition: the tile under the pointer on the level shown; X and Y may lie one tile outside the map.</summary>
    public BattlePosition SelectorPosition => new(_selectorX, _selectorY, Camera.ViewLevel);

    /// <summary>Map::init.</summary>
    public void Init()
    {
        var arrow = new IndexedSurface(ArrowSize, ArrowSize);
        for (var index = 0; index < ArrowPixels.Length; index++)
        {
            byte color = ArrowPixels[index] switch { 'o' => 16, '#' => 15, _ => 0 };
            arrow.SetPixel(index % ArrowSize, index / ArrowSize, color);
        }
        Arrow = arrow;
        Projectile = null;
        EndExplosions();
        Projectiles = _sprites.Set(Model.Depth == 0 ? "Projectiles" : "UnderwaterProjectiles");
    }

    /// <summary>Map::think: the scroll timers, the obstacles' and the night vision's.</summary>
    public override void Think()
    {
        _scrollMouseTimer.Think(_scrollMouse);
        _scrollKeyTimer.Think(_scrollKey);
        _obstacleTimer.Think(_disableObstacles);
        _fadeTimer.Think(_fade);
    }

    /// <summary>
    /// Map::draw: nothing while the map is valid; else the background in the battle's colour, which is no transparent one as
    /// <see cref="Surface.Draw"/>'s is, and the terrain, or the message that hides another side's turn.
    /// </summary>
    public override void Draw()
    {
        if (!NeedsRedraw) return;
        Invalidate(false);
        if (Buffer is not { } buffer) return;
        buffer.Clear(unchecked((byte)Model.MapBackgroundColor));
        if (IsHidden) DrawMessage(buffer);
        else DrawTerrain(buffer);
    }

    public override void MousePress(InterfaceAction action)
    {
        base.MousePress(action);
        Camera.MousePress(action);
    }

    public override void MouseRelease(InterfaceAction action)
    {
        base.MouseRelease(action);
        Camera.MouseRelease(action);
    }

    public override void KeyboardPress(InterfaceAction action)
    {
        base.KeyboardPress(action);
        Camera.KeyboardPress(action);
    }

    public override void KeyboardRelease(InterfaceAction action)
    {
        base.KeyboardRelease(action);
        Camera.KeyboardRelease(action);
    }

    /// <summary>Map::mouseOver: the camera's edge scroll, then the selector under the pointer.</summary>
    public override void MouseOver(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.MouseOver(action);
        Camera.MouseOver(action);
        (_mouseX, _mouseY) = ((int)action.AbsoluteXMouse, (int)action.AbsoluteYMouse);
        RefreshSelectorPosition();
    }

    /// <summary>Map::setSelectorPosition: the selector goes to the tile at a place of the screen, and the map is drawn again when that is another one.</summary>
    public void SetSelectorPosition(int x, int y)
    {
        var (selectorX, selectorY) = Camera.ConvertScreenToMap(x, y + _spriteHeight / 4);
        if ((selectorX, selectorY) == (_selectorX, _selectorY)) return;
        (_selectorX, _selectorY) = (selectorX, selectorY);
        Invalidate();
    }

    /// <summary>Map::refreshSelectorPosition: the selector where the pointer was last, after the map moved under it.</summary>
    public void RefreshSelectorPosition() => SetSelectorPosition(_mouseX, _mouseY);

    /// <summary>Map::setCursorType: <paramref name="size"/> counts for the normal cursor only.</summary>
    public void SetCursorType(CursorType type, int size = 1)
    {
        CursorType = type;
        CursorSize = type == CursorType.Normal ? size : 1;
        ForgetAnswers();
    }

    /// <summary>Map::setButtonsPressed.</summary>
    public void SetButtonsPressed(byte button, bool pressed) => SetButtonPressed(button, pressed);

    /// <summary>
    /// <c>BattlescapeState::resize</c>'s part of the map: the new base resolution, and the camera moved by half the base's change, so that the
    /// middle stays where it is. While an information screen has the base at 320x200 (<c>maximizeInfoScreens</c>) that is not the change of the
    /// map's size, and the middle moves, as in the reference.
    /// </summary>
    /// <param name="width">The new base resolution's width.</param>
    /// <param name="height">The new base resolution's height.</param>
    /// <param name="baseWidth">The base resolution's width until now (<see cref="Display.BaseWidth"/>).</param>
    /// <param name="baseHeight">The base resolution's height until now.</param>
    public void Resize(int width, int height, int baseWidth, int baseHeight)
    {
        SetWidth(width);
        SetHeight(height);
        Camera.Resize();
        Camera.JumpXY((width - baseWidth) / 2, (height - baseHeight) / 2);
    }

    /// <summary>The angle of a sound in the middle.</summary>
    public const int MiddleAngle = 360;

    /// <summary>
    /// Map::getSoundAngle: the balance of a sound between left and right, 280 to 440 with 360 in the middle.
    /// </summary>
    /// <param name="across"><see cref="BattleSound.Across"/>: the tile's X less its Y.</param>
    public int SoundAngle(int across)
    {
        var middle = Width / 2;
        var place = Math.Clamp(Camera.ConvertMapToScreen(new BattlePosition(across, 0, 0)).X + Camera.MapOffset.X - middle, -middle, middle);
        // 80 degrees to each side, since 90 would mute the other speaker.
        return (int)(MiddleAngle + place / (middle / 80.0));
    }
}
