using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Audio;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>The units' answers to the player's clicks, and the sound of a panic (Phase 8 branch 5 S12): <c>playUnitResponseSound</c>'s callers and <c>handlePanickingUnit</c>, by the cue log.</summary>
public sealed partial class BattlescapePlayTests
{
    private const string Speaks = "enableUnitResponseSounds: true\nunitResponseSoundsFrequency: [100, 100, 100, 100]\n";

    // Each answer has a sound of its own: selected 51, sent to walk 52, weapon chosen 53, annoyed 54.
    private static Arena Speaker(string gun = Rifle, string sounds = "selectUnitMale: 51\n    startMovingMale: 52\n    selectWeaponMale: 53\n    annoyedMale: 54")
    {
        var arena = Armed(gun, Speaks + "soldiers:\n  - type: RECRUIT\n    " + sounds + "\n");
        arena.Soldier.Gender = 0;
        return arena;
    }

    private Playing Heard(Arena arena, AudioService audio, string changes = Speaks, UserOptions? options = null, Func<ICampaignCommand, CampaignCommandResult?>? answer = null)
    {
        var play = new Playing(mods, arena, options, answer: answer, changes: changes);
        play.Context.Layer.Audio = audio;
        return play;
    }

    private static (string, int)[] Answers(AudioService audio) => [.. audio.Cues.Where(static cue => cue.Bus == AudioBus.UnitResponse).Select(static cue => (cue.Set, cue.Index))];

    private static BattleUnit Comrade(Arena arena)
    {
        var unit = new BattleUnit(970, BattleFaction.Player, BattleController.Human(0))
        {
            Stats = arena.Soldier.Stats,
            ArmorId = arena.Soldier.ArmorId,
            UnitType = "RECRUIT",
            Health = 100,
            TimeUnits = 50,
            Energy = 50,
            SoldierId = arena.Soldier.SoldierId,
        };
        arena.Battle.AddUnit(unit);
        arena.Battle.SetTile(unit, At(12, 11));
        return unit;
    }

    [Fact]
    public void AUnitAnswersItsSelectionItsWalkItsWeaponsMenuAndASecondClick()
    {
        using var audio = new AudioService(static () => null);
        var arena = Speaker();
        arena.Battle.Depth = 1;
        var other = Comrade(arena);
        using var play = Heard(arena, audio);
        play.ClickTile(12, 11);
        Assert.Equal(other.Id, play.Selected);
        Assert.Equal([("BATTLE2.CAT", 51)], Answers(audio));
        play.ClickTile(12, 11);
        Assert.Equal([51, 54], Answers(audio).Select(static cue => cue.Item2));
        // The buttons and keys that go to another unit are silent.
        play.Key("keyBattleNextUnit");
        Assert.Equal(arena.Soldier.Id, play.Selected);
        Assert.Equal(2, Answers(audio).Length);
        // One answer for a walk of three steps.
        play.ClickTile(10, 13);
        play.Finish();
        Assert.Equal(At(10, 13), arena.Soldier.Position);
        Assert.Equal([51, 54, 52], Answers(audio).Select(static cue => cue.Item2));
        play.Click(play.Screen.RightHand.Picture);
        Assert.IsType<ActionMenuState>(play.Top);
        Assert.Equal([51, 54, 52, 53], Answers(audio).Select(static cue => cue.Item2));
    }

    /// <summary>The reference pushes the walk before it asks for time units; the click that shows a preview starts none, nor does one without a way.</summary>
    [Fact]
    public void AWalkThatCannotBePaidIsAnsweredAndAPreviewOrNoWayIsNot()
    {
        using var audio = new AudioService(static () => null);
        var arena = Speaker();
        using var play = Heard(arena, audio, options: With(("battleNewPreviewPath", "2")));
        play.ClickTile(10, 13);
        Assert.Empty(Answers(audio));
        play.ClickTile(10, 13);
        play.Finish();
        Assert.Single(Answers(audio));

        var tired = Speaker();
        tired.Soldier.TimeUnits = 0;
        using var other = Heard(tired, audio);
        other.ClickTile(10, 13);
        Assert.Equal(At(10, 10), tired.Soldier.Position);
        Assert.Equal(2, Answers(audio).Length);
        // The alien stands there: no way.
        other.ClickTile(15, 10);
        Assert.Equal(2, Answers(audio).Length);
    }

    /// <summary>Each other reason why a walk with a way does not make its first step; the reference has pushed the walk by then.</summary>
    [Theory]
    [InlineData("battle.walk-not-enough-energy")]
    [InlineData("battle.walk-time-units-reserved")]
    [InlineData("battle.walk-unit-in-the-way")]
    [InlineData("battle.walk-blocked")]
    public void AWalkThatItsFirstStepRefusesIsAnswered(string code)
    {
        using var audio = new AudioService(static () => null);
        var arena = Speaker();
        var refusals = new List<string>();
        using var play = Heard(arena, audio, answer: command =>
        {
            if (command is not WalkUnit) return null;
            // No battle here has a way whose first step is impossible, so that answer is made.
            var result = code == BattleMovementReasons.WalkPathBlocked.Code ? new CampaignCommandResult([new CampaignActionBlocked("no") { Code = code }]) : arena.Campaign.Execute(command);
            refusals.AddRange(result.Events.OfType<CampaignActionBlocked>().Select(static blocked => blocked.Code!));
            return result;
        });
        switch (code)
        {
            case "battle.walk-not-enough-energy":
                arena.Soldier.Energy = 0;
                break;
            case "battle.walk-time-units-reserved":
                // One short of a step of 4 beside the burst's 40.
                arena.Battle.TimeUnitsReserved = (int)BattleActionType.AutoShot;
                arena.Soldier.TimeUnits = 43;
                break;
            case "battle.walk-unit-in-the-way":
                // The side does not know of it, so the way leads through its tile.
                arena.Battle.SetTile(arena.Alien, At(11, 10));
                arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, false);
                break;
        }
        play.ClickTile(13, 10);
        play.Finish();
        Assert.Equal([code], refusals);
        Assert.Equal(At(10, 10), arena.Soldier.Position);
        Assert.Equal([52], Answers(audio).Select(static cue => cue.Item2));
    }

    [Fact]
    public void OnlyAFirearmsMenuIsAnswered()
    {
        using var audio = new AudioService(static () => null);
        var arena = Speaker();
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToArray()) arena.Battle.RemoveItem(item);
        arena.Battle.AddItem(new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = arena.Soldier.Id, Slot = "STR_RIGHT_HAND" });
        using var play = Heard(arena, audio);
        play.Click(play.Screen.RightHand.Picture);
        Assert.IsType<ActionMenuState>(play.Top);
        Assert.Empty(Answers(audio));
    }

    [Fact]
    public void TheChanceAndTheChoiceAreTheClientsOwn()
    {
        using var audio = new AudioService(static () => null);
        var arena = Speaker(sounds: "annoyedMale: [61, 62, 63]\n    selectWeaponMale: -1");
        // Without a list of its own, the chance of the annoyed answer is 20.
        using var play = Heard(arena, audio, "enableUnitResponseSounds: true\n");
        var draws = new ScriptedDraws(20, 19, 2);
        play.Context.Seedless = draws;
        play.ClickTile(10, 10);
        Assert.Empty(Answers(audio));
        play.ClickTile(10, 10);
        Assert.Equal([63], Answers(audio).Select(static cue => cue.Item2));
        Assert.Equal([(0, 99, 20), (0, 99, 19), (0, 2, 2)], draws.Calls);
        // At 100 and with one sound nothing is drawn, and -1 is silent.
        play.Click(play.Screen.RightHand.Picture);
        Assert.IsType<ActionMenuState>(play.Top);
        Assert.Equal((3, 1), (draws.Calls.Count, Answers(audio).Length));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CtrlXTurnsTheAnswersOffAndOnWhereTheRulesHaveThem(bool ruled)
    {
        using var audio = new AudioService(static () => null);
        using var play = Heard(Speaker(), audio, ruled ? Speaks : "");
        var written = new List<(string, string)>();
        play.Context.Layer.Ui.OptionWritten = (id, value) => written.Add((id, value));
        play.Key('x', Ctrl);
        play.ClickTile(10, 10);
        Assert.Empty(Answers(audio));
        play.Key('x', Ctrl);
        play.ClickTile(10, 10);
        Assert.Equal(ruled ? 1 : 0, Answers(audio).Length);
        Assert.Equal(ruled ? [("oxceEnableUnitResponseSounds", "false"), ("oxceEnableUnitResponseSounds", "true")] : [], written);
        Assert.Equal("", play.Warning);
    }

    [Fact]
    public void TheOptionSilencesTheAnswers()
    {
        using var audio = new AudioService(static () => null);
        using var play = Heard(Speaker(), audio, options: With(("oxceEnableUnitResponseSounds", "false")));
        play.ClickTile(10, 10);
        Assert.Empty(Answers(audio));
    }

    /// <summary>handlePanickingUnit: from the middle, also for a unit that nobody sees and whose window an option hides.</summary>
    [Theory]
    [InlineData(5, false, 1)]
    [InlineData(5, true, 1)]
    [InlineData(-1, false, 0)]
    [InlineData(null, false, 0)]
    public void APanicIsHeardFromTheMiddle(int? sound, bool hides, int heard)
    {
        using var audio = new AudioService(static () => null);
        using var play = Heard(Armed(), audio);
        play.Context.HideUnseenPanics = hides;
        play.Hear(new UnitPanicked(-1, false, false) { UnitType = "STR_SECTOID", Sound = sound });
        var cues = audio.Cues.Where(static cue => cue.Kind == AudioCueKind.Sound).ToArray();
        Assert.Equal(heard, cues.Length);
        if (heard != 0) Assert.Equal(("BATTLE.CAT", 5, AudioBus.Effects, Map.MiddleAngle), (cues[0].Set, cues[0].Index, cues[0].Bus, cues[0].Angle));
    }
}
