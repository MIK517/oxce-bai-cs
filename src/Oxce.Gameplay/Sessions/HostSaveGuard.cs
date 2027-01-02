using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Sessions;

/// <summary>
/// The host's save, load and exit around a session whose background command may be running (ADR 0043): a save or load while the session is busy is refused with
/// <c>session.command-running</c> before it reads the campaign (the geoscape shows the message as its status), and the exit waits for the run before its save and writes
/// none after an exception escaped the run. A null session (no campaign attached yet) is never busy. The refusal's text names the AI's turn because
/// both background commands (<see cref="IBackgroundCommand"/>) run the AI: <c>EndTurn</c>, and <c>PlayAutoCombat</c> for the player's own units. Another one needs its own wording.
/// </summary>
public static class HostSaveGuard
{
    /// <summary>Closes the inventories that players have open in the battle and runs <paramref name="save"/>, unless <paramref name="session"/> is busy, which throws <see cref="InvalidOperationException"/>.</summary>
    public static void Save(CampaignSession? session, Action save)
    {
        ArgumentNullException.ThrowIfNull(save);
        ThrowIfRunning(session, "save");
        // The reference has no way to save under its inventory: an open one settles before the battle is written (ADR 0056).
        session?.CloseInventories();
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
    /// the run. <paramref name="finishBattle"/> (none when null) then finishes a battle whose outcome is recorded, so that the save holds the campaign after its debriefing, or a won multi-stage battle's next stage in its briefing (the reference never saves
    /// a battle that is over): it returns the refusal's line, or null when there was nothing to finish or it ran, and a refusal writes no save and leaves the last one on disk. A debriefing that opens an event window or raises a containment decision writes no save either: the campaign refuses saves while either is open, so the save is refused and the line reports that. Returns the line to report, or null: the escaped exception (no save was written), or the message of a save refused with
    /// <see cref="InvalidOperationException"/>, of a file that could not be written or of a campaign too large to be read again (<see cref="FormatException"/>).
    /// </summary>
    public static string? Close(CampaignSession? session, Action? save, Func<string?>? finishBattle = null)
    {
        if (session?.WaitForRun() is { } escaped)
            return $"The running command failed and no save was written: {escaped.GetType().Name}: {escaped.Message}";
        if (save is null) return null;
        if (finishBattle?.Invoke() is { } refused) return $"The battle could not be finished and no save was written: {refused}";
        try
        {
            save();
            return null;
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or UnauthorizedAccessException or FormatException)
        {
            return error.Message;
        }
    }

    /// <summary>
    /// The exit's finish: sends <see cref="FinishBattle"/> only when a battle with a recorded outcome exists, so that an ended campaign, a pending request or window, or a campaign with no battle
    /// is saved as before. Returns the refusal's text, or null when there was nothing to finish or it ran.
    /// </summary>
    public static string? FinishPendingBattle(CampaignState campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        if (campaign.GetQuery<IBattleOutcomeQuery>() is not { } query || !query.OutcomePending()) return null;
        return campaign.Execute(new FinishBattle()).Events.OfType<CampaignActionBlocked>().FirstOrDefault()?.Reason;
    }

    private static void ThrowIfRunning(CampaignSession? session, string action)
    {
        if (session?.Busy == true) throw new InvalidOperationException($"{SessionReasons.CommandRunning}: the AI's turn is running; {action} when it ends.");
    }
}
