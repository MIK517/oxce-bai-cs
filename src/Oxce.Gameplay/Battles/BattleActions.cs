using System.Collections.ObjectModel;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>BattleActionType, with the reference's values (the saved <c>tuReserved</c> is one).</summary>
internal enum BattleActionType
{
    None = 0,
    Turn = 1,
    Walk = 2,
    Kneel = 3,
    Prime = 4,
    Unprime = 5,
    Throw = 6,
    AutoShot = 7,
    SnapShot = 8,
    AimedShot = 9,
    Hit = 10,
    Use = 11,
    Launch = 12,
    MindControl = 13,
    Panic = 14,
    Rethink = 15,
    CloseQuarters = 16,
    TriggerTimedGrenade = 17,
    TriggerProximityGrenade = 18,
    SelfDestruct = 19,
    Wait = 20,
}

/// <summary>
/// The user options the battle rules read: their defaults (Phase 7 plan, "User options at their defaults") with the ones a mod fixes laid over them
/// (<see cref="WithFixedUserOptions"/>); the player's own choice becomes a setting with Phase 8's options screen. The battle runtime holds the set and gives it to the state, so a rule reads
/// <see cref="BattleState.Options"/> and a test chooses another set without a process-wide switch.
/// </summary>
internal sealed partial record BattleOptions
{
    /// <summary>The options at their defaults.</summary>
    public static BattleOptions Default { get; } = new();

    /// <summary><c>Options::forcedAbsoluteCosts</c>: converts every percentage action cost to its flat value (off).</summary>
    public bool ForcedAbsoluteCosts { get; init; }

    /// <summary><c>Options::oxceReactionFireThreshold</c>: the hit chance X-COM's reactors must reach to react (0, off).</summary>
    public int ReactionFireThreshold { get; init; }

    /// <summary><c>Options::allowPsionicCapture</c>: a hostile unit that X-COM mind controls is not counted among the live aliens (off).</summary>
    public bool AllowPsionicCapture { get; init; }

    /// <summary>
    /// <c>Options::battleAutoEnd</c> (off): when the last live alien or the last live soldier is out (a unit's fall on X-COM's turn, a mind control under <see cref="AllowPsionicCapture"/>,
    /// the last objective destroyed), the battle ends its turn at once (<c>BattlescapeGame::autoEndBattle</c>, <see cref="BattleState.AutoEndBattle"/>).
    /// </summary>
    public bool AutoEnd { get; init; }

    /// <summary><c>Options::battleNotifyDeath</c> (off): a killed soldier's death shows "STR_HAS_BEEN_KILLED" (<see cref="UnitCasualtyNoticed"/>). The player's own choice comes with the battle's set-options command (Phase 8 branch 2, BA4), as every battle option's does.</summary>
    public bool NotifyDeath { get; init; }

    /// <summary><c>Options::allowPsiStrengthImprovement</c>: a psi attack trains its victim's psi strength (off).</summary>
    public bool AllowPsiStrengthImprovement { get; init; }

    /// <summary><c>Options::aiCheatMode</c> (0): above 0 the hostile side's units know where their enemies are (<c>BattleUnit::isCheatOnMovement</c>).</summary>
    public int AiCheatMode { get; init; }

    /// <summary><c>Options::avoidMines</c> (on): a brutal unit that has not changed sides keeps off the dangerous tiles (X-COM's own units always do).</summary>
    public bool AvoidMines { get; init; } = true;

    /// <summary><c>Options::ignoreDelay</c> (on): the brutal blaster launches at a target on a start point too (off, it keeps its missiles from the craft's landing tiles).</summary>
    public bool IgnoreDelay { get; init; } = true;

    /// <summary><c>Options::allowPreprime</c> (on): the brutal AI primes a grenade it holds when its time units allow, before it acts.</summary>
    public bool AllowPreprime { get; init; } = true;

    /// <summary><c>Options::strafe</c> (off): a brutal unit that has the energy for it runs (<c>AIModule::wantToRun</c>).</summary>
    public bool Strafe { get; init; }

    /// <summary><c>Options::battleRealisticAccuracy</c> (off): read by <c>TileEngine::visible</c>, <c>getSightOriginVoxel</c> (S19a2), <c>getOriginVoxel</c> and the cursor (S19b3), the shot (S19b4) and the AI's scores, think and spotting units (S19b5); every reader is ported.</summary>
    public bool RealisticAccuracy { get; init; }

    /// <summary><c>Options::oxceEnableOffCentreShooting</c> (off): with the realistic accuracy, a unit that does not see a target from its eye looks from its left and right (<c>TileEngine::visible</c>), and the cursor takes the origin of the three that exposes most voxels of a target unit (<c>Map::drawTerrain</c>, S19b3), the shot (S19b4) and the spotting units (S19b5); the origin's left and right shifts are the realistic ones.</summary>
    public bool OffCentreShooting { get; init; }

    /// <summary><c>Options::battleRealisticImprovedAimed</c> (on): with the realistic accuracy, a shot of more than 100 accuracy (not a shotgun's or an arcing one) adds half of the excess to its chance to hit (<c>Map::drawTerrain</c>'s cursor).</summary>
    public bool RealisticImprovedAimed { get; init; } = true;

    /// <summary><c>Options::battleRealisticImprovedLof</c> (off): with the realistic accuracy, a small unit shoots from its eyes level whatever its action (<c>TileEngine::getOriginVoxel</c>).</summary>
    public bool RealisticImprovedLof { get; init; }

    /// <summary><c>Options::battleRealisticCoverEfficiency</c> (3, an index 0 to 4 into <see cref="Oxce.Gameplay.Battles.BattleSight.CoverEfficiency"/>): how much a target's cover lowers the realistic accuracy.</summary>
    public int RealisticCoverEfficiency { get; init; } = 3;

    /// <summary><c>Options::battleRealisticShotDispersion</c> (1, the slot of the mod's deviations: 0 realistic, 1 normal; read by the realistic accuracy's miss).</summary>
    public int RealisticShotDispersion { get; init; } = 1;

    /// <summary>
    /// <c>Options::battleRealisticDisplayRolls</c> and <c>battleRealisticDisplayOthersRolls</c> (off): the rolls of the realistic accuracy are shown, for X-COM's units and for the others
    /// (<see cref="UnitFired.Roll"/>). They change no rule.
    /// </summary>
    public bool RealisticDisplayRolls { get; init; }
    public bool RealisticDisplayOthersRolls { get; init; }

    /// <summary>The options pathfinding reads, at their defaults.</summary>
    public BattlePathingOptions Pathing { get; init; } = new();

    /// <summary><c>Options::battleUFOExtenderAccuracy</c> (off): the accuracy of a shot holds up to the range of its own firing mode (<c>RuleItem::calculateLimits</c>) and the AI scores, ranges and limits by it.</summary>
    public bool ExtenderAccuracy { get; init; }

    /// <summary><c>Options::battleExplosionHeight</c> (0, a flat explosion; 1 to 3 let it reach levels above and below: <c>TileEngine::explode</c> clamps it to 3 and the AI's estimate reads it as it is).</summary>
    public int ExplosionHeight { get; init; }

    /// <summary><c>Options::alienBleeding</c> (off): an alien that was not X-COM's bleeds from fatal wounds where its armor does not say (<c>BattleUnit::isWoundable</c>).</summary>
    public bool AlienBleeding { get; init; }

    /// <summary><c>Options::diagTerrainMelee</c> (off): terrain melee faces a diagonal too, and Alt lifts the big wall check on the unit's own tile (<c>TileEngine::validTerrainMeleeRange</c>).</summary>
    public bool DiagTerrainMelee { get; init; }

    /// <summary><c>Options::shootingSpreadMode</c> (1, the uniform spread; 2 the tightened uniform one; any other value the vanilla one, square for 0; <c>Projectile::applyAccuracy</c>).</summary>
    public int ShootingSpreadMode { get; init; } = 1;

    /// <summary><c>Options::useChanceToHit</c> (on): a reactor's accuracy goes through the hit chance table before the reaction fire threshold (<c>TileEngine::getSpottingUnits</c>).</summary>
    public bool UseChanceToHit { get; init; } = true;

    /// <summary><c>Options::battleAltGrenades</c> (off): a throw's deviation grows past a distance the accuracy allows and spreads by tiles (<c>Projectile::applyAccuracy</c>).</summary>
    public bool AltGrenades { get; init; }

    /// <summary><c>Options::battleTerrainSquishyness</c> (1): the map data's armor and high explosive block as they are; 0 makes them 255, 2 to 5 cap them (<c>MapData::getArmor</c>, <c>getBlock</c>).</summary>
    public int TerrainSquishyness { get; init; } = 1;

    /// <summary><c>Options::updateTurnsSinceSeenByClue</c> (on): a clue to a unit's place (a shot, a hit, a dropped item, a door) restarts the factions' turns since seen it (<c>BattleUnit::updateEnemyKnowledge</c>).</summary>
    public bool UpdateTurnsSinceSeenByClue { get; init; } = true;

    /// <summary><c>Options::autosaveFrequency</c> (5): a new X-COM turn that is a multiple of it asks the host to save (<c>NextTurnState::close</c>; 0 asks never, ADR 0042).</summary>
    public int AutosaveFrequency { get; init; } = 5;

    /// <summary><c>Options::forceFire</c> (on): Ctrl force-fires (the shot aims at the tile and skips the line of fire check); off, the command's flag is ignored.</summary>
    public bool ForceFire { get; init; } = true;

    /// <summary>
    /// <c>Options::oxceTogglePersonalLightType</c> (1, a HIDDEN option a mod can still fix): where the personal light toggle is kept, 1 with the battle, 2 with the campaign
    /// (<c>SavedGame::getTogglePersonalLight</c>), any other value nowhere, so every battle and every load starts with the light on (<c>TileEngine::TileEngine</c>,
    /// <c>togglePersonalLighting</c>).
    /// </summary>
    public int TogglePersonalLightType { get; init; } = 1;

    /// <summary><c>Options::oxceToggleNightVisionType</c> (1) and <c>oxceToggleBrightnessType</c> (0), HIDDEN too: where a player's night vision and brightness are kept, as <see cref="TogglePersonalLightType"/> has it (<c>Map::persistToggles</c>).</summary>
    public int ToggleNightVisionType { get; init; } = 1;
    public int ToggleBrightnessType { get; init; }

    /// <summary><c>Options::battleInstantGrenade</c> (off): any grenade whose fuse stands at 0 when it is thrown explodes where it lands (<c>BattleItem::fuseThrowEvent</c>).</summary>
    public bool InstantGrenade { get; init; }

    /// <summary><c>Options::weaponSelfDestruction</c> (off): a dead unit that was an alien from the start drops nothing (<c>UnitDieBState::convertUnitToCorpse</c>).</summary>
    public bool WeaponSelfDestruction { get; init; }

    /// <summary><c>Options::instantPrime</c> (off): a fuse that the player would set is primed for this turn at once (<see cref="FuseTypeOf"/>).</summary>
    public bool InstantPrime { get; init; }

    /// <summary>BattleFuseType BFT_FIX_MIN: a fixed fuse of 0 turns.</summary>
    private const int FirstFixedFuseType = 0;

    /// <summary><c>RuleItem::getFuseTimerType</c>: with <c>instantPrime</c> a settable fuse is a fixed one of 0 turns. Only the rule's own type tells whether it has a fuse or an instant one, which the option leaves.</summary>
    internal int FuseTypeOf(RuntimeBattleItem rule) => InstantPrime && rule.FuseType == BattleState.SetFuseType ? FirstFixedFuseType : rule.FuseType;

    /// <summary><c>Options::autoCombatEachCombat</c> and <c>autoCombatEachTurn</c> (on): off, a battle that opens and each new turn of X-COM's turn the players' switches off (<see cref="BattlePathingOptions.AutoCombat"/>).</summary>
    public bool AutoCombatEachCombat { get; init; } = true;
    public bool AutoCombatEachTurn { get; init; } = true;

    /// <summary>
    /// <c>Options::autoCombatDefaultHWP</c> and <c>autoCombatDefaultMindControl</c> (on): <see cref="BattleUnit.AllowAutoCombat"/> of a unit made from a unit rule, for X-COM's and for the others, which X-COM may take
    /// control of. A soldier brings its own; <c>autoCombatDefaultRemain</c> is for a unit of no side, which there is none of.
    /// </summary>
    public bool AutoCombatDefaultHwp { get; init; } = true;
    public bool AutoCombatDefaultMindControl { get; init; } = true;

    /// <summary>
    /// The options a battle plays with, read from the user's options (<see cref="Oxce.Core.Options.UserOptions"/>, which hold the mods' fixed and recommended options after
    /// <see cref="Oxce.Core.Options.ModUserOptions.Apply"/>): the options the rules read take the user's values; null user options give the defaults with the content's fixed
    /// options over them (<paramref name="fixedOptions"/>), the port's behaviour before the host applies options.
    /// </summary>
    public static BattleOptions For(IReadOnlyDictionary<string, string> fixedOptions, Oxce.Core.Options.UserOptions? userOptions) =>
        Default.WithFixedUserOptions(userOptions?.ToTextMap() ?? fixedOptions);

    /// <summary>
    /// The one factory of the options a campaign's battle plays with (ADR 0054, BA4), for its generation, its restoration and its runtime, and for the host's set-options action:
    /// the user options the host gave the campaign, else the defaults with the mods' fixed options over them (<see cref="For(IReadOnlyDictionary{string, string}, Oxce.Core.Options.UserOptions?)"/>),
    /// and the campaign's own <c>allowPsiStrengthImprovement</c> (saved, fixable by a mod), so a psi attack trains its victim's psi strength as the labs do.
    /// </summary>
    /// <param name="rules">The campaign's rules, whose fixed user options apply without user options.</param>
    /// <param name="userOptions">The campaign's user options; null before a host gives it any.</param>
    /// <param name="campaignOptions">The campaign's options; null for a battle without a campaign, which reads the psi option from the user or fixed options.</param>
    internal static BattleOptions For(RuntimeRuleCatalog rules, Oxce.Core.Options.UserOptions? userOptions, Campaigns.CampaignOptions? campaignOptions)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var options = For(rules.Campaign.FixedUserOptions, userOptions);
        return campaignOptions is null ? options : options with { AllowPsiStrengthImprovement = campaignOptions.AllowPsiStrengthImprovement };
    }

    /// <summary>The options a battle plays with, read from the user's options (<see cref="For(IReadOnlyDictionary{string, string}, Oxce.Core.Options.UserOptions?)"/>).</summary>
    public static BattleOptions FromUserOptions(Oxce.Core.Options.UserOptions userOptions)
    {
        ArgumentNullException.ThrowIfNull(userOptions);
        return Default.WithFixedUserOptions(userOptions.ToTextMap());
    }

    /// <summary>
    /// The options with the ones a mod fixes (<c>Mod::loadAll</c> loads <c>fixedUserOptions</c> into every <c>OptionInfo</c>, over the player's choice) laid over them: the keys of the options
    /// the battle rules read, with the value <c>OptionInfo::load</c> reads (the campaign's own readers: a bool is a case-sensitive <c>true</c> prefix, anything else false; an int its leading
    /// digits, 0 without any); a key the rules do not read is left.
    /// </summary>
    public BattleOptions WithFixedUserOptions(IReadOnlyDictionary<string, string> fixedOptions)
    {
        ArgumentNullException.ThrowIfNull(fixedOptions);
        var options = this;
        foreach (var (key, text) in fixedOptions)
        {
            options = key switch
            {
                "allowPsionicCapture" => options with { AllowPsionicCapture = Flag(text) },
                "battleAutoEnd" => options with { AutoEnd = Flag(text) },
                "battleNotifyDeath" => options with { NotifyDeath = Flag(text) },
                "allowPsiStrengthImprovement" => options with { AllowPsiStrengthImprovement = Flag(text) },
                "strafe" => options with { Strafe = Flag(text) },
                "battleRealisticAccuracy" => options with { RealisticAccuracy = Flag(text) },
                "oxceEnableOffCentreShooting" => options with { OffCentreShooting = Flag(text) },
                "battleRealisticImprovedAimed" => options with { RealisticImprovedAimed = Flag(text) },
                "battleRealisticImprovedLof" => options with { RealisticImprovedLof = Flag(text) },
                "battleRealisticCoverEfficiency" => options with { RealisticCoverEfficiency = Number(text) },
                "battleRealisticShotDispersion" => options with { RealisticShotDispersion = Number(text) },
                "battleRealisticDisplayRolls" => options with { RealisticDisplayRolls = Flag(text) },
                "battleRealisticDisplayOthersRolls" => options with { RealisticDisplayOthersRolls = Flag(text) },
                "forcedAbsoluteCosts" => options with { ForcedAbsoluteCosts = Flag(text) },
                "oxceReactionFireThreshold" => options with { ReactionFireThreshold = Number(text) },
                "aiCheatMode" => options with { AiCheatMode = Number(text) },
                "avoidMines" => options with { AvoidMines = Flag(text) },
                "ignoreDelay" => options with { IgnoreDelay = Flag(text) },
                "allowPreprime" => options with { AllowPreprime = Flag(text) },
                "battleUFOExtenderAccuracy" => options with { ExtenderAccuracy = Flag(text) },
                "battleExplosionHeight" => options with { ExplosionHeight = Number(text) },
                "battleInstantGrenade" => options with { InstantGrenade = Flag(text) },
                "weaponSelfDestruction" => options with { WeaponSelfDestruction = Flag(text) },
                "instantPrime" => options with { InstantPrime = Flag(text) },
                "alienBleeding" => options with { AlienBleeding = Flag(text) },
                "diagTerrainMelee" => options with { DiagTerrainMelee = Flag(text) },
                "shootingSpreadMode" => options with { ShootingSpreadMode = Number(text) },
                "useChanceToHit" => options with { UseChanceToHit = Flag(text) },
                "battleAltGrenades" => options with { AltGrenades = Flag(text) },
                "battleTerrainSquishyness" => options with { TerrainSquishyness = Number(text) },
                "updateTurnsSinceSeenByClue" => options with { UpdateTurnsSinceSeenByClue = Flag(text) },
                "autosaveFrequency" => options with { AutosaveFrequency = Number(text) },
                "forceFire" => options with { ForceFire = Flag(text) },
                "oxceTogglePersonalLightType" => options with { TogglePersonalLightType = Number(text) },
                "oxceToggleNightVisionType" => options with { ToggleNightVisionType = Number(text) },
                "oxceToggleBrightnessType" => options with { ToggleBrightnessType = Number(text) },
                "strictBlockedChecking" => options with { Pathing = options.Pathing with { StrictBlockedChecking = Flag(text) } },
                "autoCombat" => options with { Pathing = options.Pathing with { AutoCombat = Flag(text) } },
                "autoCombatControlPerUnit" => options with { Pathing = options.Pathing with { AutoCombatControlPerUnit = Flag(text) } },
                "autoCombatEachCombat" => options with { AutoCombatEachCombat = Flag(text) },
                "autoCombatEachTurn" => options with { AutoCombatEachTurn = Flag(text) },
                "autoCombatDefaultHWP" => options with { AutoCombatDefaultHwp = Flag(text) },
                "autoCombatDefaultMindControl" => options with { AutoCombatDefaultMindControl = Flag(text) },
                "sneakyAI" => options with { Pathing = options.Pathing with { SneakyAi = Flag(text) } },
                // (brutalAI and brutalCivilians are ints: 2 makes every unit of the side a Leeroy Jenkins, BattleUnit::isLeeroyJenkins)
                "brutalAI" => options with { Pathing = options.Pathing with { BrutalAi = Number(text) != 0, BrutalAiValue = Number(text) } },
                "brutalCivilians" => options with { Pathing = options.Pathing with { BrutalCivilians = Number(text) != 0, BrutalCiviliansValue = Number(text) } },
                // (the option's key is "aiPeformance")
                "aiPeformance" => options with { Pathing = options.Pathing with { AiPerformanceOptimization = Flag(text) } },
                _ => options,
            };
        }
        return options;
    }

    private static bool Flag(string text) => Campaigns.CampaignOptions.ReadFixedBoolean(text);

    private static int Number(string text) => Campaigns.CampaignOptions.ReadFixedInteger(text);
}

/// <summary>
/// The user options pathfinding reads (<c>Options::strictBlockedChecking</c>, <c>sneakyAI</c>, <c>brutalAI</c>, <c>brutalCivilians</c>,
/// <c>autoCombat</c>, <c>autoCombatControlPerUnit</c>, <c>aiPerformanceOptimization</c>), at their defaults with a mod's fixed values laid over them. A pathfinder takes them as a
/// value, so a test chooses another set without a process-wide switch.
/// </summary>
internal sealed record BattlePathingOptions
{
    public bool StrictBlockedChecking { get; init; }
    public bool SneakyAi { get; init; }
    public bool BrutalAi { get; init; } = true;
    public bool BrutalCivilians { get; init; }

    /// <summary>The ints of <c>Options::brutalAI</c> (1) and <c>brutalCivilians</c> (0): a 2 makes the side's units Leeroy Jenkins (<c>BattleUnit::isLeeroyJenkins</c>); any other non-zero value is brutal only.</summary>
    public int BrutalAiValue { get; init; } = 1;

    public int BrutalCiviliansValue { get; init; }

    /// <summary>Whether the hostile faction's units are Leeroy Jenkins by the options (<c>brutalAI</c> or <c>brutalCivilians</c> at 2).</summary>
    public bool HostileLeeroyJenkins => BrutalAiValue == 2 || BrutalCiviliansValue == 2;

    /// <summary><c>Options::autoCombat</c> (off): what each player's switch starts at (ADR 0056). <see cref="AutoCombatSwitches"/> has those that a player set since, by his slot.</summary>
    public bool AutoCombat { get; init; }
    public IReadOnlyDictionary<int, bool> AutoCombatSwitches { get; init; } = ReadOnlyDictionary<int, bool>.Empty;

    /// <summary><c>Options::autoCombatControlPerUnit</c> (on): the AI plays only the units that allow it.</summary>
    public bool AutoCombatControlPerUnit { get; init; } = true;

    /// <summary>The switch of the player who controls the unit.</summary>
    public bool AutoCombatOf(BattleController controller) =>
        controller.Kind == BattleControllerKind.Player && AutoCombatSwitches.TryGetValue(controller.PlayerSlot, out var on) ? on : AutoCombat;

    /// <summary><c>BattleUnit::isAIControlled</c> for a unit on X-COM's side.</summary>
    internal bool AutoCombatPlays(BattleUnit unit) => AutoCombatOf(unit.Controller) && (!AutoCombatControlPerUnit || unit.AllowAutoCombat);

    public bool AiPerformanceOptimization { get; init; }
}

/// <summary>Why <see cref="BattleActionCost.Shortfall"/> refused: BattleActionCost::haveTU's messages.</summary>
internal enum BattleActionShortfall
{
    None,

    /// <summary>No time units to pay: "no action, no message".</summary>
    NoAction,
    TimeUnits,
    Energy,
    Morale,
    Health,
    Mana,
    Stun,
}

/// <summary>
/// BattleActionCost: the cost of an action by a unit with a weapon (<c>updateTU</c>), and whether the unit can pay it
/// (<c>haveTU</c>). A skill action (<c>skillRules</c>, Phase 7 branch 6 S15) pays the skill's cost, and <c>haveTU</c> does not stop at a skill that costs no time units.
/// </summary>
internal sealed class BattleActionCost(BattleUnit? actor = null)
{
    public BattleActionType Type { get; set; }
    public BattleUnit? Actor { get; set; } = actor;
    public BattleItem? Weapon { get; set; }

    /// <summary>BattleActionCost::skillRules: set for a skill action, whose cost is the skill's and not the weapon's.</summary>
    public RuntimeSkillRule? Skill { get; set; }

    /// <summary>RuleItemUseCost: the resources the action costs.</summary>
    public int Time { get; set; }
    public int Energy { get; set; }
    public int Morale { get; set; }
    public int Health { get; set; }
    public int Stun { get; set; }
    public int Mana { get; set; }

    /// <summary>BattleActionCost(type, unit, item): the cost with <see cref="UpdateTimeUnits"/> applied.</summary>
    public static BattleActionCost For(RuntimeRuleCatalog rules, BattleActionType type, BattleUnit actor, BattleItem? weapon, RuntimeSkillRule? skill = null)
    {
        var cost = new BattleActionCost(actor) { Type = type, Weapon = weapon, Skill = skill };
        cost.UpdateTimeUnits(rules);
        return cost;
    }

    /// <summary>BattleActionCost::updateTU: the actor's cost of the action with the weapon, zero without either.</summary>
    public void UpdateTimeUnits(RuntimeRuleCatalog rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (Actor is not null && Skill is not null)
        {
            var cost = Actor.SkillActionCost(Skill);
            (Time, Energy, Morale, Health, Stun, Mana) = (cost.Time, cost.Energy, cost.Morale, cost.Health, cost.Stun, cost.Mana);
        }
        else if (Actor is not null && Weapon is not null)
        {
            var cost = Actor.ActionCost(Weapon.BattleRule.ActionCosts, Type);
            (Time, Energy, Morale, Health, Stun, Mana) = (cost.Time, cost.Energy, cost.Morale, cost.Health, cost.Stun, cost.Mana);
        }
        else ClearTimeUnits();
    }

    /// <summary>BattleActionCost::clearTU.</summary>
    public void ClearTimeUnits() => (Time, Energy, Morale, Health, Stun, Mana) = (0, 0, 0, 0, 0, 0);

    /// <summary>BattleActionCost::haveTU: <see cref="BattleActionShortfall.None"/> when the actor can pay every resource, else the first it lacks.</summary>
    public BattleActionShortfall Shortfall()
    {
        var actor = Actor ?? throw new InvalidOperationException("The action has no actor.");
        if (Skill is null && Time <= 0) return BattleActionShortfall.NoAction;
        if (actor.TimeUnits < Time) return BattleActionShortfall.TimeUnits;
        if (actor.Energy < Energy) return BattleActionShortfall.Energy;
        if (actor.Morale < Morale) return BattleActionShortfall.Morale;
        if (actor.Health <= Health) return BattleActionShortfall.Health;
        if (actor.Mana < Mana) return BattleActionShortfall.Mana;
        if (actor.Health - actor.StunLevel <= Stun + Health) return BattleActionShortfall.Stun;
        return BattleActionShortfall.None;
    }

    /// <summary>BattleActionCost::haveTU.</summary>
    public bool HaveTimeUnits() => Shortfall() == BattleActionShortfall.None;
}

internal sealed partial class BattleUnit
{
    /// <summary>The options the unit's battle runs with: the battle gives them when it holds the unit (the defaults for a unit outside a battle). Only <see cref="BattleState"/> writes it (<c>AddUnit</c> and <c>Options</c>), so a unit and its battle read one set.</summary>
    internal BattleOptions Options { get; set; } = BattleOptions.Default;

    /// <summary>
    /// BattleUnit::getActionTUs(type, item rule): the item's cost of the action (<c>getCostAimed</c> and the others, resolved in
    /// <see cref="RuntimeItemActionCosts"/>), its percentages applied to this unit's statistics. An action the item has no cost
    /// for (turn, walk, kneel...) is free.
    /// </summary>
    public RuntimeUseCost ActionCost(RuntimeItemActionCosts costs, BattleActionType type)
    {
        ArgumentNullException.ThrowIfNull(costs);
        var key = type switch
        {
            BattleActionType.Prime => RuntimeItemActionCosts.Prime,
            BattleActionType.Unprime => RuntimeItemActionCosts.Unprime,
            BattleActionType.Throw => RuntimeItemActionCosts.Throw,
            BattleActionType.AutoShot => RuntimeItemActionCosts.Auto,
            BattleActionType.SnapShot => RuntimeItemActionCosts.Snap,
            BattleActionType.Hit => RuntimeItemActionCosts.Melee,
            BattleActionType.Launch or BattleActionType.AimedShot => RuntimeItemActionCosts.Aimed,
            BattleActionType.Use => RuntimeItemActionCosts.Use,
            BattleActionType.MindControl => RuntimeItemActionCosts.MindControl,
            BattleActionType.Panic => RuntimeItemActionCosts.Panic,
            _ => null,
        };
        // Any other action pays nothing, with the use flags as the default.
        var (cost, flat) = key is null ? (RuntimeUseCost.Zero, costs.Of(RuntimeItemActionCosts.Use).Flat) : costs.Of(key);
        return ApplyPercentages(cost, flat);
    }

    /// <summary>BattleUnit::getActionTUs(type, skill rules): the skill's cost with the percentages applied to this unit's statistics.</summary>
    public RuntimeUseCost SkillActionCost(RuntimeSkillRule skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        return ApplyPercentages(skill.Cost, skill.Flat);
    }

    /// <summary>BattleUnit::applyPercentages: a percentage cost becomes a share of the unit's statistic (at least 1), unless it is flat.</summary>
    private RuntimeUseCost ApplyPercentages(RuntimeUseCost cost, RuntimeUseFlat flat)
    {
        if (Options.ForcedAbsoluteCosts) return cost;
        static int Share(int stat, int percent) => Math.Max(1, (int)MathF.Floor(stat * percent / 100.0f));
        return new RuntimeUseCost(
            !flat.Time && cost.Time != 0 ? Share(Stats.TimeUnits, cost.Time) : cost.Time,
            !flat.Energy && cost.Energy != 0 ? Share(Stats.Stamina, cost.Energy) : cost.Energy,
            !flat.Morale && cost.Morale != 0 ? Share(110 - Stats.Bravery, cost.Morale) : cost.Morale,
            !flat.Health && cost.Health != 0 ? Share(Stats.Health, cost.Health) : cost.Health,
            !flat.Stun && cost.Stun != 0 ? Share(Stats.Health, cost.Stun) : cost.Stun,
            !flat.Mana && cost.Mana != 0 ? Share(Stats.Mana, cost.Mana) : cost.Mana);
    }

    /// <summary>BattleUnit::spendCost: the resources, without checking.</summary>
    public void SpendCost(BattleActionCost cost)
    {
        ArgumentNullException.ThrowIfNull(cost);
        TimeUnits -= cost.Time;
        Energy -= cost.Energy;
        Morale -= cost.Morale;
        Health -= cost.Health;
        StunLevel += cost.Stun;
        Mana -= cost.Mana;
    }
}
