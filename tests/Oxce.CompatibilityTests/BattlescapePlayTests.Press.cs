using Oxce.Core.Options;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>What a press does while others play, by the port's own option (<see cref="UserOptionCatalog.OthersPlayPressId"/>, ADR 0055).</summary>
public sealed partial class BattlescapePlayTests
{
    /// <summary>Speeds at which a call takes ten ticks of <see cref="Playing"/>, so that the quick mode is ten times as fast.</summary>
    private static UserOptions Slow() => With(("battleXcomSpeed", "160"), ("battleAlienSpeed", "160"));

    /// <summary>Three steps of the alien, and how long they are shown when <paramref name="press"/> comes in the first.</summary>
    private static List<BattlePosition?> AlienWalks(Playing play, Action press)
    {
        var id = play.Arena.Alien.Id;
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile), Go(id, At(15, 10), At(14, 10), 6), Go(id, At(14, 10), At(13, 10), 6), Go(id, At(13, 10), At(12, 10), 6));
        play.Tick(3);
        press();
        Assert.True(play.Screen.IsPlaying);
        var seen = new List<BattlePosition?>();
        for (; play.Screen.IsPlaying && seen.Count < 1000; play.Tick()) seen.Add(Shown(play, id).Position);
        Assert.Equal(At(12, 10), Shown(play, id).Position);
        return seen;
    }

    [Fact]
    public void APressSpeedsOthersUpByDefaultUntilTheirTurnIsOver()
    {
        Assert.Equal(((int)OthersPlayPress.SpeedUp, "STR_BATTLESCAPE"),
            (UserOptions.Defaults.GetInt(UserOptionCatalog.OthersPlayPressId), Assert.Single(UserOptionCatalog.PortOnly).Category));
        int unpressed;
        using (var waits = new Playing(mods, Mover(), Slow(), press: OthersPlayPress.SpeedUp)) unpressed = AlienWalks(waits, static () => { }).Count;

        using var play = new Playing(mods, Mover(), Slow(), press: OthersPlayPress.SpeedUp);
        var ui = play.Context.Layer.Ui;
        var seen = AlienWalks(play, () => play.Click(100, 60));
        // Every step is still shown, only faster.
        Assert.Equal([At(15, 10), At(14, 10), At(13, 10)], seen.Distinct().Where(static at => at != At(12, 10)));
        Assert.InRange(seen.Count, 10, unpressed / 2);
        Assert.Equal((true, false, "STR_QUICK_MODE_ACTIVATED"), (ui.QuickAliens, ui.QuickPlayer, play.Warning));
        // A second press does not switch it off.
        play.Hear(Go(play.Arena.Alien.Id, At(12, 10), At(11, 10), 6));
        play.Key('x');
        Assert.True(ui.QuickAliens);
        play.Finish();
        play.Hear(new BattleSideChanged(2, BattleFaction.Player), new NextTurnScreenPushed(2, BattleFaction.Player));
        Assert.Equal((false, 160, 160), (ui.QuickAliens, ui.AlienSpeed, ui.PlayerSpeed));
    }

    [Fact]
    public void CtrlSEndsWhatAPressSpedUp()
    {
        using var play = new Playing(mods, Mover(), Slow(), press: OthersPlayPress.SpeedUp);
        var ui = play.Context.Layer.Ui;
        var pressed = AlienWalks(play, () => play.Click(100, 60)).Count;
        using var other = new Playing(mods, Mover(), Slow(), press: OthersPlayPress.SpeedUp);
        var ended = AlienWalks(other, () =>
        {
            other.Click(100, 60);
            other.Key('s', Ctrl);
        }).Count;
        Assert.Equal((true, false), (ui.QuickAliens, other.Context.Layer.Ui.QuickAliens));
        Assert.True(ended > 2 * pressed, $"{ended} against {pressed}");
    }

    [Fact]
    public void APressDoesNothingWhileOthersPlayWhereTheOptionSaysSo()
    {
        using var waits = new Playing(mods, Mover(), Slow(), press: OthersPlayPress.None);
        using var play = new Playing(mods, Mover(), Slow(), press: OthersPlayPress.None);
        Assert.Equal(AlienWalks(waits, static () => { }), AlienWalks(play, () =>
        {
            play.Click(100, 60);
            play.Click(100, 60, Right);
            play.Key('x');
        }));
        Assert.Equal((false, ""), (play.Context.Layer.Ui.QuickAliens, play.Warning));
    }

    /// <summary>ProjectileFlyBState::cancel, which asks for no side.</summary>
    [Theory]
    [InlineData(OthersPlayPress.None)]
    [InlineData(OthersPlayPress.SpeedUp)]
    public void TheRightButtonEndsTheFlightOfAnothersShot(OthersPlayPress press)
    {
        Assert.True(Flight(Right) < Flight(1));

        int Flight(byte button)
        {
            using var play = new Playing(mods, Mover(), Paced(("battleFireSpeed", "1")), press: press);
            play.Hear(new BattleSideChanged(1, BattleFaction.Hostile), Shoots(play.Arena.Alien.Id));
            for (var ticks = 0; play.Screen.Map.Projectile is null; ticks++)
            {
                Assert.InRange(ticks, 0, 100);
                play.Tick();
            }
            play.Click(100, 60, button);
            return While(play, () => play.Screen.Map.Projectile is not null).Count(static flies => flies);
        }
    }

    /// <summary>A soldier that panics as this player's turn opens is no order of the player's: a press works, for as long as it is shown.</summary>
    [Fact]
    public void ASoldierThatPanicsIsSpedUpAndNoOrderAfterIt()
    {
        var (calm, usual) = Panic(OthersPlayPress.SpeedUp, pressed: false);
        var (hurried, after) = Panic(OthersPlayPress.SpeedUp, pressed: true);
        Assert.InRange(hurried, 1, calm / 2);
        // But for where in a call the press came.
        Assert.InRange(after, usual - 10, usual + 10);
        Assert.Equal(calm, Panic(OthersPlayPress.None, pressed: true).Panics);
        Assert.Equal(0, Panic(OthersPlayPress.Skip, pressed: true).Panics);

        (int Panics, int Order) Panic(OthersPlayPress press, bool pressed)
        {
            using var play = new Playing(mods, Mover(), Slow(), press: press);
            var id = play.Arena.Soldier.Id;
            Hear(new EndTurn(id), Go(id, At(10, 10), At(11, 10), 2), Go(id, At(11, 10), At(12, 10), 2));
            play.Tick(3);
            if (pressed) play.Click(100, 60);
            var panics = While(play, static () => 0).Count;
            Assert.Equal((At(12, 10), false, false), (Shown(play, id).Position, play.Context.Layer.Ui.QuickPlayer, play.Context.Layer.Ui.QuickAliens));
            Hear(null, Go(id, At(12, 10), At(13, 10), 2));
            return (panics, While(play, static () => 0).Count);

            void Hear(ICampaignCommand? command, params ICampaignEvent[] events)
            {
                play.ReportsNothing = false;
                play.Context.Feed!.OnEvents(new SessionEvents(PlayerId.Local, command, events));
                play.Tick();
            }
        }
    }

    /// <summary>Between two things that it shows the screen waits for the host, and a click counts there too; the click that ends the turn does not.</summary>
    [Fact]
    public void AClickWhileTheHostThinksSpeedsUpWhatComes()
    {
        var arena = Armed();
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = new ManualSessionScheduler() };
        using var play = new Playing(mods, arena, existing: session, press: OthersPlayPress.SpeedUp);
        var ui = play.Context.Layer.Ui;
        play.Click(play.Screen.EndTurnButton);
        Assert.Equal((true, false), (play.Commands.EndTurnOpen, ui.QuickAliens));
        play.Click(100, 60);
        Assert.Equal((true, false), (ui.QuickAliens, ui.QuickPlayer));
    }
}
