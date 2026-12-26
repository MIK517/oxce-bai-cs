using System.Collections.ObjectModel;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Scripting.Globals;

namespace Oxce.Gameplay.Campaigns;

public enum CampaignDifficulty
{
    Beginner,
    Experienced,
    Veteran,
    Genius,
    Superhuman,
}

public sealed record CampaignOptions(bool StorageLimitsEnforced = false, bool CanSellLiveAliens = false,
    bool AutoCombatDefaultSoldier = true, bool AnytimePsiTraining = false, bool AllowPsiStrengthImprovement = false,
    int MaximumBases = 8, bool AllowBuildingQueue = false, bool UfoLandingAlert = false,
    bool AggressiveRetaliation = true, bool CraftLaunchAlways = false, bool SuppressLandingWithoutEquipment = false,
    bool SuppressRedundantHunterAlert = true, bool RetainCorpses = false, bool DogfightAI = true,
    bool RememberDisabledCraftWeapons = false, bool GlobeSeasons = false, int WoundedDefendBaseIf = 100,
    bool PsiStrengthEval = false, bool GeoscapeEventsInstantDelivery = true, bool Autosave = true,
    bool DisableAutoEquip = false, bool AlternateCraftEquipmentManagement = false, int PreprimeGrenades = 1,
    bool IncludePrimeStateInSavedLayout = false, bool FieldPromotions = false, bool AutomaticPromotions = true,
    bool CanTransferCraftsWhileAirborne = false)
{
    /// <summary>Every option with its external key, in record order (the order saves write them).</summary>
    public static IReadOnlyList<CampaignOptionField> Fields { get; } =
    [
        CampaignOptionField.Flag("storageLimitsEnforced", o => o.StorageLimitsEnforced, (o, v) => o with { StorageLimitsEnforced = v }),
        CampaignOptionField.Flag("canSellLiveAliens", o => o.CanSellLiveAliens, (o, v) => o with { CanSellLiveAliens = v }),
        CampaignOptionField.Flag("autoCombatDefaultSoldier", o => o.AutoCombatDefaultSoldier, (o, v) => o with { AutoCombatDefaultSoldier = v }),
        CampaignOptionField.Flag("anytimePsiTraining", o => o.AnytimePsiTraining, (o, v) => o with { AnytimePsiTraining = v }),
        CampaignOptionField.Flag("allowPsiStrengthImprovement", o => o.AllowPsiStrengthImprovement, (o, v) => o with { AllowPsiStrengthImprovement = v }),
        // A port setting, not a reference user option: mods cannot fix it and reference saves do not record it.
        CampaignOptionField.Number("maximumBases", false, o => o.MaximumBases, (o, v) => o with { MaximumBases = v }),
        CampaignOptionField.Flag("allowBuildingQueue", o => o.AllowBuildingQueue, (o, v) => o with { AllowBuildingQueue = v }),
        CampaignOptionField.Flag("oxceUfoLandingAlert", o => o.UfoLandingAlert, (o, v) => o with { UfoLandingAlert = v }),
        CampaignOptionField.Flag("aggressiveRetaliation", o => o.AggressiveRetaliation, (o, v) => o with { AggressiveRetaliation = v }),
        CampaignOptionField.Flag("craftLaunchAlways", o => o.CraftLaunchAlways, (o, v) => o with { CraftLaunchAlways = v }),
        CampaignOptionField.Flag("oxceGeoSuppressLandingWithoutEquipment", o => o.SuppressLandingWithoutEquipment,
            (o, v) => o with { SuppressLandingWithoutEquipment = v }),
        CampaignOptionField.Flag("oxceGeoSuppressRedundantHKAlert", o => o.SuppressRedundantHunterAlert,
            (o, v) => o with { SuppressRedundantHunterAlert = v }),
        CampaignOptionField.Flag("retainCorpses", o => o.RetainCorpses, (o, v) => o with { RetainCorpses = v }),
        CampaignOptionField.Flag("dogfightAI", o => o.DogfightAI, (o, v) => o with { DogfightAI = v }),
        CampaignOptionField.Flag("oxceRememberDisabledCraftWeapons", o => o.RememberDisabledCraftWeapons,
            (o, v) => o with { RememberDisabledCraftWeapons = v }),
        CampaignOptionField.Flag("globeSeasons", o => o.GlobeSeasons, (o, v) => o with { GlobeSeasons = v }),
        CampaignOptionField.Number("oxceWoundedDefendBaseIf", true, o => o.WoundedDefendBaseIf, (o, v) => o with { WoundedDefendBaseIf = v }),
        CampaignOptionField.Flag("psiStrengthEval", o => o.PsiStrengthEval, (o, v) => o with { PsiStrengthEval = v }),
        CampaignOptionField.Flag("oxceGeoscapeEventsInstantDelivery", o => o.GeoscapeEventsInstantDelivery,
            (o, v) => o with { GeoscapeEventsInstantDelivery = v }),
        CampaignOptionField.Flag("autosave", o => o.Autosave, (o, v) => o with { Autosave = v }),
        // Battle equipment (BattlescapeGenerator::deployXCOM, autoEquip, placeItemByLayout).
        CampaignOptionField.Flag("disableAutoEquip", o => o.DisableAutoEquip, (o, v) => o with { DisableAutoEquip = v }),
        CampaignOptionField.Flag("oxceAlternateCraftEquipmentManagement", o => o.AlternateCraftEquipmentManagement,
            (o, v) => o with { AlternateCraftEquipmentManagement = v }),
        CampaignOptionField.Number("preprimeGrenades", true, o => o.PreprimeGrenades, (o, v) => o with { PreprimeGrenades = v }),
        CampaignOptionField.Flag("includePrimeStateInSavedLayout", o => o.IncludePrimeStateInSavedLayout,
            (o, v) => o with { IncludePrimeStateInSavedLayout = v }),
        // The debriefing's promotions (DebriefingState::init): only soldiers who gained experience count with fieldPromotions.
        CampaignOptionField.Flag("fieldPromotions", o => o.FieldPromotions, (o, v) => o with { FieldPromotions = v }),
        CampaignOptionField.Flag("oxceAutomaticPromotions", o => o.AutomaticPromotions, (o, v) => o with { AutomaticPromotions = v }),
        // Craft in the air may change base (TransferItemsState, ConfirmDestinationState): off by default, recommended by Final Mod Pack Extended.
        CampaignOptionField.Flag("canTransferCraftsWhileAirborne", o => o.CanTransferCraftsWhileAirborne,
            (o, v) => o with { CanTransferCraftsWhileAirborne = v }),
    ];

    /// <summary>
    /// The six keys <c>Mod::loadAll</c> erases from <c>fixedUserOptions</c> before it loads them (<c>Mod.cpp:2464-2469</c>), so a mod cannot fix them: the player's own settings
    /// (<c>oxceLinks</c>, <c>oxceUpdateCheck</c>, <c>maximizeInfoScreens</c>, <c>oxceModValidationLevel</c>, <c>oxceAutoNightVisionThreshold</c>) and the craft equipment management.
    /// </summary>
    public static IReadOnlySet<string> RemovedFixedUserOptions => Oxce.Core.Options.ModUserOptions.RemovedFixed;

    /// <summary>
    /// Mod::loadAll's fixedUserOptions pass: a loaded mod forces these user options for every
    /// campaign, except the keys the pass removes first (<see cref="RemovedFixedUserOptions"/>).
    /// OptionInfo::load uses std::boolalpha: skip leading classic-locale whitespace,
    /// read the case-sensitive true/false prefix, and leave any trailing text unread.
    /// </summary>
    public CampaignOptions WithFixedUserOptions(IReadOnlyDictionary<string, string> fixedOptions)
    {
        ArgumentNullException.ThrowIfNull(fixedOptions);
        if (fixedOptions.Count == 0) return this;
        var options = this;
        foreach (var field in Fields)
        {
            if (!field.IsUserOption || RemovedFixedUserOptions.Contains(field.Key) || !fixedOptions.TryGetValue(field.Key, out var value)) continue;
            options = field.With(options, field.IsInteger ? ReadFixedInteger(value) : ReadFixedBoolean(value) ? 1 : 0);
        }
        return options;
    }

    // OptionInfo::load's reads of a mod's text (ModUserOptions): a bool as boolalpha, an int through a decimal stream.
    internal static int ReadFixedInteger(string value) => Oxce.Core.Options.ModUserOptions.ReadInteger(value);

    internal static bool ReadFixedBoolean(string value) => Oxce.Core.Options.ModUserOptions.ReadBoolean(value);

    /// <summary>
    /// The options a new campaign starts with, read from the user's options (the user options hold the mods' fixed ones after <see cref="Oxce.Core.Options.ModUserOptions.Apply"/>):
    /// every field that is a reference user option takes the option's value, the port's own settings keep their defaults.
    /// </summary>
    public static CampaignOptions FromUserOptions(Oxce.Core.Options.UserOptions userOptions)
    {
        ArgumentNullException.ThrowIfNull(userOptions);
        return new CampaignOptions().WithUserOptions(userOptions);
    }

    /// <summary>
    /// The options with every field that is a reference user option read from the user's options again, as the reference's campaign reads the current <c>Options</c>
    /// (the host's set-options action, <see cref="CampaignState.SetOptions"/>); the port's own settings keep their values.
    /// </summary>
    public CampaignOptions WithUserOptions(Oxce.Core.Options.UserOptions userOptions)
    {
        ArgumentNullException.ThrowIfNull(userOptions);
        var options = this;
        foreach (var field in Fields)
        {
            if (!field.IsUserOption) continue;
            options = field.With(options, field.IsInteger ? userOptions.GetInt(field.Key) : userOptions.GetBool(field.Key) ? 1 : 0);
        }
        return options;
    }
}

/// <summary>
/// One <see cref="CampaignOptions"/> field: its external key, whether it is a number or a flag, and whether it is a
/// reference user option (fixed by mods' fixedUserOptions and recorded in a reference save's options snapshot).
/// </summary>
public sealed class CampaignOptionField
{
    private readonly Func<CampaignOptions, int> _get;
    private readonly Func<CampaignOptions, int, CampaignOptions> _with;

    private CampaignOptionField(string key, bool isInteger, bool isUserOption, Func<CampaignOptions, int> get,
        Func<CampaignOptions, int, CampaignOptions> with)
    {
        Key = key;
        IsInteger = isInteger;
        IsUserOption = isUserOption;
        _get = get;
        _with = with;
    }

    public string Key { get; }
    public bool IsInteger { get; }
    public bool IsUserOption { get; }

    /// <summary>The value; a flag reads as 1 or 0.</summary>
    public int Get(CampaignOptions options) => _get(options);

    /// <summary>The options with this field set; a flag is set by any non-zero value.</summary>
    public CampaignOptions With(CampaignOptions options, int value) => _with(options, value);

    internal static CampaignOptionField Flag(string key, Func<CampaignOptions, bool> get,
        Func<CampaignOptions, bool, CampaignOptions> with) =>
        new(key, false, true, options => get(options) ? 1 : 0, (options, value) => with(options, value != 0));

    internal static CampaignOptionField Number(string key, bool isUserOption, Func<CampaignOptions, int> get,
        Func<CampaignOptions, int, CampaignOptions> with) => new(key, true, isUserOption, get, with);
}

public readonly record struct CampaignId
{
    public CampaignId(Guid value)
    {
        if (value == Guid.Empty) throw new ArgumentException("Campaign ID cannot be empty.", nameof(value));
        Value = value;
    }

    public Guid Value { get; }

    public override string ToString() => Value.ToString("D");
}

public sealed record CampaignIdentity(
    CampaignId Id,
    string Name,
    string MasterId,
    IReadOnlyList<string> ActiveMods,
    DateTimeOffset CreatedAtUtc,
    bool Ironman);

public sealed record CountrySnapshot(
    string RuleId,
    IReadOnlyList<int> Funding,
    IReadOnlyList<int> ActivityXcom,
    IReadOnlyList<int> ActivityAlien,
    bool Pact,
    bool NewPact,
    bool CancelPact,
    IReadOnlyList<ScriptValueEntry> ScriptValues);

public sealed record RegionSnapshot(
    string RuleId,
    IReadOnlyList<int> ActivityXcom,
    IReadOnlyList<int> ActivityAlien);

public sealed record FacilitySnapshot(
    string RuleId,
    int X,
    int Y,
    int BuildTime,
    int Ammo,
    bool AmmoMissingReported,
    bool Disabled,
    bool HadPreviousFacility)
{
    public string PreservationKey { get; init; } = string.Empty;
}

public sealed record CraftSnapshot(string RuleId, int Id)
{
    public IReadOnlyList<ScriptValueEntry> ScriptValues { get; init; } = [];
    public string PreservationKey { get; init; } = string.Empty;
    public required CraftLogisticsState Logistics { get; init; }
}

public sealed record SoldierSnapshot(string RuleId, int Id)
{
    public string PreservationKey { get; init; } = string.Empty;
    public SoldierPersonalState? Personal { get; init; }
}

/// <summary>
/// A soldier in the memorial (SavedGame deadSoldiers): the soldier as it was at death and the death time.
/// <see cref="Cause"/> is <c>SoldierDeath::getCause</c>, the kill statistic of a death in battle (Phase 7 branch 5); a soldier who died on the
/// geoscape, or one loaded from a save, keeps what its save node holds.
/// </summary>
public sealed record DeadSoldierSnapshot(SoldierSnapshot Soldier, CampaignTime? DiedAt)
{
    public Battles.BattleUnitKillSnapshot? Cause { get; init; }
}

public enum CampaignTransferKind { Item, Scientist, Engineer, Soldier, Craft }

public sealed record TransferSnapshot(
    int Id, int Hours, CampaignTransferKind Kind, string RuleId, int Quantity,
    SoldierSnapshot? Soldier = null, CraftSnapshot? Craft = null, bool Delivered = false)
{
    public string PreservationKey { get; init; } = string.Empty;
}

public sealed record ResearchProjectSnapshot(string RuleId, int Assigned, int Spent, int Cost);

public sealed record ProductionSnapshot(
    string RuleId, int Assigned, int Spent, int Amount, bool Infinite, bool Sell, bool IsFallback,
    IReadOnlyDictionary<string, int> RandomProductionInfo);

public sealed record BaseSnapshot(
    int Id,
    string Name,
    double Longitude,
    double Latitude,
    IReadOnlyList<FacilitySnapshot> Facilities,
    IReadOnlyList<CraftSnapshot> Crafts,
    IReadOnlyList<SoldierSnapshot> Soldiers,
    IReadOnlyDictionary<string, int> Items,
    int Scientists,
    int Engineers)
{
    public bool FakeUnderwater { get; init; }
    public bool RetaliationTarget { get; init; }
    public int? RetaliationMissionId { get; init; }
    /// <summary>Base::_inBattlescape: the base is defended in the campaign's battle (BattlescapeGenerator::setBase).</summary>
    public bool InBattlescape { get; init; }
    public IReadOnlyList<TransferSnapshot> Transfers { get; init; } = [];
    public IReadOnlyList<ResearchProjectSnapshot> Research { get; init; } = [];
    public IReadOnlyList<ProductionSnapshot> Productions { get; init; } = [];
}

public sealed record CampaignSnapshot(
    CampaignIdentity Identity,
    CampaignDifficulty Difficulty,
    CampaignTime Time,
    int Ending,
    int MonthsPassed,
    int DaysPassed,
    ulong RandomState,
    IReadOnlyList<long> Funds,
    IReadOnlyList<long> Maintenance,
    IReadOnlyList<long> Incomes,
    IReadOnlyList<long> Expenditures,
    IReadOnlyList<int> ResearchScores,
    IReadOnlyDictionary<string, int> NextIds,
    IReadOnlyList<CountrySnapshot> Countries,
    IReadOnlyList<RegionSnapshot> Regions,
    IReadOnlyList<BaseSnapshot> Bases,
    IReadOnlyList<ScriptValueEntry> ScriptValues)
{
    /// <summary>The memorial, in death order.</summary>
    public IReadOnlyList<DeadSoldierSnapshot> DeadSoldiers { get; init; } = [];
    public IReadOnlyList<string> CompletedResearch { get; init; } = [];
    public IReadOnlyList<ResearchDiaryEntrySnapshot> ResearchDiary { get; init; } = [];
    public ulong ResearchDiarySequence { get; init; }
    public IReadOnlyDictionary<string, int> ResearchRuleStatus { get; init; } = new ReadOnlyDictionary<string, int>(new Dictionary<string, int>());
    public IReadOnlyDictionary<string, int> ManufactureRuleStatus { get; init; } = new ReadOnlyDictionary<string, int>(new Dictionary<string, int>());
    public IReadOnlyDictionary<string, int> MonthlyPurchaseLog { get; init; } = new ReadOnlyDictionary<string, int>(new Dictionary<string, int>());
    /// <summary>SavedGame::_customRuleCraftDeployments: craft type to its [x, y, z, dir] deployment points.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<int>>> CustomRuleCraftDeployments { get; init; } = EmptyCraftDeployments;
    /// <summary>The campaign's equipment layouts by their index, without the unused ones at the end.</summary>
    public IReadOnlyList<GlobalEquipmentLayout> GlobalEquipmentLayouts { get; init; } = [];
    public bool DebugMode { get; init; }
    /// <summary>SavedGame::_warned: the monthly report has warned about funds at or below defeatFunds.</summary>
    public bool Warned { get; init; }
    /// <summary>SavedGame::_togglePersonalLight (on): the personal light a battle keeps per campaign under <c>oxceTogglePersonalLightType</c> 2.</summary>
    public bool TogglePersonalLight { get; init; } = true;
    /// <summary>SavedGame::_toggleNightVision and _toggleBrightness (off), kept per campaign under <c>oxceToggleNightVisionType</c> and <c>oxceToggleBrightnessType</c> 2.</summary>
    public BattleMapVision MapVision { get; init; }
    /// <summary>SavedGame::_missionStatistics, in save order.</summary>
    public IReadOnlyList<MissionStatisticSnapshot> MissionStatistics { get; init; } = [];
    public CampaignOptions Options { get; init; } = new();
    public WorldSnapshot World { get; init; } = WorldSnapshot.Empty;
    /// <summary>SavedGame::_battleGame: the campaign's battle (<c>battleGame</c>), or null (Phase 7 branch 2 S5).</summary>
    public Battles.BattleSnapshot? Battle { get; init; }

    public static readonly IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<int>>> EmptyCraftDeployments =
        new ReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<int>>>(new Dictionary<string, IReadOnlyList<IReadOnlyList<int>>>());

    internal static IReadOnlyList<T> ReadOnly<T>(IEnumerable<T> values) => Array.AsReadOnly(values.ToArray());

    internal static IReadOnlyDictionary<string, int> ReadOnlyIds(IEnumerable<KeyValuePair<string, int>> values) =>
        new ReadOnlyDictionary<string, int>(values.ToDictionary(static pair => pair.Key, static pair => pair.Value,
            StringComparer.Ordinal));
}

public interface ICampaignClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemCampaignClock : ICampaignClock
{
    public static SystemCampaignClock Instance { get; } = new();

    private SystemCampaignClock()
    {
    }

    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
