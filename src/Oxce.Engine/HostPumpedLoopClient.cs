using Oxce.Engine.Input;
using Oxce.Gameplay.Sessions;
using Oxce.Rendering;

namespace Oxce.Engine;

/// <summary>
/// The host loop of a session (ADR 0037 rule 5): pumps the session's clock and dogfight timer once per frame, then ticks the client. The
/// session is read on every tick because a loaded campaign replaces it. Clients behind a pumped session never pump for themselves.
/// </summary>
public sealed class HostPumpedLoopClient(Func<CampaignSession> session, IIndexedLoopClient client) : IIndexedLoopClient
{
    public IndexedSurface Frame => client.Frame;

    public IndexedPalette Palette => client.Palette;

    public long PresentationRevision => client.PresentationRevision;

    public bool ExitRequested => client.ExitRequested;

    public void HandleInput(in GameInputEvent input) => client.HandleInput(input);

    public void Tick(TimeSpan fixedInterval)
    {
        var host = session();
        host.HostLoopRunning = true;
        host.Pump(fixedInterval);
        client.Tick(fixedInterval);
    }
}
