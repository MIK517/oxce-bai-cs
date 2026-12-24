using System.Globalization;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>Pathfinding.h's <c>PathPreview</c>: what the map shows of a path before the unit walks it.</summary>
[Flags]
public enum BattlePathPreview
{
    None,
    Arrows = 1,
    TimeUnits = 2,
    Energy = 4,
}

/// <summary>What Map::drawTerrain draws for the player who plans: the cursor's text and pictures, the waypoints, the path's preview and the arrows over the selected unit and over what a scanner showed.</summary>
public sealed partial class Map
{
    private const int AimTextWidth = 44;
    private const int AimTextHeight = 18;
    private const int NumberSize = 15;

    // Pathfinding.h's colours, groups of the palette counted from 1. A mod's interface may give the first, the second and the fourth others (_pathColors), but not those of the realistic accuracy's text (TXT_GREEN and the others).
    private const int Red = 3;
    private const int Green = 4;
    private const int White = 6;
    private const int Yellow = 10;
    private const int Brown = 11;

    // Pathfinding::DIR_UP is 8 and DIR_DOWN 9; refreshPath gives the last tile 10.
    private const int DirectionDown = 9;
    private const int PathEnd = 10;

    /// <summary>The frame of <c>Pathfinding</c> under an arrow in the air.</summary>
    private const int PathInAir = 11;

    /// <summary>The frames of <c>Pathfinding</c> that lie over everything come after those that lie on the floor.</summary>
    private const int PathOverlay = 12;

    /// <summary>How low a scanned unit's arrow is: the reference takes a height of 21 for every unit, to tell nothing of it.</summary>
    private const int ScannedUnitHeight = 21;

    private readonly Text _aimText;
    private readonly Text _outOfRangeText;
    private readonly int _messageColor;
    private readonly (int Green, int Yellow, int Red) _pathColors;
    private readonly NumberText _number = new(NumberSize, NumberSize) { Bordered = true };
    private BattleSpriteSet? _pathSprites;

    // The host's last answer about the cursor's tile, and what it was asked.
    private BattleCursorView? _aimView;
    private (BattleCursorAim? Aim, BattlePosition Target, bool Ctrl, long Revision, int Options) _aimAsked;
    private bool _aimTextWithNumbers;
    private BattleCursorView? _aimTextOf;
    private IReadOnlyList<BattleContactMark>? _contacts;
    private long _contactsAsked = -1;

    // The path's tiles, each with one added to its place in _pathMarks; 0 for a tile that is on no path.
    private int[] _pathTiles = [];
    private readonly List<PathMark> _pathMarks = [];

    /// <summary>What <c>Tile</c> keeps of a path: <c>_preview</c>, <c>_TUMarker</c>, <c>_EnergyMarker</c> and <c>_markerColor</c>.</summary>
    private record struct PathMark(int Tile, int Preview, int TimeUnits, int Energy, int Color);

    /// <summary>Who answers what the cursor and Alt show; without it the cursor has no text, and Alt shows no marks. The screen sets it (S17).</summary>
    public IBattleCursorQueries? Queries { get; set; }

    /// <summary>What the player aims (<c>BattlescapeGame::getCurrentAction</c>), or null. The screen sets it with the cursor's type (S17).</summary>
    public BattleCursorAim? Aim { get; set; }

    /// <summary>Map::getWaypoints. The screen adds to the list (S17).</summary>
    public IList<BattlePosition> Waypoints { get; } = [];

    /// <summary>The path that is previewed, or null (<c>Pathfinding::isPathPreviewed</c>). <see cref="UiOptions.BattlePathPreview"/> says what of it shows.</summary>
    public BattlePathView? Path
    {
        get;
        set
        {
            field = value;
            MarkPath(value);
            Invalidate();
        }
    }

    /// <summary><c>_txtAccuracy</c>: small, in high contrast.</summary>
    private static Text NewAimText(ScreenContext context)
    {
        var text = new Text(AimTextWidth, AimTextHeight);
        var language = context.Language ?? throw new InvalidOperationException("The map's texts need a language.");
        text.InitText(context.Content.GetFont("FONT_BIG"), context.Content.GetFont("FONT_SMALL"), language, context.Ui);
        text.SetHighContrast(true);
        return text;
    }

    /// <inheritdoc/>
    public override void InitText(RuntimeFont big, RuntimeFont small, RuntimeLanguage language, UiOptions ui)
    {
        _aimText.InitText(big, small, language, ui);
        _outOfRangeText.InitText(big, small, language, ui);
        _aimTextOf = null;
    }

    /// <summary>Lets the host's answers go, so that the next frame asks for what it shows.</summary>
    private void ForgetAnswers()
    {
        _aimAsked = default;
        _aimView = null;
        _contacts = null;
        _contactsAsked = -1;
    }

    /// <summary>The text at an aiming cursor and its picture. A psi attack's or launch's cursor says 0% instead where the weapon does not reach.</summary>
    private void DrawAim(IndexedSurface surface, BattlePosition at, int x, int y)
    {
        var numbers = Model.Screen.Alt;
        var ranged = !numbers && CursorType is CursorType.Psi or CursorType.Waypoint;
        var info = Context.Ui.BattleCursorInfo && (CursorType != CursorType.Throw || !Context.Ui.BattleThrowCursorPlain);
        var view = info || ranged ? AnswerFor(at) : null;
        if (info && view is not null)
        {
            if (!ReferenceEquals(_aimTextOf, view) || _aimTextWithNumbers != numbers)
            {
                _aimText.SetText(AimText(view, numbers, CursorType != CursorType.Waypoint));
                (_aimTextOf, _aimTextWithNumbers) = (view, numbers);
            }
            var color = view.Exposure is null ? view.Color : view.ExposureColor;
            if (color != BattleCursorColor.Unchanged) SetAimColor(_aimText, color, view.Realistic);
            DrawText(_aimText);
        }
        if (numbers || CursorType == CursorType.Aim) return;
        if (ranged && view is { InRange: false })
        {
            // The reference writes it with the same text, whose colour stays red until another is set.
            SetAimColor(_aimText, BattleCursorColor.Red, false);
            DrawText(_outOfRangeText);
            return;
        }
        var frame = CursorType switch { CursorType.Psi => 11, CursorType.Waypoint => 13, _ => 15 };
        if (_cursorSprites!.Frame(frame + _animationFrame / 4 % 2) is { } sprite) surface.BlitShaded(sprite, x, y, 0);

        void DrawText(Text text)
        {
            text.Draw();
            if (text.Buffer is { } drawn) surface.BlitShaded(drawn, x, y, 0);
        }
    }

    /// <summary>Palette::blockOffset of the colour less one, for a text of high contrast.</summary>
    private void SetAimColor(Text text, BattleCursorColor color, bool realistic) => text.SetColor(unchecked((byte)(color switch
    {
        BattleCursorColor.Green => realistic ? Green : _pathColors.Green,
        BattleCursorColor.Yellow => realistic ? Yellow : _pathColors.Yellow,
        BattleCursorColor.Brown => Brown,
        BattleCursorColor.White => White,
        _ => realistic ? Red : _pathColors.Red,
    } * 16 - 17)));

    /// <summary>
    /// The host's word on the tile, asked for when the aim, the tile, Ctrl, the battle or the options are others, and not for every frame. While a command runs nothing can be asked, and what is known of another tile does not count.
    /// </summary>
    private BattleCursorView? AnswerFor(BattlePosition at)
    {
        if (Aim is not { } aim || Queries is not { } queries) return null;
        var asked = (aim, at, Model.Screen.Ctrl, Model.EventRevision, Context.Ui.Revision);
        if (asked == _aimAsked) return _aimView;
        if (queries.Busy) return null;
        (_aimAsked, _aimView) = (asked, queries.QueryCursor(aim, at, Model.Screen.Ctrl));
        return _aimView;
    }

    /// <summary>The text of Map::drawTerrain at the cursor: the chance or with Ctrl the exposure, and with Alt the psi strength and the damage.</summary>
    private static string AimText(BattleCursorView view, bool numbers, bool newLine)
    {
        var culture = CultureInfo.InvariantCulture;
        var text = view.Exposure is { } exposure ? string.Create(culture, $"> {exposure}% <") : view.Chance is { } chance ? string.Create(culture, $"{chance}%") : "";
        if (!numbers) return text;
        if (!view.NumbersKnown) return text + "\n?-?";
        if (view.PsiStrength is { } lowest) text += lowest + 55 <= 0 ? "0%" : string.Create(culture, $"{lowest}-{lowest + 55}%");
        if (view.Damage is var (low, high)) text += string.Create(culture, $"{(newLine ? "\n" : "")}{low}-{high}{(view.TwoDice ? "*" : "")}");
        return text;
    }

    /// <summary>The waypoints of the tile, once with a crosshair, and numbered for a launch and a spray.</summary>
    private void DrawWaypoints(IndexedSurface surface, BattlePosition at, int x, int y)
    {
        var numbered = Aim is { Kind: BattleAimKind.Launch } or { Spray: true };
        var (across, down) = (2, 2);
        for (var index = 0; index < Waypoints.Count; index++)
        {
            if (Waypoints[index] != at) continue;
            if ((across, down) == (2, 2) && (_cursorSprites ??= _sprites.Set("CURSOR.PCK")).Frame(7) is { } sprite) surface.BlitShaded(sprite, x, y, 0);
            if (!numbered) continue;
            DrawNumber(surface, index + 1, Path is null ? 16 : _messageColor + 1, x + across, y + down, 0);
            across += index + 1 > 9 ? 10 : 6;
            if (across >= 26) (across, down) = (2, down + 8);
        }
    }

    private void DrawNumber(IndexedSurface surface, int value, int color, int x, int y, int marker)
    {
        _number.SetColor(unchecked((byte)color));
        _number.SetValue((uint)value);
        _number.Draw();
        if (_number.Buffer is { } drawn) surface.BlitShaded(drawn, x, y, 0, replacementColorGroup: ColorGroup(marker));
    }

    /// <summary>Pathfinding::refreshPath: what each tile of the path shows. Of a large unit's tiles only the front one has the numbers.</summary>
    private void MarkPath(BattlePathView? path)
    {
        foreach (var mark in _pathMarks) _pathTiles[mark.Tile] = 0;
        _pathMarks.Clear();
        if (path is null) return;
        if (_pathTiles.Length != Model.TileCount) _pathTiles = new int[Model.TileCount];
        var last = (Model.Units.TryGetValue(path.UnitId, out var unit) ? unit.Look?.Size ?? 1 : 1) - 1;
        for (var index = 0; index < path.Steps.Count; index++)
        {
            var step = path.Steps[index];
            var preview = index + 1 < path.Steps.Count ? path.Steps[index + 1].Direction : path.GoesOn ?? PathEnd;
            var color = step.Marker switch { BattlePathMarker.Affordable => _pathColors.Green, BattlePathMarker.ReservedTimeUnits => _pathColors.Yellow, _ => _pathColors.Red };
            for (var x = last; x >= 0; x--)
                for (var y = last; y >= 0; y--)
                {
                    var at = new BattlePosition(step.Position.X + x, step.Position.Y + y, step.Position.Z);
                    if (IndexOf(at) is not (>= 0 and var tile)) continue;
                    ref var place = ref _pathTiles[tile];
                    if (place == 0)
                    {
                        _pathMarks.Add(new(tile, -1, -1, -1, 0));
                        place = _pathMarks.Count;
                    }
                    var mark = _pathMarks[place - 1] with { Preview = preview, Color = color };
                    if (last == 0 || x != 0 && y != 0) mark = mark with { TimeUnits = step.TimeUnitsLeft, Energy = step.EnergyLeft };
                    _pathMarks[place - 1] = mark;
                    // The unit falls from the tile above, whose arrow turns down.
                    if (step.Falls && IndexOf(at with { Z = at.Z + 1 }) is >= 0 and var above && _pathTiles[above] is not 0 and var over && _pathMarks[over - 1].Preview == 0)
                        _pathMarks[over - 1] = _pathMarks[over - 1] with { Preview = DirectionDown };
                }
        }
    }

    /// <summary>The path's arrow on a tile, under what stands before it or once more over everything.</summary>
    private void DrawPathArrow(IndexedSurface surface, int tile, int level, int x, int y, bool over)
    {
        if (Path is null || (Context.Ui.BattlePathPreview & BattlePathPreview.Arrows) == 0 || _pathTiles[tile] is not (not 0 and var place)) return;
        var mark = _pathMarks[place - 1];
        var first = over ? PathOverlay : 0;
        var sprites = _pathSprites ??= _sprites.Set("Pathfinding");
        if (level > 0 && !HasFloor(tile, level) && sprites.Frame(first + PathInAir) is { } air) surface.BlitShaded(air, x, y + 2, 0, replacementColorGroup: ColorGroup(mark.Color));
        if (sprites.Frame(first + mark.Preview) is { } arrow) surface.BlitShaded(arrow, x, y + TerrainLevel(tile), 0, replacementColorGroup: ColorGroup(mark.Color));
    }

    private void DrawPathOverlay(IndexedSurface surface, int tile, int level, int x, int y)
    {
        if (_pathTiles[tile] is not (not 0 and var place) || !Model.SightAt(tile).FloorKnown) return;
        DrawPathArrow(surface, tile, level, x, y, over: true);
        var mark = _pathMarks[place - 1];
        var shown = Context.Ui.BattlePathPreview;
        if (mark.TimeUnits < 0 && mark.Energy < 0) return;
        var arrows = (shown & BattlePathPreview.Arrows) != 0;
        var (timeUnits, energy) = ((shown & BattlePathPreview.TimeUnits) != 0, (shown & BattlePathPreview.Energy) != 0);
        // Above the arrow, and over the feet of a large unit.
        var up = -TerrainLevel(tile) + (arrows ? 7 : 0);
        if (SelectedUnit is { Look.Size: > 1 }) up += arrows ? 1 : 8;
        if (timeUnits) Draw(mark.TimeUnits, energy ? 22 : 29);
        if (energy) Draw(mark.Energy, 29);

        void Draw(int value, int down) => DrawNumber(surface, value, _messageColor + 1, x + 16 - (value > 9 ? 5 : 3), y + down - up, arrows ? 0 : mark.Color);
    }

    private BattleUnitView? SelectedUnit => Model.Units.GetValueOrDefault(Model.Screen.SelectedUnitId);

    /// <summary>
    /// The arrow over the selected unit, and with Alt those of X-COM's contacts. The arrows of the craft's tiles while a base's or craft's deployment is previewed come with Phase 8 branch 8.
    /// </summary>
    private void DrawArrows(IndexedSurface surface)
    {
        if (CursorType == CursorType.None || Arrow is null) return;
        if (Model.Side == Model.Viewer.Faction && SelectedUnit is { Position: { } stands, Look: { } look } unit && stands.Z <= Camera.ViewLevel)
        {
            var walk = WalkingOffset(stands, unit.Direction, look.Size, Model.MotionOf(unit.Id));
            DrawArrow(surface, stands, walk.X, walk.Y, look.Size > 1, unit.Kneeled, (unit.Kneeled ? look.KneelHeight : look.StandHeight) + look.FloatHeight, 0);
        }

        if (!Model.Screen.Alt || Model.Viewer.Faction != BattleFaction.Player || Model.Side != BattleFaction.Player)
        {
            (_contacts, _contactsAsked) = (null, -1);
            return;
        }
        if (_contactsAsked != Model.EventRevision && Queries is { Busy: false } queries) (_contacts, _contactsAsked) = (queries.QueryContacts(), Model.EventRevision);
        if (_contacts is not { } contacts) return;
        for (var index = 0; index < contacts.Count; index++)
        {
            var mark = contacts[index];
            if (mark.Scanned) DrawArrow(surface, mark.Position with { Z = Camera.ViewLevel }, 0, 0, mark.Large, mark.Kneeled, ScannedUnitHeight, 0);
            else if (mark.Position.Z == Camera.ViewLevel) DrawArrow(surface, mark.Position, 0, 0, mark.Large, mark.Kneeled, mark.UnitHeight, Red);
        }
    }

    /// <summary>An arrow over the head of a unit of this height; one that kneels has it a little higher than its height asks.</summary>
    private void DrawArrow(IndexedSurface surface, BattlePosition at, int offsetX, int offsetY, bool large, bool kneeled, int height, int color)
    {
        var (x, y) = Camera.ConvertMapToScreen(at);
        x += Camera.MapOffset.X + offsetX + _spriteWidth / 2 - ArrowSize / 2;
        y += Camera.MapOffset.Y + offsetY + (large ? 4 : 0) + LevelHeight - height - (kneeled ? 2 : 0) - ArrowSize + ArrowBob[_animationFrame % 8];
        surface.BlitShaded(Arrow!, x, y, 0, replacementColorGroup: ColorGroup(color));
    }
}
