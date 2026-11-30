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
internal sealed record BattleOptions
{
    /// <summary>The options at their defaults.</summary>
    public static BattleOptions Default { get; } = new();

    /// <summary><c>Options::forcedAbsoluteCosts</c>: converts every percentage action cost to its flat value (off).</summary>
    public bool ForcedAbsoluteCosts { get; init; }

    /// <summary><c>Options::oxceReactionFireThreshold</c>: the hit chance X-COM's reactors must reach to react (0, off).</summary>
    public int ReactionFireThreshold { get; init; }

    /// <summary><c>Options::allowPsionicCapture</c>: a hostile unit that X-COM mind controls is not counted among the live aliens (off).</summary>
    public bool AllowPsionicCapture { get; init; }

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

    /// <summary>The options pathfinding reads, at their defaults.</summary>
    public BattlePathingOptions Pathing { get; init; } = new();

    /// <summary><c>Options::battleUFOExtenderAccuracy</c> (off): the accuracy of a shot holds up to the range of its own firing mode (<c>RuleItem::calculateLimits</c>) and the AI scores, ranges and limits by it.</summary>
    public bool ExtenderAccuracy { get; init; }

    /// <summary><c>Options::battleExplosionHeight</c> (0, a flat explosion; 1 to 3 let it reach levels above and below: <c>TileEngine::explode</c> clamps it to 3 and the AI's estimate reads it as it is).</summary>
    public int ExplosionHeight { get; init; }

    /// <summary><c>Options::alienBleeding</c> (off): an alien that was not X-COM's bleeds from fatal wounds where its armor does not say (<c>BattleUnit::isWoundable</c>).</summary>
    public bool AlienBleeding { get; init; }

    /// <summary>
    /// The options with the ones a mod fixes (<c>Mod::loadAll</c> loads <c>fixedUserOptions</c> into every <c>OptionInfo</c>, over the player's choice) laid over them: the keys of the options
    /// the battle rules read, with the value <c>OptionInfo::load</c> reads (the campaign's own readers: a bool is a case-sensitive <c>true</c> prefix, anything else false; an int its leading
    /// digits, 0 without any); a key the rules do not read is left. <c>autoCombat</c> is not applied (the rules of the player's AI-controlled units are not ported, <see cref="AutoCombatFixed"/>),
    /// nor are the other battle options that are only modelled at their defaults (<see cref="UnportedFixed"/>).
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
                "allowPsiStrengthImprovement" => options with { AllowPsiStrengthImprovement = Flag(text) },
                "strafe" => options with { Strafe = Flag(text) },
                "forcedAbsoluteCosts" => options with { ForcedAbsoluteCosts = Flag(text) },
                "oxceReactionFireThreshold" => options with { ReactionFireThreshold = Number(text) },
                "aiCheatMode" => options with { AiCheatMode = Number(text) },
                "avoidMines" => options with { AvoidMines = Flag(text) },
                "ignoreDelay" => options with { IgnoreDelay = Flag(text) },
                "allowPreprime" => options with { AllowPreprime = Flag(text) },
                "battleUFOExtenderAccuracy" => options with { ExtenderAccuracy = Flag(text) },
                "battleExplosionHeight" => options with { ExplosionHeight = Number(text) },
                "alienBleeding" => options with { AlienBleeding = Flag(text) },
                "strictBlockedChecking" => options with { Pathing = options.Pathing with { StrictBlockedChecking = Flag(text) } },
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

    /// <summary>Whether a mod fixes <c>autoCombat</c> on: the player's units would be AI-controlled, which the battle does not run (Phase 8's, <c>battle.auto-combat-unsupported</c>).</summary>
    public static bool AutoCombatFixed(IReadOnlyDictionary<string, string> fixedOptions) =>
        fixedOptions.TryGetValue("autoCombat", out var text) && Flag(text);

    /// <summary>The boolean battle options the rules model only off, which a mod can fix on (<c>battle.fixed-option-unsupported</c>).</summary>
    private static readonly string[] UnportedFlags =
        ["battleRealisticAccuracy", "oxceEnableOffCentreShooting", "battleAutoEnd", "battleInstantGrenade", "weaponSelfDestruction", "instantPrime"];

    /// <summary>The first battle option a mod fixes to a value the rules do not play (one of <see cref="UnportedFlags"/> on), or null.</summary>
    public static string? UnportedFixed(IReadOnlyDictionary<string, string> fixedOptions)
    {
        foreach (var key in UnportedFlags)
            if (fixedOptions.TryGetValue(key, out var text) && Flag(text)) return key;
        return null;
    }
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
    public bool AutoCombat { get; init; }
    public bool AutoCombatControlPerUnit { get; init; } = true;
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
