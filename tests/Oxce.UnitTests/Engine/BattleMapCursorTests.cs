using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Rendering;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>
/// The cursor's text, the waypoints, the path's numbers and the marks of the map widget (Phase 8 branch 3 S15): when the host is asked, and what no private save shows. <c>PrivateBattleMapTests</c> compares the drawing with the
/// reference's own.
/// </summary>
public sealed partial class BattleMapTerrainTests
{
    /// <summary>The colour of a step that the unit can pay for.</summary>
    private const int Lit = 4;

    /// <summary>The colour of the harness's interface for the battle's messages.</summary>
    private const int MessageColor = 13;

    private static readonly BattleCursorAim Shot = new(1, 2, BattleAimKind.AimedShot);
    private static readonly BattlePosition Aimed = new(1, 1, 0);

    private sealed class Host : IBattleCursorQueries
    {
        public List<(BattleCursorAim Aim, BattlePosition Target, bool Ctrl)> Asked { get; } = [];
        public int AskedForContacts { get; private set; }
        public BattleCursorView? Answer { get; set; }
        public IReadOnlyList<BattleContactMark>? Contacts { get; set; } = [];
        public bool Busy { get; set; }

        public BattleCursorView? QueryCursor(BattleCursorAim aim, BattlePosition target, bool ctrl)
        {
            Asked.Add((aim, target, ctrl));
            return Answer;
        }

        public IReadOnlyList<BattleContactMark>? QueryContacts()
        {
            AskedForContacts++;
            return Contacts;
        }
    }

    private static BattleCursorView Answer(int? chance = 50, BattleCursorColor color = BattleCursorColor.Green, bool inRange = true) => new(Aimed, chance, color, inRange);

    private static (Map Map, Host Host, UiOptions Ui) Aiming(CursorType type = CursorType.Aim, BattleCursorView? answer = null, BattlePresentationModel? model = null)
    {
        var harness = new ScreenHarness();
        harness.Context.Ui.BattleCursorInfo = true;
        var map = NewMap(model ?? Model([]), harness);
        var host = new Host { Answer = answer ?? Answer() };
        (map.Queries, map.Aim) = (host, Shot);
        map.SetCursorType(type);
        PointAt(map, Aimed);
        return (map, host, harness.Context.Ui);
    }

    private static void Frame(Map map)
    {
        map.Animate(true);
        map.Draw();
    }

    /// <summary>The cursor's text as the reference's Text of 44x18 draws it.</summary>
    private static Blit Written(string content, int color)
    {
        var context = new ScreenHarness().Context;
        var text = new Text(44, 18);
        text.InitText(context.Content.GetFont("FONT_BIG"), context.Content.GetFont("FONT_SMALL"), context.Language!, context.Ui);
        text.SetHighContrast(true);
        text.SetColor((byte)(color * 16 - 17));
        text.SetText(content);
        text.Draw();
        return new(text.Buffer!, At: Aimed);
    }

    private static Blit Box(int frame) => Of("CURSOR.PCK", frame, at: Aimed);

    [Fact]
    public void TheHostIsAskedForTheCursorOnlyWhenItsAnswerMayBeAnother()
    {
        var (map, host, ui) = Aiming();
        for (var step = 0; step < 5; step++) Frame(map);
        Assert.Equal([(Shot, Aimed, false)], host.Asked);
        // Alt shows what is known already.
        map.Model.Screen = map.Model.Screen with { Alt = true };
        Frame(map);
        Assert.Single(host.Asked);
        PointAt(map, new(2, 1, 0));
        Frame(map);
        map.Model.Screen = map.Model.Screen with { Ctrl = true };
        Frame(map);
        map.Aim = Shot with { Kind = BattleAimKind.SnapShot };
        Frame(map);
        Assert.Equal([(Shot, Aimed, false), (Shot, new(2, 1, 0), false), (Shot, new(2, 1, 0), true), (map.Aim, new(2, 1, 0), true)], host.Asked);
        // An event, a view, and the cursor set anew.
        map.Model.Apply(new BattleUnitsChanged(BattleFaction.Player, []));
        Frame(map);
        Assert.Equal(5, host.Asked.Count);
        map.Model.Take(Model([]));
        Frame(map);
        Assert.Equal(6, host.Asked.Count);
        map.SetCursorType(CursorType.Aim);
        Frame(map);
        Assert.Equal(7, host.Asked.Count);
        // A refusal is an answer too.
        host.Answer = null;
        PointAt(map, Aimed);
        for (var step = 0; step < 3; step++) Frame(map);
        Assert.Equal(8, host.Asked.Count);
        // While a command runs nothing is asked, and it is afterwards.
        host.Busy = true;
        PointAt(map, new(2, 1, 0));
        Frame(map);
        Assert.Equal(8, host.Asked.Count);
        host.Busy = false;
        Frame(map);
        Assert.Equal(9, host.Asked.Count);
        // The host counts by the options too: new ones ask again, once.
        ui.Apply(UserOptions.Defaults.With("oxceShowAccuracyOnCrosshair", "2").With("battleRealisticAccuracy", "true"));
        for (var step = 0; step < 3; step++) Frame(map);
        Assert.Equal(10, host.Asked.Count);
        // No text, no question; and none for a cursor that does not aim.
        map.SetCursorType(CursorType.Normal);
        Frame(map);
        map.SetCursorType(CursorType.Aim);
        map.Aim = null;
        Frame(map);
        map.Aim = Shot;
        ui.BattleCursorInfo = false;
        Frame(map);
        Assert.Equal(10, host.Asked.Count);
    }

    [Fact]
    public void AltShowsTheNumbersThatThePlayerKnows()
    {
        var known = Answer() with { NumbersKnown = true };
        Check(CursorType.Aim, Answer(), "50%\n?-?");
        Check(CursorType.Aim, known with { Damage = (0, 60) }, "50%\n0-60");
        Check(CursorType.Aim, known with { Damage = (5, 60), TwoDice = true }, "50%\n5-60*");
        Check(CursorType.Waypoint, known with { Chance = null, Damage = (5, 60) }, "5-60");
        Check(CursorType.Psi, known with { Chance = null, PsiStrength = -5 }, "-5-50%");
        Check(CursorType.Psi, known with { Chance = null, PsiStrength = -54 }, "-54-1%");
        Check(CursorType.Psi, known with { Chance = null, PsiStrength = -55 }, "0%");
        Check(CursorType.Psi, known with { PsiStrength = 1, Damage = (2, 3) }, "50%1-56%\n2-3");

        static void Check(CursorType type, BattleCursorView view, string text)
        {
            var (map, _, _) = Aiming(type, view);
            map.Model.Screen = map.Model.Screen with { Alt = true };
            // With Alt the cursor has no picture.
            Blit[] box = type == CursorType.Aim ? [Box(6), Box(6)] : [Box(0), Box(3)];
            AssertDraws(map, [.. box, Written(text, 4)]);
        }
    }

    [Fact]
    public void ACursorOutOfRangeSaysSoWhateverTheOptionAndItsColourStays()
    {
        foreach (var (type, picture) in new[] { (CursorType.Psi, 11), (CursorType.Waypoint, 13), (CursorType.Throw, 15) })
        {
            var (map, host, ui) = Aiming(type, Answer(null, BattleCursorColor.Unchanged, inRange: false));
            ui.BattleCursorInfo = false;
            // A throw's range is in its number.
            var ranged = type != CursorType.Throw;
            AssertDraws(map, Box(0), Box(3), ranged ? Written("0%", 3) : Box(picture));
            Assert.Equal(ranged ? 1 : 0, host.Asked.Count);
            host.Answer = Answer(7, BattleCursorColor.Unchanged);
            map.SetCursorType(type);
            ui.BattleCursorInfo = true;
            for (var step = 0; step < 4; step++) map.Animate(false);
            // The number has no colour of its own, and so the last one's: red, or none before any.
            if (ranged) AssertDraws(map, Box(0), Box(3), Written("7%", 3), Box(picture + 1));
        }
        var (plain, asked, plainUi) = Aiming(CursorType.Throw);
        plainUi.BattleThrowCursorPlain = true;
        AssertDraws(plain, Box(0), Box(3), Box(15));
        Assert.Empty(asked.Asked);
    }

    [Fact]
    public void TheMarksAreAskedForWithAltOnTheSidesTurnOnly()
    {
        var (map, host, _) = Aiming(CursorType.Normal);
        host.Contacts = [new(new(2, 2, 1), false, false, false, 18), new(new(2, 2, 0), false, true, false, 18), new(new(0, 1, 0), true, false, true, 0)];
        for (var step = 0; step < 2; step++) Frame(map);
        Assert.Equal(0, host.AskedForContacts);
        map.Model.Screen = map.Model.Screen with { Alt = true };
        host.Busy = true;
        Frame(map);
        Assert.Equal(0, host.AskedForContacts);
        host.Busy = false;
        // At the eighth step the arrow is at its highest.
        for (var step = 0; step < 5; step++) Frame(map);
        Assert.Equal(1, host.AskedForContacts);
        // The arrow lies nine pixels over the head, in red where the unit was seen; that on another level is left out.
        var arrow = map.Arrow!;
        var (box, up) = (Of("CURSOR.PCK", 0, at: Aimed), Of("CURSOR.PCK", 3, at: Aimed));
        AssertDraws(map, box, up, new(Shifted(arrow), 0, 24 - 18 + 4 - 9, Color: 3, At: new(2, 2, 0)), new(Shifted(arrow), 0, 24 - 21 - 2 - 9, At: new(0, 1, 0)));
        // Alt pressed again, or the battle told anew.
        map.Model.Screen = map.Model.Screen with { Alt = false };
        Frame(map);
        map.Model.Screen = map.Model.Screen with { Alt = true };
        Frame(map);
        Assert.Equal(2, host.AskedForContacts);
        map.Model.Apply(new BattleUnitsChanged(BattleFaction.Player, []));
        Frame(map);
        Assert.Equal(3, host.AskedForContacts);
        // In the aliens' turn, which may still be shown when the host's battle is in X-COM's next one, there are none.
        map.Model.Apply(new BattleSideChanged(3, BattleFaction.Hostile));
        Frame(map);
        Assert.Equal(3, host.AskedForContacts);
        AssertDraws(map, box, up);
        map.Model.Apply(new BattleSideChanged(4, BattleFaction.Player));
        Frame(map);
        Assert.Equal(4, host.AskedForContacts);
        map.SetCursorType(CursorType.None);
        Frame(map);
        Assert.Equal(4, host.AskedForContacts);

        // The arrow is in the middle of the tile's 32 pixels.
        static IndexedSurface Shifted(IndexedSurface arrow)
        {
            var wide = new IndexedSurface(32, arrow.Height);
            wide.BlitShaded(arrow, 12, 0, 0);
            return wide;
        }
    }

    [Fact]
    public void APathsNumbersAreThoseOfItsLastVisitAndMayLeaveTheMap()
    {
        // The host's answer is data: a step outside the client's map draws nothing.
        var harness = new ScreenHarness();
        var ui = harness.Context.Ui;
        var map = NewMap(Model([Tile(Aimed, 0, Part(BattleTilePart.Floor, Floor))]), harness);
        ui.BattlePathPreview = BattlePathPreview.TimeUnits;
        map.Path = new(1, Aimed, BattleMoveType.Normal, [new(Aimed, 2, 30, 8, BattlePathMarker.Affordable), new(new(-1, 1, 0), 6, 20, 7, BattlePathMarker.Affordable), new(Aimed, 2, 9, 6, BattlePathMarker.Unaffordable)], 0, 0, "");
        AssertDraws(map, Terrain(0, at: Aimed), Number(9, 13, 29, 3));
        ui.BattlePathPreview |= BattlePathPreview.Energy;
        AssertDraws(map, Terrain(0, at: Aimed), Number(9, 13, 22, 3), Number(6, 13, 29, 3));
        map.Path = null;
        AssertDraws(map, Terrain(0, at: Aimed));

        static Blit Number(uint value, int x, int y, int color)
        {
            var number = new NumberText(15, 15) { Bordered = true };
            number.SetColor(MessageColor + 1);
            number.SetValue(value);
            number.Draw();
            var placed = new IndexedSurface(32, 15);
            placed.BlitShaded(number.Buffer!, x, 0, 0);
            return new(placed, 0, y, Color: color, At: Aimed);
        }
    }

    [Fact]
    public void ThePathsArrowTurnsDownWhereTheUnitFallsAndMarksTheAir()
    {
        const int down = 9, end = 10, air = 11, overlay = 12;
        BattlePosition low = new(1, 1, 0), high = new(1, 1, 1);
        var step = new BattlePathStepView(low, 9, 20, 20, BattlePathMarker.Affordable) { Falls = true };
        BattlePathView path = new(1, low, BattleMoveType.Normal, [new(high, 2, 20, 20, BattlePathMarker.Affordable), step], 0, 0, "");
        // The step before the fall goes on to the north (0), as a path tells it that names no way down.
        var way = path with { Steps = [path.Steps[0], step with { Direction = 0 }] };
        var lit = Tile(low, 0, Part(BattleTilePart.Floor, Floor));
        AssertDraws(Shown(path, lit), [.. Arrows(high, down, 0), .. Arrows(low, end, 0)]);
        AssertDraws(Shown(way, lit), [.. Arrows(high, down, 0), .. Arrows(low, end, 0)]);
        AssertDraws(Shown(way with { Steps = [way.Steps[0], way.Steps[1] with { Falls = false }] }, lit), [.. Arrows(high, 0, 0), .. Arrows(low, end, 0)]);
        // A path that goes on where the side knows nothing shows the way there.
        AssertDraws(Shown(path with { GoesOn = 3 }, lit), [.. Arrows(high, down, 0), .. Arrows(low, 3, 0)]);
        // What stands as high as the level is the floor of the tile above.
        AssertDraws(Shown(path, lit with { TerrainLevel = -24 }), [.. Arrows(high, down, 0, floor: true), .. Arrows(low, end, -24)]);

        Map Shown(BattlePathView shown, BattleTileView below)
        {
            var harness = new ScreenHarness();
            harness.Context.Ui.BattlePathPreview = BattlePathPreview.Arrows;
            var map = NewMap(Model([below, Tile(high, 0)]), harness);
            map.Camera.SetViewLevel(1);
            map.Path = shown;
            return map;
        }

        // The tile's own floor lies under its arrow; those over everything come last, but touch no pixel of another.
        static Blit[] Arrows(BattlePosition at, int frame, int y, bool floor = false) =>
        [
            .. at.Z == 0 ? [Terrain(0, at: at)] : Array.Empty<Blit>(),
            .. at.Z == 0 || floor ? Array.Empty<Blit>() : [Of("Pathfinding", air, y: 2, color: Lit, at: at), Of("Pathfinding", overlay + air, y: 2, color: Lit, at: at)],
            Of("Pathfinding", frame, y: y, color: Lit, at: at), Of("Pathfinding", overlay + frame, y: y, color: Lit, at: at),
        ];
    }

    [Fact]
    public void TheRealisticTextKeepsItsOwnColours()
    {
        foreach (var (color, group) in new[] { (BattleCursorColor.Green, 4), (BattleCursorColor.Yellow, 10), (BattleCursorColor.Red, 3), (BattleCursorColor.Brown, 11), (BattleCursorColor.White, 6) })
        {
            var (map, _, _) = Aiming(answer: Answer(color: BattleCursorColor.Yellow) with { Realistic = true, Exposure = 40, ExposureColor = color });
            AssertDraws(map, Box(6), Box(6), Written("> 40% <", group));
        }
    }

    [Fact]
    public void AFrameWithACursorWaypointsAndAPathAllocatesNothing()
    {
        var (map, _, ui) = Aiming(CursorType.Psi, Answer(inRange: false), Model([Tile(Aimed, 0, Part(BattleTilePart.Floor, Floor))]));
        ui.BattlePathPreview = BattlePathPreview.TimeUnits | BattlePathPreview.Energy;
        map.Path = new(1, Aimed, BattleMoveType.Normal, [new(Aimed, 2, 30, 8, BattlePathMarker.Affordable)], 0, 0, "");
        map.Aim = Shot with { Kind = BattleAimKind.Launch };
        for (var index = 0; index < 12; index++) map.Waypoints.Add(Aimed);
        for (var step = 0; step < 16; step++) Frame(map);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var step = 0; step < 16; step++) Frame(map);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Theory]
    [InlineData("0", "true", false)]
    [InlineData("1", "false", false)]
    [InlineData("1", "true", true)]
    [InlineData("2", "false", true)]
    public void TheOptionsOfTheCursorAndThePathAreTaken(string shown, string extender, bool info)
    {
        var options = UserOptions.Defaults.With("oxceShowAccuracyOnCrosshair", shown).With("battleUFOExtenderAccuracy", extender).With("battleNewPreviewPath", "5").With("oxceDisableInfoOnThrowCursor", extender);
        var ui = new ScreenHarness(options: options).Context.Ui;
        Assert.Equal((info, extender == "true", BattlePathPreview.Arrows | BattlePathPreview.Energy), (ui.BattleCursorInfo, ui.BattleThrowCursorPlain, ui.BattlePathPreview));
        Assert.Equal(BattlePathPreview.Arrows | BattlePathPreview.TimeUnits, new ScreenHarness(options: options.With("traceAI", "true")).Context.Ui.BattlePathPreview);
    }
}
