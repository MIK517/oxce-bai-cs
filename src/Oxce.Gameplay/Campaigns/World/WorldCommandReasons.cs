using System.Collections.Frozen;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>
/// Codes for the refusals of world craft commands and of the guarded target actions. Reasons the
/// reference shows to the player carry its language key; port guards keep their English text.
/// </summary>
public static class WorldCommandReasons
{
    internal const string Unresolved = "Craft dispatch requires resolved craft state.";
    internal const string BaseUnplaced = "A craft cannot depart from an unplaced base.";
    internal const string NotReady = "The craft is not ready to depart.";
    internal const string Returning = "The craft is returning to base.";
    internal const string SpeedRange = "Craft speed exceeds the supported range.";
    internal const string ArmorForbidden = "The craft carries armor forbidden by its rules.";
    internal const string TooManyItems = "The craft carries too many items.";
    internal const string NoPilots = "The craft does not have enough pilots.";
    internal const string NotAirborne = "The craft is not airborne.";
    internal const string AirborneTransferOff = "Airborne craft cannot be transferred.";
    internal const string FuelToBase = "Not enough fuel to reach the destination base.";
    internal const string FuelLimitUndefined = "Craft fuel limit is undefined without a positive maximum speed.";
    internal const string NoDestinationHangar = "No compatible destination hangar.";
    internal const string NoCrewQuarters = "No living space for the crew.";
    internal const string NoCraftStorage = "No storage space for craft cargo.";
    internal const string SameBase = "A transfer needs two different bases.";
    internal const string BaseUnplacedLogistics = "Place the starting base before using logistics.";
    internal const string WingSize = "A wing has one to four distinct craft.";
    internal const string WaypointIds = "Waypoint IDs are exhausted or collide with a saved waypoint.";
    internal const string TargetKind = "The destination kind is invalid.";
    internal const string UfoIdentity = "UFO dispatch requires its stable unique identity.";
    internal const string TargetGone = "The destination no longer exists or is not visible.";
    internal const string TargetSelf = "A craft cannot escort itself.";
    internal const string ForeignBase = "A craft can return only to its own base; use a transfer to change bases.";
    internal const string LandingTargetGone = "The landing target no longer offers a mission.";
    internal const string AlienBaseRaceUnknown =
        "The alien base's race does not exist, so it has no base custom deployment to land on (the reference crashes there).";
    internal const string NoInterception = "There is no such interception.";
    internal const string InterceptionsOpen = "Open interception windows stop the clock until they are minimized.";
    internal const string InterceptionMode = "The interception does not offer that mode.";
    internal const string LandingConfirmationsOpen = "Landing confirmations stop the clock until they are answered.";
    internal const string NoLandingConfirmation = "That landing confirmation is not the one shown.";
    internal const string DeploymentRequestPending = "A confirmed landing waits for its battle to start.";
    internal const string NoDeploymentRequest = "There is no deployment request to start a battle from.";
    internal const string FinalMissionUnavailable = "The craft cannot fly the final mission.";
    internal const string BaseDefenseOpen = "A base defense stops the clock until it is resolved.";
    internal const string NoBaseDefense = "That base is not under attack.";
    internal const string ContactGone = "The UFO contact no longer exists or is not visible.";
    internal const string ContactLimit = "Ignored UFO contacts exceed the supported limit.";

    private static readonly FrozenDictionary<string, CampaignReason> Known = new CampaignReason[]
    {
        new("craft.unresolved", Unresolved),
        new("craft.base-unplaced", BaseUnplaced),
        new("craft.not-ready", NotReady),
        new("craft.returning", Returning),
        new("craft.speed-range", SpeedRange),
        new("craft.armor-forbidden", ArmorForbidden) { TextKey = "STR_ARMOR_NOT_ALLOWED_ONBOARD" },
        new("craft.too-many-items", TooManyItems) { TextKey = "STR_TOO_MANY_ITEMS_ONBOARD" },
        new("craft.no-pilots", NoPilots) { TextKey = "STR_NOT_ENOUGH_PILOTS" },
        new("craft.not-airborne", NotAirborne),
        new("craft.transfer-off", AirborneTransferOff),
        new("craft.transfer-fuel", FuelToBase) { TextKey = "STR_NOT_ENOUGH_FUEL_TO_REACH_TARGET" },
        new("craft.transfer-fuel-limit", FuelLimitUndefined),
        new("craft.transfer-hangar", NoDestinationHangar) { TextKey = "STR_NO_FREE_HANGARS_FOR_TRANSFER" },
        new("craft.transfer-quarters", NoCrewQuarters) { TextKey = "STR_NO_FREE_ACCOMODATION_CREW" },
        new("craft.transfer-storage", NoCraftStorage) { TextKey = "STR_NOT_ENOUGH_STORE_SPACE_FOR_CRAFT" },
        new("craft.transfer-same-base", SameBase),
        new("craft.transfer-base-unplaced", BaseUnplacedLogistics),
        new("wing.size", WingSize),
        new("waypoint.ids", WaypointIds),
        new("target.kind", TargetKind),
        new("target.ufo-identity", UfoIdentity),
        new("target.gone", TargetGone),
        new("target.self", TargetSelf),
        new("target.foreign-base", ForeignBase),
        new("landing.no-mission", LandingTargetGone),
        new("landing.unknown-base-race", AlienBaseRaceUnknown),
        new("interception.none", NoInterception),
        new("interception.open", InterceptionsOpen),
        new("interception.mode", InterceptionMode),
        new("landing.open", LandingConfirmationsOpen),
        new("landing.none", NoLandingConfirmation),
        new("deployment.pending", DeploymentRequestPending),
        new("deployment.none", NoDeploymentRequest),
        new("final-mission.unavailable", FinalMissionUnavailable),
        new("base-defense.open", BaseDefenseOpen),
        new("base-defense.none", NoBaseDefense),
        new("contact.gone", ContactGone),
        new("contact.limit", ContactLimit),
    }.ToFrozenDictionary(static reason => reason.Text, StringComparer.Ordinal);

    /// <summary>The classified reason for a refusal text, or an unclassified one.</summary>
    public static CampaignReason For(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Known.TryGetValue(text, out var reason) ? reason : new CampaignReason(CampaignReason.Unclassified, text);
    }

    public static IReadOnlyCollection<CampaignReason> All => Known.Values;
}
