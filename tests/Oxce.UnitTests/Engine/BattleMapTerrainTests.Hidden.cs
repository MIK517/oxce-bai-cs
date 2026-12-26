using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>What stands in the map's place while another side moves out of sight (<c>Map::draw</c>, <c>BattlescapeMessage</c>), and a projectile that flies through what the side does not see; Phase 8 branch 3 S22.</summary>
public sealed partial class BattleMapTerrainTests
{
    /// <summary>A map in the turn that the AI plays for a side, at a unit that is not seen.</summary>
    private static Map HiddenMap(ScreenHarness harness, BattleFaction side = BattleFaction.Hostile, int progress = 50)
    {
        var map = NewMap(Model([]), harness);
        map.Model.Apply(new BattleSideChanged(3, side));
        map.Model.Apply(new AiUnitSelected(-1, side, progress));
        map.Invalidate();
        map.Draw();
        return map;
    }

    [Theory]
    [InlineData(BattleFaction.Hostile, 33)]
    [InlineData(BattleFaction.Neutral, 65)]
    public void TheMessageIsAWindowInTheMiddleAboveThePanelWithTheAisProgress(BattleFaction side, byte color)
    {
        var harness = new ScreenHarness();
        var map = HiddenMap(harness, side);
        var picture = harness.Context.Content.GetSurface("TAC00.SCR");
        byte At(int x, int y) => map.Buffer!.GetPixel(x, y);
        // Window::draw's border with high contrast from the colour 255, and the picture inside it.
        Assert.Equal([5, 3, 1, 3, 5], Enumerable.Range(0, 5).Select(step => (int)At(step, 60)));
        Assert.Equal((5, Background), (At(0, 143), At(0, 144)));
        Assert.Equal(picture.GetPixel(20, 120), At(20, 120));
        // The bar of 102x5: its border, half of the inside, and nothing in the rest.
        Assert.Equal((1, 1, color, color), (At(200, 20), At(301, 24), At(201, 21), At(250, 23)));
        Assert.NotEqual(color, At(251, 22));
        Assert.Equal(("STR_HIDDEN_MOVEMENT", "STR_THINKING", 13, 13), (map.Message.Text.Content, map.Message.Thinking.Content, map.Message.Text.Color, map.Message.Thinking.Color));
        Assert.Contains(Enumerable.Range(60, 24), y => Enumerable.Range(60, 200).Any(x => At(x, y) != At(20, 120)));
        // What the host thinks through hides the map for its own side and progress.
        map.Model.Apply(new BattleSideChanged(4, BattleFaction.Player));
        Assert.False(map.IsHidden);
        map.Thinking = new BattleAiProgress(side, -1, -1) { Percent = 20 };
        Assert.Equal((true, true), (map.IsHidden, map.NeedsRedraw));
        map.Draw();
        Assert.Equal((color, 20), (At(220, 22), map.Message.Bar.Value));
        Assert.NotEqual(color, At(221, 22));
    }

    [Fact]
    public void TheProgressBarGoesWithItsOptionAndTheMessageWithTheMapsSize()
    {
        var harness = new ScreenHarness(options: UserOptions.Defaults.With("oxceDisableThinkingProgressBar", "true"));
        var map = HiddenMap(harness);
        Assert.Equal((false, false, true), (map.Message.Bar.Visible, map.Message.Thinking.Visible, map.Message.Text.Visible));
        Assert.Equal(map.Buffer!.GetPixel(150, 22), map.Buffer.GetPixel(210, 22));
        map.Resize(640, 400, 320, 200);
        map.Draw();
        Assert.Equal((160, 72, 200), (map.Message.X, map.Message.Y, map.Message.Height));
        Assert.Equal((Background, 5, 5, Background), (map.Buffer.GetPixel(159, 80), map.Buffer.GetPixel(160, 80), map.Buffer.GetPixel(200, 271), map.Buffer.GetPixel(200, 272)));
        harness.Context.Ui.Apply(UserOptions.Defaults);
        map.Invalidate();
        map.Draw();
        Assert.Equal((true, 33), (map.Message.Bar.Visible, map.Buffer.GetPixel(361, 93)));
        // Another language's texts are taken when it changes.
        harness.Context.Language = RuntimeLanguage.Load("en-US", 0, "en-US", static _ => [], static _ => false,
            new Dictionary<string, IReadOnlyDictionary<string, string>> { ["en-US"] = new Dictionary<string, string> { ["STR_THINKING"] = "HMM" } });
        map.Invalidate();
        map.Draw();
        Assert.Equal("HMM", map.Message.Thinking.Content);
        // The background is asked for at each drawing.
        map.MessageBackground = static () => "BACK_HARNESS";
        map.Invalidate();
        map.Draw();
        Assert.Same(harness.Context.Content.GetSurface("BACK_HARNESS"), map.Message.Window.Background);
    }

    [Fact]
    public void AFrameWithTheMessageAllocatesNothing()
    {
        var map = HiddenMap(new ScreenHarness());
        for (var frame = 0; frame < 100; frame++) Frame();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 16; frame++) Frame();
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 0);

        void Frame()
        {
            map.Invalidate();
            map.Draw();
        }
    }

    /// <summary>Map's <c>_projectileInFOV</c>: a bullet is drawn, and the camera follows it, where the side sees it; the particles that are elsewhere are not told.</summary>
    [Fact]
    public void ABulletIsNotDrawnWhileItFliesOutOfSight()
    {
        var map = NewMap();
        var way = East(45);
        // Of the way the voxels 10 to 19 and the last five are not seen.
        BattlePosition[] seen = [.. way[..10], .. way[20..40]];
        var projectile = Fly(map, Flight(Bullet, seen) with { Gaps = [new(10, 10), new(30, 5)] }, 9);
        Assert.Equal((true, way[9]), (projectile.IsSeen, projectile.Position));
        AssertFlies(map, [.. Drawn(9)]);
        Assert.True(projectile.Move());
        Assert.Equal((false, way[9]), (projectile.IsSeen, projectile.Position));
        AssertFlies(map);
        for (var call = 0; call < 15; call++) Assert.True(projectile.Move());
        Assert.Equal((true, way[25]), (projectile.IsSeen, projectile.Position));
        AssertFlies(map, [.. Drawn(25)]);
        projectile.Skip();
        Assert.False(projectile.IsSeen);
        // It leaves its vapour where it is seen: at each of the thirty voxels but the first.
        map = Clouded((_, _, _) => Still);
        map.Launch(Flight(Trail, seen) with { Gaps = [new(10, 10), new(30, 5)] }).Skip();
        map.Animate(false);
        Assert.Equal(29, map.VaporCount);
        // One of which nothing is seen has no place, and one that is not seen yet leaves the camera.
        map = NewMap();
        var camera = map.Camera.MapOffset;
        map.Launch(new UnitFired(-1, -1, -1, BattleAimKind.SnapShot, [], 4) { Gaps = [new(0, 9)], Unseen = new(0, 0, false, false, CameraFollows: true) });
        AssertFlies(map);
        Put(map, seen[0], -1, 50);
        map.Launch(Flight(Bullet with { CameraFollows = true, Sprite = -1 }, seen) with { Gaps = [new(0, 1)] });
        camera = map.Camera.MapOffset;
        AssertFlies(map);
        Assert.Equal(camera, map.Camera.MapOffset);
        Assert.True(map.Projectile!.Move());
        map.Invalidate();
        map.Draw();
        Assert.NotEqual(camera, map.Camera.MapOffset);

        IEnumerable<Drawn> Drawn(int at) => Enumerable.Range(0, 35).Select(part => (Part: part, At: Math.Max(0, at + 1 - part))).Where(static drawn => drawn.At is < 10 or >= 20 and < 40)
            .OrderBy(drawn => way[drawn.At].X / 16).ThenBy(static drawn => drawn.Part)
            .SelectMany(drawn => new Drawn[] { new(Particle(drawn.Part), way[drawn.At] with { Z = 2 }, 16), new(Particle(drawn.Part), way[drawn.At]) });
    }
}
