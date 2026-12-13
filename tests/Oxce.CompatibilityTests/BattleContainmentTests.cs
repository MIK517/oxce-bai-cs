using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Xunit;
using static Oxce.CompatibilityTests.BattleDebriefingTests;
using static Oxce.CompatibilityTests.BattleOutcomeTestSupport;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S10a: the pending containment decision (<c>DebriefingState::btnOkClick</c>'s refreshed state 2 and <c>ManageAlienContainmentState</c>): raised by <c>FinishBattle</c>, holding time and saves,
/// answered by <see cref="ManageContainment"/> (<c>dealWithSelectedAliens</c>) and <see cref="CleanupPrisons"/> (<c>Base::cleanupPrisons</c>), and closed by whatever makes the prison type fit.
/// </summary>
public sealed class BattleContainmentTests
{
    internal const string Amp = "  - type: AMP\n    battleType: 9\n";

    internal const string Items = "  - type: CORPSE\n    battleType: 11\n"
        + "  - type: ALIEN\n    liveAlien: true\n    prisonType: 0\n    costSell: 1000\n"
        + "  - type: OTHER\n    liveAlien: true\n    prisonType: 1\n    costSell: 300\n";

    internal const string Prison = "\nfacilities:\n  - type: PRISON\n    mapName: LOGISTICS\n    aliens: 2\n  - type: PRISON_B\n    mapName: LOGISTICS\n    aliens: 1\n    prisonType: 1\n";

    internal const string Held = "\nresearch:\n  - name: ALIEN\n    cost: 1\n    needItem: true\n    destroyItem: true\n";

    internal static Func<CampaignSnapshot, CampaignSnapshot> Options(bool enforced = false, bool canSell = false, bool retain = false) => snapshot => snapshot with
    {
        Options = snapshot.Options with { StorageLimitsEnforced = enforced, CanSellLiveAliens = canSell, RetainCorpses = retain },
    };

    /// <summary>A debriefed campaign (the battle is gone) whose base holds the stores given, with room for two aliens of type 0 and one of type 1.</summary>
    internal const string Events = "\nevents:\n  - {name: E_OPEN, timer: 60, funds: 0}\n";

    internal static (Arena Arena, CampaignState.BaseState Base) Debriefed(bool enforced = true, bool canSell = false, bool retain = false, int alien = 3, int other = 0, bool prison = true, string items = Items, long? funds = null)
    {
        var arena = Landed(rules: rules => Replaced(rules + Prison + Held + Events, Amp, Amp + items), adjust: snapshot => funds is { } set
            ? Options(enforced, canSell, retain)(snapshot) with { Funds = [.. snapshot.Funds.SkipLast(1), set] } : Options(enforced, canSell, retain)(snapshot));
        Win(arena);
        Assert.IsType<MissionDebriefed>(arena.Campaign.Execute(new FinishBattle()).Events[0]);
        return (arena, Stock(arena, prison, alien, other));
    }

    /// <summary>The debriefed base of the arena with the two prison facilities (when <paramref name="prison"/>) and the live aliens and other items in its stores.</summary>
    internal static CampaignState.BaseState Stock(Arena arena, bool prison, int alien, int other)
    {
        var owner = arena.Campaign.BaseStates[0];
        if (prison)
        {
            owner.Facilities.Add(new CampaignState.FacilityState(arena.Rules.Facilities.GetRequired("PRISON"), 5, 5, 0, 0, false, false, false));
            owner.Facilities.Add(new CampaignState.FacilityState(arena.Rules.Facilities.GetRequired("PRISON_B"), 5, 4, 0, 0, false, false, false));
        }
        if (alien > 0) owner.Items[arena.Rules.Items.GetRequired("ALIEN")] = alien;
        if (other > 0) owner.Items[arena.Rules.Items.GetRequired("OTHER")] = other;
        return owner;
    }

    internal static int Stored(CampaignState.BaseState owner, Arena arena, string item) => owner.Items.GetValueOrDefault(arena.Rules.Items.GetRequired(item));

    internal static void Raise(CampaignState campaign, CampaignState.BaseState owner, params (int Type, int State)[] states) =>
        campaign.RaiseContainmentDecisions(owner, states.ToDictionary(static pair => pair.Type, static pair => pair.State));

    internal static IReadOnlyList<ContainmentDecisionView> Pending(CampaignState campaign) => campaign.GetQuery<IContainmentQuery>()!.QueryContainmentDecisions();

    internal static ManageContainment Take(int decision, bool sell, params (string Item, int Quantity)[] picks) =>
        new(decision, [.. picks.Select(static pick => new ContainmentSelection(pick.Item, pick.Quantity))], sell);

    // ---- raising ----

    [Fact]
    public void OnlyTheOvercrowdedStateTwoTypesBecomeDecisionsInAscendingOrderWithTheirScreensContents()
    {
        var (arena, owner) = Debriefed(alien: 3, other: 2);
        Assert.Empty(Pending(arena.Campaign));
        // Type 0 holds 3 of its 2, type 1 holds 2 of its 1, type 2 is a state of 1 (no containment anywhere): not a decision.
        Raise(arena.Campaign, owner, (1, 2), (0, 2), (2, 1));
        var views = Pending(arena.Campaign);
        Assert.Equal([(1, 0), (2, 1)], views.Select(static view => (view.Id, view.PrisonType)));
        var first = views[0];
        Assert.Equal((owner.Id, 2, 3, true, true, false), (first.BaseId, first.Available, first.Used, first.Overcrowded, first.TransferShown, first.CleanupShown));
        var row = Assert.Single(first.Aliens);
        Assert.Equal(("ALIEN", 3, 0, null), (row.Item, row.Stored, row.Interrogated, row.SellPrice));
        Assert.Equal([("OTHER", 2)], views[1].Aliens.Select(static alien => (alien.Item, alien.Stored)));
        // A type that fits (a state of 2 the base can hold) raises nothing, and a type already raised is not raised twice.
        Raise(arena.Campaign, owner, (0, 2), (1, 2));
        Assert.Equal(2, Pending(arena.Campaign).Count);
        var fits = Debriefed(alien: 1);
        Raise(fits.Arena.Campaign, fits.Base, (0, 2));
        Assert.Empty(Pending(fits.Arena.Campaign));
    }

    [Fact]
    public void FinishBattleRaisesTheDecisionForASurrenderedAlienThatOverfillsThePrison()
    {
        var arena = Landed(rules: rules => Replaced(rules + Prison + Held, Amp, Amp + Items.Replace("  - type: OTHER", "  - type: OTHER_UNUSED")), adjust: Options(enforced: true));
        var owner = arena.Campaign.BaseStates[0];
        owner.Facilities.Add(new CampaignState.FacilityState(arena.Rules.Facilities.GetRequired("PRISON"), 5, 5, 0, 0, false, false, false));
        owner.Items[arena.Rules.Items.GetRequired("ALIEN")] = 2;
        arena.Alien.IsSurrendering = true;
        Assert.True(arena.Battle.CloseFirstTurn());
        var report = arena.Campaign.Execute(new FinishBattle()).Events.OfType<MissionDebriefed>().Single().Report;
        Assert.Equal(2, report.ContainmentStates[0]);
        var view = Assert.Single(Pending(arena.Campaign));
        Assert.Equal((0, 2, 3), (view.PrisonType, view.Available, view.Used));
    }

    [Fact]
    public void WithTheLimitsOffABaseWithoutAPrisonOfTheTypeStillGetsTheDecisionWhileAnotherBaseHasOne()
    {
        var arena = Landed(rules: rules => Replaced(rules + Prison + Held, Amp, Amp + Items.Replace("  - type: OTHER", "  - type: OTHER_UNUSED")), adjust: Options(enforced: false));
        var second = new CampaignState.BaseState(9, "BASE_B", 0, 0, [], [], [], [], 0, 0);
        second.Facilities.Add(new CampaignState.FacilityState(arena.Rules.Facilities.GetRequired("PRISON"), 5, 5, 0, 0, false, false, false));
        arena.Campaign.BaseStates.Add(second);
        arena.Alien.IsSurrendering = true;
        Assert.True(arena.Battle.CloseFirstTurn());
        var report = arena.Campaign.Execute(new FinishBattle()).Events.OfType<MissionDebriefed>().Single().Report;
        Assert.Equal(2, report.ContainmentStates[0]);
        var view = Assert.Single(Pending(arena.Campaign));
        Assert.Equal((0, 0, 1, true), (view.PrisonType, view.Available, view.Used, view.Overcrowded));
        // The alien can only go: the screen's hidden OK shows once the prison type holds what remains (nothing).
        var owner = arena.Campaign.BaseStates[0];
        Assert.Equal("containment.still-overcrowded", Refusal(arena.Campaign, Take(1, false)));
        var done = Assert.IsType<ContainmentManaged>(Assert.Single(arena.Campaign.Execute(Take(1, false, ("ALIEN", 1))).Events));
        Assert.True(done.Closed);
        Assert.Equal(0, Stored(owner, arena, "ALIEN"));
        Assert.Empty(Pending(arena.Campaign));
    }

    [Fact]
    public void WithTheLimitsOffAPrisonThatHoldsLessThanTheStoresRaisesNoDecision()
    {
        var (arena, owner) = Debriefed(enforced: false, alien: 5);
        Raise(arena.Campaign, owner, (0, 2));
        Assert.Empty(Pending(arena.Campaign));
    }

    // ---- the holds ----

    [Fact]
    public void TimeAndSavesAreRefusedWhileADecisionIsPendingAndTheExitWritesNoSave()
    {
        var (arena, owner) = Debriefed();
        var campaign = arena.Campaign;
        Assert.Null(campaign.QuerySaveRefusal());
        Raise(campaign, owner, (0, 2));
        AssertTimeBlocked(campaign, ContainmentReasons.Pending.Text);
        Assert.Equal(ContainmentReasons.Pending.Text, campaign.QuerySaveRefusal());
        Assert.Null(campaign.CaptureForSave(out var refusal));
        Assert.Equal(ContainmentReasons.Pending.Text, refusal);
        // The host's exit: its save is refused, so nothing is written and the line says why.
        var written = 0;
        var line = HostSaveGuard.Close(null, () =>
        {
            if (campaign.CaptureForSave(out var why) is null) throw new InvalidOperationException($"The campaign was not saved: {why}");
            written++;
        });
        Assert.Contains(ContainmentReasons.Pending.Text, line, StringComparison.Ordinal);
        Assert.Equal(0, written);
        var query = campaign.GetQuery<IContainmentQuery>()!;
        Assert.Equal((true, false), (query.IsPending(1), query.IsPending(2)));
        // Answered, time and saves are free again.
        Assert.IsType<ContainmentManaged>(Assert.Single(campaign.Execute(Take(1, false, ("ALIEN", 1))).Events));
        Assert.False(query.IsPending(1));
        Assert.Null(campaign.QuerySaveRefusal());
        Assert.NotNull(campaign.CaptureForSave(out _));
        Assert.Equal(1, Assert.IsType<CampaignTimeAdvanced>(campaign.Execute(new AdvanceCampaignTime(1)).Events[0]).Summary.TickCount);
    }

    [Fact]
    public void ASaveAfterTheDecisionClosesReloadsAndAdvancesLikeTheCampaignThatWasNeverSaved()
    {
        var (arena, owner) = Debriefed(alien: 4);
        Raise(arena.Campaign, owner, (0, 2));
        Assert.IsType<ContainmentManaged>(Assert.Single(arena.Campaign.Execute(Take(1, false, ("ALIEN", 2))).Events));
        var restored = CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), BattleStartTests.TerrainFiles(BattleSightTests.Terrain));
        Assert.Equivalent(arena.Campaign.Capture(), restored.Capture(), strict: true);
        Assert.Empty(Pending(restored));
        AssertContinuesLike(arena.Campaign, restored, 1);
    }

    // ---- ManageContainment ----

    [Fact]
    public void KillingTheSelectedAliensTakesThemFromTheStoresAddsTheirCorpsesAndClosesTheDecisionOnceThePrisonFits()
    {
        var (arena, owner) = Debriefed(alien: 4);
        Raise(arena.Campaign, owner, (0, 2));
        // One kill leaves three of the two places: the screen hides OK, so the command is refused with nothing changed.
        var before = arena.Campaign.Capture();
        Assert.Equal("containment.still-overcrowded", Refusal(arena.Campaign, Take(1, false, ("ALIEN", 1))));
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
        var done = Assert.IsType<ContainmentManaged>(Assert.Single(arena.Campaign.Execute(Take(1, false, ("ALIEN", 2))).Events));
        Assert.Equal((1, owner.Id, 0, false, 0L, true), (done.DecisionId, done.BaseId, done.PrisonType, done.Sold, done.Proceeds, done.Closed));
        Assert.Equal((2, 2), (Stored(owner, arena, "ALIEN"), Stored(owner, arena, "CORPSE")));
        Assert.Empty(Pending(arena.Campaign));
        Assert.Equal(before.Funds[^1], arena.Campaign.Capture().Funds[^1]);
    }

    [Fact]
    public void ACorpseIsAddedOnlyWhenItsItemIsRecoverableAndTheAlienItemNamesAUnit()
    {
        // The corpse item does not recover its corpse: killing leaves none.
        var (arena, owner) = Debriefed(alien: 3, items: Items.Replace("battleType: 11\n", "battleType: 11\n    recoverCorpse: false\n"));
        Raise(arena.Campaign, owner, (0, 2));
        Assert.IsType<ContainmentManaged>(Assert.Single(arena.Campaign.Execute(Take(1, false, ("ALIEN", 2))).Events));
        Assert.Equal((1, 0), (Stored(owner, arena, "ALIEN"), Stored(owner, arena, "CORPSE")));
        // An alien item with no unit of its name leaves none either.
        var named = Debriefed(alien: 0, other: 3);
        Raise(named.Arena.Campaign, named.Base, (1, 2));
        Assert.IsType<ContainmentManaged>(Assert.Single(named.Arena.Campaign.Execute(Take(1, false, ("OTHER", 2))).Events));
        Assert.Equal((1, 0), (Stored(named.Base, named.Arena, "OTHER"), Stored(named.Base, named.Arena, "CORPSE")));
    }

    [Fact]
    public void AnAlienWhoseSellPriceScriptIsUnavailableShowsNoPriceAndItsSaleIsRefusedWithNothingChanged()
    {
        // The step bound: the reference has no bound on a script, the port refuses the price (ADR 0045). A null armor's getArmor is no
        // refusal: getArmorValueScript answers 0 and the script runs (branch audit X-H1).
        var scripted = Items.Replace("    costSell: 1000\n", "    costSell: 1000\n    scripts:\n      sellCostItem: |\n        loop var i 2147483647; add cost_current 0; end; return cost_current;\n");
        var (arena, owner) = Debriefed(canSell: true, alien: 3, items: scripted);
        Raise(arena.Campaign, owner, (0, 2));
        Assert.Null(Assert.Single(Pending(arena.Campaign)).Aliens[0].SellPrice);
        var before = arena.Campaign.Capture();
        Assert.Equal("containment.price-unavailable", Refusal(arena.Campaign, Take(1, true, ("ALIEN", 2))));
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
        // The kill is refused when live aliens sell and no corpses are kept, so the decision stays until a transfer or a cleanup answers it, holding the saves meanwhile.
        Assert.Equal("containment.kill-unavailable", Refusal(arena.Campaign, Take(1, false, ("ALIEN", 2))));
        Assert.NotNull(arena.Campaign.QuerySaveRefusal());
        Assert.Single(Pending(arena.Campaign));
    }

    [Fact]
    public void ASaleThatWouldExceedTheFundsRangeIsRefusedWithNothingChanged()
    {
        var (arena, owner) = Debriefed(canSell: true, alien: 3, funds: long.MaxValue - 10);
        Raise(arena.Campaign, owner, (0, 2));
        var before = arena.Campaign.Capture();
        Assert.Equal("containment.funds-range", Refusal(arena.Campaign, Take(1, true, ("ALIEN", 2))));
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
        Assert.Equal(3, Stored(owner, arena, "ALIEN"));
    }

    [Fact]
    public void ASelectionBeyondTheStockOrNamingNoAlienOfTheTypeOrTheSameAlienTwiceOrZeroIsRefusedWithNothingChanged()
    {
        var (arena, owner) = Debriefed(alien: 3, other: 1);
        Raise(arena.Campaign, owner, (0, 2));
        var before = arena.Campaign.Capture();
        Assert.Equal("containment.beyond-stock", Refusal(arena.Campaign, Take(1, false, ("ALIEN", 4))));
        Assert.Equal("containment.selection-invalid", Refusal(arena.Campaign, Take(1, false, ("OTHER", 1))));
        Assert.Equal("containment.selection-invalid", Refusal(arena.Campaign, Take(1, false, ("CORPSE", 1))));
        Assert.Equal("containment.selection-invalid", Refusal(arena.Campaign, Take(1, false, ("ALIEN", 1), ("ALIEN", 1))));
        Assert.Equal("containment.selection-invalid", Refusal(arena.Campaign, Take(1, false, ("ALIEN", 0))));
        Assert.Equal("containment.selection-invalid", Refusal(arena.Campaign, Take(1, false, ("MISSING", 1))));
        Assert.Equal("containment.no-decision", Refusal(arena.Campaign, Take(7, false, ("ALIEN", 2))));
        Assert.Equal("containment.still-overcrowded", Refusal(arena.Campaign, Take(1, false)));
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
    }

    [Fact]
    public void TheOptionsDecideWhetherTheScreensOkKillsOrSellsAndWhetherTheSellButtonExists()
    {
        // Neither option: OK kills, no sale.
        var neither = Debriefed(alien: 3);
        Raise(neither.Arena.Campaign, neither.Base, (0, 2));
        Assert.Equal("containment.sell-unavailable", Refusal(neither.Arena.Campaign, Take(1, true, ("ALIEN", 2))));
        var view = Assert.Single(Pending(neither.Arena.Campaign));
        Assert.Equal((true, false, null), (view.KillAllowed, view.SellAllowed, view.Aliens[0].SellPrice));
        // canSellLiveAliens without retainCorpses: OK sells, there is no kill.
        var sells = Debriefed(canSell: true, alien: 3);
        Raise(sells.Arena.Campaign, sells.Base, (0, 2));
        Assert.Equal("containment.kill-unavailable", Refusal(sells.Arena.Campaign, Take(1, false, ("ALIEN", 2))));
        view = Assert.Single(Pending(sells.Arena.Campaign));
        Assert.Equal((false, true), (view.KillAllowed, view.SellAllowed));
        var price = view.Aliens[0].SellPrice ?? throw new Xunit.Sdk.XunitException("no price");
        Assert.True(price > 0);
        var funds = sells.Arena.Campaign.Capture().Funds[^1];
        var income = sells.Arena.Campaign.Capture().Incomes[^1];
        var sold = Assert.IsType<ContainmentManaged>(Assert.Single(sells.Arena.Campaign.Execute(Take(1, true, ("ALIEN", 2))).Events));
        Assert.Equal((true, price * 2, true), (sold.Sold, sold.Proceeds, sold.Closed));
        Assert.Equal(funds + price * 2, sells.Arena.Campaign.Capture().Funds[^1]);
        Assert.Equal(income + price * 2, sells.Arena.Campaign.Capture().Incomes[^1]);
        // A sale leaves no corpse.
        Assert.Equal((1, 0), (Stored(sells.Base, sells.Arena, "ALIEN"), Stored(sells.Base, sells.Arena, "CORPSE")));
        // Both options: both the kill and the Sell button.
        var both = Debriefed(canSell: true, retain: true, alien: 4);
        Raise(both.Arena.Campaign, both.Base, (0, 2));
        view = Assert.Single(Pending(both.Arena.Campaign));
        Assert.Equal((true, true), (view.KillAllowed, view.SellAllowed));
        Assert.IsType<ContainmentManaged>(Assert.Single(both.Arena.Campaign.Execute(Take(1, false, ("ALIEN", 2))).Events));
        Assert.Equal(2, Stored(both.Base, both.Arena, "CORPSE"));
    }

    // ---- CleanupPrisons ----

    [Fact]
    public void CleanupEndsTheInterrogationsAndDeliversTheIncomingPrisonersWhereTheScreenShowsTheButton()
    {
        // No prison any more (a lost defense): one in the stores, one being interrogated, one on its way.
        var (arena, owner) = Debriefed(alien: 1, prison: false);
        owner.Research.Add(new CampaignState.ResearchProjectState(arena.Rules.Research.GetRequired("ALIEN"), 3, 0, 10));
        owner.Transfers.Add(new TransferSnapshot(900, 12, CampaignTransferKind.Item, "ALIEN", 2));
        var scientists = owner.Scientists;
        Raise(arena.Campaign, owner, (0, 2));
        var view = Assert.Single(Pending(arena.Campaign));
        Assert.Equal((0, 4, true, true), (view.Available, view.Used, view.Overcrowded, view.CleanupShown));
        Assert.Equal(("ALIEN", 1, 1), (view.Aliens[0].Item, view.Aliens[0].Stored, view.Aliens[0].Interrogated));
        var cleaned = Assert.IsType<PrisonsCleaned>(Assert.Single(arena.Campaign.Execute(new CleanupPrisons(1)).Events));
        // Everything is in the stores now, and the prison type is still overcrowded: the decision stays.
        Assert.False(cleaned.Closed);
        Assert.Equal((4, scientists + 3, 0, 0), (Stored(owner, arena, "ALIEN"), owner.Scientists, owner.Research.Count, owner.Transfers.Count));
        view = Assert.Single(Pending(arena.Campaign));
        Assert.Equal((4, false), (view.Used, view.CleanupShown));
        Assert.Equal("containment.cleanup-unavailable", Refusal(arena.Campaign, new CleanupPrisons(1)));
        Assert.Equal("containment.no-decision", Refusal(arena.Campaign, new CleanupPrisons(5)));
        // They can now be killed, which closes it.
        var done = Assert.IsType<ContainmentManaged>(Assert.Single(arena.Campaign.Execute(Take(1, false, ("ALIEN", 4))).Events));
        Assert.True(done.Closed);
    }

    [Fact]
    public void ACleanupThatWouldFreeMoreScientistsThanTheStaffCountHoldsRefusesAndChangesNothing()
    {
        var (arena, owner) = Debriefed(alien: 1, prison: false);
        owner.Research.Add(new CampaignState.ResearchProjectState(arena.Rules.Research.GetRequired("ALIEN"), 3, 0, 10));
        owner.Scientists = int.MaxValue - 2;
        Raise(arena.Campaign, owner, (0, 2));
        var before = arena.Campaign.Capture();

        Assert.Equal("containment.staff-range", Refusal(arena.Campaign, new CleanupPrisons(1)));
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
        // The same cleanup is free to run when the staff count has room.
        owner.Scientists = int.MaxValue - 3;
        Assert.IsType<PrisonsCleaned>(Assert.Single(arena.Campaign.Execute(new CleanupPrisons(1)).Events));
        Assert.Equal(int.MaxValue, owner.Scientists);
    }

    [Fact]
    public void TheCleanupButtonIsHiddenWhenThePrisonersInTransferAndInterrogationFitTheSpaceOrThereAreNone()
    {
        var (arena, owner) = Debriefed(alien: 3);
        owner.Transfers.Add(new TransferSnapshot(900, 12, CampaignTransferKind.Item, "ALIEN", 1));
        Raise(arena.Campaign, owner, (0, 2));
        // Two places, one prisoner on its way: the stores are what overfill the prison.
        Assert.False(Assert.Single(Pending(arena.Campaign)).CleanupShown);
        var before = arena.Campaign.Capture();
        Assert.Equal("containment.cleanup-unavailable", Refusal(arena.Campaign, new CleanupPrisons(1)));
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
    }

    // ---- whatever makes it fit ----

    [Fact]
    public void AnyCommandThatMakesThePrisonTypeFitClosesTheDecision()
    {
        var (arena, owner) = Debriefed(alien: 3);
        Raise(arena.Campaign, owner, (0, 2));
        // The screen's Transfer button leaves through Phase 6's transfer commands; here the stores change as one would (a delivered prisoner is gone), and the next command sees it fit.
        owner.Items[arena.Rules.Items.GetRequired("ALIEN")] = 2;
        var events = arena.Campaign.Execute(new CleanupPrisons(9)).Events;
        Assert.Equal("containment.no-decision", Assert.IsType<CampaignActionBlocked>(events[0]).Code);
        // The command that saw it fit announces the closing.
        Assert.Equal(new ContainmentDecisionClosed(1, owner.Id, 0), events[1]);
        Assert.Empty(Pending(arena.Campaign));
        Assert.Null(arena.Campaign.QuerySaveRefusal());
    }

    [Fact]
    public void ATransferOfTheAliensToABaseWithRoomClosesTheDecision()
    {
        var (arena, owner) = Debriefed(alien: 3, prison: false);
        owner.Facilities.Add(new CampaignState.FacilityState(arena.Rules.Facilities.GetRequired("PRISON"), 5, 5, 0, 0, false, false, false));
        var second = new CampaignState.BaseState(9, "BASE_B", 0, 0, [], [], [], [], 0, 0);
        second.Facilities.Add(new CampaignState.FacilityState(arena.Rules.Facilities.GetRequired("PRISON"), 5, 5, 0, 0, false, false, false));
        arena.Campaign.BaseStates.Add(second);
        Raise(arena.Campaign, owner, (0, 2));
        var decision = Assert.Single(Pending(arena.Campaign));
        Assert.Equal((2, 3), (decision.Available, decision.Used));
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(arena.Campaign.Execute(new PrepareLogisticsQuote(owner.Id, LogisticsOperation.Transfer, second.Id)).Events)).Quote;
        var row = quote.Rows.Single(static candidate => candidate.RuleId == "ALIEN");
        Assert.IsType<LogisticsOrderCompleted>(arena.Campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new LogisticsSelection(row.Id, 1)])).Events[0]);
        Assert.Empty(Pending(arena.Campaign));
    }

    [Fact]
    public void ATransferThatMakesThePrisonTypeFitAnnouncesTheClosedDecisionAfterItsOwnEvent()
    {
        var (arena, owner) = Debriefed(alien: 3, prison: false);
        owner.Facilities.Add(new CampaignState.FacilityState(arena.Rules.Facilities.GetRequired("PRISON"), 5, 5, 0, 0, false, false, false));
        var second = new CampaignState.BaseState(9, "BASE_B", 0, 0, [], [], [], [], 0, 0);
        second.Facilities.Add(new CampaignState.FacilityState(arena.Rules.Facilities.GetRequired("PRISON"), 5, 5, 0, 0, false, false, false));
        arena.Campaign.BaseStates.Add(second);
        Raise(arena.Campaign, owner, (0, 2));
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(arena.Campaign.Execute(new PrepareLogisticsQuote(owner.Id, LogisticsOperation.Transfer, second.Id)).Events)).Quote;
        var row = quote.Rows.Single(static candidate => candidate.RuleId == "ALIEN");
        var events = arena.Campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new LogisticsSelection(row.Id, 1)])).Events;
        Assert.Equal(2, events.Count);
        Assert.IsType<LogisticsOrderCompleted>(events[0]);
        Assert.Equal(new ContainmentDecisionClosed(1, owner.Id, 0), events[1]);
    }

    // ---- the event window ----

    [Fact]
    public void TheContainmentCommandsAnswerWhileAnEventWindowIsOpenButOtherCommandsAreRefused()
    {
        // The limits are off and the base has no prison, so the type is overcrowded by having no room at all: once answered, nothing admits the logistics commands.
        var (arena, owner) = Debriefed(enforced: false, alien: 4, prison: false);
        Raise(arena.Campaign, owner, (0, 2));
        Assert.True(arena.Campaign.SpawnInstantEvent("E_OPEN", []));
        Assert.Single(arena.Campaign.GetQuery<ICampaignEventWindowQuery>()!.QueryEventWindows());
        // The reference opens the event window below the containment screens: the screens answer first.
        Assert.IsType<ContainmentManaged>(Assert.Single(arena.Campaign.Execute(Take(1, false, ("ALIEN", 4))).Events));
        Assert.Empty(Pending(arena.Campaign));
        Assert.Equal(CampaignState.EventWindowOpen, Assert.IsType<CampaignActionBlocked>(Assert.Single(arena.Campaign.Execute(new PrepareLogisticsQuote(owner.Id, LogisticsOperation.Sell)).Events)).Reason);
    }

    [Fact]
    public void CleanupAnswersWhileAnEventWindowIsOpen()
    {
        var (arena, owner) = Debriefed(alien: 1, prison: false);
        owner.Transfers.Add(new TransferSnapshot(900, 12, CampaignTransferKind.Item, "ALIEN", 2));
        Raise(arena.Campaign, owner, (0, 2));
        Assert.True(arena.Campaign.SpawnInstantEvent("E_OPEN", []));
        Assert.IsType<PrisonsCleaned>(Assert.Single(arena.Campaign.Execute(new CleanupPrisons(1)).Events));
    }
}
