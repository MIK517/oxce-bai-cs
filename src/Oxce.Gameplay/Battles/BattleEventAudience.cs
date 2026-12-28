using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The per-viewer filter of the battle's events (Phase 7 branch 6 S2, audit B2; ADR 0037 and the plan's "Hidden information").
/// The sink stamps each event, when it is raised, with the factions that see each unit it names, the faction each owns and, for a
/// change of the map, the factions that know its place; the session asks for the form a viewer may see. An event about a unit the
/// viewer has not spotted is dropped, or leaves its sound and its time in a <see cref="BattleSoundHeard"/> when it has one of them (a death, a strike, a psi attack, a hit, an opened door, a medikit),
/// but for a panic, which X-COM's viewers get with the unit's ID and flight left out (ADR 0042); an impact's voxel and animation show only where the viewer's side sees its tile; a unit an event only mentions (a shooter, a killer, an attacker) the viewer has not spotted is
/// blanked to -1, with its items (a hit on an unseen unit leaves its size to the attacker's side), and a shot shows the voxels of its trajectory over the tiles the viewer's side saw at the stamp (a tile one of
/// its units saw then, not one it explored before), all of them on the viewer's own turn (<c>Map::draw</c> draws the projectile while X-COM is on
/// turn or its tile is visible), so the tile of a shooter no unit of the viewer's side sees stays hidden. What a
/// seen unit of another side has in hand stays hidden: its health, the time units and energy it spent and why it stopped (the
/// reference shows these for the selected own unit only) are blanked, and an event about a unit's own state (selection, reserves,
/// hands, the inventory, a primed item, what a walker spotted, why an attack stopped) reaches the unit's own faction only. A change of
/// the map (a fire, smoke, a part, a door, the items on a tile) reaches the factions that know the tile's floor or the part, as the views show it (<c>Map::draw</c> draws them over a tile X-COM discovered),
/// and what a side sees changed reaches that side only. A blast
/// (an area explosion: the reference's big explosion, which <c>Map::draw</c> shows wherever it is; OXCE draws no screen flash) reaches every
/// viewer, as do the briefing and the battle's start; so does every event this filter has no stamp for and no rule (the campaign's). A battle event with a rule and no stamp
/// is dropped.
/// </summary>
internal static class BattleEventAudience
{
    /// <summary>What a viewer sees of an event's stamp: the unit IDs it sees, the ones its faction owns and whether it knows the place.</summary>
    internal sealed class Viewing(Func<int, bool> sees, Func<int, bool> owns, bool place, BattleViewer? viewer = null, Func<int, bool>? knowsPath = null, bool aiPlays = false)
    {
        /// <summary>
        /// The voxels of a projectile's path whose tiles the viewer's side saw when the shot was stamped (<c>Map::draw</c>'s <c>_projectileInFOV</c>: the side on turn draws the
        /// whole flight, any other viewer the voxels over the tiles its units see); the same list when it saw them all or the stamp has no path.
        /// </summary>
        /// <remarks>Any list with an entry for each voxel is masked the same way.</remarks>
        public IReadOnlyList<T> KnownPath<T>(IReadOnlyList<T> voxels)
        {
            if (knowsPath is null) return voxels;
            List<T>? known = null;
            for (var index = 0; index < voxels.Count; index++)
            {
                if (knowsPath(index))
                {
                    known?.Add(voxels[index]);
                    continue;
                }
                known ??= [.. voxels.Take(index)];
            }
            return known is null ? voxels : known;
        }

        /// <summary>The stretches of a path of so many voxels that <see cref="KnownPath"/> leaves out.</summary>
        public IReadOnlyList<BattleFlightGap> UnseenOf(int voxels)
        {
            var gaps = new List<BattleFlightGap>();
            var (seen, unseen) = (0, 0);
            for (var index = 0; index <= voxels; index++)
            {
                if (index < voxels && knowsPath?.Invoke(index) == false)
                {
                    unseen++;
                    continue;
                }
                if (unseen != 0) gaps.Add(new(seen, unseen));
                (seen, unseen) = (seen + 1, 0);
            }
            return gaps.AsReadOnly();
        }

        /// <summary>
        /// The sound of something that the viewer does not see. In a turn that the AI plays the reference has its camera on the AI's unit, seen or not (<c>handleAI</c>, <c>popState</c>), and hears what the unit does from about the middle;
        /// the port's camera stays where it is, as the place is not told, so the sound has none either (nor what the unit hits far away, which the reference hears from its side). On X-COM's turn both have the player's
        /// own camera, and the sound its column. So they do where a seen unit's shot lands out of sight, as both have the camera on the unit or on what was seen of the flight.
        /// </summary>
        public BattleSound? FromUnseen(BattleSound? sound) => aiPlays && sound is { } heard ? heard with { Across = null } : sound;

        /// <summary>The viewer's faction; null for a viewer of no side.</summary>
        public BattleFaction? Faction => viewer?.Faction;

        /// <summary>The viewer's player slot; -1 for a viewer of no side.</summary>
        public int PlayerSlot => viewer?.PlayerSlot ?? -1;

        /// <summary>The unit ID when the viewer sees the unit (or there is none: below 0), else -1.</summary>
        public int Id(int unitId) => unitId < 0 || sees(unitId) ? unitId : -1;

        /// <summary>Whether the viewer's own faction owns the unit.</summary>
        public bool Owns(int unitId) => unitId >= 0 && owns(unitId);

        /// <summary>Whether the viewer knows the place of a change of the map.</summary>
        public bool Place => place;
    }

    /// <summary>How one event type names units and what a viewer who does not see them gets.</summary>
    private sealed record Rule(Func<ICampaignEvent, int[]> Ids, bool Own, Func<ICampaignEvent, Viewing, ICampaignEvent?> Show);

    private static readonly Dictionary<Type, Rule> Rules = [];

    /// <summary>The events that happen at a place a viewer must know to see them: the tile and the part of it (smoke and fire are drawn with the floor).</summary>
    private static readonly Dictionary<Type, Func<ICampaignEvent, (BattlePosition Tile, BattleTilePart Part)>> Places = new()
    {
        [typeof(TileIgnited)] = static e => (((TileIgnited)e).Position, BattleTilePart.Floor),
        [typeof(TileSmokeChanged)] = static e => (((TileSmokeChanged)e).Position, BattleTilePart.Floor),
        [typeof(TileItemsChanged)] = static e => (((TileItemsChanged)e).Position, BattleTilePart.Floor),
        [typeof(TilePartChanged)] = static e => (((TilePartChanged)e).Position, ((TilePartChanged)e).Part),
        [typeof(TileDoorChanged)] = static e => (((TileDoorChanged)e).Position, ((TileDoorChanged)e).Part),
    };

    /// <summary>
    /// The battle's events that name no unit and no place a viewer must know: every viewer gets them. A blast is one: <c>Map::draw</c> sets
    /// <c>_explosionInFOV</c> for any big explosion (an area blast's, <c>ExplosionBState</c>) wherever it is (<c>setBlastFlash</c> turns the screen flash off).
    /// </summary>
    internal static readonly IReadOnlySet<Type> UnitLess = new HashSet<Type>
    {
        typeof(BattleStarted), typeof(BriefingOpened), typeof(BriefingConfirmed), typeof(BattleSideChanged), typeof(BattleOutcomePending), typeof(MissionDebriefed), typeof(ContainmentManaged), typeof(PrisonsCleaned), typeof(ContainmentDecisionClosed), typeof(ReinforcementsArrived), typeof(EnvironmentalConditionApplied),
        typeof(NextTurnScreenPushed), typeof(BugHuntModeActive), typeof(EndMissionConfirmationAsked), typeof(BattleExploded),
        typeof(BattleSoundHeard),
    };

    /// <summary>The event types with a rule (a unit-naming one).</summary>
    internal static IReadOnlyCollection<Type> Classified => Rules.Keys;

    /// <summary>The event types with a place rule (the changes of the map).</summary>
    internal static IReadOnlyCollection<Type> Placed => Places.Keys;

    /// <summary>Whether the event type has a rule or a place rule (so an event of it must be stamped to be shown).</summary>
    internal static bool IsFiltered(ICampaignEvent battleEvent) => Rules.ContainsKey(battleEvent.GetType()) || Places.ContainsKey(battleEvent.GetType());

    private static void Add<T>(Func<T, int[]> ids, bool own = false, Func<T, Viewing, ICampaignEvent?>? show = null) where T : ICampaignEvent =>
        Rules[typeof(T)] = new Rule(e => ids((T)e), own, (e, view) => show is null ? (view.Id(ids((T)e)[0]) < 0 ? null : e) : show((T)e, view));

    /// <summary>What is left of an event for a viewer that sees nothing of it: its sound and its time, as the reference plays both for a unit or place X-COM does not see; null for none.</summary>
    private static BattleSoundHeard? Heard(Viewing view, BattleSound? sound, BattleSound? then = null, BattleUnseenTime time = default) =>
        sound is null && then is null && time == default ? null : new BattleSoundHeard(view.FromUnseen(sound), view.FromUnseen(then)) { Time = time };

    static BattleEventAudience()
    {
        // Only the target's own side learns what it has left and what it lost. The attacker's side learns how much its hit did, also to a unit it does not see (the hit log), and nothing else of that one.
        Add<UnitHit>(e => [e.UnitId, e.AttackerId], show: (e, v) => v.Id(e.UnitId) < 0 ? v.Owns(e.AttackerId) ? new UnitHit(-1, e.AttackerId, -1, -1) { Size = e.Size } : null
            : v.Owns(e.UnitId) ? e with { AttackerId = v.Id(e.AttackerId) } : e with { AttackerId = v.Id(e.AttackerId), HealthLost = -1, Health = -1 });
        // The side that is fired back at hears of it, whoever does it.
        Add<ReactionFireBegan>(e => [e.UnitId, e.TargetUnitId], show: (e, v) => v.Id(e.UnitId) < 0 && !v.Owns(e.TargetUnitId) ? null : new ReactionFireBegan(v.Id(e.UnitId), v.Id(e.TargetUnitId)));
        Add<UnitDied>(e => [e.UnitId, e.KillerId], show: (e, v) => v.Id(e.UnitId) < 0 ? null : e with { KillerId = v.Id(e.KillerId) });
        Add<UnitKnockedOut>(e => [e.UnitId, e.KillerId], show: (e, v) => v.Id(e.UnitId) < 0 ? null : e with { KillerId = v.Id(e.KillerId) });
        Add<UnitCollapsed>(e => [e.UnitId], show: (e, v) => v.Id(e.UnitId) < 0 ? Heard(v, e.Sound, time: e.Time) : e);
        // Each side keeps the unit it sees: the one it does not see is blanked.
        Add<UnitConverted>(e => [e.UnitId, e.NewUnitId], show: (e, v) => v.Id(e.UnitId) < 0 && v.Id(e.NewUnitId) < 0 ? null : e with { UnitId = v.Id(e.UnitId), NewUnitId = v.Id(e.NewUnitId) });
        Add<UnitIgnited>(e => [e.UnitId]);
        // A shot shows the part of its trajectory over the tiles the viewer's side saw (all of it on the viewer's own turn), whoever fired it; an unseen shooter loses its ID and those
        // of its weapon and ammunition. The look is that of the projectile it saw, with the types of both, which the vapour's scripts need; the sound is heard either way. A roll is written on X-COM's screen, and is the shooter's own side's to know.
        Add<UnitFired>(e => [e.UnitId], show: (e, v) =>
        {
            var path = v.KnownPath(e.Trajectory);
            if (!ReferenceEquals(path, e.Trajectory)) e = e with
            {
                Trajectory = path,
                Covers = v.KnownPath(e.Covers),
                Look = path.Count == 0 ? null : e.Look,
                Gaps = v.UnseenOf(e.Trajectory.Count),
                Unseen = path.Count == 0 && e.Look is { } look ? new(look.AmmoSpeed, look.WeaponSpeed, look.ItemType.Length != 0, look.Instant, look.CameraFollows) : null
            };
            if (e.Roll is not null && v.Faction != BattleFaction.Player && !v.Owns(e.UnitId)) e = e with { Roll = null };
            if (v.Id(e.UnitId) < 0 && e.Gaps is [.., var last] && last.After == path.Count) e = e with { LandingSound = v.FromUnseen(e.LandingSound) };
            return v.Id(e.UnitId) < 0 ? e with { UnitId = -1, ItemId = -1, AmmoItemId = -1, FireSound = v.FromUnseen(e.FireSound) } : e;
        });
        // A pellet's hit is seen on a tile the viewer's side sees, whoever fired it and whoever's turn it is (_explosionInFOV asks for the tile alone, not for X-COM's turn as _projectileInFOV does).
        Add<UnitPelletLanded>(e => [e.UnitId], show: (e, v) => v.KnownPath([e.Voxel]).Count == 0 ? null
            : v.Id(e.UnitId) < 0 ? e with { UnitId = -1, ItemId = -1, AmmoItemId = -1 } : e);
        // So is any other hit, whose sound is heard from any tile, and from its place when the attacker is seen.
        Add<AttackLanded>(e => [e.UnitId], show: (e, v) =>
        {
            if (v.KnownPath([e.Voxel]).Count != 0) return v.Id(e.UnitId) < 0 ? e with { UnitId = -1, ItemId = -1, AmmoItemId = -1 } : e;
            var heard = Heard(v, e.Sound, time: BattleUnseenTime.Of(e.Look));
            return heard is null || v.Id(e.UnitId) < 0 ? heard : heard with { Sound = e.Sound };
        });
        // Why an attack stopped is the attacker's own side's message (popState warns the player's side only).
        Add<UnitAttackStopped>(e => [e.UnitId], own: true);
        Add<UnitCloseQuartersFailed>(e => [e.UnitId, e.DefenderId], show: (e, v) => v.Id(e.UnitId) < 0 ? null
            : v.Owns(e.DefenderId) ? e with { DefenderId = v.Id(e.DefenderId) } : e with { DefenderId = v.Id(e.DefenderId), DefenderTimeUnitsSpent = 0, DefenderEnergySpent = 0 });
        Add<UnitMeleeAttacked>(e => [e.UnitId, e.TargetUnitId], show: (e, v) =>
        {
            var attacker = v.Id(e.UnitId);
            var target = v.Id(e.TargetUnitId);
            var seen = e.Voxel is not { } voxel || v.KnownPath([voxel]).Count != 0;
            // A strike on an unseen tile that nobody the viewer sees took part in is only heard; one side seen shows that side only, and the place and animation show where its tile is seen.
            if (attacker < 0 && target < 0 && !seen) return Heard(v, e.Sound, e.HitSound, BattleUnseenTime.Of(e.Look));
            if (!seen) e = e with { Voxel = null, Look = null, Time = BattleUnseenTime.Of(e.Look) };
            return attacker < 0 ? e with { UnitId = -1, ItemId = -1, TargetUnitId = target } : e with { TargetUnitId = target };
        });
        Add<UnitPsiAttacked>(e => [e.UnitId, e.TargetUnitId], show: (e, v) =>
        {
            var attacker = v.Id(e.UnitId);
            var target = v.Id(e.TargetUnitId);
            var seen = e.Voxel is not { } voxel || v.KnownPath([voxel]).Count != 0;
            if (attacker < 0 && target < 0 && (!seen || e.Look is null)) return Heard(v, e.Sound, time: e.Voxel is null ? default : BattleUnseenTime.Of(e.Look));
            if (!seen) e = e with { Voxel = null, Look = null, Time = BattleUnseenTime.Of(e.Look) };
            return attacker < 0 ? e with { UnitId = -1, ItemId = -1, TargetUnitId = target } : e with { TargetUnitId = target };
        });
        // The medikit's screen, the scanner's blips and the mind probe's page are the user's own side's: what the others learn is that a medikit was used (a seen healer, a target they see).
        Add<MedikitOpened>(e => [e.UnitId], own: true);
        Add<ItemScanned>(e => [e.UnitId], own: true);
        Add<MindProbed>(e => [e.UnitId], own: true);
        // A chosen skill is the user's own side's (the action it goes on to shows as that action's own events).
        Add<SkillUsed>(e => [e.UnitId], own: true);
        Add<MedikitUsed>(e => [e.UnitId, e.TargetUnitId], show: (e, v) => v.Id(e.UnitId) < 0 ? Heard(v, e.Sound) : e with { TargetUnitId = v.Id(e.TargetUnitId), Screen = v.Owns(e.UnitId) ? e.Screen : null });
        // A charge is heard whether the unit is seen or not.
        Add<UnitCried>(e => [e.UnitId], show: (e, v) => v.Id(e.UnitId) < 0 ? Heard(v, e.Sound) : e);
        // Which unit the AI is at is for who sees it; that it plays, and how far it is, is everyone's (Map::draw, Map::refreshAIProgress).
        Add<AiUnitSelected>(e => [e.UnitId], show: (e, v) => v.Id(e.UnitId) < 0 ? e with { UnitId = -1, Centers = false } : e);
        // A unit that changed sides shows to the viewers that see it; the one that controls it only when seen too.
        Add<UnitMindControlled>(e => [e.UnitId, e.ControllerUnitId], show: (e, v) => v.Id(e.UnitId) < 0 ? null : e with { ControllerUnitId = v.Id(e.ControllerUnitId) });
        // A seen walk, turn or kneel shows the movement; the time units and energy it cost and why it stopped are its own side's.
        Add<UnitStepped>(e => [e.UnitId], show: (e, v) => v.Id(e.UnitId) < 0 ? null : v.Owns(e.UnitId) ? e : e with { TimeUnitsSpent = 0, EnergySpent = 0 });
        Add<UnitWalkTurned>(e => [e.UnitId], show: (e, v) => v.Id(e.UnitId) < 0 ? null : v.Owns(e.UnitId) ? e : e with { TimeUnitsSpent = 0 });
        Add<UnitWalkOpenedDoor>(e => [e.UnitId], show: (e, v) => v.Id(e.UnitId) < 0 ? Heard(v, e.Sound) : v.Owns(e.UnitId) ? e : e with { TimeUnitsSpent = 0 });
        Add<UnitTurned>(e => [e.UnitId], show: (e, v) => v.Id(e.UnitId) < 0 ? Heard(v, e.Sound) : v.Owns(e.UnitId) ? e : e with { TimeUnitsSpent = 0, Stop = BattleTurnStop.Arrived, Result = "" });
        // A message a script flashed is shown on X-COM's screen, the only one the reference has: it names no unit, and the viewers of the other sides never get it.
        Add<BattleMessageFlashed>(_ => [], show: (e, v) => v.Faction == BattleFaction.Player ? e : null);
        Add<PersonalLightToggled>(_ => [], show: (e, v) => v.Faction == BattleFaction.Player ? e : null);
        // What a side sees is its own; the units in it are that side's view, so none is named here.
        Add<BattleSightChanged>(_ => [], show: (e, v) => v.Faction == e.Side ? e : null);
        Add<BattleDarkTerrainChanged>(_ => [], show: (e, v) => v.Faction == e.Side ? e : null);
        // So are the items it is shown, whose values the other sides are not.
        Add<BattleItemsChanged>(_ => [], show: (e, v) => v.Faction == e.Side ? e : null);
        // And the units it is shown, with the numbers of its own alone.
        Add<BattleUnitsChanged>(_ => [], show: (e, v) => v.Faction == e.Side ? e : null);
        Add<BattleScriptValuesChanged>(_ => [], show: (e, v) => v.Faction == e.Side ? e : null);
        Add<UnitSpawned>(e => [e.UnitId]);
        Add<UnitRevived>(e => [e.UnitId]);
        Add<UnitFell>(e => [e.UnitId]);
        Add<UnitWalkEnded>(e => [e.UnitId], show: (e, v) => v.Id(e.UnitId) < 0 ? null
            // (The rest of the way may lead over tiles that the side does not know: only the player who walks the unit gets it, ADR 0055.)
            : v.Owns(e.UnitId) ? e.Rest is { } rest && rest.PlayerSlot != v.PlayerSlot ? e with { Rest = null } : e
            : e with { Stop = BattleWalkStop.Arrived, Steps = 0, TimeUnitsSpent = 0, EnergySpent = 0, Result = "", Rest = null });
        // handlePanickingUnit shows every unit's infobox on X-COM's screen, seen or not, with the camera where it stands (ADR 0042, "The panic message"); noAlienPanicMessages, which
        // hides the unseen ones, is the client's. The reference tells nothing more of an unseen unit: neither which it is nor that it flees. Another side's viewer gets the units it sees.
        Add<UnitPanicked>(e => [e.UnitId], show: (e, v) => v.Id(e.UnitId) >= 0 ? e
            : v.Faction != BattleFaction.Player ? null : e with { UnitId = e.UnitType.Length == 0 ? e.UnitId : -1, Flees = false, Seen = false });
        // The notices of X-COM's own casualties are its screen's, whoever controls the unit.
        Add<PsiAttackNoticed>(_ => [], show: (e, v) => v.Faction == BattleFaction.Player ? e : null);
        Add<UnitCasualtyNoticed>(e => [e.UnitId], show: (e, v) => v.Faction == BattleFaction.Player ? e : null);
        Add<UnitKneeled>(e => [e.UnitId], show: (e, v) => v.Id(e.UnitId) < 0 ? null : v.Owns(e.UnitId) ? e : e with { TimeUnitsSpent = 0 });
        // What the unit's own side knows or decided: the viewer's other factions never get it.
        Add<UnitsSpotted>(e => [e.UnitId], own: true);
        Add<ItemPrimed>(e => [e.UnitId], own: true);
        Add<ItemUnprimed>(e => [e.UnitId], own: true);
        Add<InventoryItemMoved>(e => [e.UnitId], own: true);
        Add<InventoryAmmoLoaded>(e => [e.UnitId], own: true);
        Add<HandKeyStopped>(e => [e.UnitId], own: true);
        Add<InventoryItemUnloaded>(e => [e.UnitId], own: true);
        Add<InventoryCleared>(e => [e.UnitId], own: true);
        Add<InventoryAutoEquipped>(e => [e.UnitId], own: true);
        Add<InventoryLayoutApplied>(e => [e.UnitId], own: true);
        Add<SoldierRenamed>(e => [e.UnitId], own: true);
        Add<GlobalInventoryLayoutSaved>(e => [e.UnitId], own: true);
        Add<PersonalInventoryLayoutSaved>(e => [e.UnitId], own: true);
        Add<HandForReactionsChanged>(e => [e.UnitId], own: true);
        Add<ActiveHandChanged>(e => [e.UnitId], own: true);
        Add<TimeUnitReserveChanged>(e => [e.UnitId], own: true);
        Add<NameDisplayChanged>(e => [e.UnitId], own: true);
        Add<UnitMarked>(e => [e.UnitId], own: true);
        Add<TimeUnitsCleared>(e => [e.UnitId], own: true);
        Add<UnitSelected>(e => [e.UnitId], own: true);
        Add<AiActionStopped>(e => [e.UnitId], own: true);
        Add<UnitAutoCombatChanged>(e => [e.UnitId], own: true);
        // A switch and the end of the units it plays are its player's alone.
        Add<AutoCombatFinished>(_ => [], show: (e, v) => v.Faction == BattleFaction.Player && v.PlayerSlot == e.PlayerSlot ? e : null);
        Add<AutoCombatChanged>(_ => [], show: (e, v) => v.Faction == BattleFaction.Player && v.PlayerSlot == e.PlayerSlot ? e : null);
        Add<UnitSkipped>(e => [e.UnitId, e.SelectedUnitId], own: true);
        // The first turn starts for everyone; which unit the player has selected and how many soldiers' layouts the closing inventory saved are its own side's (-1 stays "no unit").
        Add<BattleFirstTurnStarted>(e => [e.SelectedUnitId], show: (e, v) =>
        {
            var layouts = v.Faction == BattleFaction.Player ? e.LayoutsSaved : 0;
            return v.Owns(e.SelectedUnitId) && layouts == e.LayoutsSaved ? e : e with { SelectedUnitId = v.Owns(e.SelectedUnitId) ? e.SelectedUnitId : -1, LayoutsSaved = layouts };
        });
    }

    /// <summary>The unit IDs an event names and whether only their own faction hears it; null for an event with no rule.</summary>
    internal static (int[] Ids, bool Own)? Named(ICampaignEvent battleEvent) =>
        Rules.TryGetValue(battleEvent.GetType(), out var rule) ? (rule.Ids(battleEvent), rule.Own) : null;

    /// <summary>The voxels a projectile flew over (a shot's, a throw's or a launch leg's trajectory), or the one a hit is drawn at; null for an event with none.</summary>
    internal static IReadOnlyList<BattlePosition>? PathOf(ICampaignEvent battleEvent) => battleEvent switch
    {
        UnitFired fired => fired.Trajectory,
        UnitPelletLanded pellet => [pellet.Voxel],
        AttackLanded landed => [landed.Voxel],
        UnitMeleeAttacked { Voxel: { } voxel } => [voxel],
        UnitPsiAttacked { Voxel: { } voxel } => [voxel],
        _ => null,
    };

    /// <summary>The place a change of the map happens at; null for an event with no place rule.</summary>
    internal static (BattlePosition Tile, BattleTilePart Part)? PlaceOf(ICampaignEvent battleEvent) =>
        Places.TryGetValue(battleEvent.GetType(), out var place) ? place(battleEvent) : null;

    /// <summary>
    /// The event as a viewer may see it, or null when it is dropped. An event with no rule passes whole; a place event is dropped
    /// when the viewer does not know its tile.
    /// </summary>
    internal static ICampaignEvent? Show(ICampaignEvent battleEvent, Viewing view)
    {
        if (Places.ContainsKey(battleEvent.GetType())) return view.Place ? battleEvent : null;
        if (!Rules.TryGetValue(battleEvent.GetType(), out var rule)) return battleEvent;
        return rule.Show(battleEvent, view);
    }
}

/// <summary>
/// What an event's stamp holds, taken when the event was raised: a bit per <see cref="BattleFaction"/> for the factions that see each
/// unit the event names, the faction each of them belongs to, the factions that know the place of a change of the map, and for a shot or an impact the factions that saw the tile of
/// each voxel of its path (an impact's is the one voxel it is drawn at).
/// </summary>
internal sealed class BattleEventStamp(IReadOnlyDictionary<int, byte> masks, IReadOnlyDictionary<int, byte> owners, byte place = 0, byte[]? path = null, bool aiPlays = false)
{
    /// <summary>Whether it happened in a turn that the AI plays for a whole side.</summary>
    public bool AiPlays => aiPlays;

    /// <summary>Whether the stamp holds a path (a shot's, or an impact's one voxel).</summary>
    public bool HasPath => path is not null;

    /// <summary>Whether the faction saw the tile of the path's voxel at <paramref name="index"/> (the side on turn always, for a shot).</summary>
    public bool KnowsPath(int index, BattleFaction faction) => path is not null && (uint)index < (uint)path.Length && (path[index] & (1 << (int)faction)) != 0;

    public bool Sees(int unitId, BattleFaction faction) => masks.TryGetValue(unitId, out var mask) && (mask & (1 << (int)faction)) != 0;

    public bool Owns(int unitId, BattleFaction faction) => owners.TryGetValue(unitId, out var mask) && (mask & (1 << (int)faction)) != 0;

    public bool KnowsPlace(BattleFaction faction) => (place & (1 << (int)faction)) != 0;
}
