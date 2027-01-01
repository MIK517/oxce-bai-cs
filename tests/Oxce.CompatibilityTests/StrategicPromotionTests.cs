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
/// Phase 7 branch 8 S12 (ADR 0035, "Promotion"; ADR 0058): a promoted tick runs on a shadow with every level; if its handlers
/// complete the campaign adopts the shadow's state, random state and notifications, and if one throws
/// <see cref="UnsupportedTickException"/> the tick is refused with its reason and nothing is changed. Every ten-minute tick is
/// promoted; the test's handler there draws, numbers and notifies.
/// </summary>
public sealed class StrategicPromotionTests
{
    // The staged mode promotes the five-second ticks too, which are counted below.
    public StrategicPromotionTests() => CampaignState.StageEveryTick = false;

    private const CampaignTimeTrigger Level = CampaignTimeTrigger.TenMinutes;
    private const string Unsupported = "Test unsupported case in the handler.";
    private const string Counter = "promotion-test";
    private const string InvalidData = "Test invalid data in the handler.";
    private const string InvalidState = "Test invalid state after the handler.";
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
                // On its way from elsewhere, so that it is not home in the tick's own five seconds.
                Longitude = owner.Longitude + 1,
                Destination = new WorldTargetReference(WorldTargetKind.Base, WorldTargetReference.BaseType, owner.Id, owner.Longitude + 0.3, owner.Latitude + 0.2),
            },
        };
    }

    private enum Variant { Plain, Failing, InvalidData, InvalidState, Defect, Argument, Unjudged }

    /// <summary>State a snapshot drops, copied by a transient registration like the world's windows and queues.</summary>
    private sealed class Window { public int Value; }

    private static CampaignSnapshot ShortTickSnapshot(RuntimeContent content) =>
        CreateLifecycleSnapshot(content) with { Time = new CampaignTime(5, 1, 1, 1999, 1, 9, 55) };

    /// <summary>The same handler in every variant; a control is run by <see cref="Direct{T}"/>, on the campaign itself.</summary>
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
            if (variant == Variant.InvalidState)
                registry.Validate(() =>
                {
                    if (campaign.PeekNextId(Counter) > 1) throw new InvalidDataException(InvalidState);
                });
            registry.Timed(level, 9_000, "test handler", effects =>
            {
                campaign.NextId(Counter);
                campaign.Random.NextInclusive(0, 1_000_000);
                effects.Notify(new CampaignActionBlocked("Test notification of the handler."));
                own.Value = 42;
                if (moveCraft) MoveCraft(campaign);
                if (variant == Variant.InvalidData) throw new InvalidDataException(InvalidData);
                if (variant == Variant.Failing) throw new UnsupportedTickException(Unsupported);
                if (variant == Variant.Defect) throw new InvalidOperationException(Defect);
                if (variant == Variant.Argument) throw new ArgumentException(Defect);
                if (variant == Variant.Unjudged) campaign.BaseStates[0].Items[content.RuntimeRules.Items.GetRequired("LOCKED")] = 0;
            });
        })];
        try { return CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(snapshot.RandomState)); }
        finally { CampaignState.TestCapabilities.Value = previous; }
    }

    [Fact]
    public void ATenMinuteTickRunsOnAShadowAndIsAdoptedLikeTheControl()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = ShortTickSnapshot(content);
        int[] restores = [0], controlRestores = [0];
        var promoted = Build(content, snapshot, Variant.Plain, restores);
        var control = Build(content, snapshot, Variant.Plain, controlRestores);
        var before = CampaignState.PromotedTicks;

        var result = promoted.Execute(new AdvanceCampaignTime(3));
        var expected = Direct(() => control.Execute(new AdvanceCampaignTime(3)));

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
        var campaign = Build(content, snapshot with { Options = snapshot.Options with { Autosave = true } }, Variant.Plain);
        campaign.UserOptions = UserOptions.Defaults.With("oxceGeoAutosaveFrequency", "1");
        var before = CampaignState.PromotedTicks;

        var events = campaign.Execute(new AdvanceCampaignTime(3)).Events;

        Assert.Equal(before + 1, CampaignState.PromotedTicks);
        Assert.Equal(new CampaignSaveRequested(CampaignSaveKind.Autosave, Day: snapshot.DaysPassed + 1), Assert.Single(events.OfType<CampaignSaveRequested>()));
    }

    [Fact]
    public void ACommandThatThrowsAfterItsFirstChangeFaultsTheCampaignUntilALoad()
    {
        // Audit ST7 (the battle's fault model, ADR 0038): the handler, on the campaign itself, numbers and draws, then throws. The
        // tick stopped half way, so the campaign refuses every later command and the save; a load of the last save goes on.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = ShortTickSnapshot(content);
        var campaign = Build(content, snapshot, Variant.Defect);
        Assert.Null(campaign.QueryFault());

        var failure = Direct(() => Assert.Throws<InvalidOperationException>(() => campaign.Execute(new AdvanceCampaignTime(3))));
        Assert.Equal(Defect, failure.Message);
        var fault = campaign.QueryFault();
        Assert.Equal($"The campaign stopped after an internal error (InvalidOperationException: {Defect}) and refuses further commands; load the last save.", fault);
        var refused = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Equal(fault, Assert.IsType<CampaignActionBlocked>(Assert.Single(refused.Events)).Reason);
        Assert.Equal(fault, campaign.QuerySaveRefusal());
        Assert.Null(campaign.CaptureForSave(out var refusal));
        Assert.Equal(fault, refusal);

        // A caller's argument is refused before anything changes: it does not fault.
        var control = Build(content, snapshot, Variant.Plain);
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
        var promoted = Build(content, snapshot, Variant.Plain);
        var control = Build(content, snapshot, Variant.Plain);
        promoted.Execute(new AdvanceCampaignTime(1));
        Direct(() => control.Execute(new AdvanceCampaignTime(1)));

        var saved = promoted.Capture();
        var reloaded = Build(content, saved, Variant.Plain);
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
        var campaign = Build(content, ShortTickSnapshot(content), Variant.Failing);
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
    public void TheShadowsTransientStateAndLiveCraftDestinationsAreAdoptedLikeTheControls()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = ShortTickSnapshot(content);
        Window[] promotedWindow = [null!], controlWindow = [null!];
        var promoted = Build(content, snapshot, Variant.Plain, window: promotedWindow, moveCraft: true);
        var control = Build(content, snapshot, Variant.Plain, window: controlWindow, moveCraft: true);

        promoted.Execute(new AdvanceCampaignTime(3));
        Direct(() => control.Execute(new AdvanceCampaignTime(3)));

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
        var campaign = Build(content, ShortTickSnapshot(content), Variant.InvalidData);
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
        var campaign = Build(content, ShortTickSnapshot(content), Variant.InvalidState);
        var before = campaign.Capture();

        var result = campaign.Execute(new AdvanceCampaignTime(3));

        Assert.Equal(InvalidState, Assert.Single(result.Events.OfType<CampaignActionBlocked>()).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Equal(before.RandomState, campaign.Random.State);
        Assert.Equal(1, campaign.PeekNextId(Counter));
    }

    [Fact]
    public void AStateThatNoCopyCouldTakeRefusesThePromotedTickInsteadOfStoppingTheCampaignAtTheNext()
    {
        // The stores were judged by the copy alone, when the tick that spoilt them was long adopted (S19, finding R9, step 1).
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        AssertTimeRefused(Build(content, ShortTickSnapshot(content), Variant.Unjudged), "The stores hold an entry of 0 of 'LOCKED'.");
    }

    private static CampaignSnapshot DirectTickSnapshot(RuntimeContent content) =>
        CreateLifecycleSnapshot(content) with { Time = new CampaignTime(5, 1, 1, 1999, 1, 5, 0) };

    [Fact]
    public void TheTestsJudgeTheCampaignAfterEveryCommand()
    {
        // A direct tick, like a landing or a debriefing, is judged by nothing in the game before the next copy (S19, finding R9-3).
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, DirectTickSnapshot(content), Variant.Unjudged, level: CampaignTimeTrigger.FiveSeconds);
        var error = Assert.Throws<CampaignVerificationException>(() => campaign.Execute(new AdvanceCampaignTime(1)));
        Assert.Equal("The stores hold an entry of 0 of 'LOCKED'.", error.InnerException!.Message);

        // After another command the next ten minutes are tried on a copy of their own, without a trace.
        campaign = Build(content, DirectTickSnapshot(content), Variant.Plain);
        var before = campaign.Capture();
        var promoted = CampaignState.PromotedTicks;
        campaign.Execute(new PrepareLogisticsQuote(before.Bases[0].Id, LogisticsOperation.Sell));
        AssertSameState(before, campaign.Capture());
        Assert.Equal((promoted, 1), (CampaignState.PromotedTicks, campaign.PeekNextId(Counter)));
    }

    [Fact]
    public void AnArgumentExceptionInADirectTickStopsTheCampaignAndOneOfTheCallerDoesNot()
    {
        // The tick has changed part of the campaign, which could be saved so (S19, finding R1-2).
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, DirectTickSnapshot(content), Variant.Argument, level: CampaignTimeTrigger.FiveSeconds);
        Assert.Throws<ArgumentOutOfRangeException>(() => campaign.Execute(new AdvanceCampaignTime(0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => campaign.Execute(new AdvanceCampaignTime(1) { SelectedSpeed = (CampaignTimeSpeed)99 }));
        Assert.Null(campaign.QueryFault());

        Assert.Throws<ArgumentException>(() => campaign.Execute(new AdvanceCampaignTime(1)));

        Assert.Equal(2, campaign.PeekNextId(Counter));
        Assert.Contains(Defect, campaign.QueryFault(), StringComparison.Ordinal);
        Assert.Null(campaign.CaptureForSave(out var refusal));
        Assert.Equal(campaign.QueryFault(), refusal);
    }

    /// <summary>A campaign with a UFO on its way, whose next tick is a ten-minute one, with a test capability of its own.</summary>
    private static CampaignState WithCapability(Action<CampaignState, CampaignCapabilityRegistry> register)
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 9, 55)).Capture();
        var previous = CampaignState.TestCapabilities.Value;
        CampaignState.TestCapabilities.Value = campaign => [new DelegatedCampaignCapability(registry => register(campaign, registry))];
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
        const string fault = "The state of a promoted tick or a command could not be adopted.";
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

    [Fact]
    public void ATickThatStartsAnInterceptionIsAdoptedWithTheWindowBoundToTheCampaign()
    {
        // A dogfight is bound to the world that made it, which here is the shadow's; the campaign rebinds it when it takes
        // the shadow over (S15e), so the window steps against the campaign's craft and UFO and not the discarded shadow's.
        var (content, original, _) = StrategicInterceptionTests.Create();
        var snapshot = original.Capture();
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(7));
        var control = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(7));
        var promoted = CampaignState.PromotedTicks;

        var result = campaign.Execute(new AdvanceCampaignTime(1));
        var expected = Direct(() => control.Execute(new AdvanceCampaignTime(1)));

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
    public void AFiveSecondTickWithoutAnEventIsNotPromoted()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var control = Build(content, ShortTickSnapshot(content) with { Time = new(5, 1, 1, 1999, 1, 9, 35) }, Variant.Plain, level: CampaignTimeTrigger.FiveSeconds);
        var before = CampaignState.PromotedTicks;

        control.Execute(new AdvanceCampaignTime(3));

        Assert.Equal(2, control.PeekNextId(Counter));
        Assert.Equal(before, CampaignState.PromotedTicks);
    }
}
