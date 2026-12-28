using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Globals;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The rest of a unit's saved state (BattleUnit's members that <c>load</c> reads and <c>save</c> writes, Phase 7 branch 2
/// S3): the constructor's values until a later branch changes them. Per-faction arrays are indexed by
/// <see cref="BattleFaction"/>.
/// </summary>
internal sealed partial class BattleUnit
{
    /// <summary>UnitSide's SIDE_MAX and UnitBodyPart's BODYPART_MAX.</summary>
    public const int ArmorSides = 9;
    public const int BodyParts = 6;

    /// <summary>
    /// The unit rule object (<c>BattleUnit::_unitRules</c>) by <see cref="UnitType"/>: null for a soldier (the reference sets it only in the unit constructor) or a type the catalog lacks.
    /// Resolved by <see cref="BindRules"/> at creation and restore.
    /// </summary>
    internal RuntimeBattleUnitRule? UnitRule { get; private set; }

    /// <summary>The armor rule object (<c>BattleUnit::_armor</c>) by <see cref="ArmorId"/>, after any transformation; null when the catalog lacks it.</summary>
    internal RuntimeArmorRule? Armor { get; private set; }

    /// <summary>Whether <see cref="BindRules"/> has run.</summary>
    internal bool RulesBound { get; private set; }

    /// <summary>Resolves the unit type and the armor in the catalog (the unit and armor IDs stay for saves and queries).</summary>
    internal void BindRules(RuntimeRuleCatalog rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        UnitRule = SoldierId is null && rules.Units.TryGet(UnitType, out var unitHandle) ? rules.Units[unitHandle].Value.Battle : null;
        Armor = rules.Armors.TryGet(ArmorId, out var handle) ? rules.Armors[handle].Value : null;
        RulesBound = true;
    }

    /// <summary>Binds the rules from <paramref name="rules"/> when the unit has none yet: a unit built by hand and never added to a battle reads through the catalog it is asked with.</summary>
    internal void EnsureBound(RuntimeRuleCatalog rules)
    {
        if (!RulesBound) BindRules(rules);
    }

    /// <summary>BattleUnit::getOriginalFaction: the faction the unit was created for (mind control changes the faction only).</summary>
    public BattleFaction OriginalFaction { get; set => SetShown(ref field, value); }

    /// <summary>
    /// BattleUnit::_status. A turn, a step or a shot sets its status while it runs and puts the unit back to standing, also when it is refused (a turn that cannot be paid):
    /// going between those is no change of the battle, whose time units, direction and place are counted by themselves.
    /// </summary>
    public BattleUnitStatus Status
    {
        get;
        set
        {
            if (InAction(field) && InAction(value)) field = value;
            else SetShown(ref field, value);
        }
    }

    /// <summary>
    /// The unit stands, or it acts and will stand after it: it does not panic, is not berserk, falling or out. <c>isStanding</c> as the host tells it to the presentation scripts: what an action makes of the status only
    /// the client knows, which animates it.
    /// </summary>
    public bool StandsOrActs => InAction(Status);

    private static bool InAction(BattleUnitStatus status) =>
        status is BattleUnitStatus.Standing or BattleUnitStatus.Walking or BattleUnitStatus.Flying or BattleUnitStatus.Turning or BattleUnitStatus.Aiming;

    /// <summary>BattleUnit::isOut: dead, unconscious or removed from the game.</summary>
    public bool IsOut => Status is BattleUnitStatus.Dead or BattleUnitStatus.Unconscious or BattleUnitStatus.IgnoreMe;

    public bool WantsToSurrender { get; set => Set(ref field, value); }
    public bool IsSurrendering { get; set => Set(ref field, value); }

    /// <summary>BattleUnit::getPosition while the unit stands on no tile (an out unit keeps where it fell; else (0, 0, 0)).</summary>
    public BattlePosition SavedPosition { get; set => SetShown(ref field, value); }

    public int DirectionTurret { get; set => SetShown(ref field, value); }
    public bool Kneeled { get; set => SetShown(ref field, value); }
    public bool Floating { get; set => SetShown(ref field, value); }

    /// <summary>BattleUnit's <c>_currentArmor</c> per UnitSide; the four diagonal sides are kept as saved and 0 otherwise.</summary>
    public int[] CurrentArmor { get; } = new int[ArmorSides];

    /// <summary>BattleUnit's <c>_maxArmor</c> per UnitSide: the armor's sides as the constructor set them (the difficulty's adjustment and a soldier's bonuses included).</summary>
    public int[] MaxArmor { get; } = new int[ArmorSides];

    /// <summary>UnitSide's values, and UnitBodyPart's (BODYPART_HEAD to BODYPART_LEFTLEG).</summary>
    public const int SideFront = 0, SideLeft = 1, SideRight = 2, SideRear = 3, SideUnder = 4;

    public const int BodyPartHead = 0, BodyPartTorso = 1, BodyPartRightArm = 2, BodyPartLeftArm = 3, BodyPartRightLeg = 4, BodyPartLeftLeg = 5;

    /// <summary>BattleUnit::hasAlreadyExploded: the self-destruct explosion was pushed. Runtime state, not saved.</summary>
    public bool AlreadyExploded { get; set; }

    /// <summary>BattleUnit::getGender (GENDER_MALE 0, GENDER_FEMALE 1): a soldier's, else male.</summary>
    public int Gender { get; set; }

    /// <summary>The geoscape soldier's current psi skill (<c>getCurrentStats()->psiSkill</c>, without the armor's bonus), 0 for a unit that is no soldier.</summary>
    public int SoldierPsiSkill { get; set; }

    /// <summary>The soldier bonuses the geoscape soldier has (<c>Soldier::getBonuses</c>: the types), kept when the unit is made from it; not saved. Empty for a unit that is no soldier.</summary>
    public IReadOnlyList<string> SoldierBonusTypes { get; set; } = [];

    /// <summary><c>BattleUnit::_skillMenuCheck</c>: the soldier has a skill it can use (its bonuses, a cost in time units or mana, the psi skill it needs), set when the unit is made; not saved.</summary>
    public bool SkillMenuCheck { get; set; }

    public int[] FatalWounds { get; } = new int[BodyParts];
    public int Fire { get; set => SetShown(ref field, value); }

    /// <summary>BattleUnit::getExpStats (the eight saved fields).</summary>
    public BattleUnitStats Experience { get; set => Set(ref field, value); }

    /// <summary>BattleUnit::_expTmp: the experience <see cref="RememberExperience"/> took (runtime state, not saved).</summary>
    private BattleUnitStats _rememberedExperience;

    /// <summary>BattleUnit::rememberXP: remembers the experience, for <see cref="NerfExperience"/> to cut what extra shotgun pellets add.</summary>
    internal void RememberExperience() => _rememberedExperience = Experience;

    /// <summary>BattleUnit::nerfXP: each experience statistic gains at most one over the remembered value.</summary>
    internal void NerfExperience()
    {
        var kept = _rememberedExperience;
        static short Cut(short now, short before) => unchecked((short)Math.Min(now, before + 1));
        Experience = new BattleUnitStats(Cut(Experience.TimeUnits, kept.TimeUnits), Cut(Experience.Stamina, kept.Stamina), Cut(Experience.Health, kept.Health),
            Cut(Experience.Bravery, kept.Bravery), Cut(Experience.Reactions, kept.Reactions), Cut(Experience.Firing, kept.Firing),
            Cut(Experience.Throwing, kept.Throwing), Cut(Experience.Strength, kept.Strength), Cut(Experience.PsiStrength, kept.PsiStrength),
            Cut(Experience.PsiSkill, kept.PsiSkill), Cut(Experience.Melee, kept.Melee), Cut(Experience.Mana, kept.Mana));
    }

    public BattleCountedValues<byte> TurnsSinceSpotted { get; } = new(255);
    public BattleCountedValues<byte> TurnsLeftSpottedForSnipers { get; } = new(0);
    public byte TurnsSinceStunned { get; set => Set(ref field, value); } = 255;
    public BattleCountedValues<int> TurnsSinceSeenBy { get; } = new(255);
    public BattleCountedValues<int> TileLastSpottedBy { get; } = new(-1);
    public BattleCountedValues<int> TileLastSpottedForBlindShotBy { get; } = new(-1);

    /// <summary>BattleUnit::getRankIntUnified: the rank on the unified scale (a soldier's rank, an alien rank string's index).</summary>
    public int RankIntUnified { get; set; }

    public int MoraleRestored { get; set => Set(ref field, value); }
    public int NotificationShown { get; set => Set(ref field, value); }

    /// <summary>BattleUnit::killedBy (a UnitFaction value): the constructor's faction.</summary>
    public int KilledBy { get; set => Set(ref field, value); }

    public int Kills { get; set => Set(ref field, value); }
    public bool DontReselect { get; set => Set(ref field, value); }
    public bool AiMedikitUsed { get; set => Set(ref field, value); }

    /// <summary><c>BattleUnit::isHiding</c> (<c>_hidingForTurn</c>): the AI's escape put the unit out of sight for the turn; <c>handleAI</c> clears it at the unit's first think. Not saved.</summary>
    public bool IsHiding { get; set; }

    /// <summary>The saved <c>isBrutal</c>, <c>isNotBrutal</c> and <c>isCheatOnMovement</c> (load-only, see the snapshot).</summary>
    public bool IsBrutal { get; set; }
    public bool IsNotBrutal { get; set; }
    public bool IsCheatOnMovement { get; set; }

    /// <summary>BattleUnit::getSpawnUnit ("" for none), isRespawn and getSpawnUnitFaction.</summary>
    public string SpawnUnit { get; set => Set(ref field, value); } = "";
    public bool Respawn { get; set => Set(ref field, value); }
    public int SpawnUnitFaction { get; set => Set(ref field, value); } = (int)BattleFaction.Hostile;

    public int MotionPoints { get; set => Set(ref field, value); }

    /// <summary><c>BattleUnit::_scannedTurn</c>: the turn in which a motion scanner last showed the unit, -1 for never. Not saved, as in the reference.</summary>
    public int ScannedTurn { get; set => Set(ref field, value); } = -1;
    public int CustomMarker { get; set => Set(ref field, value); }
    public bool AlreadyRespawned { get; set => Set(ref field, value); }
    public string ActiveHand { get; set => SetShown(ref field, value); } = "STR_RIGHT_HAND";
    public string PreferredHandForReactions { get; set => Set(ref field, value); } = "";
    public bool ReactionsDisabledForLeftHand { get; set => Set(ref field, value); }
    public bool ReactionsDisabledForRightHand { get; set => Set(ref field, value); }

    /// <summary>BattleUnit::getStatistics.</summary>
    public BattleUnitStatisticsSnapshot Statistics { get; set => Set(ref field, value); } = BattleUnitStatisticsSnapshot.Empty;

    public int MurdererId { get; set => Set(ref field, value); }
    public int FatalShotSide { get; set => Set(ref field, value); }
    public int FatalShotBodyPart { get; set => Set(ref field, value); }
    public string MurdererWeapon { get; set => Set(ref field, value); } = "";
    public string MurdererWeaponAmmo { get; set => Set(ref field, value); } = "";

    /// <summary>BattleUnit::getRecolor.</summary>
    public List<BattleRecolor> Recolor { get; } = [];

    public int MindControllerId { get; set => Set(ref field, value); }

    /// <summary>
    /// The controller a mind controlled unit had before it changed sides (a psi attack gives it the attacker's), which <c>prepareNewTurn</c> gives back with its faction; null
    /// while none is held (a unit that returns then takes its original faction's default). Saved in the port block with the controller.
    /// </summary>
    public BattleController? HomeController { get; set => Set(ref field, value); }

    public bool ResummonedFakeCivilian { get; set => Set(ref field, value); }
    public bool PickUpWeaponsMoreActively { get; set; }
    public bool DisableIndicators { get; set => SetShown(ref field, value); }

    /// <summary>BattleUnit's <c>_originalMovementType</c>: the armor's by depth, which the save compares the movement type with.</summary>
    public int OriginalMovementType { get; set; }

    /// <summary>BattleUnit's move cost bases, and the armor's (the save writes those that differ).</summary>
    public RuntimeArmorMoveCosts MoveCosts { get; set => Set(ref field, value); } = RuntimeArmorMoveCosts.Default;
    public RuntimeArmorMoveCosts ArmorMoveCosts { get; set; } = RuntimeArmorMoveCosts.Default;

    public bool BannedInNextStage { get; set; }
    private readonly List<int> _meleeAttackedBy = [];

    /// <summary>The units whose melee attacks the unit had since its last turn began, in the order they came.</summary>
    public IReadOnlyList<int> MeleeAttackedBy => _meleeAttackedBy;

    internal void AddMeleeAttacker(int unitId)
    {
        _meleeAttackedBy.Add(unitId);
        Changes?.Count();
    }

    internal void ClearMeleeAttackers()
    {
        if (_meleeAttackedBy.Count == 0) return;
        _meleeAttackedBy.Clear();
        Changes?.Count();
    }

    public bool AllowAutoCombat { get; set; } = true;

    /// <summary><c>BattleUnit::_isLeeroyJenkins</c> as a player set it in this battle; null for the soldier's or the unit rule's own. As in the reference, no save has it, and the soldier keeps his.</summary>
    public bool? LeeroyJenkins { get; set; }

    /// <summary>
    /// basicEnergyRegeneration, the default energy recovery's term: a soldier's initial time units over three, else the unit
    /// rule's <c>energyRecovery</c>.
    /// </summary>
    public int EnergyRegeneration { get; set; }
    public int Aggression { get; set; }
    public bool HasPanickedLastTurn { get; set => Set(ref field, value); }

    /// <summary>BattleUnit::getCharging (<c>_charging</c>, never saved): the unit a melee attacker walks to. <c>meleeAction</c> sets it; the walk, the think and the mode evaluation read it (S20).</summary>
    public BattleUnit? Charging { get; set; }

    /// <summary>
    /// <c>BattleUnit::getReachablePositions</c> with <c>getPositionOfUpdate</c>, <c>wasMaxTusOfUpdate</c> and <c>getRanOutOfTUs</c> (never saved): the time units left at each tile
    /// the AI last found this unit could reach, from the position and with the time units it was asked for. <c>AIModule::getReachableBy</c> reuses it when asked again for the same
    /// start and kind, as the reference does (the time units the unit has now are not part of the key).
    /// </summary>
    public SortedDictionary<BattlePosition, int> ReachablePositions { get; set; } = new(BattlePositionOrder.Instance);

    public BattlePosition PositionOfUpdate { get; set; } = new(-1, -1, -1);
    public bool MaxTimeUnitsOfUpdate { get; set; }
    public bool RanOutOfTimeUnits { get; set; }

    /// <summary>BattleUnit::getAIModule, or null.</summary>
    public BattleAiState? Ai { get; set; }

    /// <summary>
    /// AIModule::setStartNode, which sets the AI's <c>_fromNode</c>: the node the unit spawned on, or null (also without
    /// an AI module).
    /// </summary>
    public int? StartNodeId
    {
        get => Ai is { FromNode: >= 0 } ai ? ai.FromNode : null;
        set => (Ai ?? throw new InvalidOperationException($"Battle unit {Id} has no AI module.")).FromNode = value ?? -1;
    }

    /// <summary>BattleUnit::getPreviousOwner's ID, or null.</summary>
    public int? PreviousOwnerId { get; set => Set(ref field, value); }

    /// <summary>The unit's script values (owner <c>BattleUnit</c>); null for a battle built without content.</summary>
    public ScriptValueState? ScriptValues { get; set; }
}

/// <summary>
/// AIModule's saved state: the node the unit came from and is going to (-1 for none), the AI mode (AI_PATROL 0), the
/// units that hit it, whether it picked up a weapon, and the faction it targets.
/// </summary>
internal sealed class BattleAiState
{
    /// <summary>
    /// AIModule::AIModule: the player as target, the hostile faction for a neutral or player unit, and <c>_tuWhenChecking</c> the unit's time units now
    /// (<paramref name="timeUnits"/>: the creation's, the load's restored ones, or <c>handleAI</c>'s and reaction fire's at their call).
    /// </summary>
    public BattleAiState(BattleFaction originalFaction, int timeUnits, int fromNode = -1)
    {
        FromNode = fromNode;
        TargetFaction = (int)DefaultTargetFaction(originalFaction);
        TimeUnitsWhenChecking = timeUnits;
    }

    /// <summary>AIModule::AIModule's target: the hostile faction for a unit that began on the neutral or player side, the player for the rest.</summary>
    public static BattleFaction DefaultTargetFaction(BattleFaction originalFaction) =>
        originalFaction is BattleFaction.Neutral or BattleFaction.Player ? BattleFaction.Hostile : BattleFaction.Player;

    public int FromNode { get; set; }
    public int ToNode { get; set; } = -1;
    public int Mode { get; set; }
    public List<int> WasHitBy { get; } = [];
    public bool WeaponPickedUp { get; set; }
    public int TargetFaction { get; set; }

    /// <summary><c>AIModule::_reserve</c>: the shot the unit keeps time units for (<c>getReserveMode</c>); the hostile side's <c>checkReservedTU</c> reads it. Not saved; the decision sets it.</summary>
    public BattleActionType Reserve { get; set; }

    /// <summary><c>AIModule::_wantToEndTurn</c>: the unit has nothing more to do this turn. Not saved; <c>prepareNewTurn</c> clears it.</summary>
    public bool WantToEndTurn { get; set; }

    /// <summary>
    /// <c>AIModule::_tuWhenChecking</c>: the unit's time units when its module was made, until the brutal think records a way out of the enemies' sight and sets it to the time units
    /// it has then. Not saved (<c>AIModule::load</c> does not read it): a load makes it from the restored time units.
    /// </summary>
    public int TimeUnitsWhenChecking { get; set; }

    /// <summary>The classic AI's working state (S17), made by its first think; null for a unit that never thought with it.</summary>
    public ClassicAiMemory? Classic { get; set; }
}

internal sealed partial class BattleUnit
{
    /// <summary>
    /// BattleUnit::updateEnemyKnowledge(index, clue: true, door): the hostile and neutral factions' last spotted tile (and the blind shot
    /// one) is the tile and their turns since seen restart (only with <c>updateTurnsSinceSeenByClue</c>, default true); the player's too unless the
    /// knowledge comes from a door (<paramref name="door"/>), which tells the player's side nothing.
    /// </summary>
    internal void UpdateEnemyKnowledge(int tileIndex, bool door = false)
    {
        for (var faction = 0; faction < TileLastSpottedBy.Length; faction++)
        {
            if (door && faction == (int)BattleFaction.Player) continue;
            TileLastSpottedBy[faction] = tileIndex;
            TileLastSpottedForBlindShotBy[faction] = tileIndex;
            if (Options.UpdateTurnsSinceSeenByClue) TurnsSinceSeenBy[faction] = 0;
        }
    }
}
