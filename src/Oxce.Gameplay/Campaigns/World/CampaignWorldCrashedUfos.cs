namespace Oxce.Gameplay.Campaigns.World;

/// <summary>GeoscapeState's crash expiry and Ufo::think's non-moving crashed branch.</summary>
internal static class WorldCrashedUfo
{
    internal static UfoSnapshot HalfHour(UfoSnapshot ufo) => ufo.Status != UfoStatus.Crashed ? ufo :
        ufo.SecondsRemaining >= 1800 ? ufo with { SecondsRemaining = ufo.SecondsRemaining - 1800 } :
        ufo with { Status = UfoStatus.Destroyed };

    internal static UfoSnapshot FiveSeconds(UfoSnapshot ufo) => ufo.Status != UfoStatus.Crashed ? ufo :
        ufo.SecondsRemaining == 0 ? ufo with { Status = UfoStatus.Destroyed, Detected = false } :
        ufo.Detected ? ufo : ufo with { Detected = true };

    /// <summary><c>AlienMission::ufoLifting</c> for a crashed UFO, whose mission site ends: it is gone.</summary>
    internal static UfoSnapshot Lifted(UfoSnapshot ufo) => ufo with { Status = UfoStatus.Destroyed, Detected = false };
}

internal sealed partial class CampaignWorld
{
    private void ExpireCrashedUfos(CampaignState.TimeEffects _)
    {
        for (var index = 0; index < _ufos.Count; index++) _ufos[index] = WorldCrashedUfo.HalfHour(_ufos[index]);
    }
}
