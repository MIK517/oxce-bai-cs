using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// A battlescape client's view of the battle (Phase 7 branch 3 S5): what the battle's queries answer for its viewer, its own
/// selection and its camera. It decides nothing: every change of the battle is a command, every fact comes from a query, and the
/// selection, the legal actions and the visible tiles are the rules' (ADR 0037, ADR 0038).
/// </summary>
public sealed class BattleViewModel
{
    private readonly ICampaignCommandTarget _commands;
    private readonly IBattlePlayerQueries _queries;
    private readonly PresentationRevisionGate _gate = new();
    private int? _selected;
    private int _levelRead = -1;
    private (int X, int Y)? _previewTile;
    private bool _previewDirty;
    private bool _showReachable;

    public BattleViewModel(ICampaignCommandTarget commands, IBattlePlayerQueries queries)
    {
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        _queries = queries ?? throw new ArgumentNullException(nameof(queries));
    }

    /// <summary>Whose view the queries answer for, fixed by the session from the player's controller slots (a player with none shows the local side's).</summary>
    public BattleViewer Viewer => _queries.Viewer ?? BattleViewer.LocalPlayer;

    public BattleCamera Camera { get; } = new();

    /// <summary>The battle as the viewer sees it, or null while there is none.</summary>
    public BattleOverview? Overview { get; private set; }

    public BattleSelectionView? Selection { get; private set; }

    /// <summary>The level at the camera's view level, with the tiles the viewer may see.</summary>
    public BattleLevelView? Level { get; private set; }

    /// <summary>The viewer's selected unit (this client's own: another player's selection never moves it), or null.</summary>
    public int? SelectedUnitId => _selected;

    public BattleUnitInfo? SelectedUnit { get; private set; }

    public BattleLegalActions? Actions { get; private set; }

    /// <summary>
    /// The path to the previewed tile (<see cref="Preview"/>) at the camera's level, as the rules answer for this viewer; null with no preview, no
    /// selection or a tile the viewer has not discovered. A path that does not exist is a view with no steps and its reason.
    /// </summary>
    public BattlePathView? Path { get; private set; }

    /// <summary>The discovered tiles the selected unit can reach, while <see cref="ShowReachable"/> is on.</summary>
    public BattleReachableView? Reachable { get; private set; }

    /// <summary>Whether the reachable tiles are asked for and shown.</summary>
    public bool ShowReachable
    {
        get => _showReachable;
        set
        {
            _showReachable = value;
            _previewDirty = true;
        }
    }

    /// <summary>The action menu of the weapon in the hand the player opened (<c>ActionMenuState</c>), or null while none is open.</summary>
    public BattleAimMenuView? Menu { get; private set; }

    /// <summary>The weapon and the action being aimed (<c>BattleAction::targeting</c>): null while the player is not aiming.</summary>
    public (int ItemId, BattleAimKind Kind)? Aiming { get; private set; }

    /// <summary>What aiming at the tile under the pointer shows (the cursor's accuracy and the checks of <c>ProjectileFlyBState</c>), or null.</summary>
    public BattleAimView? Aim { get; private set; }

    /// <summary>The waypoints of a launch, in order (<c>BattleAction::waypoints</c>).</summary>
    public IReadOnlyList<BattlePosition> Waypoints => _waypoints;

    /// <summary>The turns a primed item's fuse is set to (the prime grenade menu's buttons, 0 to 23), used by the menu's priming line and by a priming skill; -1 once that menu was closed without a choice (<c>BattleAction::value</c>).</summary>
    public int PrimeTurns { get; set; }

    private readonly List<BattlePosition> _waypoints = [];
    private (int X, int Y, bool Force)? _aimTile;
    private int _maxWaypoints, _sprayMax, _skillUnit;

    /// <summary>Whether the host may still keep the aim of the last skill chosen (set with the client's skill aim, cleared when the client ends it at the host).</summary>
    private bool _hostSkillAim;
    private bool _spraying;

    /// <summary>The hand and special buttons' middle click (Ufopaedia), refused by owner.</summary>
    public const string UfopaediaCode = "battle.ufopaedia-unsupported (Phase 8)";

    /// <summary>The skills menu (<c>SkillMenuState</c>) of the selected soldier while it is open, or null.</summary>
    public BattleSkillMenuView? SkillMenu { get; private set; }

    /// <summary>The skill whose action is being aimed (<c>BattleAction::skillRules</c>): its attack carries it so the rules pay the skill's cost. Empty for a weapon's own action.</summary>
    public string AimingSkill { get; private set; } = "";

    /// <summary>
    /// The aim is one the rules answered a skill with while another aim was in progress whose click only turns the unit (<see cref="SkillUsed.TurnOnly"/>: a hit, medikit, scanner or priming skill,
    /// or a shot or other skill whose time units fell short: its result is shown and targeting stays on). The host keeps the aim and whether its action is none.
    /// </summary>
    private bool _turnOnly;

    /// <summary>The result that a skill's choice left in the action (<c>BattleAction::result</c>), with which every state of that action ends, or "".</summary>
    private string _aimResult = "";

    /// <summary>The events of the last command that ran (empty after a refusal): what the screen replays.</summary>
    public IReadOnlyList<ICampaignEvent> LastEvents { get; private set; } = [];

    /// <summary>The refusal code of the last command, or "".</summary>
    public string Message
    {
        get;
        private set => (field, MessageKey) = (value, "");
    } = "";

    /// <summary>The reference's language key of that refusal (its result), or "" where the reference says nothing.</summary>
    public string MessageKey { get; private set; } = "";

    private void Refused(CampaignCommandResult result)
    {
        var blocked = result.Events.OfType<CampaignActionBlocked>().FirstOrDefault();
        Message = blocked?.Code ?? "";
        MessageKey = blocked?.TextKey ?? "";
    }

    /// <summary>What is aimed as the map's cursor asks for it (<c>BattlescapeGame::getCurrentAction</c>), or null.</summary>
    internal BattleCursorAim? CursorAim => Aiming is var (item, kind) && _selected is { } unit ? new(unit, item, kind, _spraying, AimingSkill) : null;

    /// <summary>Forgets what the client held of the battle it showed (another battle follows, the next stage): the selection and the revision gate.</summary>
    public void Forget()
    {
        _gate.Reset();
        _selected = null;
        CancelAim();
    }

    /// <summary>
    /// Reads the queries again when the battle changed (its revision), or the camera's level did. Returns true when anything
    /// was read, so a screen knows to draw.
    /// </summary>
    public bool Refresh()
    {
        // A background command runs (ADR 0043): nothing reads the battle, and the last view, selection and aim stay.
        if (_queries.Busy) return false;
        var overview = _queries.QueryBattle();
        if (overview is null)
        {
            var had = Overview is not null;
            Overview = null;
            (Selection, Level, SelectedUnit, Actions, _selected, Path, Reachable) = (null, null, null, null, null, null, null);
            CancelAim();
            _gate.Reset();
            return had;
        }
        var changed = _gate.TryAccept(overview.Revision);
        if (!changed && Camera.ViewLevel == _levelRead && !_previewDirty) return false;
        Overview = overview;
        Camera.SetMap(overview.Width, overview.Length, overview.Height);
        Selection = _queries.QuerySelection();
        // The client keeps its own selection while the unit is still the viewer's; otherwise it follows the saved one.
        if (_selected is not { } own || _queries.QueryUnitInfo(own) is null) _selected = Selection?.SelectedUnitId;
        SelectedUnit = _selected is { } id ? _queries.QueryUnitInfo(id) : null;
        Actions = _selected is { } unit ? _queries.QueryLegalActions(unit) : null;
        _levelRead = Camera.ViewLevel;
        Level = _queries.QueryLevel(Camera.ViewLevel);
        // The preview and the reachable tiles are the rules' answers for the selected unit now; a new revision or level asks again.
        // No path preview while an action is aimed (ActionMenuState::btnActionMenuItemClick removes it, and targeting draws none).
        Path = Aiming is null && _selected is { } walker && _previewTile is var (x, y) ? _queries.QueryPath(walker, new BattlePosition(x, y, Camera.ViewLevel)) : null;
        Reachable = _showReachable && _selected is { } reacher ? _queries.QueryReachable(reacher) : null;
        _previewDirty = false;
        // An aim belongs to the unit and weapon it was opened for: another selection, or a weapon that left the hand, ends it.
        // A skill's weapon is found wherever the soldier carries it, so only the unit binds a skill's menu or aim.
        if (AimingSkill.Length != 0 || SkillMenu is not null)
        {
            if (SelectedUnit is null || SelectedUnit.UnitId != (SkillMenu?.UnitId ?? _skillUnit)) CancelAim();
        }
        else if ((Aiming?.ItemId ?? Menu?.ItemId) is { } weapon && (SelectedUnit is null || SelectedUnit.UnitId != (Menu?.UnitId ?? SelectedUnit.UnitId) ||
                SelectedUnit.RightHand?.ItemId != weapon && SelectedUnit.LeftHand?.ItemId != weapon && SelectedUnit.SpecialWeaponIds?.Contains(weapon) != true)) CancelAim();
        Aim = Aiming is { Kind: not (BattleAimKind.Launch or BattleAimKind.Hit) } aiming && !_turnOnly && _aimTile is var (ax, ay, force) && _selected is { } shooter
            ? _queries.QueryAim(shooter, aiming.ItemId, aiming.Kind, new BattlePosition(ax, ay, Camera.ViewLevel), force, AimingSkill)
            : null;
        return true;
    }

    /// <summary>
    /// The hand buttons (<c>btnLeftHandItemClick</c>, <c>btnRightHandItemClick</c>): an aim in progress is cancelled instead (the touch concession; a launch loses its last waypoint); else
    /// the clicked hand becomes the unit's active hand, and the left click opens the action menu of the item in it (an empty hand opens the menu of the special weapon that uses an empty hand,
    /// and nothing when there is none). The right click toggles the hand for reactions (<paramref name="ctrl"/> disables its reactions instead) and the middle one opens the item's Ufopaedia page, which
    /// is refused by name. <paramref name="button"/> is 1, 2 or 3. True when the menu opened or the reaction hand was toggled.
    /// </summary>
    public bool OpenMenu(bool rightHand, int button = 1, bool ctrl = false)
    {
        Refresh();
        Message = "";
        if (Aiming is not null)
        {
            CancelLast();
            return false;
        }
        CancelAim();
        if (SelectedUnit is not { } unit) return false;
        var result = _commands.Execute(new SetActiveHand(unit.UnitId, rightHand));
        Refused(result);
        if (Message.Length != 0) return false;
        _gate.Reset();
        Refresh();
        if (button == 3)
        {
            var toggled = _commands.Execute(new ToggleHandForReactions(unit.UnitId, rightHand, ctrl));
            Refused(toggled);
            _gate.Reset();
            Refresh();
            return Message.Length == 0;
        }
        return OpenItemMenu(unit, (rightHand ? unit.RightHand : unit.LeftHand) ?? unit.EmptyHandItem, button == 2);
    }

    /// <summary>
    /// The special-weapon button (<c>btnSpecialClick</c>): an aim in progress is cancelled instead (a launch loses its last waypoint, as with the hand buttons); an open menu is closed first, as the hand buttons do; else the menu of the unit's special icon weapon opens (the middle click is its Ufopaedia page).
    /// A unit with none does nothing, but for the skills menu the reference's button falls back on (<see cref="OpenSkills"/>) for a soldier whose rules list a skill.
    /// </summary>
    public bool OpenSpecialMenu(bool middle = false)
    {
        Refresh();
        Message = "";
        if (Aiming is not null)
        {
            CancelLast();
            return false;
        }
        CancelAim();
        if (SelectedUnit is not { } unit) return false;
        if (unit.SpecialIconItem is null) return unit.HasSkills && OpenSkills();
        return OpenItemMenu(unit, unit.SpecialIconItem, middle);
    }

    /// <summary>
    /// The skills button (<c>btnSkillsClick</c> only pops <c>SkillMenuState</c>, whose constructor restores the action it found: an aim in progress stays and is the one that goes on when the menu
    /// is dismissed with <see cref="CloseSkillMenu"/>); the soldier's skill menu opens as the rules answer it. False when the unit is no soldier of this side on turn or lists no skill the menu offers.
    /// </summary>
    public bool OpenSkills()
    {
        Refresh();
        Message = "";
        if (SelectedUnit is not { HasSkills: true } unit) return false;
        SkillMenu = _queries.QuerySkillMenu(unit.UnitId);
        _skillUnit = unit.UnitId;
        return SkillMenu is not null;
    }

    /// <summary>Dismisses the skill menu without a choice: the aim that was in progress when it opened goes on.</summary>
    public void CloseSkillMenu() => SkillMenu = null;

    /// <summary>
    /// A line of the skill menu (<c>SkillMenuState::btnActionMenuItemClick</c>): the rules run the skill's choice (<see cref="UseSkill"/>). A skill whose action the weapon would aim (or turns the unit
    /// towards a tile: the turn, walk, kneel, rethink and close quarters modes) starts the aim of that action
    /// (the weapon its choice found, the skill named in the attack), a hit is struck at once, and one with no aim ends with its events (a medikit or scanner use, a priming or unpriming, a script's answer). A refusal leaves the menu closed
    /// and says why.
    /// </summary>
    public bool ChooseSkill(string skillId)
    {
        if (SkillMenu is not { } menu || menu.Items.All(item => item.SkillId != skillId)) return false;
        // The choice replaces the action that was in progress (SkillMenuState::btnActionMenuItemClick sets the action's type, weapon and skill anew).
        // An aim in progress is targeting still: a priming skill then leaves handleNonTargetAction doing nothing and the aim goes on as one of the prime kind, whose click only turns the unit.
        var aiming = Aiming is not null;
        CancelAim();
        Message = "";
        LastEvents = [];
        // A priming skill primes with the value the current action last held (the prime grenade menu's choice, which the client keeps as PrimeTurns).
        var result = _commands.Execute(new UseSkill(menu.UnitId, skillId, PrimeTurns, aiming));
        Refused(result);
        if (Message.Length != 0) return false;
        LastEvents = result.Events;
        _gate.Reset();
        Refresh();
        var used = result.Events.OfType<SkillUsed>().LastOrDefault();
        // A script that paid and could not go on answers in the event (STR_SKILL_NEEDS_ITEM), and so does a skill chosen during an aim that the rules could not carry out (the aim goes on).
        if (used is { Message.Length: > 0 })
        {
            Message = used.Message;
            MessageKey = used.Message;
        }
        if (used is not { Kind: { } kind, ItemId: >= 0 and var itemId }) return true;
        if (kind == BattleAimKind.Hit && !aiming) return SendAction(new Attack(menu.UnitId, itemId, kind, Skill: skillId));
        AimSkill(menu.UnitId, kind, skillId, used);
        // The rules say when targeting stays set with a click that only turns the unit (a hit, medikit or scanner chosen during an aim, or a result that left the aim on).
        _turnOnly = used.TurnOnly;
        return true;
    }

    /// <summary>The aim of a skill's action (<c>BattleAction::targeting</c> with <c>skillRules</c>): the weapon's waypoint limits are the ones the rules named in the choice (the weapon may be carried outside the hands).</summary>
    private void AimSkill(int unitId, BattleAimKind kind, string skillId, SkillUsed used)
    {
        Aiming = (used.ItemId, kind);
        AimingSkill = skillId;
        _hostSkillAim = true;
        _turnOnly = false;
        _aimResult = used.Message;
        _skillUnit = unitId;
        Path = null;
        _waypoints.Clear();
        (_maxWaypoints, _sprayMax, _spraying) = (used.Waypoints, used.SprayWaypoints, false);
    }

    /// <summary>
    /// The psi button (<c>BattlescapeGame::psiButtonAction</c>): the unit's psi amp starts aiming its panic, or its own use when the panic costs nothing. Nothing happens while a launch has waypoints (a
    /// misclick), without a selected unit with the button, or with an open menu in the way. True when the aim started.
    /// </summary>
    public bool PsiButton()
    {
        Refresh();
        Message = "";
        if (_waypoints.Count != 0 || SelectedUnit?.PsiButton is not { } psi) return false;
        EndHostSkillAim();
        CancelAim();
        Aiming = (psi.ItemId, psi.Kind);
        Path = null;
        return true;
    }

    /// <summary><c>handleItemClick</c>: nothing for no item, the Ufopaedia refusal for a middle click, else the item's action menu.</summary>
    private bool OpenItemMenu(BattleUnitInfo unit, BattleTileItemView? shown, bool middle)
    {
        if (shown is not { } item) return false;
        if (middle)
        {
            Message = UfopaediaCode;
            return false;
        }
        Menu = _queries.QueryAimMenu(unit.UnitId, item.ItemId);
        return Menu is not null;
    }

    /// <summary>
    /// A line of the open menu (<c>ActionMenuState::btnActionMenuItemClick</c>): a priming line, a hit and a medikit's or scanner's use act at once, the other lines start aiming. The launch line checks the time units
    /// and the ammunition first and refuses at once, as the menu does. <paramref name="alt"/> is the Alt key of the click or key that chose the line (a hit reads it).
    /// </summary>
    public bool Choose(BattleAimKind kind, bool alt = false)
    {
        if (Menu is not { } menu || menu.Items.All(item => item.Kind != kind)) return false;
        Menu = null;
        // The menu's action replaces the current action (ActionMenuState sets it anew): a skill's aim the host still keeps ends with it, whatever ended the client's.
        if (_hostSkillAim) EndHostSkillAim(true);
        switch (kind)
        {
            case BattleAimKind.Prime:
                // ActionMenuState::btnActionMenuItemClick: a weapon with a settable fuse asks the prime grenade menu (the client's turns); any other sets the action's value to its default fuse, which a
                // priming skill then uses.
                // The value is set once the research and use checks passed (handleAction's BA_PRIME branch) and the time units are paid after: a prime refused for what it costs still leaves it, one
                // refused by a check before it leaves it as it was.
                var primed = SendAction(new PrimeItem(menu.UnitId, menu.ItemId, menu.FuseSettable ? Math.Clamp(PrimeTurns, 0, 23) : 0));
                if (!menu.FuseSettable && (primed || MessageKey.StartsWith("STR_NOT_ENOUGH_", StringComparison.Ordinal))) PrimeTurns = menu.FuseDefault;
                return primed;
            case BattleAimKind.Unprime: return SendAction(new UnprimeItem(menu.UnitId, menu.ItemId));
            case BattleAimKind.Hit: return SendAction(new Attack(menu.UnitId, menu.ItemId, BattleAimKind.Hit, alt));
            // A medikit's and a scanner's use line takes no target (ActionMenuState::handleAction uses it at once); the psi lines and a mind probe's aim at a unit.
            case BattleAimKind.Use when !menu.UseAims: return SendAction(new Attack(menu.UnitId, menu.ItemId, BattleAimKind.Use));
            case BattleAimKind.Launch when menu.LaunchRefusal.Length != 0:
                Message = menu.LaunchRefusal;
                MessageKey = menu.LaunchRefusalKey;
                return false;
        }
        Aiming = (menu.ItemId, kind);
        Message = "";
        // btnActionMenuItemClick removes the path preview.
        Path = null;
        _waypoints.Clear();
        (_maxWaypoints, _sprayMax, _spraying) = (menu.Waypoints, menu.SprayWaypoints, false);
        return true;
    }

    /// <summary>Closes the menu and ends the aim and its waypoints (<c>cancelCurrentAction</c>).</summary>
    public void CancelAim()
    {
        (Menu, Aiming, Aim, _aimTile, SkillMenu, AimingSkill, _turnOnly, _aimResult) = (null, null, null, null, null, "", false, "");
        _waypoints.Clear();
        _spraying = false;
        // The hovered tile's path preview comes back with the next refresh.
        _previewDirty = true;
    }

    /// <summary>The pointer over a tile while aiming: the rules answer what a shot there would show (Ctrl is force fire).</summary>
    public void AimAt(int? x, int? y, bool force)
    {
        var tile = x is { } px && y is { } py ? (px, py, force) : ((int, int, bool)?)null;
        if (_aimTile == tile) return;
        _aimTile = tile;
        _previewDirty = true;
        Refresh();
    }

    /// <summary>
    /// The click of an aim (<c>primaryAction</c> while targeting): a shot or a throw goes at the tile; a launch adds a waypoint (a click beyond the weapon's limit is ignored), and the launch
    /// button then fires it; Ctrl and Shift with the first click of an auto shot of a weapon with spray waypoints start the spray, whose clicks collect the waypoints and fire early with
    /// Ctrl and Shift or at the last one. With <paramref name="confirm"/> (<c>battleConfirmFireMode</c>) a first click only marks the tile of a shot or a throw and a second on it fires, and a
    /// spray does not fire by itself at its last waypoint. A shot leaves the aim as it was, so the player can shoot again; a refusal leaves it too, and a throw or a launch that was done ends it.
    /// </summary>
    public bool Target(int x, int y, bool force, bool alt = false, bool shift = false, bool confirm = false)
    {
        Refresh();
        if (Aiming is not { } aiming || _selected is not { } unit) return false;
        var target = new BattlePosition(x, y, Camera.ViewLevel);
        Message = "";
        LastEvents = [];
        if (aiming.Kind == BattleAimKind.Launch)
        {
            if (_maxWaypoints == -1 || _waypoints.Count < _maxWaypoints) _waypoints.Add(target);
            return true;
        }
        if (_spraying)
        {
            // At the limit, or with Ctrl and Shift, or at the last free waypoint, the spray fires (with one more waypoint when it is early).
            if (_waypoints.Count >= _sprayMax || force && shift || !confirm && _waypoints.Count == _sprayMax - 1)
            {
                if (_waypoints.Count < _sprayMax) _waypoints.Add(target);
                var spray = _waypoints.ToArray();
                _spraying = false;
                _waypoints.Clear();
                return SendAction(new Attack(unit, aiming.ItemId, aiming.Kind, alt, spray[0], true, SprayWaypoints: spray, Skill: AimingSkill));
            }
            _waypoints.Add(target);
            return true;
        }
        if (aiming.Kind == BattleAimKind.AutoShot && _sprayMax > 0 && force && shift && _waypoints.Count == 0)
        {
            _spraying = true;
            _waypoints.Add(target);
            return true;
        }
        // primaryAction handles a mind probe and the psi actions before it asks for a confirmation.
        if (confirm && (_turnOnly || aiming.Kind is not (BattleAimKind.MindControl or BattleAimKind.Panic or BattleAimKind.Use)))
        {
            var marked = _waypoints.Count != 0 && _waypoints[0] == target;
            _waypoints.Clear();
            if (!marked)
            {
                _waypoints.Add(target);
                return true;
            }
        }
        return SendAction(new Attack(unit, aiming.ItemId, aiming.Kind, alt, target, force, Skill: AimingSkill, TurnOnly: _turnOnly));
    }

    /// <summary>The launch button (<c>btnLaunchClick</c>): the missile flies through the waypoints set so far. Nothing happens without a waypoint.</summary>
    public bool Launch()
    {
        Refresh();
        if (Aiming is not { Kind: BattleAimKind.Launch } aiming || _waypoints.Count == 0 || _selected is not { } unit) return false;
        return SendAction(new Attack(unit, aiming.ItemId, BattleAimKind.Launch, Waypoints: [.. _waypoints], Skill: AimingSkill));
    }

    /// <summary>
    /// The right click or Esc while aiming (<c>cancelCurrentAction</c>): the last waypoint of a launch or a spray, or the mark of a shot to confirm, goes first (the spray ends with its last one), else the aim ends (a skill's aim
    /// at the host too, <see cref="CancelAction"/>). False when nothing was aimed.
    /// </summary>
    public bool CancelLast()
    {
        if (Menu is null && Aiming is null) return false;
        if (_waypoints.Count != 0)
        {
            _waypoints.RemoveAt(_waypoints.Count - 1);
            if (_waypoints.Count == 0) _spraying = false;
        }
        else
        {
            EndHostSkillAim();
            CancelAim();
        }
        return true;
    }

    /// <summary>
    /// Tells the host that the aim of a skill's action ends here (<see cref="CancelAction"/>): the host keeps that aim for its clicks that are not the action's own attack, and only the client
    /// sees the cancel. A refusal (the battle went on without the unit) changes nothing to show.
    /// </summary>
    private void EndHostSkillAim(bool kept = false)
    {
        if (kept || (Aiming is not null && AimingSkill.Length != 0)) _commands.Execute(new CancelAction(_skillUnit));
        _hostSkillAim = false;
    }

    /// <summary>
    /// Sends the command of an action. As in <c>BattlescapeGame::popState</c> the aim stays after a shot (the player may shoot again in the same mode) and after a refusal (a launch keeps
    /// its waypoints); a throw or a launch that was done ends it. A priming or a hit has no aim (the menu closed).
    /// </summary>
    private bool SendAction(ICampaignCommand command)
    {
        Message = "";
        LastEvents = [];
        var result = _commands.Execute(command);
        Refused(result);
        if (Message.Length != 0) return false;
        LastEvents = result.Events;
        // popState's actionFailed: a throw or launch that stopped with a result keeps the aim and the waypoints.
        if (Aiming is { Kind: BattleAimKind.Throw or BattleAimKind.Launch } && !result.Events.OfType<UnitAttackStopped>().Any()) CancelAim();
        // primaryAction's mind probe: the page is pushed and cancelCurrentAction ends the aim.
        if (result.Events.OfType<MindProbed>().Any()) CancelAim();
        _gate.Reset();
        Refresh();
        return true;
    }

    /// <summary>The reserve buttons (<c>btnReserveClick</c>): the time units kept for a snap, aimed or auto shot, or none.</summary>
    public bool Reserve(BattleReserveKind kind) => SendReserve(unit => new SetTimeUnitReserve(unit, kind));

    /// <summary>The kneel reserve button (<c>btnReserveKneelClick</c>).</summary>
    public bool ToggleKneelReserve() => SendReserve(static unit => new ToggleKneelReserve(unit));

    /// <summary>The right click on the unit's numbers (<c>btnStatsClick</c>): the soldiers' names instead of their callsigns, or the other way round.</summary>
    public bool ToggleNames() => SendMovement(unit => new SetNameDisplay(unit, Overview?.NamesShown != true), follow: false);

    /// <summary>The zero time units button (<c>btnZeroTUsClick</c>): the selected unit gives up its time units. An aim in progress stays.</summary>
    public bool ClearTimeUnits()
    {
        // btnZeroTUsClick acts only on a selected unit (no refusal to show otherwise).
        Refresh();
        Message = "";
        return _selected is not null && SendMovement(static unit => new ClearTimeUnits(unit), follow: false);
    }

    /// <summary>The personal light's key (<c>btnPersonalLightingClick</c>), which asks for no unit.</summary>
    public bool TogglePersonalLight() => SendReserve(unit => new SetPersonalLight(unit, Overview?.PersonalLight == false));

    /// <summary>What this player's map shows is kept for the next time (<c>Map::persistToggles</c>). A refusal changes nothing to show.</summary>
    public void KeepVision(BattleMapVision vision) => _commands.Execute(new KeepMapVision(_selected ?? SlotUnit(), vision.NightVision, vision.Brightness));

    /// <summary>Alt and C: the next marker of the unit on a tile.</summary>
    public bool MarkUnit(BattlePosition at) => SendReserve(unit => new MarkUnit(unit, at));

    /// <summary>Ctrl, Shift and Del: this player's units give up their time units.</summary>
    public bool ClearAllTimeUnits() => SendReserve(static unit => new ClearAllTimeUnits(unit));

    private IPendingCommand? _endRun;

    /// <summary>True from <see cref="BeginEndTurn"/> until <see cref="TryFinishEndTurn"/> takes the result: the client keeps its last view meanwhile.</summary>
    public bool EndTurnOpen => _endRun is not null;

    /// <summary>The AI's progress through the turn being run, for this viewer (null when nothing is published or running).</summary>
    public BattleAiProgress? RunProgress => _endRun is null ? null : _queries.QueryRunProgress();

    /// <summary>
    /// The first half of <see cref="EndTurn"/>: the refresh, the end of an aim and the send. Through a session port (ADR 0053) the command is submitted (it may run on a worker, the session busy
    /// until its run is completed); any other target runs it now.
    /// </summary>
    public void BeginEndTurn()
    {
        if (_endRun is not null) return;
        Refresh();
        CancelAim();
        Message = "";
        LastEvents = [];
        var command = new EndTurn(_selected ?? SlotUnit());
        _endRun = _commands is ISessionPort port ? port.Submit(command) : PendingCommands.Answered(_commands.Execute(command));
    }

    /// <summary>
    /// The second half: takes the run's result when it is complete (false while it is not; the exception that escaped the command is rethrown here, once) and does the rest of
    /// <see cref="EndTurn"/>. <paramref name="ran"/> is false for a refusal, whose code is <see cref="Message"/>.
    /// </summary>
    public bool TryFinishEndTurn(out bool ran)
    {
        ran = false;
        if (_endRun is not { } run) return false;
        CampaignCommandResult result;
        try
        {
            if (!run.TryTake(out result!)) return false;
        }
        catch
        {
            _endRun = null;
            throw;
        }
        _endRun = null;
        ran = FinishEndTurn(result);
        return true;
    }

    private bool FinishEndTurn(CampaignCommandResult result)
    {
        Refused(result);
        if (Message.Length != 0) return false;
        LastEvents = result.Events;
        _gate.Reset();
        Refresh();
        _selected = Selection?.SelectedUnitId;
        _gate.Reset();
        Refresh();
        return true;
    }

    /// <summary>A unit of this client's slot (the selected one is better); the reference needs none for the buttons that act on the side.</summary>
    internal int SlotUnit() =>
        Overview?.Units.FirstOrDefault(own => own.Faction == Viewer.Faction && own.ControllerSlot == Viewer.PlayerSlot)?.Id ?? -1;

    /// <summary>
    /// The reference needs no selected unit for a reserve button, only that the buttons are allowed; the command names a unit of this client's slot, the selected one or else any.
    /// An aim in progress stays (<c>btnReserveClick</c> does not touch the targeting).
    /// </summary>
    private bool SendReserve(Func<int, ICampaignCommand> command)
    {
        Refresh();
        Message = "";
        var unit = _selected ?? SlotUnit();
        var result = _commands.Execute(command(unit));
        Refused(result);
        if (Message.Length != 0) return false;
        _gate.Reset();
        Refresh();
        return true;
    }

    /// <summary>
    /// Takes the rules' selection as this client's own (<c>BattlescapeState</c> shows <c>getSelectedUnit</c>), for when the rules
    /// moved it themselves: <c>startFirstTurn</c> selects the unit standing on the inventory tile. A negative ID is no selection.
    /// </summary>
    public void FollowSelection(int unitId)
    {
        _selected = unitId >= 0 ? unitId : null;
        _gate.Reset();
    }

    /// <summary>Clicking a unit: <c>BattlescapeGame::primaryAction</c>'s selection; the camera stays.</summary>
    public bool Select(int unitId) => Send(new SelectUnit(unitId), centerOnSelection: false);

    /// <summary>The next soldier button (right click: the previous one).</summary>
    public bool Next(bool backwards = false, bool keepCamera = false) => SendFromSelection(unit => new SelectNextUnit(unit, backwards), keepCamera, backwards);

    /// <summary>The inventory screen's previous and next soldier: units with an inventory, the camera stays.</summary>
    public bool NextInventoryUnit(bool backwards = false) => SendFromSelection(unit => new SelectNextUnit(unit, backwards, InventoryOnly: true), keepCamera: true, backwards);

    /// <summary>"Next and stop", by list order or by distance.</summary>
    public bool Skip(bool byDistance = false, bool keepCamera = false) => SendFromSelection(unit => new SkipUnit(unit, byDistance), keepCamera);

    /// <summary>The right click of "next and stop": the unit skipped last is selected again.</summary>
    public bool ReselectSkipped(bool keepCamera = false)
    {
        Refresh();
        CancelAim();
        Message = "";
        return Selection?.UndoUnitId is { } undo && Send(new ReselectSkippedUnit(undo), !keepCamera);
    }

    /// <summary>The selection buttons and keys (<c>selectNextPlayerUnit</c>, <c>selectPreviousPlayerUnit</c>) end an aim (<c>cancelAllActions</c>).</summary>
    private bool SendFromSelection(Func<int, ICampaignCommand> command, bool keepCamera, bool backwards = false)
    {
        Refresh();
        CancelAim();
        if (_selected is { } unit) return Send(command(unit), !keepCamera);
        // Nothing selected (the reference then starts at the front of the list): select the first unit the rules offer.
        // The reference starts at the front of the list (at the end, going back); a command on no unit is refused with the rules' or the
        // session's reason. Skipping from nothing does not clear the undo unit as the reference does (ADR 0039).
        var units = Selection?.SelectableUnitIds ?? [];
        return Send(new SelectUnit(units.Count == 0 ? -1 : backwards ? units[^1] : units[0]), !keepCamera);
    }

    /// <summary>Previews the path to a tile of the camera's level (the pointer over it), or none (null).</summary>
    public void Preview(int? x, int? y)
    {
        var tile = x is { } px && y is { } py ? (px, py) : ((int, int)?)null;
        if (_previewTile == tile) return;
        _previewTile = tile;
        _previewDirty = true;
        Refresh();
    }

    /// <summary>
    /// A click on a tile (<c>BattlescapeGame::primaryAction</c>'s "start walking"): the selected unit walks to the tile at the camera's level;
    /// <paramref name="ignoreSpottedEnemies"/> is the Shift key, <paramref name="move"/> what Ctrl and Alt ask for. The camera follows the unit.
    /// </summary>
    public bool Walk(int x, int y, bool ignoreSpottedEnemies, BattleMoveType move = BattleMoveType.Normal, int stepLimit = 0) =>
        SendMovement(unit => new WalkUnit(unit, new BattlePosition(x, y, Camera.ViewLevel), move, ignoreSpottedEnemies) { StepLimit = stepLimit }, follow: true);

    /// <summary>The next part of a walk that is sent a step at a time (ADR 0055), or its end; whoever is selected by now.</summary>
    internal bool GoOn(WalkUnit walk) => SendMovement(_ => walk, follow: false);

    /// <summary>The right click on a tile (<c>secondaryAction</c>): the selected unit turns towards it, or tries the door it faces; with <paramref name="turret"/> its turret alone, if it has one. An aim stays,
    /// but that of a throw or a launch ends with the turn as with the action itself (<c>popState</c>; a throw's mark to confirm goes first), unless the turn could not be paid.</summary>
    public bool Turn(int x, int y, bool turret = false)
    {
        if (!SendMovement(unit => new TurnUnit(unit, new BattlePosition(x, y, Camera.ViewLevel), turret, Aiming is not null), follow: false)) return false;
        if (Aiming is not { } aiming || LastEvents.OfType<UnitTurned>().Any(static turned => turned.Stop == BattleTurnStop.NotEnoughTimeUnits)) return true;
        if (_aimResult.Length != 0) (Message, MessageKey) = (_aimResult, _aimResult);
        else if (aiming.Kind is BattleAimKind.Throw or BattleAimKind.Launch)
        {
            if (aiming.Kind == BattleAimKind.Launch) _waypoints.Clear();
            CancelLast();
        }
        return true;
    }

    /// <summary>The kneel button (<c>btnKneelClick</c>).</summary>
    public bool Kneel() => SendMovement(static unit => new KneelUnit(unit), follow: false);

    /// <summary>
    /// The unit up and down buttons (<c>btnUnitUpClick</c>, <c>btnUnitDownClick</c>); the camera follows the unit to its level. A way that is there
    /// ends an aim (<c>cancelAllActions</c> once <c>validateUpDown</c> passed), also when the walk then cannot be paid.
    /// </summary>
    public bool MoveUpDown(bool up)
    {
        if (CanMoveUpDown(up)) CancelAim();
        return SendMovement(unit => new MoveUnitUpDown(unit, up), follow: true);
    }

    /// <summary><c>Pathfinding::validateUpDown</c> for the selected unit.</summary>
    public bool CanMoveUpDown(bool up)
    {
        Refresh();
        return Actions?.Actions.Contains(up ? BattleActionKind.MoveUp : BattleActionKind.MoveDown) == true;
    }

    private bool SendMovement(Func<int, ICampaignCommand> command, bool follow)
    {
        Refresh();
        Message = "";
        LastEvents = [];
        // With nothing selected the command names no unit and the rules refuse it (as the selection buttons do).
        var result = _commands.Execute(command(_selected ?? -1));
        Refused(result);
        if (Message.Length != 0) return false;
        LastEvents = result.Events;
        _gate.Reset();
        Refresh();
        if (follow) CenterOnSelection();
        return true;
    }

    /// <summary>A visible-unit button's left click (<c>btnVisibleUnitClick</c>): the camera centers on that unit, or on the unit that carries it.</summary>
    public bool CenterOnUnit(int unitId)
    {
        Message = "";
        if (Overview?.Units.FirstOrDefault(unit => unit.Id == unitId)?.Whereabouts is not { } position) return false;
        Camera.CenterOn(position);
        Refresh();
        return true;
    }

    /// <summary><c>Camera::centerOnPosition</c>: the camera shows a tile.</summary>
    public void CenterOnTile(BattlePosition position)
    {
        Camera.CenterOn(position);
        Refresh();
    }

    /// <summary>A visible-unit button's right click: the rules select the unit of the side that sees it with the most time units left, and the camera centers on it.</summary>
    public bool SelectSpotter(int targetUnitId)
    {
        Refresh();
        return Send(new SelectSpotter(_selected ?? -1, targetUnitId), centerOnSelection: true);
    }

    private bool Send(ICampaignCommand command, bool centerOnSelection)
    {
        var result = _commands.Execute(command);
        Refused(result);
        if (Message.Length != 0) return false;
        foreach (var raised in result.Events)
            switch (raised)
            {
                case UnitSelected selected:
                    _selected = selected.UnitId >= 0 ? selected.UnitId : null;
                    break;
                case UnitSkipped skipped:
                    _selected = skipped.SelectedUnitId >= 0 ? skipped.SelectedUnitId : null;
                    break;
            }
        _gate.Reset();
        Refresh();
        if (centerOnSelection) CenterOnSelection();
        return true;
    }

    /// <summary>Camera centered on the selected unit (<c>btnCenterClick</c>); false without a selection or off the map.</summary>
    public bool CenterOnSelection()
    {
        Message = "";
        if (Overview is not { Side: BattleFaction.Player } || _selected is not { } id || Overview.Units.FirstOrDefault(unit => unit.Id == id)?.Position is not { } position) return false;
        Camera.CenterOn(position);
        Refresh();
        return true;
    }

    /// <summary>The map level buttons (<c>btnMapUpClick</c>, <c>btnMapDownClick</c>): only on X-COM's turn.</summary>
    public bool LevelUp() => ChangeLevel(static camera => camera.Up());

    public bool LevelDown() => ChangeLevel(static camera => camera.Down());

    private bool ChangeLevel(Func<BattleCamera, bool> change)
    {
        // A level button the camera or the turn does not allow is a silent no-op, as in the reference.
        Message = "";
        if (Overview is not { Side: BattleFaction.Player } || !change(Camera)) return false;
        Refresh();
        return true;
    }
}
