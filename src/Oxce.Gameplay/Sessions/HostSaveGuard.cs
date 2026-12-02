using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Sessions;

/// <summary>
/// The host's save, load and exit around a session whose background command may be running (ADR 0043): a save or load while the session is busy is refused with
/// <c>session.command-running</c> before it reads the campaign (the geoscape shows the message as its status), and the exit waits for the run before its save and writes
/// none after an exception escaped the run. A null session (no campaign attached yet) is never busy. The refusal's text names the AI's turn because
/// <c>EndTurn</c> is the only <see cref="IBackgroundCommand"/>; a second background command needs its own wording.
/// </summary>
public static class HostSaveGuard
{
    /// <summary>Runs <paramref name="save"/> unless <paramref name="session"/> is busy, which throws <see cref="InvalidOperationException"/>.</summary>
    public static void Save(CampaignSession? session, Action save)
    {
        ArgumentNullException.ThrowIfNull(save);
        ThrowIfRunning(session, "save");
        save();
    }

    /// <summary>Runs <paramref name="load"/> unless <paramref name="session"/> is busy, which throws <see cref="InvalidOperationException"/>.</summary>
    public static T Load<T>(CampaignSession? session, Func<T> load)
    {
        ArgumentNullException.ThrowIfNull(load);
        ThrowIfRunning(session, "load");
        return load();
    }

    /// <summary>
    /// The exit after the frame loop ended: waits for the run in flight and completes it, then runs <paramref name="save"/> (none when null) unless an exception escaped
    /// the run. Returns the line to report, or null: the escaped exception (no save was written), or the message of a save refused with
    /// <see cref="InvalidOperationException"/>.
    /// </summary>
    public static string? Close(CampaignSession? session, Action? save)
    {
        if (session?.WaitForRun() is { } escaped)
            return $"The running command failed and no save was written: {escaped.GetType().Name}: {escaped.Message}";
        if (save is null) return null;
        try
        {
            save();
            return null;
        }
        catch (InvalidOperationException error)
        {
            return error.Message;
        }
    }

    private static void ThrowIfRunning(CampaignSession? session, string action)
    {
        if (session?.Busy == true) throw new InvalidOperationException($"{SessionReasons.CommandRunning}: the AI's turn is running; {action} when it ends.");
    }
}
