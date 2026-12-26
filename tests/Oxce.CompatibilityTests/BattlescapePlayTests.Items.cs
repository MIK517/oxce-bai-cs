using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>The screens of a medikit, a scanner and a mind probe, opened from the battlescape (<c>MedikitState</c>, <c>ScannerState</c>, <c>UnitInfoState</c>).</summary>
public sealed partial class BattlescapePlayTests
{
    private const string Medikit = "- type: GRENADE\n    battleType: 6\n    costUse: {time: 10}\n    heal: 3\n    stimulant: 2\n    painKiller: 2\n    medikitTargetSelf: true\n";
    private const string Scanner = "- type: GRENADE\n    battleType: 7\n    costUse: {time: 8}\n";
    private const string Probe = "- type: GRENADE\n    battleType: 8\n    costUse: {time: 12}\n";

    private static (Arena Arena, BattleItem Held) Holding(string item) =>
        BattleThrowingTests.Load(more: rules => BattleTestSupport.Replaced(rules, "- type: GRENADE\n    battleType: 4\n", item));

    private static void UseHeld(Playing play)
    {
        play.Click(play.Screen.RightHand.Picture);
        play.Key("keyBattleActionItem1");
        play.Tick();
    }

    private Playing Listed(Arena arena, List<ICampaignCommand> sent) => new(mods, arena, answer: command =>
    {
        sent.Add(command);
        return null;
    });

    [Fact]
    public void AMedikitsButtonsAreCommandsAndItsUsesRunOut()
    {
        var (arena, held) = Holding(Medikit);
        (held.HealQuantity, held.StimulantQuantity, held.PainKillerQuantity) = (3, 2, 2);
        List<ICampaignCommand> sent = [];
        using var play = Listed(arena, sent);
        UseHeld(play);
        var screen = Assert.IsType<BattleMedikitScreen>(play.Top);
        Assert.Equal((arena.Soldier.Id, 3, 2, 2, arena.Soldier.Health), (screen.View.TargetUnitId, screen.View.HealUses, screen.View.StimulantUses, screen.View.PainKillerUses, screen.View.Health));
        // The painkiller key sends the use; the answer's view has one use less.
        play.Key('p');
        Assert.Equal((new UseMedikit(arena.Soldier.Id, held.Id, BattleMedikitAction.PainKiller), 1), (sent[^1], screen.View.PainKillerUses));
        // A body part's heal names it (the keys 1 to 6 are head, torso, right arm, left arm, right leg, left leg).
        play.Key('3');
        Assert.Equal((new UseMedikit(arena.Soldier.Id, held.Id, BattleMedikitAction.Heal, 2), 2), (sent[^1], screen.View.HealUses));
        // MedikitState returns silently for a use with none left, and the screen stays.
        play.Key('s');
        play.Key('s');
        var timeUnits = arena.Soldier.TimeUnits;
        play.Key('s');
        Assert.Equal(("", 0, timeUnits), (screen.Message, screen.View.StimulantUses, arena.Soldier.TimeUnits));
        Assert.Same(screen, play.Top);
        play.Key(27);
        Assert.Same(play.Screen, play.Top);
    }

    [Fact]
    public void AMedikitClosesWhenItCannotGoOnAndOnARightClickAndItsLinesAreClicks()
    {
        var (arena, kit, _) = BattleItemUseTests.Use();
        List<ICampaignCommand> sent = [];
        using (var play = Listed(arena, sent))
        {
            UseHeld(play);
            Assert.IsType<BattleMedikitScreen>(play.Top);
            // The stimulant's row (the seventh) is a click; it wakes the unit that has no wound left, so the screen cannot go on (onStimulantClick's canContinueHealing).
            play.Context.Screens.HandleInput(At(20, 120 + 6 * 14 + 1, 1));
            Assert.Equal(new UseMedikit(arena.Soldier.Id, kit.Id, BattleMedikitAction.Stimulant), Assert.Single(sent.OfType<UseMedikit>()));
            Assert.Equal((play.Screen, ""), (play.Top, play.Warning));
        }
        // MedikitState::handle: a right click closes the screen, and nothing was used.
        (arena, kit, _) = BattleItemUseTests.Use();
        sent.Clear();
        using var other = Listed(arena, sent);
        UseHeld(other);
        Assert.IsType<BattleMedikitScreen>(other.Top);
        other.Context.Screens.HandleInput(At(300, 300, 3));
        Assert.Same(other.Screen, other.Top);
        Assert.Empty(sent.OfType<UseMedikit>());
        Assert.Equal(2, kit.PainKillerQuantity);

        static GameInputEvent At(int x, int y, byte button) => GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, x, y, button, 1);
    }

    [Fact]
    public void AScannerShowsTheTilesAroundItsUserAndAnyKeyClosesIt()
    {
        var (arena, held) = Holding(Scanner);
        using var play = new Playing(mods, arena);
        UseHeld(play);
        var screen = Assert.IsType<BattleScannerScreen>(play.Top);
        var origin = arena.Soldier.Position!.Value;
        Assert.Equal((arena.Soldier.Id, held.Id, arena.Soldier.Direction, origin), (screen.Scan.UnitId, screen.Scan.ItemId, screen.Scan.Direction, screen.Origin));
        // The view is 19 by 19 tiles around the user: the middle is the user's tile and a blip beyond nine tiles has no cell.
        Assert.Equal((9, 9), screen.CellOf(new BattleScanBlip(origin, 1)));
        Assert.Equal((12, 7), screen.CellOf(new BattleScanBlip(origin with { X = origin.X + 3, Y = origin.Y - 2 }, 3)));
        Assert.Null(screen.CellOf(new BattleScanBlip(origin with { X = origin.X + 10 }, 1)));
        play.Key('x');
        Assert.Same(play.Screen, play.Top);
    }

    // MedikitState, ScannerState and UnitInfoState with maximizeInfoScreens: 320x200 while they are open.
    [Theory]
    [InlineData(Medikit, true, 320)]
    [InlineData(Scanner, true, 320)]
    [InlineData(Probe, true, 320)]
    [InlineData(Medikit, false, 640)]
    public void AnItemsScreenIsShownAtTheOriginalBaseResolutionWithTheMaximizeOption(string item, bool maximize, int width)
    {
        var (arena, _) = Holding(item);
        using var play = new Playing(mods, arena, UserOptions.Defaults.With("battlescapeScale", "2").With("maximizeInfoScreens", maximize ? "true" : "false"));
        var layer = play.Context.Layer;
        Assert.Equal((640, 400), (layer.BaseWidth, layer.BaseHeight));
        UseHeld(play);
        if (item == Probe)
        {
            play.ClickTile(15, 10);
            Assert.Contains(Assert.IsType<BattleMindProbeScreen>(play.Top).Lines, static line => line.Contains("STR_TIME_UNITS", StringComparison.Ordinal));
        }
        Assert.NotSame(play.Screen, play.Top);
        Assert.Equal(width, layer.BaseWidth);
        play.Key(27);
        Assert.Same(play.Screen, play.Top);
        Assert.Equal((640, 400), (layer.BaseWidth, layer.BaseHeight));
    }

    [Fact]
    public void ASkillsMedikitAndScannerOpenTheirScreensAndPayTheSkillsCost()
    {
        var (arena, gun) = BattleSkillTests.Open("  - type: SKILL_MED\n    targetMode: 11\n    battleType: 6\n    costUse: {time: 6}\n");
        arena.Battle.RemoveItem(gun);
        BattleSkillTests.CarryKit(arena, "MED");
        using (var play = new Playing(mods, arena))
        {
            play.Click(play.Screen.SkillsButton);
            play.Key("keyBattleActionItem1");
            play.Tick();
            Assert.IsType<BattleMedikitScreen>(play.Top);
            play.Key('s');
            Assert.Equal(94, arena.Soldier.TimeUnits);
        }
        (arena, gun) = BattleSkillTests.Open("  - type: SKILL_SCAN\n    targetMode: 11\n    battleType: 7\n    costUse: {time: 6}\n");
        arena.Battle.RemoveItem(gun);
        BattleSkillTests.Carry(arena, "SCAN", "STR_RIGHT_HAND");
        using var scans = new Playing(mods, arena);
        scans.Click(scans.Screen.SkillsButton);
        scans.Key("keyBattleActionItem1");
        scans.Tick();
        Assert.IsType<BattleScannerScreen>(scans.Top);
        Assert.Equal(94, arena.Soldier.TimeUnits);
    }
}
