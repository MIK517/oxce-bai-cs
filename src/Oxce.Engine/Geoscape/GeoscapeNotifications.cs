using System.Globalization;
using Oxce.Core.Text;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Engine.Geoscape;

/// <summary>
/// A button on a geoscape popup. <see cref="ResetSpeed"/> is GeoscapeState::timerReset;
/// <see cref="OkKey"/> and <see cref="CancelKey"/> bind Options::keyOk (Enter) and keyCancel (Esc)
/// as the reference state does.
/// </summary>
public sealed record GeoscapePopupAction(string Label, bool ResetSpeed = false, WorldPosition? Center = null,
    bool OkKey = false, bool CancelKey = false)
{
    /// <summary>The screen the button opens after the popup closes.</summary>
    public GeoscapeIntent? Intent { get; init; }
    /// <summary>The campaign command the button executes; a refusal is reported in a popup.</summary>
    public ICampaignCommand? Command { get; init; }
    /// <summary>The button is shown but refuses with this reason (a hidden reference button).</summary>
    public string? Disabled { get; init; }
    /// <summary>What the button becomes while Ctrl is held (ConfirmLandingState's No/Patrol toggle).</summary>
    public GeoscapePopupAction? ControlAlternative { get; init; }
    /// <summary>The window the button shows next, in place of this one (MonthlyReportState's failure screen).</summary>
    public GeoscapePopup? Next { get; init; }
}

/// <summary>A geoscape screen a popup button leads to.</summary>
public abstract record GeoscapeIntent;

/// <summary>InterceptState: the craft list, optionally aimed at a target.</summary>
public sealed record InterceptIntent(WorldTargetReference? Target = null, int? BaseId = null) : GeoscapeIntent;

/// <summary>GeoscapeCraftState for an airborne craft.</summary>
public sealed record CraftIntent(CraftKey Craft) : GeoscapeIntent;

/// <summary>SelectDestinationState for a wing whose first craft leads.</summary>
public sealed record SelectDestinationIntent(IReadOnlyList<CraftKey> Wing) : GeoscapeIntent;

/// <summary>BasescapeState (or ManufactureState) for one base.</summary>
public sealed record BaseIntent(int BaseId) : GeoscapeIntent;

/// <summary>TargetInfoState for a UFO, mission site or alien base.</summary>
public sealed record TargetInfoIntent(WorldTargetReference Target) : GeoscapeIntent;

/// <summary>A queued geoscape message window and its buttons.</summary>
public sealed record GeoscapePopup(string Title, IReadOnlyList<string> Lines, IReadOnlyList<GeoscapePopupAction> Actions)
{
    /// <summary>The reference resets the speed when it queues this popup (research completion).</summary>
    public bool ResetsSpeedWhenShown { get; init; }
    /// <summary>What the window plays when it is shown, empty for nothing of its own.</summary>
    public string Music { get; init; } = "";
    /// <summary><c>State::_customSound</c>: the sounds of <c>GEO.CAT</c> of which one is heard when the window is on top for the first time; none for a silent one.</summary>
    public IReadOnlyList<int> Sounds { get; init; } = [];
}

/// <summary>
/// Maps campaign notifications to the reference geoscape popups and their speed resets
/// (GeoscapeState::popup callers and each state's timerReset buttons). Notifications without a
/// reference popup, such as an auto-patrol relaunch, produce none.
/// </summary>
public static class GeoscapeNotifications
{
    /// <param name="rules">Labels the craft screen's weapon slots; the defaults are used without it.</param>
    public static GeoscapePopup? Describe(ICampaignEvent notification, CampaignWorldOverview world, Func<string, string> tr,
        RuntimeRuleCatalog? rules = null, int etaMode = 0, string currency = "$")
    {
        ArgumentNullException.ThrowIfNull(notification);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(tr);
        // Single-button states bind both keys to OK; two-button states bind Esc to OK and Enter to the
        // other button (LowFuelState, CraftErrorState, ItemsArrivingState, ...).
        GeoscapePopupAction Ok() => new(tr("STR_OK"), OkKey: true, CancelKey: true);
        GeoscapePopupAction OkCancelOnly() => new(tr("STR_OK"), CancelKey: true);
        GeoscapePopupAction OkFiveSeconds() => new(tr("STR_OK_5_SECONDS"), ResetSpeed: true, OkKey: true);
        GeoscapePopupAction Cancel() => new(tr("STR_CANCEL_UC"), CancelKey: true);
        // ItemsArrivingState and ProductionCompleteState: the base button resets the speed; only
        // ItemsArrivingState binds it to Enter.
        GeoscapePopupAction GoToBase(int baseId, string label = "STR_GO_TO_BASE", bool okKey = false) =>
            new(tr(label), ResetSpeed: true, OkKey: okKey) { Intent = new BaseIntent(baseId) };
        switch (notification)
        {
            case UfoContactDetected detected:
                {
                    // UfoDetectedState: Intercept and Centre reset the speed and centre on the UFO; Cancel does not.
                    var ufo = Ufo(detected.UniqueId);
                    if (ufo is not null) return GeoscapeScreens.Ufo(ufo, detected: true, detected.Hyperwave, tr) with { Sounds = [detected.Sound] };
                    var lines = new List<string> { tr("STR_DETECTED") };
                    if (detected.Hyperwave) lines.Add(tr("STR_HYPER_WAVE_TRANSMISSIONS_ARE_DECODED"));
                    return new(UfoName(ufo, detected.UniqueId), lines,
                    [
                        new(tr("STR_INTERCEPT"), true, Position(ufo)) { Intent = new InterceptIntent(ufo?.Reference) },
                        new(tr("STR_CENTER_ON_UFO_TIME_5_SECONDS"), true, Position(ufo)), Cancel(),
                    ])
                    { Sounds = [detected.Sound] };
                }
            case UfoContactLost lost:
                // UfoLostState names the UFO as it was when lost; it may already be off the radar.
                return new(Ufo(lost.UniqueId) is { } known ? GeoscapeScreens.TargetLabel(known, tr)
                    : lost.MarkerId > 0 ? Format(tr("STR_UFO_"), lost.MarkerId) : UfoName(null, lost.UniqueId),
                    [tr("STR_TRACKING_LOST")], [Ok()]);
            case MissionSiteLost site:
                return new(site.CustomName.Length != 0 ? site.CustomName : Format(tr(site.MarkerName), site.SiteId),
                    [tr("STR_TRACKING_LOST")], [Ok()]);
            case MissionSiteDetected site:
                {
                    var target = Find(WorldTargetKind.MissionSite, site.SiteId);
                    return new(target is null ? Format(tr(site.MarkerName), site.SiteId) : GeoscapeScreens.TargetLabel(target, tr), [],
                    [
                        new(tr("STR_INTERCEPT"), true, Position(target)) { Intent = new InterceptIntent(target?.Reference) },
                        new(tr("STR_CENTER_ON_SITE_TIME_5_SECONDS"), true, Position(target)), Cancel(),
                    ])
                    { Sounds = [site.Sound] };
                }
            case AlienBaseDiscovered alienBase:
                {
                    // AlienBaseState: OK centres on the base and resets the speed.
                    // AlienBaseState: "country, region", the region alone or unknown, in the deployment's message.
                    var target = Find(WorldTargetKind.AlienBase, alienBase.Id);
                    var location = target is { CountryId.Length: > 0 }
                        ? Format(tr("STR_COUNTRIES_COMMA"), tr(target.CountryId), target.RegionId.Length == 0 ? "" : tr(target.RegionId))
                        : target is { RegionId.Length: > 0 } ? tr(target.RegionId) : tr("STR_UNKNOWN");
                    var title = target is { DiscoveredMessage.Length: > 0 }
                        ? Format(tr(target.DiscoveredMessage), location, tr(target.Reference.TypeId))
                        : Format(tr("STR_XCOM_AGENTS_HAVE_LOCATED_AN_ALIEN_BASE_IN_REGION"), location);
                    return new(title, [],
                        [new(tr("STR_OK"), true, Position(target), OkKey: true, CancelKey: true)]);
                }
            case UfoLanded landed:
                return new(Format(tr("STR_UFO_HAS_LANDED"), UfoName(Ufo(landed.UfoUniqueId), landed.UfoUniqueId)), [],
                    [OkCancelOnly(), OkFiveSeconds()]);
            case UfoStartedHunting hunting:
                return new(Format(tr("STR_UFO_STARTED_HUNTING"), UfoName(Ufo(hunting.UniqueId), hunting.UniqueId),
                    CraftName(null, hunting.CraftTypeId, hunting.CraftId)), [], [OkCancelOnly(), OkFiveSeconds()]);
            case CraftLowFuel fuel:
                return new(CraftName(fuel.BaseId, fuel.CraftTypeId, fuel.CraftId),
                    [tr("STR_IS_LOW_ON_FUEL_RETURNING_TO_BASE")], [OkCancelOnly(), OkFiveSeconds()]);
            case CraftArrivalServiceMessage service:
                {
                    // GeoscapeState::time1Hour/time30Minutes: "craft is ready" names craft and base;
                    // the refuel and rearm warnings name the item first.
                    var craft = CraftName(service.BaseId, service.CraftType, service.CraftId);
                    var text = service.ItemId.Length == 0
                        ? Format(tr(service.Message), craft, BaseName(service.BaseId))
                        : Format(tr(service.Message), tr(service.ItemId), craft, BaseName(service.BaseId));
                    return new(text, [], [OkCancelOnly(), OkFiveSeconds()]);
                }
            case FacilityServiceMessage service:
                return new(Format(tr(service.Message), tr(service.ItemId), tr(service.FacilityRuleId),
                    BaseName(service.BaseId)), [], [OkCancelOnly(), OkFiveSeconds()]);
            case CraftArrivedAtWaypoint arrived:
                return new(Format(tr("STR_CRAFT_HAS_REACHED_DESTINATION"),
                    CraftName(arrived.BaseId, arrived.CraftTypeId, arrived.CraftId),
                    Format(tr(WorldTargetReference.WaypointType), arrived.WaypointId)), [tr("STR_NOW_PATROLLING")],
                    [
                        OkCancelOnly(),
                        // CraftPatrolState::btnRedirectClick opens GeoscapeCraftState without a timer reset.
                        new(tr("STR_REDIRECT_CRAFT"), OkKey: true)
                        {
                            Intent = new CraftIntent(new(arrived.BaseId, arrived.CraftTypeId, arrived.CraftId)),
                        },
                    ]);
            case CraftTargetLost { OffersLastPosition: true, Target.Kind: WorldTargetKind.Ufo } lostTarget
                when world.Crafts.FirstOrDefault(craft => craft.BaseId == lostTarget.BaseId &&
                    craft.TypeId == lostTarget.CraftTypeId && craft.Id == lostTarget.CraftId) is { } pursuer:
                // GeoscapeState::time5Seconds: a pursued UFO left radar; the craft screen offers its last position.
                return GeoscapeScreens.Craft(pursuer, world, rules, tr, etaMode,
                    new GeoscapeLostUfo(lostTarget.Target.Position, lostTarget.Target.Id));
            case CraftTargetLost:
                // A visible destroyed or ignored UFO, or a target that no longer exists: the craft just returns or patrols.
                return null;
            case SuppliesArrived supplies:
                return new(tr("STR_ITEMS_ARRIVING"), [BaseName(supplies.BaseId)], [OkCancelOnly(), GoToBase(supplies.BaseId, okKey: true)]);
            case CampaignConstructionCompleted construction:
                return new(Format(tr("STR_CONSTRUCTION_OF_FACILITY_AT_BASE_IS_COMPLETE"), tr(construction.RuleId),
                    BaseName(construction.BaseId)), [], [OkCancelOnly(), GoToBase(construction.BaseId)]);
            case CampaignProductionProgress { StopReason: { } reason } production:
                // GeoscapeState::time1Hour opens ProductionCompleteState only when a project ends.
                return new(Format(tr(ProductionMessage(reason)), tr(production.RuleId), BaseName(production.BaseId)), [],
                    [OkCancelOnly(), GoToBase(production.BaseId, "STR_ALLOCATE_MANUFACTURE")]);
            case CampaignResearchCompleted research:
                return new(tr("STR_RESEARCH_COMPLETED"), [tr(research.RuleId)], [OkCancelOnly()]) { ResetsSpeedWhenShown = true };
            case CampaignTrainingCompleted training:
                return new(tr(training.Psi ? "STR_PSI_TRAINING" : "STR_TRAINING"),
                    [BaseName(training.BaseId), "#" + training.SoldierId.ToString(CultureInfo.InvariantCulture)], [OkCancelOnly()]);
            case LandingConfirmationRequested landing:
                {
                    // ConfirmLandingState: Yes on Enter; No on Esc, which reads Patrol while Ctrl is held.
                    var target = Find(landing.Target.Kind, landing.Target.Id);
                    var name = target is null ? tr(landing.Target.TypeId) : GeoscapeScreens.TargetLabel(target, tr);
                    var no = new GeoscapePopupAction(tr("STR_NO"), CancelKey: true)
                    {
                        Command = new AnswerLanding(landing.Confirmation, LandingAnswer.No),
                        ControlAlternative = new(tr("STR_PATROL"), CancelKey: true)
                        {
                            Command = new AnswerLanding(landing.Confirmation, LandingAnswer.Patrol),
                        },
                    };
                    return new(Format(tr("STR_CRAFT_READY_TO_LAND_NEAR_DESTINATION"),
                            CraftName(landing.BaseId, landing.CraftTypeId, landing.CraftId), name),
                        [tr("STR_BEGIN_MISSION")],
                        [new(tr("STR_YES"), OkKey: true) { Command = new AnswerLanding(landing.Confirmation, LandingAnswer.Yes) }, no]);
                }
            case InterceptionWaiting waiting:
                // DogfightErrorState: the craft cannot engage yet; its window waits minimized.
                return new(tr(waiting.TextKey), [], [Ok()]);
            case LandingRefused refused:
                // CraftErrorState with the starting condition's message; the craft is already returning.
                return new(tr(refused.TextKey), [CraftName(refused.BaseId, refused.CraftTypeId, refused.CraftId)],
                    [OkCancelOnly(), OkFiveSeconds()]);
            case BaseDefenseStarted defense:
                {
                    // BaseDefenseState: the defenses fire round by round, or the player skips them.
                    var ufo = Ufo(defense.UfoUniqueId);
                    var lines = new List<string> { tr("STR_BASE_DEFENSES_INITIATED") };
                    if (ufo is not null) lines.Add(GeoscapeScreens.TargetLabel(ufo, tr));
                    return new(Format(tr("STR_BASE_UNDER_ATTACK"), BaseName(defense.BaseId)), lines,
                    [
                        new(tr("STR_START_FIRING")) { Command = new ResolveBaseDefense(defense.BaseId, Fire: true) },
                        new(tr("STR_SKIP_FIRING")) { Command = new ResolveBaseDefense(defense.BaseId, Fire: false) },
                    ]);
                }
            case BaseDefenseResolved { UfoDestroyed: true } resolved:
                return new(Format(tr("STR_BASE_UNDER_ATTACK"), BaseName(resolved.BaseId)), [tr("STR_UFO_DESTROYED")], [Ok()]);
            case BaseDefenseResolved:
                // The attack goes on: the battle request or the base's loss follows in its own window.
                return null;
            case BaseDestroyed destroyed:
                return new(Format(tr(destroyed.Missiles ? "STR_ALIEN_MISSILES_HAVE_DESTROYED_OUR_BASE"
                    : "STR_THE_ALIENS_HAVE_DESTROYED_THE_UNDEFENDED_BASE"), destroyed.Name), [], [Ok()])
                { Sounds = [destroyed.Sound] };
            case BaseDamagedByMissiles damaged:
                {
                    // BaseDestroyedState with partial destruction: the facilities lost, then the storage warning that
                    // opens the sell screen in the reference (here the base screens).
                    var lines = damaged.Destroyed.Select(item => tr(item.RuleId) + " " + item.Count.ToString(CultureInfo.InvariantCulture)).ToList();
                    if (damaged.StoresOverfull) lines.Add(Format(tr("STR_STORAGE_EXCEEDED"), damaged.Name));
                    return new(Format(tr("STR_ALIEN_MISSILES_HAVE_DAMAGED_OUR_BASE"), damaged.Name), lines,
                        damaged.StoresOverfull ? [GoToBase(damaged.BaseId, "STR_OK", okKey: true)] : [Ok()])
                    { Sounds = [damaged.Sound] };
                }
            case MonthlyReportReady ready:
                return MonthlyReport(ready.Report, tr, currency);
            case MonthlyReportAcknowledged { Cutscene: { } reportVideo }:
                return Cutscene(reportVideo, tr);
            case SoldiersCommended commended:
                // CommendationState: each soldier's new or raised commendations.
                return new(tr("STR_MEDALS"), [.. commended.Soldiers.SelectMany(soldier => soldier.Awards.Select(award =>
                    soldier.Name + " " + (award.Noun == CommendationAward.NoNoun ? tr(award.Commendation) : Format(tr(award.Commendation), tr(award.Noun))) + " " + tr(award.LevelName)))], [Ok()]);
            case PsiTrainingReminder psi:
                // PsiTrainingState: a button for each base with psi labs; the base screens assign the training.
                return new(tr("STR_PSIONIC_TRAINING"), [],
                    [.. psi.BaseIds.Select(id => new GeoscapePopupAction(BaseName(id)) { Intent = new BaseIntent(id) }), Ok()]);
            case CampaignEventOpened opened:
                return EventWindow(opened.Window, tr, rules);
            case CampaignEventAcknowledged acknowledged:
                return EventOk(acknowledged, world, tr) is { Count: > 0 } okPopups ? okPopups[0] : null;
            case CampaignCutscenePlayed played:
                return Cutscene(played.Cutscene, tr);
            case CampaignEnded ended:
                // The reference plays the defeat or victory cutscene; the port has none yet.
                return new(PortStrings.Get(tr, ended.Ending == 2 ? "PORT_CAMPAIGN_LOST" : "PORT_CAMPAIGN_WON"),
                    ended.Cutscene is { } endingVideo ? [PortStrings.Get(tr, "PORT_CUTSCENE", endingVideo)] : [], [Ok()]);
            case DeploymentRequested deployment:
                // The host starts the battle on the request (CampaignBattles' StartBattle); a refusal shows in its own window.
                return new(PortStrings.Get(tr, "PORT_START_BATTLE"), [tr(deployment.Request.MissionType)],
                    [new(tr("STR_OK"), OkKey: true) { Command = new Oxce.Gameplay.Contracts.StartBattle() }]);
            case CampaignActionBlocked blocked:
                return new(PortStrings.Get(tr, "PORT_TIME_CANNOT_ADVANCE"), [blocked.Reason], [Ok()]);
            default:
                return null;
        }

        CampaignWorldTarget? Ufo(int uniqueId) =>
            world.Targets.FirstOrDefault(target => target.Kind == WorldTargetKind.Ufo && target.Reference.UniqueId == uniqueId);

        CampaignWorldTarget? Find(WorldTargetKind kind, int id) =>
            world.Targets.FirstOrDefault(target => target.Kind == kind && target.Id == id);

        static WorldPosition? Position(CampaignWorldTarget? target) =>
            target is null ? null : new WorldPosition(target.Longitude, target.Latitude);

        string UfoName(CampaignWorldTarget? ufo, int uniqueId) =>
            ufo is null ? "UFO-" + uniqueId.ToString(CultureInfo.InvariantCulture) : GeoscapeScreens.TargetLabel(ufo, tr);

        string CraftName(int? baseId, string typeId, int craftId) =>
            world.Crafts.FirstOrDefault(craft => (baseId is null || craft.BaseId == baseId) && craft.TypeId == typeId &&
                craft.Id == craftId) is { Name.Length: > 0 } craft
                ? craft.Name
                : GeoscapeScreens.DefaultCraftName(typeId, craftId, tr);

        string BaseName(int baseId) =>
            world.Bases.FirstOrDefault(owner => owner.Id == baseId)?.Name ?? "#" + baseId.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>ProductionCompleteState's message for a project that ended.</summary>
    private static string ProductionMessage(string reason) => reason switch
    {
        "STR_PRODUCTION_COMPLETE" => "STR_PRODUCTION_OF_ITEM_AT_BASE_IS_COMPLETE",
        "STR_NOT_ENOUGH_MONEY" => "STR_NOT_ENOUGH_MONEY_TO_PRODUCE_ITEM_AT_BASE",
        "STR_NOT_ENOUGH_MATERIALS" => "STR_NOT_ENOUGH_SPECIAL_MATERIALS_TO_PRODUCE_ITEM_AT_BASE",
        "STR_NOT_ENOUGH_LIVING_SPACE" => "STR_NOT_ENOUGH_LIVING_SPACE_AT_BASE",
        _ => reason,
    };

    /// <summary>FundingState: each country's funding and change, then the total.</summary>
    public static GeoscapePopup Funding(IReadOnlyList<CampaignCountryFunding> countries, Func<string, string> tr, string currency = "$")
    {
        ArgumentNullException.ThrowIfNull(countries);
        ArgumentNullException.ThrowIfNull(tr);
        string Money(long value) => UnicodeText.FormatFunding(value, currency);
        string Change(long change) => (change > 0 ? "+" : "") + Money(change);
        List<string> lines = [tr("STR_COUNTRY") + " | " + tr("STR_FUNDING") + " | " + tr("STR_CHANGE")];
        lines.AddRange(countries.Select(country => tr(country.CountryId) + " | " + Money(country.Funding) + " | " + Change(country.Change)));
        lines.Add(tr("STR_TOTAL_UC") + " | " + Money(countries.Sum(static c => (long)c.Funding)));
        return new(tr("STR_INTERNATIONAL_RELATIONS"), lines, [new(tr("STR_OK"), OkKey: true, CancelKey: true)]);
    }

    private static readonly string[] Months =
        ["STR_JAN", "STR_FEB", "STR_MAR", "STR_APR", "STR_MAY", "STR_JUN", "STR_JUL", "STR_AUG", "STR_SEP", "STR_OCT", "STR_NOV", "STR_DEC"];

    /// <summary>
    /// MonthlyReportState: the month, rating, income with its change, maintenance, bonus, balance, the council's text
    /// with the debt warning and the country lists, or the failure screen; OK acknowledges the report.
    /// </summary>
    private static GeoscapePopup MonthlyReport(CampaignMonthlyReport report, Func<string, string> tr, string currency)
    {
        string Money(long value) => UnicodeText.FormatFunding(value, currency);
        var acknowledge = new GeoscapePopupAction(tr("STR_OK"), OkKey: true, CancelKey: true) { Command = new AcknowledgeMonthlyReport() };
        // A failed month: the first OK hides the report for the failure screen, whose OK plays the lose cutscene.
        var ok = report.GameOver == 0 ? acknowledge : new GeoscapePopupAction(tr("STR_OK"), OkKey: true, CancelKey: true)
        {
            Next = new(tr("STR_YOU_HAVE_FAILED"), [], [acknowledge]) { ResetsSpeedWhenShown = true, Music = "GMLOSE" },
        };
        var month = report.Month is >= 1 and <= 12 ? tr(Months[report.Month - 1]) : "";
        var change = (report.FundingChange > 0 ? "+" : "") + Money(report.FundingChange);
        List<string> lines =
        [
            Format(tr("STR_MONTH"), month, report.Year),
            Format(tr("STR_MONTHLY_RATING"), report.Rating, tr(report.RatingText)),
            tr("STR_INCOME") + "> " + Money(report.CountryFunding) + " (" + change + ")",
        ];
        // With a bonus, the bonus takes the maintenance line and maintenance and balance move down.
        if (report.PerformanceBonus > 0) lines.Add(tr("STR_PERFORMANCE_BONUS") + "> " + Money(report.PerformanceBonus));
        lines.Add(tr("STR_MAINTENANCE") + "> " + Money(report.Maintenance));
        lines.Add(tr("STR_BALANCE") + "> " + Money(report.Balance));
        lines.Add(tr(report.CouncilText));
        if (report.DebtWarning) lines.Add(tr("STR_COUNCIL_REDUCE_DEBTS"));
        AddCountries(report.HappyCountries, "STR_COUNTRY_IS_PARTICULARLY_PLEASED", "STR_COUNTRIES_ARE_PARTICULARLY_HAPPY");
        AddCountries(report.UnhappyCountries, "STR_COUNTRY_IS_UNHAPPY_WITH_YOUR_ABILITY", "STR_COUNTRIES_ARE_UNHAPPY_WITH_YOUR_ABILITY");
        AddCountries(report.SignedPacts, "STR_COUNTRY_HAS_SIGNED_A_SECRET_PACT", "STR_COUNTRIES_HAVE_SIGNED_A_SECRET_PACT");
        AddCountries(report.CancelledPacts, "STR_COUNTRY_HAS_CANCELLED_A_SECRET_PACT", "STR_COUNTRIES_HAVE_CANCELLED_A_SECRET_PACT");
        // GeoscapeState::time1Month resets the speed before the report pops up.
        return new(tr("STR_XCOM_PROJECT_MONTHLY_REPORT"), lines, [ok]) { ResetsSpeedWhenShown = true };

        // MonthlyReportState::countryList: "A", "A and B", "A, B and C".
        void AddCountries(IReadOnlyList<string> countries, string singular, string plural)
        {
            if (countries.Count == 0) return;
            if (countries.Count == 1)
            {
                lines.Add(Format(tr(singular), tr(countries[0])));
                return;
            }
            var list = tr(countries[0]);
            for (var index = 1; index < countries.Count - 1; index++) list = Format(tr("STR_COUNTRIES_COMMA"), list, tr(countries[index]));
            lines.Add(Format(tr(plural), Format(tr("STR_COUNTRIES_AND"), list, tr(countries[^1]))));
        }
    }

    /// <summary>
    /// GeoscapeEventState: the title and message name the place (the city of a city-specific event, otherwise the
    /// region), then the items given or taken; OK acknowledges the event.
    /// </summary>
    internal static GeoscapePopup EventWindow(CampaignEventWindow window, Func<string, string> tr, RuntimeRuleCatalog? rules)
    {
        var payload = rules is not null && rules.Events.TryGet(window.RuleId, out var handle) ? rules.Events[handle].Value.Payload : null;
        var place = payload is { CitySpecific: true } && window.City is { } city ? tr(city) : window.Region is { } region ? tr(region) : null;
        var description = payload is { Description.Length: > 0 } ? tr(payload.Description) : "";
        List<string> lines = [place is null ? description : Format(description, place)];
        if (window.Items.Count != 0)
        {
            lines.Add(tr(payload is { Invert: true } ? "STR_SUMMARY" : "STR_ITEMS_ARRIVING"));
            lines.AddRange(window.Items.Select(row => tr(row.ItemId) + " " + row.Quantity.ToString(CultureInfo.InvariantCulture)));
        }
        // GeoscapeState resets the speed before an event pops up.
        return new(place is null ? tr(window.RuleId) : Format(tr(window.RuleId), place), lines,
            [new(tr("STR_OK"), OkKey: true, CancelKey: true) { Command = new AcknowledgeCampaignEvent() }])
        { ResetsSpeedWhenShown = true, Music = payload?.Music ?? "" };
    }

    /// <summary>
    /// Every window a notification opens, in the order they show: an event's OK opens several (Describe gives the first).
    /// </summary>
    public static IReadOnlyList<GeoscapePopup> DescribeAll(ICampaignEvent notification, CampaignWorldOverview world,
        Func<string, string> tr, RuntimeRuleCatalog? rules = null, int etaMode = 0, string currency = "$") =>
        notification is CampaignEventAcknowledged acknowledged ? EventOk(acknowledged, world, tr)
            : Describe(notification, world, tr, rules, etaMode, currency) is { } popup ? [popup] : [];

    /// <summary>
    /// GeoscapeEventState::btnOkClick pushes the cutscene, then the sell screen with its storage warning, then the bonus
    /// and research articles; the last pushed shows first.
    /// </summary>
    private static List<GeoscapePopup> EventOk(CampaignEventAcknowledged acknowledged, CampaignWorldOverview world,
        Func<string, string> tr)
    {
        List<GeoscapePopup> popups = [];
        var ok = new GeoscapePopupAction(tr("STR_OK"), OkKey: true, CancelKey: true);
        // Ufopaedia::openArticle: the research article was pushed last.
        if (acknowledged.ResearchName.Length != 0) popups.Add(new(tr(acknowledged.ResearchName), [PortStrings.Get(tr, "PORT_UFOPAEDIA_ARTICLE")], [ok]));
        if (acknowledged.BonusResearchName.Length != 0) popups.Add(new(tr(acknowledged.BonusResearchName), [PortStrings.Get(tr, "PORT_UFOPAEDIA_ARTICLE")], [ok]));
        if (acknowledged.StorageExceeded && world.Bases.Count != 0)
            popups.Add(new(Format(tr("STR_STORAGE_EXCEEDED"), world.Bases[0].Name), [],
                [new(tr("STR_OK"), ResetSpeed: true, OkKey: true, CancelKey: true) { Intent = new BaseIntent(world.Bases[0].Id) }]));
        if (acknowledged.Cutscene is { } video) popups.Add(Cutscene(video, tr));
        return popups;
    }

    /// <summary>A port window for a video the port cannot play yet (CutsceneState, Phase 8).</summary>
    private static GeoscapePopup Cutscene(string cutscene, Func<string, string> tr) =>
        new(PortStrings.Get(tr, "PORT_CUTSCENE_UNAVAILABLE"), [PortStrings.Get(tr, "PORT_CUTSCENE_CANNOT_PLAY", cutscene)],
            [new(tr("STR_OK"), OkKey: true, CancelKey: true)]);

    /// <summary>LocalizedText::arg: replaces <c>{0}</c>, <c>{1}</c>, ... in order.</summary>
    public static string Format(string text, params object[] arguments) =>
        PortStrings.Format(text, arguments);
}
