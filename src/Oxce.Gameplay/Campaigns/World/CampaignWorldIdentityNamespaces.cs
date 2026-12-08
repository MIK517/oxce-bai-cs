namespace Oxce.Gameplay.Campaigns.World;

/// <summary>
/// The identity counters a base or a site marker can share with the UFO identities and the mission ids, and the births that
/// follow a decrease of the counter in one tick (S16b). The forecast reserves a marker's identities apart from theirs, so a
/// tick that births such a target is marked and a shadow plays it; every allocation checks the identity it drew against the
/// targets of its own kind that already hold it (a UFO's landing or crash number and a site's marker identity never collide).
/// </summary>
internal sealed partial class CampaignWorld
{
    private const string MarkerIdentityRestriction = "mission marker identities";

    private const string SharedMarkerIdentityReason =
        "A base or site marker's identity can repeat one the forecast does not follow.";

    private void RegisterMarkerIdentities(CampaignCapabilityRegistry registry) =>
        registry.Restriction(CampaignPreflightOrder.WorldSimulation + 5, MarkerIdentityRestriction,
            (_, _, _) => _pass.SharedMarkerIdentity);

    /// <summary>A marker whose counter UFOs or missions draw from too: its births are marked for a shadow.</summary>
    private static bool SharesIdentityCounter(string marker) => marker == "ALIEN_MISSIONS" || IsUfoIdNamespace(marker);

    /// <summary>Marks the tick for a shadow run and returns null, so the caller goes on with the other checks.</summary>
    private string? MarkSharedMarkerIdentity()
    {
        _pass.SharedMarkerIdentity ??= SharedMarkerIdentityReason;
        return null;
    }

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
    /// among all crafts and takes the first match, a decided refusal of ADR 0045). The scan holds the sites and bases, the
    /// newborn included. It has no craft clause: production precedes every world birth in a tick (<c>CampaignTimeOrder</c>) and a
    /// craft born later cannot collide with an earlier birth, so every craft that can hold the drawn number exists when the
    /// forecast window runs on the shadow, and the window (<c>CraftIdCollision</c> over the counter's whole range) refuses first.
    /// A UFO's identity of the same name is another kind of target and does not collide. The marker <c>ALIEN_MISSIONS</c> draws
    /// from the missions' counter.
    /// </summary>
    private int AllocateMarkerId(string marker)
    {
        if (marker == "ALIEN_MISSIONS") return AllocateMissionId();
        var id = campaign.NextId(marker);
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

    private bool TargetIdentityHeld(string marker, int id)
    {
        foreach (var site in _sites)
            if (site.Id == id && MarkerName(site.DeploymentId) == marker) return true;
        foreach (var alienBase in _alienBases)
            if (alienBase.Id == id && MarkerName(alienBase.DeploymentId) == marker) return true;
        return false;
    }
}
