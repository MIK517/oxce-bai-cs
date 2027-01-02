using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Campaigns.World.Interception;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Whose pilots learn from a UFO that is shot down: those of the windows that are open at that moment
/// (<c>GeoscapeState::handleDogfightExperience</c>), however these opened, and of none that has ended.
/// </summary>
public sealed class StrategicInterceptionExperienceTests
{
    public enum Fate
    {
        Recalled,
        Sold,
        Lost,
    }

    private const string PilotRules = """

        soldiers:
          - type: RECRUIT
            dogfightExperience: {firing: 100, reactions: 100, bravery: 100}
            statCaps: {firing: 100, reactions: 100, bravery: 100}
        """;

    private static int ShotDown(CampaignState campaign, int soldier) =>
        campaign.BaseStates[0].Soldiers.Single(candidate => candidate.Id == soldier).Personal!.UfosShotDownTotal;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePilotsOfAWindowThatOpensByTheCraftsArrivalLearn(bool promoted)
    {
        var (_, campaign, world) = StrategicInterceptionTests.Create(ufoDamage: 24, shipRules: "    soldiers: 1\n    pilots: 1\n",
            extraRules: PilotRules, singlePilot: true);
        // On a shadow the window is copied to the campaign, whose own windows it then reads.
        var started = promoted ? PromotedFrom(CampaignTimeTrigger.FiveSeconds, () => AssertInterceptionStarts(campaign, ufoAttacking: false))
            : AssertInterceptionStarts(campaign, ufoAttacking: false);
        StrategicInterceptionTests.FightToTheEnd(campaign, world, started.Interception);
        var pilot = campaign.BaseStates[0].Soldiers[0].Personal!;
        Assert.Equal((1, new SoldierDogfightExperience(1, 1, 10)), (pilot.UfosShotDownTotal, pilot.DailyDogfightExperience));
    }

    /// <summary>Two crafts, each with one pilot, that reach one UFO beside their base in one tick, and their pilots.</summary>
    private static (CampaignState Campaign, CampaignWorld World, int[] Pilots) TwoCrafts(string pilotRules = PilotRules)
    {
        var (content, created, _) = StrategicInterceptionTests.Create(shipRules: "    soldiers: 1\n    pilots: 1\n", longitude: 0.2, latitude: 0.1,
            extraRules: pilotRules);
        var snapshot = created.Capture();
        var owner = snapshot.Bases[0];
        var ship = owner.Crafts.Single(static craft => craft.RuleId == "SHIP");
        var recruit = owner.Soldiers[0];
        SoldierSnapshot Pilot(int id, int craft) => recruit with { Id = id, Personal = recruit.Personal! with { CraftType = "SHIP", CraftId = craft } };
        int[] pilots = [recruit.Id, recruit.Id + 1000];
        var campaign = CampaignState.Restore(snapshot with
        {
            Bases = [owner with
            {
                Crafts = [ship, ship with { Id = 2 }], Soldiers = [Pilot(pilots[0], 1), Pilot(pilots[1], 2)], Transfers = [], Productions = [], Research = [],
            }],
        }, content, new SplitMix64RandomSource(7));
        AssertInterceptionStarts(campaign, ufoAttacking: false);
        var world = (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!;
        Assert.Equal(2, world.QueryInterceptions().Count);
        return (campaign, world, pilots);
    }

    private static int Window(CampaignWorld world, int craft) => world.QueryInterceptions().Single(window => window.CraftId == craft).Number;

    private static IReadOnlyList<ICampaignEvent> Run(CampaignState campaign, ICampaignCommand command)
    {
        var events = campaign.Execute(command).Events;
        Assert.Empty(events.OfType<CampaignActionBlocked>());
        return events;
    }

    /// <summary>The craft fires once and goes back to its standoff range; the UFO is then one hit from its end.</summary>
    private static void FireOnce(CampaignState campaign, CampaignWorld world, int craft)
    {
        var number = Window(world, craft);
        Run(campaign, new SetInterceptionMode(number, InterceptionMode.Aggressive));
        CampaignInterception Now() => world.QueryInterceptions().Single(window => window.Number == number);
        for (var step = 0; Now().Weapons[0].Ammo == 200; step++)
        {
            Assert.InRange(step, 0, 2000);
            Run(campaign, new AdvanceInterceptions());
        }
        Run(campaign, new SetInterceptionMode(number, InterceptionMode.Standoff));
        for (var step = 0; Now().Distance < Now().TargetDistance; step++)
        {
            Assert.InRange(step, 0, 2000);
            Run(campaign, new AdvanceInterceptions());
        }
        var ufos = Ufos(world);
        Assert.Equal(UfoStatus.Flying, ufos[0].Status);
        ufos[0] = ufos[0] with { Damage = 24 };
    }

    private static List<UfoSnapshot> Ufos(CampaignWorld world) => List<UfoSnapshot>(world, "_ufos");

    private static List<T> List<T>(CampaignWorld world, string field) => (List<T>)typeof(CampaignWorld)
        .GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(world)!;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheWindowsDrawForTheirPilotsInTheirOrderAndThoseThatWaitToOpenLast(bool waiting)
    {
        // GeoscapeState::handleDogfightExperience goes through _dogfights, then through _dogfightsToBeStarted.
        HashSet<bool> differs = [];
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var (campaign, world, pilots) = TwoCrafts(PilotRules.Replace("dogfightExperience: {firing: 100, reactions: 100, bravery: 100}",
                "dogfightExperience: {firing: 50, reactions: 50, bravery: 50}", StringComparison.Ordinal));
            FireOnce(campaign, world, 1);
            FireOnce(campaign, world, 2);
            var open = List<Dogfight>(world, "_interceptions");
            Assert.Equal([2, 1], world.QueryInterceptions().Select(static window => window.CraftId));
            foreach (var window in open) window.Ufo.Damage = window.Ufo.Stats.DamageMaximum;
            int[] order = [pilots[1], pilots[0]];
            if (waiting)
            {
                List<Dogfight>(world, "_pendingInterceptions").Add(open[0]);
                open.RemoveAt(0);
                order = pilots;
            }
            for (var skipped = 0UL; skipped < seed; skipped++) campaign.Random.NextInclusive(0, 99);
            var draws = new SplitMix64RandomSource(campaign.Capture().RandomState);
            var expected = order.ToDictionary(static pilot => pilot, _ => new SoldierDogfightExperience(Draw(1), Draw(1), Draw(10)));

            var type = typeof(CampaignWorld).GetNestedType("InterceptionWorld", System.Reflection.BindingFlags.NonPublic)!;
            ((IDogfightWorld)Activator.CreateInstance(type, world, false, null)!).DogfightExperience();

            foreach (var pilot in pilots)
                Assert.Equal(expected[pilot], campaign.BaseStates[0].Soldiers.Single(soldier => soldier.Id == pilot).Personal!.DailyDogfightExperience);
            Assert.Equal(draws.State, campaign.Capture().RandomState);
            differs.Add(expected[pilots[0]] != expected[pilots[1]]);

            int Draw(int amount) => RandomChance.Percent(draws, 50) ? amount : 0;
        }
        Assert.Contains(true, differs);
    }

    [Theory]
    [InlineData(Fate.Recalled)]
    [InlineData(Fate.Sold)]
    [InlineData(Fate.Lost)]
    public void ACraftWhoseWindowIsGoneDoesNotShareInTheUfoThatAnotherShootsDown(Fate fate)
    {
        var (campaign, world, pilots) = TwoCrafts();
        FireOnce(campaign, world, 1);
        var second = Window(world, 2);
        if (fate == Fate.Lost)
        {
            foreach (var number in world.QueryInterceptions().Select(static window => window.Number).ToArray()) Run(campaign, new MinimizeInterception(number));
            var crafts = campaign.BaseStates[0].Crafts;
            crafts[0] = crafts[0] with { Logistics = crafts[0].Logistics with { Damage = 100 } };
            AdvanceUnblocked(campaign, 1);
        }
        else
        {
            Run(campaign, new RecallCraft(0, "SHIP", 1));
            Assert.Single(Run(campaign, new AdvanceInterceptions()).OfType<InterceptionEnded>());
            Run(campaign, new MinimizeInterception(second));
            AdvanceUnblocked(campaign, 1);
            if (fate == Fate.Sold)
            {
                var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(Run(campaign, new PrepareLogisticsQuote(0, LogisticsOperation.Sell)))).Quote;
                var row = quote.Rows.Single(static row => row is { Kind: CampaignTransferKind.Craft, RuleId: "SHIP", EntityId: 1 });
                Assert.IsType<LogisticsOrderCompleted>(Assert.Single(Run(campaign, new SubmitLogisticsOrder(quote.Id, [new(row.Id, 1)]))));
            }
        }
        Assert.Equal(fate == Fate.Recalled, campaign.BaseStates[0].Crafts.Any(static craft => craft.Id == 1));
        Assert.Equal(second, Assert.Single(world.QueryInterceptions()).Number);
        Run(campaign, new RestoreInterception(second));
        StrategicInterceptionTests.FightToTheEnd(campaign, world, second);
        Assert.Equal(1, ShotDown(campaign, pilots[1]));
        // The crew of the lost craft is on its way home.
        if (fate != Fate.Lost) Assert.Equal(0, ShotDown(campaign, pilots[0]));
        Assert.Null(campaign.QueryFault());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWindowThatEndsInTheStepInWhichALaterOneShootsTheUfoDownDoesNotShareInIt(bool recalled)
    {
        // The last window that waited opens first, so the second craft's is stepped before the first one's, and is deleted there.
        int Play(int? recallBefore, out CampaignState campaign, out int[] pilots)
        {
            (campaign, var world, pilots) = TwoCrafts();
            Assert.Equal([2, 1], world.QueryInterceptions().Select(static window => window.CraftId));
            FireOnce(campaign, world, 2);
            Run(campaign, new SetInterceptionMode(Window(world, 1), InterceptionMode.Aggressive));
            for (var step = 1; ; step++)
            {
                Assert.InRange(step, 1, 5000);
                if (step == recallBefore) Run(campaign, new RecallCraft(0, "SHIP", 2));
                Run(campaign, new AdvanceInterceptions());
                if (Ufos(world)[0].Status != UfoStatus.Flying) return step;
            }
        }

        var last = Play(null, out var campaign, out var pilots);
        if (recalled) Assert.Equal(last, Play(last, out campaign, out pilots));
        Assert.Equal((1, recalled ? 0 : 1), (ShotDown(campaign, pilots[0]), ShotDown(campaign, pilots[1])));
    }
}
