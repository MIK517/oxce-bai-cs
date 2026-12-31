using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>Phase 8 branch 4's acceptance: every key and button of the battlescape opens its window or does its work, or names the branch that has it.</summary>
public sealed partial class BattlescapePlayTests
{
    private const string Nothing = "";

    /// <summary>What each key of the options does on the battlescape with a soldier selected: the window it opens, the command it sends, the warning, or what the view has changed.</summary>
    private static readonly Dictionary<string, string> KeysOfTheBattlescape = new()
    {
        ["keyGeoUfopedia"] = BattleViewModel.UfopaediaCode,
        ["keyBattleLeft"] = "camera",
        ["keyBattleRight"] = "camera",
        ["keyBattleUp"] = "camera",
        ["keyBattleDown"] = "camera",
        ["keyBattleLevelUp"] = "camera, level",
        ["keyBattleLevelDown"] = "camera, level",
        ["keyBattleCenterUnit"] = "camera, level",
        ["keyBattlePrevUnit"] = "SelectNextUnit",
        ["keyBattleNextUnit"] = "SelectNextUnit",
        ["keyBattleDeselectUnit"] = "SkipUnit",
        ["keyBattleUseLeftHand"] = "SetActiveHand",
        ["keyBattleUseRightHand"] = "ActionMenuState",
        ["keyBattleInventory"] = "InventoryState",
        ["keyBattleMap"] = "MiniMapState",
        ["keyBattleOptions"] = "Pause",
        ["keyBattleEndTurn"] = "NextTurnState",
        ["keyBattleAbort"] = "AbortMissionState",
        ["keyBattleStats"] = "UnitInfoState",
        ["keyBattleKneel"] = "KneelUnit",
        ["keyBattleReload"] = "ReloadWeapon",
        ["keyBattlePersonalLighting"] = "SetPersonalLight",
        ["keyBattleReserveNone"] = "SetTimeUnitReserve",
        ["keyBattleReserveSnap"] = "SetTimeUnitReserve",
        ["keyBattleReserveAimed"] = "SetTimeUnitReserve",
        ["keyBattleReserveAuto"] = "SetTimeUnitReserve",
        ["keyBattleReserveKneel"] = "ToggleKneelReserve",
        ["keyBattleZeroTUs"] = "ClearTimeUnits",
        ["keyBattleCenterEnemy1"] = "camera, level",
        // Only one is in sight.
        ["keyBattleCenterEnemy2"] = Nothing,
        ["keyBattleCenterEnemy3"] = Nothing,
        ["keyBattleCenterEnemy4"] = Nothing,
        ["keyBattleCenterEnemy5"] = Nothing,
        ["keyBattleCenterEnemy6"] = Nothing,
        ["keyBattleCenterEnemy7"] = Nothing,
        ["keyBattleCenterEnemy8"] = Nothing,
        ["keyBattleCenterEnemy9"] = Nothing,
        ["keyBattleCenterEnemy10"] = Nothing,
        ["keyBattleVoxelView"] = BattlescapeState.VoxelViewCode,
        ["keyBattleUnitUp"] = "MoveUnitUpDown",
        ["keyBattleUnitDown"] = "MoveUnitUpDown",
        ["keyBattleShowLayers"] = "layers",
        // The soldier has no special weapon.
        ["keyBattleUseSpecial"] = Nothing,
        // The keys of the action menu, which is closed.
        ["keyBattleActionItem1"] = Nothing,
        ["keyBattleActionItem2"] = Nothing,
        ["keyBattleActionItem3"] = Nothing,
        ["keyBattleActionItem4"] = Nothing,
        ["keyBattleActionItem5"] = Nothing,
        ["keyNightVisionToggle"] = "KeepMapVision",
        // It counts while it is held.
        ["keyNightVisionHold"] = Nothing,
        ["keySelectMusicTrack"] = "SelectMusicTrackState",
        ["keyAIList"] = "SoldiersAIState",
        // With Ctrl.
        ["keyToggleAutoPlay"] = "InfoboxState",
        ["keyReadyLightGrenade"] = "STR_NO_ITEM",
        ["keyReadyHeavyGrenade"] = "STR_NO_ITEM",
        ["keyReadyProximityGrenade"] = "STR_NO_ITEM",
        ["keyReadySmokeGrenade"] = "STR_NO_ITEM",
        ["keyReadyStunGrenade"] = "STR_NO_ITEM",
        ["keyReadyFlare"] = "STR_NO_ITEM",
        ["keyReadyScanner"] = "STR_NO_ITEM",
        ["keyReadyMedikit"] = "STR_NO_ITEM",
        ["keyClearLeftHand"] = "ClearLeftHand",
    };

    private static bool IsOfTheBattlescape(string option) => option.StartsWith("keyBattle", StringComparison.Ordinal) || option.StartsWith("keyReady", StringComparison.Ordinal)
        || option is "keyClearLeftHand" or "keyAIList" or "keyToggleAutoPlay" or "keyNightVisionToggle" or "keyNightVisionHold" or "keySelectMusicTrack" or "keyGeoUfopedia";

    [Fact]
    public void EveryKeyOfTheBattlescapeOpensItsWindowOrDoesItsWorkOrNamesItsBranch()
    {
        var keys = UserOptionCatalog.All.Select(static option => option.Id).Where(IsOfTheBattlescape).ToArray();
        // Each alone, as some of the defaults are shared.
        var none = keys.Aggregate(UserOptions.Defaults, static (all, key) => all.With(key, "0"));
        Assert.Equal(KeysOfTheBattlescape, keys.ToDictionary(static key => key, key => Does(none.With(key, "117"), play => play.Key(key, key == "keyToggleAutoPlay" ? Ctrl : InputKeyModifiers.None), key.EndsWith("Up", StringComparison.Ordinal) ? 0 : 1)));
    }

    [Fact]
    public void EveryButtonOfTheBattlescapeOpensItsWindowOrDoesItsWork()
    {
        var found = new Dictionary<string, string>();
        foreach (var button in typeof(BattlescapeState).GetProperties().Where(static property => property.PropertyType == typeof(BattlescapeButton) || property.Name == "StatsButton"))
            found[button.Name] = Does(UserOptions.Defaults, play =>
            {
                var surface = (Surface)button.GetValue(play.Screen)!;
                if (surface.Visible) play.Click(surface, button.Name == "ZeroTimeUnitsButton" ? Right : (byte)1);
            }, button.Name.EndsWith("UpButton", StringComparison.Ordinal) ? 0 : 1);
        Assert.Equal(ButtonsOfTheBattlescape, found);
    }

    private static readonly Dictionary<string, string> ButtonsOfTheBattlescape = new()
    {
        ["UnitUpButton"] = "MoveUnitUpDown",
        ["UnitDownButton"] = "MoveUnitUpDown",
        ["MapUpButton"] = "camera, level",
        ["MapDownButton"] = "camera, level",
        ["MinimapButton"] = "MiniMapState",
        ["KneelButton"] = "KneelUnit",
        ["InventoryButton"] = "InventoryState",
        ["CenterButton"] = "camera, level",
        ["NextUnitButton"] = "SelectNextUnit",
        ["NextStopButton"] = "SkipUnit",
        ["LayersButton"] = "layers",
        ["OptionsButton"] = "Pause",
        ["EndTurnButton"] = "NextTurnState",
        ["AbortButton"] = "AbortMissionState",
        ["ReserveNoneButton"] = "SetTimeUnitReserve",
        ["ReserveSnapButton"] = "SetTimeUnitReserve",
        ["ReserveAimedButton"] = "SetTimeUnitReserve",
        ["ReserveAutoButton"] = "SetTimeUnitReserve",
        ["ReserveKneelButton"] = "ToggleKneelReserve",
        ["ZeroTimeUnitsButton"] = "ClearTimeUnits",
        ["StatsButton"] = "UnitInfoState",
        // Hidden without an aim, a special weapon, skills and the touch options.
        ["LaunchButton"] = Nothing,
        ["PsiButton"] = Nothing,
        ["SpecialButton"] = Nothing,
        ["SkillsButton"] = Nothing,
        ["CtrlButton"] = Nothing,
        ["AltButton"] = Nothing,
        ["ShiftButton"] = Nothing,
        ["RightButton"] = Nothing,
        ["MiddleButton"] = Nothing,
    };

    /// <summary>What a press does in a battle of its own, in which a soldier with a rifle has another beside him and sees an alien.</summary>
    private string Does(UserOptions options, Action<Playing> press, int level)
    {
        var arena = Armed();
        BattleAbortTests.Xcom(arena, 50, 12, 12);
        Watch(arena, arena.Soldier);
        var (play, sent) = Listed(arena, options);
        using var _ = play;
        var (screen, camera) = (play.Screen, play.Screen.Map.Camera);
        play.Finish();
        camera.CenterOnPosition(At(5, 5, level));
        sent.Clear();
        var before = View();
        // What a press opens is still there after the game's whole cycle.
        play.ThinksAfterInput = true;
        press(play);
        if (play.Menus.Count != 0) return $"{play.Menus[0].Menu}";
        if (play.Top != screen) return play.Top!.GetType().Name;
        play.Tick(3);
        if (play.Warning.Length != 0) return play.Warning;
        if (sent.Count != 0) return sent[0].ToString()!.Split(' ')[0];
        return string.Join(", ", View().Zip(before).Where(static both => both.First != both.Second).Select(static both => both.First.Split(' ')[0]));

        string[] View() => [$"selection {play.Selected}", $"camera {camera.MapOffset}", $"level {camera.ViewLevel}", $"layers {camera.ShowAllLayers}", $"vision {screen.Map.Vision}"];
    }
}
