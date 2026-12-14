using Oxce.Engine;
using Oxce.Gameplay.Sessions;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The tests' composition of a geoscape session (ADR 0053): the geoscape never builds a host of its own, so a session over a bare campaign gets a
/// single-player host here, as the app composes one: commands, queries, the clock and the notices go through the port.
/// </summary>
internal static class GeoscapeTestSessions
{
    public static CampaignUiSession Hosted(CampaignUiSession session, Func<TimeSpan>? stopwatch = null)
    {
        if (session.Port is not null) return session;
        var port = CampaignSession.HostLocal(session.Commands, session.Queries, stopwatch ?? Zero, session.Player);
        // Commands and queries go through the port, as the app's do; the bare session's globe view comes along.
        return CampaignUiSession.ForCampaign(port, port, port) with { GlobeView = session.GlobeView };
    }

    private static TimeSpan Zero() => TimeSpan.Zero;
}
