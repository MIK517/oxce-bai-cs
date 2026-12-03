using Oxce.Engine;
using Oxce.Engine.Input;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Rendering;
using Oxce.TestSupport;
using Oxce.UnitTests.Gameplay;
using Xunit;

namespace Oxce.UnitTests.Engine;

public sealed class HostPumpedLoopClientTests
{
    private sealed class Inner(Func<CampaignTime> time) : IIndexedLoopClient
    {
        public List<CampaignTime> TimeAtTick { get; } = [];

        public IndexedSurface Frame { get; } = new(4, 4);

        public IndexedPalette Palette { get; } = IndexedPalette.CreateGrayscale();

        public long PresentationRevision => 7;

        public bool ExitRequested => false;

        public void HandleInput(in GameInputEvent input)
        {
        }

        public void Tick(TimeSpan fixedInterval) => TimeAtTick.Add(time());
    }

    [Fact]
    public void TheHostLoopPumpsTheSessionBeforeEachClientTickAndTheClientNeverPumpsAgain()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "Pump");
        var start = campaign.QueryBaseSites(true).First(site => site.Longitude != 0 || site.Latitude != 0);
        Assert.IsType<StartingBasePlaced>(Assert.Single(campaign.Execute(new PlaceStartingBase(0, "Alpha", start.Longitude, start.Latitude)).Events));
        var host = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        host.UseQueries(campaign);
        using var local = host.Attach(PlayerId.Local);
        var inner = new Inner(() => campaign.QueryOverview().Time);
        var loop = new HostPumpedLoopClient(() => host, inner);
        var before = campaign.QueryOverview().Time;

        Assert.Equal(7, loop.PresentationRevision);
        Assert.False(host.HostLoopRunning);
        loop.Tick(SessionClock.GeoClock);
        Assert.True(host.HostLoopRunning);
        // The client ticked after the pump: it already saw the time the host advanced.
        var seen = Assert.Single(inner.TimeAtTick);
        Assert.NotEqual(before, seen);
        Assert.Equal(seen, campaign.QueryOverview().Time);
        Assert.Same(inner.Frame, loop.Frame);
        // A client behind a running host loop does not pump for itself.
        local.PumpWithoutHostLoop(SessionClock.GeoClock);
        Assert.True(local.HostLoopRunning);
        Assert.Equal(seen, campaign.QueryOverview().Time);
    }
}
