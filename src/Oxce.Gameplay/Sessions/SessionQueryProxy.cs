using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Oxce.Gameplay.Sessions;

/// <summary>
/// A typed campaign query as a session hands it to a client (audit UI7): every call is refused while the session runs a
/// background command (ADR 0043), whose worker holds the campaign's lock, instead of waiting for it on the frame thread.
/// </summary>
public class SessionQueryProxy<TQuery> : DispatchProxy where TQuery : class
{
    private CampaignSession _session = null!;
    private TQuery _target = null!;

    internal static TQuery Create(CampaignSession session, TQuery target)
    {
        var proxy = DispatchProxy.Create<TQuery, SessionQueryProxy<TQuery>>();
        var self = (SessionQueryProxy<TQuery>)(object)proxy;
        self._session = session;
        self._target = target;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        _session.ThrowIfBusyUnlocked();
        try
        {
            return targetMethod.Invoke(_target, args);
        }
        catch (TargetInvocationException error) when (error.InnerException is { } inner)
        {
            ExceptionDispatchInfo.Capture(inner).Throw();
            throw;
        }
    }
}
