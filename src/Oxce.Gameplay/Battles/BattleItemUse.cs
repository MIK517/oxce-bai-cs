using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// Item uses (Phase 7 branch 6 S14): the use line (<c>BA_USE</c>) of a medikit, a scanner and a mind probe. <c>ActionMenuState::handleAction</c> chooses a medikit's target by its target
/// fields (an unconscious unit on the user's tile, one in front of the user, then the user) and runs a medikit of a heal, stimulant or painkiller type once (<c>medikitUse</c> with the
/// <c>healUnit</c> script's values, <c>BattleUnit::heal</c>, <c>painKillers</c> and <c>stimulant</c>, <c>medikitRemoveIfEmpty</c>) or opens <c>MedikitState</c> for the normal type, whose three
/// buttons are <see cref="UseMedikit"/>; a scanner pays and shows the blips of <c>ScannerView</c>; <c>BattlescapeGame::primaryAction</c>'s mind probe branch pays and shows a hostile unit's page.
/// The answers of the scanner and the mind probe are events for the user's side only: they are the result of an action that was paid for, so a client never reads them without paying.
/// The sound, the infobox and the scanned unit's arrow are presentation.
/// </summary>
internal sealed partial class BattleState
{
    private const int BodyParts = BattleUnit.BodyParts;

    /// <summary>ScannerView::draw's half width: the blips cover 19 by 19 tiles around the user.</summary>
    private const int ScannerReach = 9;

    /// <summary>The use line of an item that offers it to the unit: the battle type is a medikit, scanner or mind probe, and the unit may use the weapon (a psi weapon needs the skill).</summary>
    private bool WeaponOffersUse(BattleResearchGate research, BattleUnit unit, BattleItem weapon) =>
        weapon.Rule.BattleType is RuntimeBattleItem.MedikitBattleType or RuntimeBattleItem.ScannerBattleType or RuntimeBattleItem.MindProbeBattleType &&
        WeaponShoots(research, unit, weapon);

    /// <summary>
    /// The use line of the item in a hand of a unit of the side on turn: a psi amp's (<see cref="PsiAttackAction"/>), a medikit's, a scanner's or a mind probe's. A refusal comes before any
    /// change; the target is the tile of a unit for a psi amp and a mind probe, and ignored by the others.
    /// </summary>
    internal CampaignReason? UseItemAction(BattleResearchGate research, int unitId, int itemId, BattlePosition target)
    {
        ArgumentNullException.ThrowIfNull(research);
        if (SelectionUnit(unitId, out var found) is { } closed) return closed;
        var unit = found!;
        if (unit.Position is null) return BattleSelectionReasons.UnitUnknown;
        if (WeaponOf(unit, itemId) is not { } weapon) return BattleAttackReasons.WeaponUnavailable;
        if (weapon.Rule.BattleType == RuntimeBattleItem.PsiAmpBattleType) return PsiAttackAction(research, unitId, itemId, BattleAimKind.Use, target);
        // A skill's use is not filtered by the menu's use line (the skill menu applies none of the line's rules), but only the three items have a use to run.
        if (SkillRuns(unit) ? weapon.Rule.BattleType is not (RuntimeBattleItem.MedikitBattleType or RuntimeBattleItem.ScannerBattleType or RuntimeBattleItem.MindProbeBattleType)
            : !WeaponOffersUse(research, unit, weapon)) return BattleAttackReasons.ActionNotOffered;
        // handleAction's checks, which the mind probe click of an aim a skill chosen during another aim left after them skips (primaryAction's probe branch asks neither).
        if (!UseChecksWaived(unit) && CanUseWeapon(research, weapon, unit, false, BattleActionType.Use) is { Usable: false } usable) return BattleAttackReasons.ForMessage(usable.Message);
        return weapon.Rule.BattleType switch
        {
            RuntimeBattleItem.MedikitBattleType => OpenMedikit(unit, weapon),
            RuntimeBattleItem.ScannerBattleType => UseScanner(unit, weapon),
            _ => UseMindProbe(unit, weapon, target),
        };
    }

    // ---- the medikit ----

    /// <summary>What the hands' tooltips say of the unit a medikit would be used on.</summary>
    internal BattleMedikitAimView? MedikitAim(BattleViewer viewer, int unitId, int itemId)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        if (UnitById(unitId) is not { IsOut: false, Position: not null } user || user.Faction != viewer.Faction || ItemById(itemId) is not { HasRule: true } weapon ||
            weapon.Rule.BattleType != RuntimeBattleItem.MedikitBattleType ||
            weapon != Inventory.HandItem(user, right: true) && weapon != Inventory.HandItem(user, right: false) && weapon != SpecialIconWeapon(user) || MedikitTarget(user, weapon) is not { } target) return null;
        return new BattleMedikitAimView(target.OriginalFaction, target.IsOut, target == user);
    }

    /// <summary>
    /// The unit a medikit is used on (<c>ActionMenuState::handleAction</c>): an unconscious unit on the user's tile that can bleed (or the medikit allows the immune), is no big unit and is of a
    /// faction the medikit allows on the ground; else the unit the user could strike in front of it (<c>validMeleeRange</c>, no enemy preferred) of a faction the medikit allows standing;
    /// else the user, if the medikit allows it.
    /// </summary>
    private BattleUnit? MedikitTarget(BattleUnit user, BattleItem weapon)
    {
        var rule = weapon.BattleRule.Medikit;
        var matrix = rule.TargetMatrix;
        BattleUnit? target = null;
        if (rule.AllowGround)
        {
            foreach (var other in _units)
            {
                // we can heal a unit that is at the same position, unconscious and healable(=woundable)
                if (RestingPosition(other) != user.Position || other == user ||
                    other.Status != BattleUnitStatus.Unconscious || !(IsWoundable(ArmorOf(other), other, Options.AlienBleeding) || rule.TargetImmune))
                    continue;
                // never EVER apply anything to 2x2 units on the ground
                if (other.IsBigUnit) continue;
                if ((matrix & 1) != 0 && other.OriginalFaction == BattleFaction.Player || (matrix & 4) != 0 && other.OriginalFaction == BattleFaction.Neutral ||
                    (matrix & 16) != 0 && other.OriginalFaction == BattleFaction.Hostile)
                {
                    target = other;
                    break;
                }
            }
        }
        if (target is null && rule.AllowStanding && ValidMeleeRange(user.RequiredPosition, user.Direction, user, null, out var dest, preferEnemy: false) &&
            UnitOnTile(Map.TileIndex(dest!.Value)) is { } front && (IsWoundable(ArmorOf(front), front, Options.AlienBleeding) || rule.TargetImmune) &&
            ((matrix & 2) != 0 && front.OriginalFaction == BattleFaction.Player || (matrix & 8) != 0 && front.OriginalFaction == BattleFaction.Neutral ||
                (matrix & 32) != 0 && front.OriginalFaction == BattleFaction.Hostile))
            target = front;
        if (target is null && rule.TargetSelf) target = user;
        return target;
    }

    /// <summary>
    /// A medikit's use line: no target is <c>STR_THERE_IS_NO_ONE_THERE</c>. A medikit of the normal type opens (the event names the target; <see cref="UseMedikit"/> does the rest, and a consumable
    /// medikit with nothing left is removed as the screen opens); one of a heal, stimulant or painkiller type is used at once (the first wounded body part for a heal, the torso with no wounds),
    /// refused with <c>STR_NO_USES_LEFT</c> when it has none of that left, then paid for.
    /// </summary>
    private CampaignReason? OpenMedikit(BattleUnit user, BattleItem weapon)
    {
        if (MedikitTarget(user, weapon) is not { } target) return BattleAttackReasons.ForMessage(BattleAttackReasons.NoOneThere);
        var type = weapon.BattleRule.Medikit.Type;
        if (type == RuntimeMedikit.Normal)
        {
            SetMedikitScreen(user, weapon, target);
            Events.Add(new MedikitOpened(user.Id, weapon.Id, target.Id, MedikitScreenView(weapon, target)));
            MedikitRemoveIfEmpty(weapon);
            NonTargetUse(user, weapon);
            return null;
        }
        // A type that is none of the four matches no quantity check in the reference, which says STR_NO_USES_LEFT and spends nothing.
        if (type is not (RuntimeMedikit.Heal or RuntimeMedikit.Stimulant or RuntimeMedikit.PainKiller)) return BattleAttackReasons.ForMessage(BattleItemUseReasons.NoUsesLeft);
        var action = type switch
        {
            RuntimeMedikit.Heal => BattleMedikitAction.Heal,
            RuntimeMedikit.Stimulant => BattleMedikitAction.Stimulant,
            _ => BattleMedikitAction.PainKiller,
        };
        if (MedikitCharges(weapon, action) <= 0) return BattleAttackReasons.ForMessage(BattleItemUseReasons.NoUsesLeft);
        var part = BattleUnit.BodyPartTorso;
        if (action == BattleMedikitAction.Heal && target.FatalWounds.Sum() != 0)
            for (var i = 0; i < BodyParts; i++)
                if (target.FatalWounds[i] != 0)
                {
                    part = i;
                    break;
                }
        return UseMedikitCharge(user, weapon, target, action, part);
    }

    /// <summary><c>MedikitState</c>'s three buttons: a medikit of the normal type heals a body part, gives a stimulant or gives painkillers, each for the time units of the use action.</summary>
    internal CampaignReason? MedikitAction(BattleResearchGate research, int unitId, int itemId, BattleMedikitAction action, int bodyPart)
    {
        ArgumentNullException.ThrowIfNull(research);
        if (SelectionUnit(unitId, out var found) is { } closed) return closed;
        var unit = found!;
        if (unit.Position is null) return BattleSelectionReasons.UnitUnknown;
        // A screen a skill opened works on the medikit wherever the unit carries it (MedikitState holds the BattleAction, with its weapon and skill):
        // the whole command runs as the skill's, as the skill's own use does, so the lookup, the use line's gate and each use's cost are the skill's.
        if (ItemById(itemId) is { } held && held.OwnerUnitId == unit.Id && unit.MedikitScreenSkill is { } skill && OpenMedikitTarget(unit, held) is not null)
        {
            _actionSkill = (unit, skill);
            try
            {
                return MedikitActionOf(research, unit, itemId, action, bodyPart);
            }
            finally
            {
                _actionSkill = null;
            }
        }
        return MedikitActionOf(research, unit, itemId, action, bodyPart);
    }

    private CampaignReason? MedikitActionOf(BattleResearchGate research, BattleUnit unit, int itemId, BattleMedikitAction action, int bodyPart)
    {
        if (WeaponOf(unit, itemId) is not { } weapon) return BattleAttackReasons.WeaponUnavailable;
        if (weapon.Rule.BattleType != RuntimeBattleItem.MedikitBattleType || weapon.BattleRule.Medikit.Type != RuntimeMedikit.Normal) return BattleItemUseReasons.NotAMedikit;
        if (!SkillRuns(unit) && !WeaponOffersUse(research, unit, weapon)) return BattleAttackReasons.ActionNotOffered;
        var usable = CanUseWeapon(research, weapon, unit, false, BattleActionType.Use);
        if (!usable.Usable) return BattleAttackReasons.ForMessage(usable.Message);
        if (!Enum.IsDefined(action)) return BattleItemUseReasons.ActionUnknown;
        if (action == BattleMedikitAction.Heal && (uint)bodyPart >= BodyParts) return BattleItemUseReasons.BodyPartUnknown;
        // A quantity below zero never runs out on the screen, unlike with the use line of the other types.
        if (MedikitCharges(weapon, action) == 0) return BattleAttackReasons.ForMessage(BattleItemUseReasons.NoUsesLeft);
        var open = OpenMedikitTarget(unit, weapon);
        var target = open ?? MedikitTarget(unit, weapon);
        if (target is null) return BattleAttackReasons.ForMessage(BattleAttackReasons.NoOneThere);
        var part = action == BattleMedikitAction.Heal ? bodyPart : BattleUnit.BodyPartTorso;
        return UseMedikitCharge(unit, weapon, target, action, part);
    }

    /// <summary>
    /// The unit the medikit screen was opened on (<c>MedikitState</c> keeps its target while it is open): still that medikit, the unit not dead or removed and with a tile of it at the user's or beside it
    /// (a unit that woke is put there). Null once the screen closed (its last use said it could not go on) or when it no longer applies, and the use line's rules choose again.
    /// </summary>
    private BattleUnit? OpenMedikitTarget(BattleUnit user, BattleItem weapon)
    {
        if (user.MedikitScreen is not { } screen || screen.Item != weapon.Id || UnitById(screen.Target) is not { } target ||
            target.Status is BattleUnitStatus.Dead or BattleUnitStatus.IgnoreMe || RestingPosition(target) is not { } at || user.Position is not { } here)
            return null;
        // The screen is modal: a unit that walked, turned or lived through a turn change since it opened has closed it.
        if (user.MedikitScreenStamp is not { } stamp || stamp.At != here || stamp.Direction != user.Direction || stamp.Turn != Turn * 3 + (int)Side) return null;
        // A big unit's position is its north-west tile, and a big user reaches from each of its tiles.
        return Beside(here.X - at.X) && Beside(here.Y - at.Y) && Math.Abs(at.Z - here.Z) <= 1 ? target : null;

        bool Beside(int from) => from >= -user.ArmorSize && from <= target.ArmorSize;
    }

    private void SetMedikitScreen(BattleUnit user, BattleItem weapon, BattleUnit target)
    {
        user.MedikitScreen = (weapon.Id, target.Id);
        user.MedikitScreenStamp = (user.RequiredPosition, user.Direction, Turn * 3 + (int)Side);
        // The screen keeps the action it was opened with (MedikitState holds the BattleAction, with its skillRules): each use pays the skill's cost.
        user.MedikitScreenSkill = _actionSkill is { } active && active.Unit == user ? active.Skill : null;
    }

    /// <summary>RuleItem::getHitSound, which a medikit plays without a place (<c>TileEngine::medikitUse</c>) and a mind probe at its target (<c>BattlescapeGame::primaryAction</c>).</summary>
    private BattleSound? UseSound(BattleItem item, BattlePosition? at) => SoundAt(DrawSound(item.BattleRule.Presentation.HitSounds), at);

    private static void CloseMedikitScreen(BattleUnit user)
    {
        user.MedikitScreen = null;
        user.MedikitScreenStamp = null;
        user.MedikitScreenSkill = null;
    }

    /// <summary>What <c>MedikitState</c> shows: the target's wounds and the uses left of the medikit.</summary>
    private static BattleMedikitView MedikitScreenView(BattleItem weapon, BattleUnit target) =>
        new(target.Id, weapon.ItemType, [.. target.FatalWounds], weapon.HealQuantity, weapon.StimulantQuantity, weapon.PainKillerQuantity);

    /// <summary>The screen that a unit of the viewer's side has open on a medikit, as it is now.</summary>
    internal BattleMedikitView? OpenMedikit(BattleViewer viewer, int unitId, int itemId)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        return UnitById(unitId) is { IsOut: false } user && user.Faction == viewer.Faction && ItemById(itemId) is { HasRule: true } weapon && weapon.OwnerUnitId == user.Id &&
            OpenMedikitTarget(user, weapon) is { } target ? MedikitScreenView(weapon, target) : null;
    }

    private static int MedikitCharges(BattleItem weapon, BattleMedikitAction action) => action switch
    {
        BattleMedikitAction.Heal => weapon.HealQuantity,
        BattleMedikitAction.Stimulant => weapon.StimulantQuantity,
        _ => weapon.PainKillerQuantity,
    };

    /// <summary>The time units are paid (a use with none to pay, or too few, is refused before anything changes), then the medikit is used and removed when it is spent.</summary>
    private CampaignReason? UseMedikitCharge(BattleUnit user, BattleItem weapon, BattleUnit target, BattleMedikitAction action, int bodyPart)
    {
        var cost = OwnActionCost(BattleActionType.Use, user, weapon);
        var shortfall = cost.Shortfall();
        if (shortfall == BattleActionShortfall.NoAction) return BattleAttackReasons.ActionNotOffered;
        if (shortfall != BattleActionShortfall.None) return BattleAttackReasons.ForMessage(ShortfallMessage(shortfall));
        var place = Events.Count;
        var sound = UseSound(weapon, null);
        user.SpendCost(cost);
        var wasUnconscious = target.Status == BattleUnitStatus.Unconscious;
        var canContinue = MedikitUse(user, weapon, target, action, bodyPart, out var healing);
        // The screen of a normal medikit goes on with the same unit (one that woke stands beside the user now), until a use says it cannot.
        if (canContinue && weapon.BattleRule.Medikit.Type == RuntimeMedikit.Normal) SetMedikitScreen(user, weapon, target);
        else CloseMedikitScreen(user);
        MedikitRemoveIfEmpty(weapon);
        // The use comes before what it changed: the time units, the charge, a unit that woke or died, a spent medikit (ADR 0055).
        Events.Insert(place, new MedikitUsed(user.Id, weapon.Id, target.Id, (BattleMedikitAction)healing.Action, healing.BodyPart, wasUnconscious && target.Status != BattleUnitStatus.Unconscious, canContinue,
            MedikitScreenView(weapon, target))
        { Sound = sound });
        MarkChanged();
        ResolveFalls(raise: true);
        return null;
    }

    /// <summary>TileEngine::medikitRemoveIfEmpty: a consumable medikit with no heals, stimulants or painkillers left leaves the game.</summary>
    internal void MedikitRemoveIfEmpty(BattleItem weapon)
    {
        if (weapon.BattleRule.Consumable && weapon.PainKillerQuantity == 0 && weapon.StimulantQuantity == 0 && weapon.HealQuantity == 0) RemoveItem(weapon);
    }

    /// <summary>
    /// TileEngine::medikitUse: one use of the medikit on the target. The charge is spent first; the target's armor's <c>healUnit</c> script may change the values (action, body part and
    /// recoveries) that the use then applies: painkillers' morale and the share of the lost health that restores it, a stimulant's energy, stun and mana, and a heal's wound and health
    /// (the body part's wound, if it has one, trains the user as an attack's experience mode says). A normal medikit counts the user's statistics and whether the target woke; the
    /// casualties, revivals, infections, lighting and sight follow (<see cref="UpdateGameStateAfterScript"/>). Returns whether the screen goes on: a normal medikit's does not once the target
    /// woke with no wounds left.
    /// </summary>
    internal bool MedikitUse(BattleUnit user, BattleItem weapon, BattleUnit target, BattleMedikitAction original, int bodyPart, out BattleHealing healing)
    {
        var attack = new BattleAttack(BattleActionType.Use, user, weapon, weapon);
        var rule = weapon.BattleRule.Medikit;
        switch (original)
        {
            case BattleMedikitAction.PainKiller: weapon.PainKillerQuantity--; break;
            case BattleMedikitAction.Stimulant: weapon.StimulantQuantity--; break;
            case BattleMedikitAction.Heal: weapon.HealQuantity--; break;
        }

        healing = Hooks.HealUnit(this, attack, target, new BattleHealing((int)original, bodyPart, rule.WoundRecovery, rule.HealthRecovery, rule.EnergyRecovery, rule.StunRecovery,
            rule.ManaRecovery, rule.MoraleRecovery, (int)(rule.PainKillerRecovery * 100f)));
        var action = healing.Action;
        bodyPart = healing.BodyPart;

        // 0 = normal, 1 = heal, 2 = stim, 4 = pain
        if ((action & (int)BattleMedikitAction.PainKiller) != 0) PainKillers(target, healing.MoraleRecovery, healing.PainKillerPercent / 100f);
        if ((action & (int)BattleMedikitAction.Stimulant) != 0) Stimulant(target, healing.EnergyRecovery, healing.StunRecovery, healing.ManaRecovery);
        if ((action & (int)BattleMedikitAction.Heal) != 0)
        {
            // award experience only if healed body part has a fatal wound (to prevent abuse)
            if ((uint)bodyPart < BodyParts && target.FatalWounds[bodyPart] != 0) AwardExperience(attack, target, false);
            HealBodyPart(target, bodyPart, healing.WoundRecovery, healing.HealthRecovery);
        }

        var canContinue = true;
        // normal medikit usage, track statistics
        if (rule.Type == RuntimeMedikit.Normal)
        {
            var statistics = user.Statistics;
            if ((action & (int)BattleMedikitAction.PainKiller) != 0) statistics = statistics with { AppliedPainKill = statistics.AppliedPainKill + 1 };
            if ((action & (int)BattleMedikitAction.Stimulant) != 0) statistics = statistics with { AppliedStimulant = statistics.AppliedStimulant + 1 };
            if ((action & (int)BattleMedikitAction.Heal) != 0) statistics = statistics with { WoundsHealed = statistics.WoundsHealed + 1 };
            if (target.Status == BattleUnitStatus.Unconscious && !target.IsOutThresholdExceeded)
            {
                statistics = target.OriginalFaction switch
                {
                    BattleFaction.Player => statistics with { RevivedSoldier = statistics.RevivedSoldier + 1 },
                    BattleFaction.Hostile => statistics with { RevivedHostile = statistics.RevivedHostile + 1 },
                    _ => statistics with { RevivedNeutral = statistics.RevivedNeutral + 1 },
                };
                // if the unit has revived and has no more wounds, we cannot continue healing
                if (target.FatalWounds.Sum() == 0) canContinue = false;
            }
            user.Statistics = statistics;
        }

        // check for casualties, revive unconscious unit (+ change status), re-calc fov & lighting
        UpdateGameStateAfterScript(attack, user.Position);
        return canContinue;
    }

    /// <summary>TileEngine::updateGameStateAfterScript: the casualties, the units that wake, the infected, then the lighting and sight around the position.</summary>
    internal void UpdateGameStateAfterScript(in BattleAttack attack, BattlePosition? position)
    {
        CheckForCasualties(null, attack);
        ReviveUnconsciousUnits(noTU: true);
        ConvertInfected();
        if (position is { } at)
        {
            // limit area of the following calls to the position
            Field.CalculateLighting(BattleLightLayer.Items, at, 2, true);
            Sight().CalculateFov(at, 1, false);
        }
    }

    /// <summary>BattleUnit::heal: a body part with a wound loses the wounds, and the unit gains the health (never to less than 1 or its current health, nor past its maximum).</summary>
    private static void HealBodyPart(BattleUnit unit, int part, int woundAmount, int healthAmount)
    {
        if ((uint)part >= BodyParts || unit.FatalWounds[part] == 0) return;
        unit.SetFatalWounds(part, Bound(unit.FatalWounds[part] - woundAmount, 0, BaseStatLimit));
        unit.Health = Bound(unit.Health + healthAmount, Math.Min(unit.Health, 1), unit.Stats.Health);
    }

    /// <summary>BattleUnit::painKillers: the lost health's share (the painkillers' strength) restores morale beyond what was restored this way before, then the medikit's morale.</summary>
    private void PainKillers(BattleUnit unit, int moraleAmount, float strength)
    {
        var lostHealth = (int)((unit.Stats.Health - unit.Health) * strength);
        if (lostHealth > unit.MoraleRestored)
        {
            unit.Morale = Math.Min(100, lostHealth - unit.MoraleRestored + unit.Morale);
            unit.MoraleRestored = lostHealth;
        }
        MoraleChange(ArmorOf(unit), unit, moraleAmount);
    }

    /// <summary>BattleUnit::stimulant: energy (to the unit's stamina), less stun and mana (to the unit's mana).</summary>
    private static void Stimulant(BattleUnit unit, int energy, int stun, int mana)
    {
        unit.Energy += energy;
        if (unit.Energy > unit.Stats.Stamina) unit.Energy = unit.Stats.Stamina;
        unit.StunLevel = Math.Max(unit.StunLevel - stun, 0);
        unit.Mana = Bound(unit.Mana + mana, 0, unit.Stats.Mana);
    }

    // ---- the scanner and the mind probe ----

    /// <summary>
    /// A scanner's use line: the time units are spent first, then <c>ScannerView::draw</c>'s blips are listed: every tile within nine tiles of the user, on every level, whose unit has
    /// motion points (a fifth of them, to 5, is the blip's frame). A big unit shows on each tile it covers.
    /// </summary>
    private CampaignReason? UseScanner(BattleUnit user, BattleItem weapon)
    {
        var cost = OwnActionCost(BattleActionType.Use, user, weapon);
        var shortfall = cost.Shortfall();
        if (shortfall == BattleActionShortfall.NoAction) return BattleAttackReasons.ActionNotOffered;
        if (shortfall != BattleActionShortfall.None) return BattleAttackReasons.ForMessage(ShortfallMessage(shortfall));
        var place = Events.Count;
        user.SpendCost(cost);
        var origin = user.RequiredPosition;
        var blips = new List<BattleScanBlip>();
        for (var x = -ScannerReach; x <= ScannerReach; x++)
            for (var y = -ScannerReach; y <= ScannerReach; y++)
                for (var z = 0; z < Map.Height; z++)
                {
                    var at = new BattlePosition(origin.X + x, origin.Y + y, z);
                    if (!Contains(at) || UnitOnTile(Map.TileIndex(at)) is not { MotionPoints: not 0 } unit) continue;
                    var frame = Math.Min(unit.MotionPoints / 5, 5);
                    if (frame < 0) continue;
                    unit.ScannedTurn = Turn;
                    blips.Add(new BattleScanBlip(at, frame));
                }
        Events.Insert(place, new ItemScanned(user.Id, weapon.Id, user.Direction, blips));
        NonTargetUse(user, weapon);
        return null;
    }

    /// <summary>
    /// <c>BattlescapeGame::handleNonTargetAction</c>'s <c>BA_USE</c> branch, which <c>BattlescapeState::think</c> runs once the screen a use line opened has closed: the casualties, the units
    /// that wake (a revival that found no free tile earlier) and the infected, as after a script, with no position to refresh. The port runs it as the screen opens: every use inside a
    /// medikit's screen runs its own pass (<see cref="MedikitUse"/>), so nothing the screen changes waits for the close.
    /// </summary>
    private void NonTargetUse(BattleUnit user, BattleItem weapon)
    {
        UpdateGameStateAfterScript(new BattleAttack(BattleActionType.Use, user, weapon, weapon), null);
        MarkChanged();
        ResolveFalls(raise: true);
    }

    /// <summary>
    /// A mind probe's use line (<c>primaryAction</c>'s branch): a unit of another faction that the player has spotted stands on the tile (else nothing happens), the probe's line of sight is
    /// required (not of an X-COM unit's for a unit that is no hostile one), the time units are spent, and the unit's page is told to the user's side.
    /// </summary>
    private CampaignReason? UseMindProbe(BattleUnit user, BattleItem weapon, BattlePosition target)
    {
        if (!Contains(target)) return BattleShotReasons.TargetOutside;
        if (UnitOnTile(Map.TileIndex(target)) is not { IsOut: false } victim || victim.Faction == user.Faction || !victim.IsVisibleToPlayer(RequiredRules))
            return BattleItemUseReasons.ProbeTargetNotAllowed;
        if (weapon.BattleRule.Combat.LosRequired && !(user.Faction == BattleFaction.Player && victim.Faction != BattleFaction.Hostile) && !Sees(user, victim))
            return BattleAttackReasons.ForMessage("STR_LINE_OF_SIGHT_REQUIRED");
        var cost = OwnActionCost(BattleActionType.Use, user, weapon);
        var shortfall = cost.Shortfall();
        if (shortfall == BattleActionShortfall.NoAction) return BattleAttackReasons.ActionNotOffered;
        if (shortfall != BattleActionShortfall.None) return BattleAttackReasons.ForMessage(ShortfallMessage(shortfall));
        var place = Events.Count;
        user.SpendCost(cost);
        Events.Insert(place, new MindProbed(user.Id, weapon.Id, victim.Id, StatsOf(victim)) { Sound = UseSound(weapon, target) });
        MarkChanged();
        return null;
    }
}

internal sealed partial class BattleUnit
{
    /// <summary>The medikit and the unit its open screen works on (<c>MedikitState</c>'s target); not saved: a loaded battle has no screen open.</summary>
    internal (int Item, int Target)? MedikitScreen { get; set; }

    /// <summary>
    /// Where the user stood, which way it faced and in which turn (turn count and side) when <see cref="MedikitScreen"/> was last set: the real screen is modal (the unit cannot move, turn or end the
    /// turn while it is open), so a screen that outlived any of these is a closed one.
    /// </summary>
    internal (BattlePosition At, int Direction, int Turn)? MedikitScreenStamp { get; set; }

    /// <summary>The skill the open medikit screen was opened by (its uses pay the skill's cost), or null; not saved.</summary>
    internal RuntimeSkillRule? MedikitScreenSkill { get; set; }
}
