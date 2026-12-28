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
            Assert.IsType<UnitInfoState>(play.Top);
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
            Assert.IsType<MedikitState>(play.Top);
            play.Key('2');
            Assert.Equal(94, arena.Soldier.TimeUnits);
            // The panel shows it once the medikit is closed.
            play.Key(27);
            play.Finish();
            Assert.Equal((play.Screen, 94u), (play.Top, play.Screen.TimeUnits.Value));
        }
        (arena, gun) = BattleSkillTests.Open("  - type: SKILL_SCAN\n    targetMode: 11\n    battleType: 7\n    costUse: {time: 6}\n");
        arena.Battle.RemoveItem(gun);
        BattleSkillTests.Carry(arena, "SCAN", "STR_RIGHT_HAND");
        using var scans = new Playing(mods, arena);
        scans.Click(scans.Screen.SkillsButton);
        scans.Key("keyBattleActionItem1");
        scans.Tick();
        Assert.IsType<ScannerState>(scans.Top);
        Assert.Equal(94, arena.Soldier.TimeUnits);
    }
}
