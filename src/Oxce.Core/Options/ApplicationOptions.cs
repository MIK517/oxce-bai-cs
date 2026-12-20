using System.Collections.Frozen;

namespace Oxce.Core.Options;

/// <summary>
/// The options of the options pages that no running campaign, battle or client of theirs reads: the application applies them, or nothing
/// does until a later branch. Only these can change while a campaign is open until the host has its set-options action (ADR 0054).
/// </summary>
public static class ApplicationOptions
{
    private static readonly FrozenSet<string> Ids = DisplayOptions.Ids.Concat(
    [
        // The window and the menus.
        "keepAspectRatio", "nonSquarePixelRatio", "captureMouse", "saveOrder",
        // The audio page.
        "soundVolume", "musicVolume", "uiVolume", "backgroundMute", "preferredVideo", "preferredMusic", "preferredSound",
        // The geoscape page, stored only.
        "geoDragScrollButton", "geoScrollSpeed", "dogfightSpeed", "geoClockSpeed", "globeDetail", "globeRadarLines", "globeFlightPaths",
        "showFundsOnGeoscape",
        // The battlescape page without battleNotifyDeath, which the battle's rules read; stored only.
        "battleEdgeScroll", "battleDragScrollButton", "battleScrollSpeed", "battleFireSpeed", "battleXcomSpeed", "battleAlienSpeed",
        "battleNewPreviewPath", "battleTooltips",
        // The advanced page: what the application reads itself.
        "playIntro", "FPS", "FPSInactive",
        // The advanced page, stored only: no code reads them, also where the game plays one value (customInitialBase, battleConfirmFireMode).
        // ADR 0054 names those left out though no code reads them either.
        "lazyLoadResources", "maximizeInfoScreens", "vSyncForOpenGL", "oxceUpdateCheck", "oxceLinks", "oxceHighlightNewTopics",
        "oxcePediaShowClipSize", "showCraftHangar",
        "geoDragScrollInvert", "customInitialBase", "oxceInterceptTableSize", "oxceEnableSlackingIndicator", "oxceInterceptGuiMaintenanceTime",
        "oxceShowBaseNameInPopups", "displayHiddenAlienActivity",
        "oxceBaseInfoScaleEnabled", "oxceResearchScrollSpeed", "oxceResearchScrollSpeedWithCtrl", "oxceManufactureFilterSuppliesOK",
        "oxceManufactureScrollSpeed", "oxceManufactureScrollSpeedWithCtrl", "oxcePersonalLayoutIncludingArmor", "oxceManualPromotions",
        "baseDefenseProbability", "baseDetectionProbability",
        "battleDragScrollInvert", "showMoreStatsInInventoryView", "battleHairBleach", "battleSmoothCamera", "battleConfirmFireMode",
        "oxcePlayBriefingMusicDuringEquipment", "oxceNightVisionColor", "oxceAutoNightVisionThreshold", "oxceShowAccuracyOnCrosshair",
        "oxceAutoSell", "oxceCrashedOrLanded", "battleRealisticDisplayRolls", "battleRealisticDisplayOthersRolls", "battleThrownSpeed",
        "oxceFOW", "oxceFOWColor",
    ]).ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Whether the option can change without the open campaign; an option that is not known to be so cannot.</summary>
    public static bool Contains(string id) => Ids.Contains(id);

    /// <summary>The options of a campaign that differ, in the catalog's order.</summary>
    public static IReadOnlyList<string> CampaignChanges(UserOptions before, UserOptions after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        return [.. UserOptionCatalog.All.Select(static info => info.Id).Where(id => !Contains(id) && before.Get(id) != after.Get(id))];
    }
}
