using System.Reflection;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>What the menus, the buttons of the special weapons, the psi attacks and the skills do on <see cref="BattlescapeState"/>, and what the screen says of a refusal.</summary>
public sealed partial class BattlescapePlayTests
{
    [Fact]
    public void AWeaponThatMayNotBeUsedClosesTheMenuAndSaysWhyButItCanBeThrown()
    {
        using var play = new Playing(mods, Armed("requires: [RES_GUN]\n" + Rifle, "research:\n  - name: RES_GUN\n    cost: 10\n"));
        play.Click(play.Screen.RightHand.Picture);
        play.Key("keyBattleActionItem1");
        Assert.Equal((play.Screen, "STR_UNABLE_TO_USE_ALIEN_ARTIFACT_UNTIL_RESEARCHED"), (play.Top, play.Warning));
        Assert.Equal((null, CursorType.Normal), (play.Commands.Aiming, play.Screen.Map.CursorType));
        play.Pick("STR_THROW");
        Assert.Equal(CursorType.Throw, play.Screen.Map.CursorType);
    }

    /// <summary>ActionMenuState::handleAction asks canUseWeapon with the line's action, and so its ammunition.</summary>
    [Fact]
    public void AmmunitionForWaterAloneRefusesAtTheMenusLineAndTheWeaponCanBeThrown()
    {
        var (arena, _, _) = BattleShootingTests.Load(clip: "power: 10\ndamageType: 1\nunderwaterOnly: true");
        using var play = new Playing(mods, arena);
        play.Click(play.Screen.RightHand.Picture);
        play.Key("keyBattleActionItem1");
        Assert.Equal((play.Screen, "STR_UNDERWATER_EQUIPMENT"), (play.Top, play.Warning));
        Assert.Equal((null, CursorType.Normal), (play.Commands.Aiming, play.Screen.Map.CursorType));
        play.Pick("STR_THROW");
        Assert.Equal(CursorType.Throw, play.Screen.Map.CursorType);
    }

    /// <summary>ProjectileFlyBState::init returns on the time units and the ammunition before it looks for what is in the way.</summary>
    [Theory]
    [InlineData(5, 12, "STR_NOT_ENOUGH_TIME_UNITS")]
    [InlineData(100, 0, "STR_NO_ROUNDS_LEFT")]
    public void AShotThatIsRefusedBeforeItsLineIsLookedForMarksNothing(int timeUnits, int rounds, string warning)
    {
        var (arena, gun) = BattleProjectileEventTests.Blocked(static arena => arena.Put(10, 7, 0, BattleTilePart.ObjectPart, Wall));
        using var play = new Playing(mods, arena);
        play.Pick("STR_AIMED_SHOT");
        // Turns the unit.
        play.ClickTile(10, 5);
        play.Finish();
        arena.Soldier.TimeUnits = timeUnits;
        arena.Battle.ItemById(gun.AmmoSlots[0]!.Value)!.AmmoQuantity = rounds;
        play.ClickTile(10, 5);
        play.Finish();
        Assert.Equal((warning, 0), (play.Warning, Obstacles(play, 7 * arena.Map.Width + 10)));
    }

    [Fact]
    public void WhatStopsAShotPulsesWhetherTheHostSaysItOrRefusesUntilTheNextClick()
    {
        var (arena, _) = BattleProjectileEventTests.Blocked(static arena => arena.Put(10, 7, 0, BattleTilePart.ObjectPart, Wall));
        using var play = new Playing(mods, arena);
        var wall = 7 * arena.Map.Width + 10;
        play.Pick("STR_AIMED_SHOT");
        // The first click turns the unit and stops there; the second is refused with no event.
        for (var click = 0; click < 2; click++)
        {
            play.ClickTile(10, 5);
            play.Finish();
            Assert.Equal((0, "STR_NO_LINE_OF_FIRE"), (arena.Soldier.Direction, play.Warning));
            Assert.Equal(1 << (int)BattleTilePart.ObjectPart, Obstacles(play, wall));
        }
        // The hand ends the aim first.
        play.Click(play.Screen.RightHand.Picture);
        play.Pick("STR_THROW");
        play.ClickTile(12, 10);
        Assert.Equal(0, Obstacles(play, wall));
    }

    private static int Obstacles(Playing play, int tile)
    {
        var terrain = typeof(Map).GetField("_terrain", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(play.Screen.Map)!;
        return (int)terrain.GetType().GetMethod("Obstacles")!.Invoke(terrain, [tile])!;
    }

    [Fact]
    public void TheSpecialWeaponsButtonOpensItsMenuAndItsMiddleClickNamesTheUfopaedia()
    {
        var (arena, _) = BattleModelCombatTests.WithFist();
        using var play = new Playing(mods, arena);
        Assert.True(play.Screen.SpecialButton.Visible);
        play.Click(play.Screen.SpecialButton);
        Assert.Equal(["STR_THROW", "STR_HIT_MELEE"], Assert.IsType<ActionMenuState>(play.Top).Items.Select(static item => item.Description.Content).Order(StringComparer.Ordinal).Reverse());
        // A hit is done at once and leaves no aim.
        play.Key("keyBattleActionItem4");
        play.Finish();
        Assert.Equal((play.Screen, CursorType.Normal), (play.Top, play.Screen.Map.CursorType));
        play.Click(play.Screen.SpecialButton, Middle);
        Assert.Equal((play.Screen, BattleViewModel.UfopaediaCode), (play.Top, play.Warning));
        // The button lies on the map: its click ends the aim and does no more there.
        play.Click(play.Screen.SpecialButton);
        play.Key("keyBattleActionItem5");
        Assert.Equal(CursorType.Throw, play.Screen.Map.CursorType);
        play.Click(play.Screen.SpecialButton);
        Assert.Equal((play.Screen, CursorType.Normal, false), (play.Top, play.Screen.Map.CursorType, play.Screen.IsPlaying));
        Assert.Equal(At(10, 10), arena.Soldier.Position);
        // The empty hand uses it too.
        play.Click(play.Screen.LeftHand.Picture);
        Assert.IsType<ActionMenuState>(play.Top);
    }

    [Fact]
    public void ThePsiButtonAimsAndTheAimStaysAfterTheAttack()
    {
        var (arena, _) = BattleModelItemUseTests.Holding(BattleModelItemUseTests.Amp);
        var special = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = arena.Soldier.Id, Slot = "", IsSpecialWeapon = true };
        arena.Battle.AddItem(special);
        arena.Soldier.SpecialWeaponIds.Add(special.Id);
        using var play = new Playing(mods, arena);
        play.Click(play.Screen.PsiButton);
        Assert.Equal((CursorType.Psi, BattleAimKind.Panic), (play.Screen.Map.CursorType, play.Commands.Aiming!.Value.Kind));
        play.ClickTile(15, 10);
        play.Finish();
        Assert.Equal((80, CursorType.Psi), (arena.Soldier.TimeUnits, play.Screen.Map.CursorType));
        // A tile with no one on it is no target, and the reference says nothing of it.
        play.Tick(200);
        play.ClickTile(12, 12);
        Assert.Equal((80, ""), (arena.Soldier.TimeUnits, play.Warning));
    }

    [Fact]
    public void ASkillsLineAimsTheWeaponThatItChooses()
    {
        var (arena, gun) = BattleModelItemUseTests.WithSkill("  - type: SKILL_AIM\n    targetMode: 9\n    battleType: 1\n    costUse: {time: 7}\n  - type: SKILL_MANA\n    costUse: {mana: 3}\n");
        using var play = new Playing(mods, arena);
        play.Click(play.Screen.SkillsButton);
        var menu = Assert.IsType<ActionMenuState>(play.Top);
        var lines = play.Commands.SkillMenu!.Items;
        Assert.Equal(lines.Select(static line => line.SkillId), menu.Items.Select(static item => item.Description.Content));
        Assert.Equal(($"ACC {lines[0].Accuracy}%", "TU 7"), (menu.Items[0].Accuracy.Content, menu.Items[0].Cost.Content));
        // Three percent of a mana of 0, and never less than 1 (BattleUnit::getActionTUs).
        Assert.Equal(("", "MANA 1"), (menu.Items[1].Accuracy.Content, menu.Items[1].Cost.Content));
        play.Key("keyCancel");
        Assert.Equal((play.Screen, null), (play.Top, play.Commands.SkillMenu));
        play.Click(play.Screen.SkillsButton);
        play.Key("keyBattleActionItem1");
        Assert.Equal(((gun.Id, BattleAimKind.AimedShot), CursorType.Aim), (play.Commands.Aiming!.Value, play.Screen.Map.CursorType));
        play.ClickTile(15, 10);
        Assert.Equal(93, arena.Soldier.TimeUnits);
    }

    /// <summary>SkillMenuState::addItem works out an accuracy only for a weapon.</summary>
    [Fact]
    public void ASkillWithoutItsWeaponShowsNoAccuracy()
    {
        var (arena, _) = BattleModelItemUseTests.WithSkill("  - type: SKILL_AIM\n    targetMode: 9\n    battleType: 7\n    costUse: {time: 7}\n");
        using var play = new Playing(mods, arena);
        play.Click(play.Screen.SkillsButton);
        var line = Assert.Single(Assert.IsType<ActionMenuState>(play.Top).Items);
        Assert.Equal(("SKILL_AIM", "", "TU 7"), (line.Description.Content, line.Accuracy.Content, line.Cost.Content));
    }

    [Fact]
    public void AnEnemysStepOutsideTheScreenIsCentredOnAndTheMapGoesToItsLevel()
    {
        var arena = Armed();
        using var play = new Playing(arena: arena, mods: mods);
        var camera = play.Screen.Map.Camera;
        camera.CenterOnPosition(At(10, 10));
        play.Screen.Map.Model.Units.TryGetValue(arena.Alien.Id, out var alien);
        Assert.NotNull(alien);
        play.Hear(Step(arena.Alien.Id, At(15, 10), At(16, 10)));
        play.Finish();
        Assert.Equal(At(10, 10), camera.CenterPosition);
        play.Hear(Step(arena.Alien.Id, At(16, 10), At(29, 0, 1)));
        play.Finish();
        Assert.Equal((At(29, 0, 1), 1), (camera.CenterPosition, camera.ViewLevel));
        // The player's own leaves the camera where it is.
        play.Hear(Step(arena.Soldier.Id, At(10, 10), At(0, 29)));
        play.Finish();
        Assert.Equal((29, 0), (camera.CenterPosition.X, camera.CenterPosition.Y));
        Assert.Equal(0, camera.ViewLevel);
    }

    private static UnitStepped Step(int unit, BattlePosition from, BattlePosition to) => new(unit, from, to, 2, 4, 2);

    [Fact]
    public void AnotherPlayersRefusalsAndWarningsAreTheirs()
    {
        using var play = new Playing(mods, Armed());
        play.Hear(new UnitWalkEnded(play.Arena.Soldier.Id, BattleWalkStop.NotEnoughEnergy, 1, 4, 2, At(10, 10)) { Result = "STR_NOT_ENOUGH_ENERGY" });
        play.Finish();
        Assert.Equal("", play.Warning);
        play.Context.Feed!.OnEvents(new SessionEvents(PlayerId.Local, null,
            [new UnitWalkEnded(play.Arena.Alien.Id, BattleWalkStop.NotEnoughEnergy, 1, 4, 2, At(10, 10)) { Result = "STR_NOT_ENOUGH_ENERGY" }]));
        play.Tick();
        play.Finish();
        // An alien's is none of the player's.
        Assert.Equal("", play.Warning);
        play.Context.Feed.OnEvents(new SessionEvents(PlayerId.Local, null,
            [new UnitWalkEnded(play.Arena.Soldier.Id, BattleWalkStop.NotEnoughEnergy, 1, 4, 2, At(10, 10)) { Result = "STR_NOT_ENOUGH_ENERGY" }]));
        play.Tick();
        play.Finish();
        Assert.Equal("STR_NOT_ENOUGH_ENERGY", play.Warning);
        // What stopped a shot pulses for the player who fired alone.
        var stopped = new UnitAttackStopped(play.Arena.Soldier.Id, 900, BattleAimKind.AimedShot, "STR_NO_LINE_OF_FIRE") { Obstacles = [new(At(11, 10), BattleTilePart.Floor)] };
        play.Hear(stopped);
        play.Finish();
        Assert.False(play.Screen.Map.ShowsObstacles);
        play.Context.Feed.OnEvents(new SessionEvents(PlayerId.Local, null, [stopped]));
        play.Tick();
        play.Finish();
        Assert.True(play.Screen.Map.ShowsObstacles);
    }

    [Fact]
    public void AWalkWithoutEnergyADoorAndAKneelSayWhatTheyLack()
    {
        using var play = new Playing(mods, Armed());
        var soldier = play.Arena.Soldier;
        soldier.Energy = 0;
        play.ClickTile(13, 10);
        play.Finish();
        Assert.Equal((At(10, 10), "STR_NOT_ENOUGH_ENERGY"), (soldier.Position, play.Warning));
        soldier.TimeUnits = 3;
        play.Click(play.Screen.KneelButton);
        Assert.Equal((false, "STR_NOT_ENOUGH_TIME_UNITS"), (soldier.Kneeled, play.Warning));
        soldier.TimeUnits = 0;
        play.ClickTile(10, 13, Right);
        Assert.Equal((2, "STR_NOT_ENOUGH_TIME_UNITS"), (soldier.Direction, play.Warning));
        (soldier.TimeUnits, soldier.Energy) = (32, 100);
        play.Click(play.Screen.ReserveAimedButton);
        play.Click(play.Screen.KneelButton);
        Assert.Equal((false, "STR_TIME_UNITS_RESERVED_FOR_AIMED_SHOT"), (soldier.Kneeled, play.Warning));
        soldier.TimeUnits = 36;
        play.Click(play.Screen.ReserveKneelButton);
        play.ClickTile(13, 10);
        play.Finish();
        Assert.Equal("STR_TIME_UNITS_RESERVED_FOR_KNEELING_AND_FIRING", play.Warning);
    }

    /// <summary>UnitWalkBState::think: whatever keeps a unit from standing up, the time units are the walk's result, over the warning of the reserve.</summary>
    [Fact]
    public void AWalkThatTheReserveKeepsDownSaysThatTimeUnitsLack()
    {
        using var play = new Playing(mods, Armed());
        var soldier = play.Arena.Soldier;
        play.Click(play.Screen.KneelButton);
        play.Finish();
        play.Click(play.Screen.ReserveAimedButton);
        soldier.TimeUnits = 32;
        play.Click(play.Screen.KneelButton);
        Assert.Equal((true, "STR_TIME_UNITS_RESERVED_FOR_AIMED_SHOT"), (soldier.Kneeled, play.Warning));
        play.ClickTile(13, 10);
        play.Finish();
        Assert.Equal((At(10, 10), true, "STR_NOT_ENOUGH_TIME_UNITS"), (soldier.Position, soldier.Kneeled, play.Warning));
    }

    [Fact]
    public void NothingIsPlayedInAnotherSidesTurn()
    {
        var arena = Armed();
        using var play = new Playing(mods, arena);
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile));
        play.Finish();
        var level = play.Screen.Map.Camera.ViewLevel;
        play.Click(play.Screen.MapUpButton);
        play.Key("keyBattleKneel");
        play.Click(play.Screen.EndTurnButton);
        play.Click(play.Screen.AbortButton);
        play.Click(play.Screen.RightHand.Picture);
        Assert.Equal((play.Screen, level, false, 1), (play.Top, play.Screen.Map.Camera.ViewLevel, arena.Soldier.Kneeled, arena.Battle.Turn));
    }
}
