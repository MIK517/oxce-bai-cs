using System.IO;
using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S12 (ADR 0035, "Promotion"): a tick whose preflight only marks a restriction runs on a shadow with
/// every level; if its handlers complete the campaign adopts the shadow's state, random state and notifications, and if
/// one throws <see cref="UnsupportedTickException"/> the tick is refused with its reason and nothing is changed. The test
/// restriction marks every tick that reaches the day level; its day handler draws, numbers and notifies.
/// </summary>
public sealed class StrategicPromotionTests
{
    private const string Mark = "Test restriction: the day handler is not proven.";
    private const string Unsupported = "Test unsupported case in the day handler.";
    private const string Counter = "promotion-test";
    private const string InvalidData = "Test invalid data in the day handler.";
    private const string InvalidState = "Test invalid state after the day handler.";
    private const string LateMark = "Test restriction found after the day handler.";
    private const string Defect = "Test defect after the day handler's changes.";

    /// <summary>Gives the first craft a live destination that a load would rewrite: its own base with stale coordinates.</summary>
    private static void MoveCraft(CampaignState campaign)
    {
        var owner = campaign.BaseStates[0];
        var index = owner.Crafts.FindIndex(static craft => craft.Logistics is not null);
        var craft = owner.Crafts[index];
        owner.Crafts[index] = craft with
        {
            Logistics = craft.Logistics! with
            {
                Destination = new WorldTargetReference(WorldTargetKind.Base, WorldTargetReference.BaseType, owner.Id, owner.Longitude + 0.3, owner.Latitude + 0.2),
            },
        };
    }

    private enum Variant
    {
        Control, Marked, MarkedFailing, MarkedWithHardRefusal, MarkedLateRefusal, MarkedInvalidData,
        MarkedInvalidState, UnmarkedLateMark, ControlDefect,
    }

    /// <summary>State a snapshot drops, copied by a transient registration like the world's windows and queues.</summary>
    private sealed class Window { public int Value; }

    private static CampaignSnapshot MidnightSnapshot(RuntimeContent content) =>
        CreateLifecycleSnapshot(content) with { Time = new CampaignTime(5, 1, 1, 1999, 23, 59, 55) };

    /// <summary>The same day handler in every variant; the control runs it unmarked, directly on the real campaign.</summary>
    private static CampaignState Build(RuntimeContent content, CampaignSnapshot snapshot, Variant variant, int[]? restores = null,
        Window[]? window = null, bool moveCraft = false)
    {
        var previous = CampaignState.TestCapabilities.Value;
        CampaignState.TestCapabilities.Value = campaign => [new DelegatedCampaignCapability(registry =>
        {
            registry.Restore(_ => { if (restores is not null) restores[0]++; });
            // The first campaign built is the real one; later builds are its shadows.
            var own = new Window();
            if (window is not null) window[0] ??= own;
            registry.Transient("promotion test window", own, static (source, shadow) => shadow.Value = source.Value);
            if (variant is not (Variant.Control or Variant.UnmarkedLateMark or Variant.ControlDefect))
                registry.Restriction(9_990, "test restriction", (_, highest, _) => highest >= CampaignTimeTrigger.OneDay ? Mark : null);
            if (variant == Variant.MarkedInvalidState)
                registry.Validate(() =>
                {
                    if (campaign.PeekNextId(Counter) > 1) throw new InvalidDataException(InvalidState);
                });
            if (variant == Variant.UnmarkedLateMark)
            {
                // Nothing marks the tick as it begins; the day level's work makes the lower levels need a promotion.
                registry.StagePoint(CampaignTimeTrigger.OneDay, "test day stage", static (_, highest) => highest >= CampaignTimeTrigger.OneDay);
                registry.Restriction(9_991, "test late mark", (_, highest, _) =>
                    highest < CampaignTimeTrigger.OneDay && campaign.PeekNextId(Counter) > 1 ? LateMark : null);
            }
            if (variant == Variant.MarkedWithHardRefusal)
                registry.Preflight(9_995, "test hard refusal", (_, highest) => highest >= CampaignTimeTrigger.OneDay ? "Test hard refusal." : null);
            if (variant == Variant.MarkedLateRefusal)
            {
                registry.StagePoint(CampaignTimeTrigger.OneDay, "test day stage", static (_, highest) => highest >= CampaignTimeTrigger.OneDay);
                registry.Preflight(9_996, "test late refusal", (_, highest) =>
                    highest < CampaignTimeTrigger.OneDay && campaign.PeekNextId(Counter) > 1 ? "Test late refusal after the day handler." : null);
            }
            registry.Timed(CampaignTimeTrigger.OneDay, 9_000, "test day handler", effects =>
            {
                campaign.NextId(Counter);
                campaign.Random.NextInclusive(0, 1_000_000);
                effects.Notify(new CampaignActionBlocked("Test notification of the day handler."));
                own.Value = 42;
                if (moveCraft) MoveCraft(campaign);
                if (variant == Variant.MarkedInvalidData) throw new InvalidDataException(InvalidData);
                if (variant == Variant.MarkedFailing) throw new UnsupportedTickException(Unsupported);
                if (variant == Variant.ControlDefect) throw new InvalidOperationException(Defect);
            });
        })];
        try { return CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(snapshot.RandomState)); }
        finally { CampaignState.TestCapabilities.Value = previous; }
    }

    [Fact]
    public void AMarkedTickRunsOnAShadowAndIsAdoptedLikeAnUnmarkedControl()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = MidnightSnapshot(content);
        int[] restores = [0], controlRestores = [0];
        var promoted = Build(content, snapshot, Variant.Marked, restores);
        var control = Build(content, snapshot, Variant.Control, controlRestores);
        var before = CampaignState.PromotedTicks;

        var result = promoted.Execute(new AdvanceCampaignTime(3));
        var expected = control.Execute(new AdvanceCampaignTime(3));

        Assert.Equal(before + 1, CampaignState.PromotedTicks);
        Assert.Equal(2, promoted.PeekNextId(Counter));
        Assert.Equivalent(expected.Events, result.Events, strict: true);
        Assert.Contains(result.Events, static e => e is CampaignActionBlocked { Reason: "Test notification of the day handler." });
        Assert.Equivalent(control.Capture(), promoted.Capture(), strict: true);
        Assert.Equal(control.Random.State, promoted.Random.State);
        // The capabilities restored the shadow's state: the campaign, the shadow and the adoption each restore once.
        // A staging verification run also stages the control's tick on a shadow, which restores once more.
        Assert.Equal((3, CampaignState.StageEveryTick ? 2 : 1), (restores[0], controlRestores[0]));
    }

    [Fact]
    public void ADayThatIsPromotedAsksForItsDailySaveWithTheUsersOptions()
    {
        // Phase 8 branch 2 S8: the daily save reads its frequency from the user options, which the shadow takes from the campaign.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = MidnightSnapshot(content);
        var campaign = Build(content, snapshot with { Options = snapshot.Options with { Autosave = true } }, Variant.Marked);
        campaign.UserOptions = UserOptions.Defaults.With("oxceGeoAutosaveFrequency", "1");
        var before = CampaignState.PromotedTicks;

        var events = campaign.Execute(new AdvanceCampaignTime(3)).Events;

        Assert.Equal(before + 1, CampaignState.PromotedTicks);
        Assert.Equal(new CampaignSaveRequested(CampaignSaveKind.Autosave, Day: snapshot.DaysPassed + 1), Assert.Single(events.OfType<CampaignSaveRequested>()));
    }

    [Fact]
    public void ACommandThatThrowsAfterItsFirstChangeFaultsTheCampaignUntilALoad()
    {
        // Audit ST7 (the battle's fault model, ADR 0038): the unmarked day handler numbers and draws, then throws. The tick
        // stopped half way, so the campaign refuses every later command and the save; a load of the last save goes on.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = MidnightSnapshot(content);
        var campaign = Build(content, snapshot, Variant.ControlDefect);
        Assert.Null(campaign.QueryFault());

        var failure = Assert.Throws<InvalidOperationException>(() => campaign.Execute(new AdvanceCampaignTime(3)));
        Assert.Equal(Defect, failure.Message);
        var fault = campaign.QueryFault();
        Assert.Equal($"The campaign stopped after an internal error (InvalidOperationException: {Defect}) and refuses further commands; load the last save.", fault);
        var refused = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Equal(fault, Assert.IsType<CampaignActionBlocked>(Assert.Single(refused.Events)).Reason);
        Assert.Equal(fault, campaign.QuerySaveRefusal());
        Assert.Null(campaign.CaptureForSave(out var refusal));
        Assert.Equal(fault, refusal);

        // A caller's argument is refused before anything changes: it does not fault.
        var control = Build(content, snapshot, Variant.Control);
        Assert.Throws<ArgumentException>(() => control.Execute(new UnregisteredCommand()));
        Assert.Null(control.QueryFault());
        control.Execute(new AdvanceCampaignTime(3));
        Assert.Equal(2, control.PeekNextId(Counter));
    }

    private sealed record UnregisteredCommand : ICampaignCommand;

    [Fact]
    public void AdoptedStateSavesReloadsAndContinuesLikeTheControl()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = MidnightSnapshot(content);
        var promoted = Build(content, snapshot, Variant.Marked);
        var control = Build(content, snapshot, Variant.Control);
        promoted.Execute(new AdvanceCampaignTime(1));
        control.Execute(new AdvanceCampaignTime(1));

        var saved = promoted.Capture();
        var reloaded = Build(content, saved, Variant.Control);
        AdvanceUnblocked(reloaded, 40);
        AdvanceUnblocked(control, 40);
        AdvanceUnblocked(promoted, 40);

        Assert.Equivalent(control.Capture(), reloaded.Capture(), strict: true);
        Assert.Equivalent(control.Capture(), promoted.Capture(), strict: true);
    }

    [Fact]
    public void AnUnsupportedCaseRefusesTheTickWithNothingChangedAndTheStreamPutBack()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, MidnightSnapshot(content), Variant.MarkedFailing);
        var before = campaign.Capture();

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var result = campaign.Execute(new AdvanceCampaignTime(3));

            Assert.Equal(0, Assert.IsType<CampaignTimeAdvanced>(result.Events[0]).Summary.TickCount);
            Assert.Equal(Unsupported, Assert.Single(result.Events.OfType<CampaignActionBlocked>()).Reason);
            Assert.Equivalent(before, campaign.Capture(), strict: true);
            Assert.Equal(before.RandomState, campaign.Random.State);
        }
        Assert.Equal(1, campaign.PeekNextId(Counter));
    }

    [Fact]
    public void TheWorldsMarkFunctionsTakeOnlyTheDecidedMarks()
    {
        // Branch audit X-M1: MarkUfoWave and MarkUfoMovement refuse a reason that is not in WorldMarkReasons, the list the refusal
        // inventory's generator reads into its mark class and checks against its MARKS.
        var decided = typeof(CampaignWorld).GetMethod("DecidedMark", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        Assert.Equal(15, CampaignWorld.WorldMarkReasons.Count);
        foreach (var reason in CampaignWorld.WorldMarkReasons) Assert.Equal(reason, decided.Invoke(null, [reason]));
        var error = Assert.Throws<System.Reflection.TargetInvocationException>(() => decided.Invoke(null, ["A new restriction."]));
        Assert.Equal("The mark 'A new restriction.' is not a decided mark.", Assert.IsType<InvalidOperationException>(error.InnerException).Message);
    }

    [Fact]
    public void AHardRefusalStillStopsATickThatAlsoHasAMark()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, MidnightSnapshot(content), Variant.MarkedWithHardRefusal);
        var before = campaign.Capture();

        var result = campaign.Execute(new AdvanceCampaignTime(3));

        Assert.Equal("Test hard refusal.", Assert.Single(result.Events.OfType<CampaignActionBlocked>()).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void ARecheckAfterAStagePointThatFailsOnTheShadowRefusesTheTickInsteadOfFaultingTheCampaign()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, MidnightSnapshot(content), Variant.MarkedLateRefusal);
        var before = campaign.Capture();

        var result = campaign.Execute(new AdvanceCampaignTime(3));

        Assert.Equal("Test late refusal after the day handler.", Assert.Single(result.Events.OfType<CampaignActionBlocked>()).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Equal(before.RandomState, campaign.Random.State);
        // Not faulted: a command still runs.
        Assert.IsType<CampaignTimeAdvanced>(campaign.Execute(new AdvanceCampaignTime(1)).Events[0]);
    }

    [Fact]
    public void TheShadowsTransientStateAndLiveCraftDestinationsAreAdoptedLikeTheControls()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = MidnightSnapshot(content);
        Window[] promotedWindow = [null!], controlWindow = [null!];
        var promoted = Build(content, snapshot, Variant.Marked, window: promotedWindow, moveCraft: true);
        var control = Build(content, snapshot, Variant.Control, window: controlWindow, moveCraft: true);

        promoted.Execute(new AdvanceCampaignTime(3));
        control.Execute(new AdvanceCampaignTime(3));

        Assert.Equal(42, controlWindow[0].Value);
        Assert.Equal(42, promotedWindow[0].Value);
        var live = control.BaseStates[0].Crafts.First(static craft => craft.Logistics is not null).Logistics!.Destination;
        Assert.Equal(live, promoted.BaseStates[0].Crafts.First(static craft => craft.Logistics is not null).Logistics!.Destination);
        Assert.NotEqual(control.BaseStates[0].Longitude, live!.Longitude);
    }

    [Fact]
    public void AnInvalidDataFailureOfAPromotedTickRefusesItWithTheStreamPutBack()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, MidnightSnapshot(content), Variant.MarkedInvalidData);
        var before = campaign.Capture();

        var result = campaign.Execute(new AdvanceCampaignTime(3));

        Assert.Equal(InvalidData, Assert.Single(result.Events.OfType<CampaignActionBlocked>()).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Equal(before.RandomState, campaign.Random.State);
        Assert.Equal(1, campaign.PeekNextId(Counter));
    }

    [Fact]
    public void AShadowThatCannotStandAsACampaignRefusesTheTickBeforeAnythingIsAdopted()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, MidnightSnapshot(content), Variant.MarkedInvalidState);
        var before = campaign.Capture();

        var result = campaign.Execute(new AdvanceCampaignTime(3));

        Assert.Equal(InvalidState, Assert.Single(result.Events.OfType<CampaignActionBlocked>()).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Equal(before.RandomState, campaign.Random.State);
        Assert.Equal(1, campaign.PeekNextId(Counter));
    }

    [Fact]
    public void AMarkFoundAtAStagePointOfAnUnmarkedTickRefusesItBeforeTheRealTickRuns()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, MidnightSnapshot(content), Variant.UnmarkedLateMark);
        var before = campaign.Capture();
        var promoted = CampaignState.PromotedTicks;

        var result = campaign.Execute(new AdvanceCampaignTime(3));

        Assert.Equal(LateMark, Assert.Single(result.Events.OfType<CampaignActionBlocked>()).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Equal(before.RandomState, campaign.Random.State);
        Assert.Equal(1, campaign.PeekNextId(Counter));
        Assert.Equal(promoted, CampaignState.PromotedTicks);
    }

    [Fact]
    public void ATickThatStartsAnInterceptionIsAdoptedWithTheWindowBoundToTheCampaign()
    {
        // A dogfight is bound to the world that made it, which here is the shadow's; the campaign rebinds it when it takes
        // the shadow over (S15e), so the window steps against the campaign's craft and UFO and not the discarded shadow's.
        var (content, original, _) = StrategicInterceptionTests.Create();
        var snapshot = original.Capture();
        var previous = CampaignState.TestCapabilities.Value;
        CampaignState.TestCapabilities.Value = _ => [new DelegatedCampaignCapability(registry =>
            registry.Restriction(9_990, "test restriction", (_, _, _) => Mark))];
        CampaignState campaign;
        try { campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(7)); }
        finally { CampaignState.TestCapabilities.Value = previous; }
        var control = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(7));
        var promoted = CampaignState.PromotedTicks;

        var result = campaign.Execute(new AdvanceCampaignTime(1));
        var expected = control.Execute(new AdvanceCampaignTime(1));

        Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
        Assert.DoesNotContain(result.Events, static e => e is CampaignActionBlocked);
        Assert.Single(result.Events.OfType<InterceptionStarted>());
        Assert.Equal(expected.Events.Select(static e => e.GetType()), result.Events.Select(static e => e.GetType()));
        Assert.Equivalent(control.Capture(), campaign.Capture(), strict: true);
        var window = Assert.Single(campaign.GetQuery<ICampaignInterceptionQuery>()!.QueryInterceptions());
        Assert.Equivalent(Assert.Single(control.GetQuery<ICampaignInterceptionQuery>()!.QueryInterceptions()), window, strict: true);
        // The adopted window plays like the control's: its steps change the campaign, which only a rebound window does.
        Assert.Empty(campaign.Execute(new SetInterceptionMode(window.Number, InterceptionMode.Aggressive)).Events);
        Assert.Empty(control.Execute(new SetInterceptionMode(window.Number, InterceptionMode.Aggressive)).Events);
        var ended = false;
        // The shadow never stepped its window, whose first step here is its start.
        Assert.Equal([new InterceptionAction(window.Number, InterceptionFact.Began)], campaign.Execute(new AdvanceInterceptions()).Events);
        Assert.Single(control.Execute(new AdvanceInterceptions()).Events);
        for (var step = 0; step < 5000 && !ended; step++)
        {
            var played = campaign.Execute(new AdvanceInterceptions()).Events;
            var expectedStep = control.Execute(new AdvanceInterceptions()).Events;
            Assert.Equal(expectedStep, played);
            ended = played.Any(static e => e is InterceptionEnded);
        }
        Assert.True(ended);
        Assert.Empty(campaign.GetQuery<ICampaignInterceptionQuery>()!.QueryInterceptions());
        Assert.Equivalent(control.Capture(), campaign.Capture(), strict: true);
        Assert.Equal(control.Random.State, campaign.Random.State);
    }

    [Fact]
    public void ATickWithNoMarkIsNotPromoted()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var control = Build(content, MidnightSnapshot(content), Variant.Control);
        var before = CampaignState.PromotedTicks;

        control.Execute(new AdvanceCampaignTime(3));

        Assert.Equal(before, CampaignState.PromotedTicks);
    }
}
