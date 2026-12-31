namespace Oxce.Gameplay.Campaigns.World;

/// <summary>
/// The draws of an identity. A base's or a site's marker can share its counter with the UFOs and the missions, and a counter can
/// be decreased, so each draw checks its number against the targets of its own kind that already hold it (a UFO's landing or
/// crash number and a site's marker identity never collide).
/// </summary>
internal sealed partial class CampaignWorld
{
    /// <summary>
    /// <c>SavedGame::getId</c> for a UFO's own identities. Only a UFO that already holds the unique id or the marker id
    /// (<c>STR_UFO_UNIQUE</c>, <c>STR_UFO</c>) is a collision: the reference matches those by first match (the escort and site
    /// links by <c>uniqueId</c>, <c>Ufo.cpp:217-225</c>, <c>SavedGame.cpp:628-636</c>; a craft's destination by marker id,
    /// <c>Craft.cpp:208-251</c>) and the restore rejects them. A landing or crash identity is only a display number
    /// (<c>Ufo.cpp:365-371</c>), and a site or base of the same marker is another kind of target, so neither is checked.
    /// The forecasts of the callers prove this check (<c>CanAllocateUfoIds</c>, <c>CanAllocateUfoMarkerIds</c>), so it only
    /// throws where a promoted shadow plays an unproven tick.
    /// </summary>
    private int AllocateUfoId(string name)
    {
        var id = campaign.NextId(name);
        if (UfoIdentityHeld(name, id))
            throw new UnsupportedTickException($"A new {name} identity {id} is already held by another UFO.");
        return id;
    }

    /// <summary>
    /// <c>SavedGame::getId</c> for a site's or a base's marker: the identity must not repeat one a site, a base or a craft
    /// of that type name holds (<c>Craft::finishLoading</c>, <c>Craft.cpp:281-302</c>, resolves a destination by type name and id
    /// among all crafts and takes the first match, a decided refusal of ADR 0045), one on its way in a transfer included.
    /// A UFO's identity of the same name is another kind of target and does not collide. The marker <c>ALIEN_MISSIONS</c> draws
    /// from the missions' counter.
    /// </summary>
    private int AllocateMarkerId(string marker)
    {
        var id = marker == "ALIEN_MISSIONS" ? AllocateMissionId() : campaign.NextId(marker);
        if (TargetIdentityHeld(marker, id))
            throw new UnsupportedTickException($"A new {marker} identity {id} is already held by another target.");
        return id;
    }

    /// <summary>A mission id from the <c>ALIEN_MISSIONS</c> counter, which a site or base marker can share: it must not repeat a saved mission's.</summary>
    private int AllocateMissionId()
    {
        var id = campaign.NextId("ALIEN_MISSIONS");
        if (MissionIdHeld(id))
            throw new UnsupportedTickException($"A new alien mission id {id} is already held by another mission.");
        return id;
    }

    private bool MissionIdHeld(int id)
    {
        foreach (var mission in _missions)
            if (mission.Id == id) return true;
        return false;
    }

    private bool UfoIdentityHeld(string name, int id)
    {
        foreach (var ufo in _ufos)
            if (name == "STR_UFO_UNIQUE" ? ufo.UniqueId == id : name == "STR_UFO" && ufo.Id == id) return true;
        return false;
    }

    private bool TargetIdentityHeld(string marker, int id) => TargetIdentityHeld(marker, id, (long)id + 1);

    /// <summary>Whether a site, a base or a craft of the marker holds a number from <paramref name="first"/> to below <paramref name="end"/>.</summary>
    private bool TargetIdentityHeld(string marker, int first, long end)
    {
        foreach (var site in _sites)
            if (site.Id >= first && site.Id < end && MarkerName(site.DeploymentId) == marker) return true;
        foreach (var alienBase in _alienBases)
            if (alienBase.Id >= first && alienBase.Id < end && MarkerName(alienBase.DeploymentId) == marker) return true;
        var crafts = campaign.Content.RuntimeRules.Crafts;
        foreach (var owner in campaign.BaseStates)
        {
            foreach (var craft in owner.Crafts)
                if (craft.Id >= first && craft.Id < end && crafts.GetExternalId(craft.Rule) == marker) return true;
            foreach (var transfer in owner.Transfers)
                if (!transfer.Delivered && transfer.Craft is { } craft && craft.Id >= first && craft.Id < end && craft.RuleId == marker) return true;
        }
        return false;
    }
}
