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
/// one throws <see cref="UnsupportedTickException"/> the tick is refused with its reason and nothing is changed. Since Phase 8
/// branch 6 only a ten-minute or five-second tick needs a mark for that (<see cref="StrategicLongerTickTests"/> for the
/// longer ones), so the test restriction marks the ticks that reach the ten-minute level; its handler there draws, numbers and notifies.
/// </summary>
public sealed class StrategicPromotionTests
{
    // The staged mode promotes the short ticks without a mark, which is what these compare with.
    public StrategicPromotionTests() => CampaignState.StageEveryTick = false;

    private const CampaignTimeTrigger Level = CampaignTimeTrigger.TenMinutes;
    private const string Mark = "Test restriction: the handler is not proven.";
    private const string Unsupported = "Test unsupported case in the handler.";
    private const string Counter = "promotion-test";
    private const string InvalidData = "Test invalid data in the handler.";
    private const string InvalidState = "Test invalid state after the handler.";
    private const string LateMark = "Test restriction found after the handler.";
    private const string Defect = "Test defect after the handler's changes.";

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

    private static CampaignSnapshot ShortTickSnapshot(RuntimeContent content) =>
        CreateLifecycleSnapshot(content) with { Time = new CampaignTime(5, 1, 1, 1999, 1, 9, 55) };

    private static CampaignSnapshot HalfHourSnapshot(RuntimeContent content) =>
        CreateLifecycleSnapshot(content) with { Time = new CampaignTime(5, 1, 1, 1999, 1, 29, 55) };

    /// <summary>The same handler in every variant; the control runs it unmarked, directly on the real campaign.</summary>
    private static CampaignState Build(RuntimeContent content, CampaignSnapshot snapshot, Variant variant, int[]? restores = null,
        Window[]? window = null, bool moveCraft = false, CampaignTimeTrigger level = Level)
    {
        var previous = CampaignState.TestCapabilities.Value;
        CampaignState.TestCapabilities.Value = campaign => [new DelegatedCampaignCapability(registry =>
        {
            registry.Restore(_ => { if (restores is not null) restores[0]++; });
            // The first campaign built is the real one; later builds are its shadows.
            var own = new Window();
            if (window is not null) window[0] ??= own;
            registry.Transient("promotion test window", own, static (source, shadow) => shadow.Value = source.Value);
            registry.Adopt("promotion test window", own, static (shadow, real) => real.Value = shadow.Value);
            if (variant is not (Variant.Control or Variant.UnmarkedLateMark or Variant.ControlDefect))
                registry.Restriction(9_990, "test restriction", (_, highest, _) => highest >= level ? Mark : null);
            if (variant == Variant.MarkedInvalidState)
                registry.Validate(() =>
                {
                    if (campaign.PeekNextId(Counter) > 1) throw new InvalidDataException(InvalidState);
                });
            if (variant == Variant.UnmarkedLateMark)
            {
                // Nothing marks the tick as it begins; the handler's work makes the level below need a promotion.
                registry.StagePoint(level, "test stage", (_, highest) => highest >= level);
                registry.Restriction(9_991, "test late mark", (_, highest, _) =>
                    highest < level && campaign.PeekNextId(Counter) > 1 ? LateMark : null);
            }
            if (variant == Variant.MarkedWithHardRefusal)
                registry.Preflight(9_995, "test hard refusal", (_, highest) => highest >= level ? "Test hard refusal." : null);
            if (variant == Variant.MarkedLateRefusal)
            {
                registry.StagePoint(level, "test stage", (_, highest) => highest >= level);
                registry.Preflight(9_996, "test late refusal", (_, highest) =>
                    highest < level && campaign.PeekNextId(Counter) > 1 ? "Test late refusal after the handler." : null);
            }
            registry.Timed(level, 9_000, "test handler", effects =>
            {
                campaign.NextId(Counter);
                campaign.Random.NextInclusive(0, 1_000_000);
                effects.Notify(new CampaignActionBlocked("Test notification of the handler."));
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
        var snapshot = ShortTickSnapshot(content);
        int[] restores = [0], controlRestores = [0];
        var promoted = Build(content, snapshot, Variant.Marked, restores);
        var control = Build(content, snapshot, Variant.Control, controlRestores);
        var before = CampaignState.PromotedTicks;

        var result = promoted.Execute(new AdvanceCampaignTime(3));
        var expected = control.Execute(new AdvanceCampaignTime(3));

        Assert.Equal(before + 1, CampaignState.PromotedTicks);
        Assert.Equal(2, promoted.PeekNextId(Counter));
        Assert.Equal(Described(expected.Events), Described(result.Events));
        Assert.Contains(result.Events, static e => e is CampaignActionBlocked { Reason: "Test notification of the handler." });
        AssertSameState(control.Capture(), promoted.Capture());
        Assert.Equal(control.Random.State, promoted.Random.State);
        // The campaign and the shadow each restore once; the adoption moves the shadow's state and restores nothing (ADR 0058).
        Assert.Equal((2, 1), (restores[0], controlRestores[0]));
    }

    [Fact]
    public void ADayThatIsPromotedAsksForItsDailySaveWithTheUsersOptions()
    {
        // Phase 8 branch 2 S8: the daily save reads its frequency from the user options, which the shadow takes from the campaign.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = ShortTickSnapshot(content) with { Time = new CampaignTime(5, 1, 1, 1999, 23, 59, 55) };
        var campaign = Build(content, snapshot with { Options = snapshot.Options with { Autosave = true } }, Variant.Control);
        campaign.UserOptions = UserOptions.Defaults.With("oxceGeoAutosaveFrequency", "1");
        var before = CampaignState.PromotedTicks;

        var events = campaign.Execute(new AdvanceCampaignTime(3)).Events;

        Assert.Equal(before + 1, CampaignState.PromotedTicks);
        Assert.Equal(new CampaignSaveRequested(CampaignSaveKind.Autosave, Day: snapshot.DaysPassed + 1), Assert.Single(events.OfType<CampaignSaveRequested>()));
    }

    [Fact]
    public void ACommandThatThrowsAfterItsFirstChangeFaultsTheCampaignUntilALoad()
    {
        // Audit ST7 (the battle's fault model, ADR 0038): the unmarked handler numbers and draws, then throws. The tick
        // stopped half way, so the campaign refuses every later command and the save; a load of the last save goes on.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = ShortTickSnapshot(content);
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
        var snapshot = ShortTickSnapshot(content);
        var promoted = Build(content, snapshot, Variant.Marked);
        var control = Build(content, snapshot, Variant.Control);
        promoted.Execute(new AdvanceCampaignTime(1));
        control.Execute(new AdvanceCampaignTime(1));

        var saved = promoted.Capture();
        var reloaded = Build(content, saved, Variant.Control);
        AdvanceUnblocked(reloaded, 40);
        AdvanceUnblocked(control, 40);
        AdvanceUnblocked(promoted, 40);

        AssertSameState(control.Capture(), reloaded.Capture());
        AssertSameState(control.Capture(), promoted.Capture());
    }

    [Fact]
    public void AnUnsupportedCaseRefusesTheTickWithNothingChangedAndTheStreamPutBack()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, ShortTickSnapshot(content), Variant.MarkedFailing);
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
        var campaign = Build(content, ShortTickSnapshot(content), Variant.MarkedWithHardRefusal);
        var before = campaign.Capture();

        var result = campaign.Execute(new AdvanceCampaignTime(3));

        Assert.Equal("Test hard refusal.", Assert.Single(result.Events.OfType<CampaignActionBlocked>()).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void ARecheckAfterAStagePointThatFailsOnTheShadowRefusesTheTickInsteadOfFaultingTheCampaign()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, HalfHourSnapshot(content), Variant.MarkedLateRefusal, level: CampaignTimeTrigger.ThirtyMinutes);
        var before = campaign.Capture();

        var result = campaign.Execute(new AdvanceCampaignTime(3));

        Assert.Equal("Test late refusal after the handler.", Assert.Single(result.Events.OfType<CampaignActionBlocked>()).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Equal(before.RandomState, campaign.Random.State);
        // Not faulted: a command still runs.
        Assert.IsType<CampaignTimeAdvanced>(campaign.Execute(new AdvanceCampaignTime(1)).Events[0]);
    }

    [Fact]
    public void TheShadowsTransientStateAndLiveCraftDestinationsAreAdoptedLikeTheControls()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = ShortTickSnapshot(content);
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
        var campaign = Build(content, ShortTickSnapshot(content), Variant.MarkedInvalidData);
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
        var campaign = Build(content, ShortTickSnapshot(content), Variant.MarkedInvalidState);
        var before = campaign.Capture();

        var result = campaign.Execute(new AdvanceCampaignTime(3));

        Assert.Equal(InvalidState, Assert.Single(result.Events.OfType<CampaignActionBlocked>()).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Equal(before.RandomState, campaign.Random.State);
        Assert.Equal(1, campaign.PeekNextId(Counter));
    }

    /// <summary>A campaign with a UFO on its way, whose ticks are all marked, with a test capability of its own.</summary>
    private static CampaignState WithCapability(Action<CampaignState, CampaignCapabilityRegistry> register, bool marked = true)
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0)).Capture();
        var previous = CampaignState.TestCapabilities.Value;
        CampaignState.TestCapabilities.Value = campaign => [new DelegatedCampaignCapability(registry =>
        {
            if (marked) registry.Restriction(9_990, "test restriction", static (_, _, _) => Mark);
            register(campaign, registry);
        })];
        try { return CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(40)); }
        finally { CampaignState.TestCapabilities.Value = previous; }
    }

    [Theory]
    [InlineData(UfoStatus.Flying)]
    [InlineData(UfoStatus.Landed)]
    [InlineData(UfoStatus.IgnoreMe)]
    public void ALiveUfoLeftWithoutADestinationRefusesThePromotedTick(UfoStatus status)
    {
        // The reference clears the destination of a UFO that is shot down (DogfightState.cpp:1168-1171, :1260-1263) or attacks a
        // base (GeoscapeState.cpp:1078) only, so on any other the shadow is wrong and must not be adopted.
        var lose = true;
        var campaign = WithCapability((owner, registry) => registry.Timed(CampaignTimeTrigger.FiveSeconds, 9_000, "test destination loss", _ =>
        {
            var world = owner.GetQuery<ICampaignWorldQuery>()!;
            var ufos = (List<UfoSnapshot>)typeof(CampaignWorld).GetField("_ufos", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(world)!;
            if (lose) ufos[0] = ufos[0] with { Status = status, Destination = null };
        }));
        var before = campaign.Capture();
        var promoted = CampaignState.PromotedTicks;

        var result = campaign.Execute(new AdvanceCampaignTime(1));

        Assert.Equal("A UFO must have a destination.", Assert.Single(result.Events.OfType<CampaignActionBlocked>()).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Equal(before.RandomState, campaign.Random.State);
        Assert.Equal(promoted, CampaignState.PromotedTicks);
        Assert.Null(campaign.QueryFault());
        // The campaign's own UFO kept its destination: without the loss the same tick is adopted.
        lose = false;
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
    }

    [Theory]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(InvalidDataException))]
    [InlineData(typeof(OverflowException))]
    [InlineData(typeof(UnsupportedTickException))]
    public void AnAdoptionThatFailsHalfWayFaultsTheCampaignUntilALoad(Type type)
    {
        // The one failure that leaves the campaign changed: its own part is taken over before the capabilities adopt theirs. An
        // ArgumentException, which Execute takes for the caller's argument and does not make a fault of itself; and those that
        // refuse a tick before the adoption, which would hide here that the campaign is half taken over (audit S2-M3).
        const string fault = "A promoted tick's state could not be adopted.";
        var error = (Exception)Activator.CreateInstance(type, Defect)!;
        var campaign = WithCapability((owner, registry) => registry.Adopt("test failing adoption", owner, (_, _) => throw error));
        var time = campaign.Time;
        var promoted = CampaignState.PromotedTicks;

        Assert.Same(error, Assert.Throws(type, () => campaign.Execute(new AdvanceCampaignTime(1))));

        Assert.NotEqual(time, campaign.Time);
        Assert.Equal(promoted, CampaignState.PromotedTicks);
        Assert.Equal(fault, campaign.QueryFault());
        Assert.Equal(fault, Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events)).Reason);
        Assert.Null(campaign.CaptureForSave(out var refusal));
        Assert.Equal(fault, refusal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARefusalOnTheShadowIsTheTicksWhenItsLevelPromotesItAndADefectWhenAMarkDoes(bool marked)
    {
        // A marked tick's whole preflight passed on the campaign, so its shadow must agree. One promoted by its level has that
        // preflight on the shadow alone.
        const string refusal = "Test refusal on the shadow.";
        CampaignState? real = null;
        var campaign = WithCapability((owner, registry) =>
        {
            real ??= owner;
            registry.Preflight(9_995, "test shadow refusal", (_, _) => ReferenceEquals(real, owner) ? null : refusal);
        }, marked);
        var before = campaign.Capture();

        if (marked)
        {
            var failure = Assert.Throws<InvalidOperationException>(() => campaign.Execute(new AdvanceCampaignTime(1)));
            Assert.Equal("A shadow campaign disagreed with its original's preflight: " + refusal, failure.Message);
        }
        else
        {
            var result = PromotedFrom(CampaignTimeTrigger.FiveSeconds, () => campaign.Execute(new AdvanceCampaignTime(1)));
            Assert.Equal(refusal, Assert.Single(result.Events.OfType<CampaignActionBlocked>()).Reason);
            Assert.Null(campaign.QueryFault());
        }
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Equal(before.RandomState, campaign.Random.State);
    }

    [Fact]
    public void AMarkFoundAtAStagePointOfALongerTickLeavesItPromoted()
    {
        // The tick is on a shadow already, so a case that only an execution can judge is played there (ADR 0058).
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, HalfHourSnapshot(content), Variant.UnmarkedLateMark, level: CampaignTimeTrigger.ThirtyMinutes);
        var control = Build(content, HalfHourSnapshot(content), Variant.Control, level: CampaignTimeTrigger.ThirtyMinutes);
        var promoted = CampaignState.PromotedTicks;

        var events = campaign.Execute(new AdvanceCampaignTime(1)).Events;

        Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
        Assert.Equivalent(Direct(() => control.Execute(new AdvanceCampaignTime(1)).Events), events, strict: true);
        Assert.Equal(2, campaign.PeekNextId(Counter));
        AssertSameState(control.Capture(), campaign.Capture());
        Assert.Equal(control.Random.State, campaign.Random.State);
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
        AssertSameState(control.Capture(), campaign.Capture());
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
        AssertSameState(control.Capture(), campaign.Capture());
        Assert.Equal(control.Random.State, campaign.Random.State);
    }

    [Fact]
    public void AShortTickWithNoMarkIsNotPromoted()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var control = Build(content, ShortTickSnapshot(content), Variant.Control);
        var before = CampaignState.PromotedTicks;

        control.Execute(new AdvanceCampaignTime(3));

        Assert.Equal(before, CampaignState.PromotedTicks);
    }
}
