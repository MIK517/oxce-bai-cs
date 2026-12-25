using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>What an attack does where it lands: <c>ExplosionBState</c>, with the parts of <c>ProjectileFlyBState</c>, <c>MeleeAttackBState</c> and <c>PsiAttackBState</c> around it.</summary>
internal sealed partial class BattleAnimator
{
    /// <summary>Half of <c>DEFAULT_ANIM_SPEED</c>: the milliseconds of a frame where no rule says another number.</summary>
    private const int ImpactInterval = BattlescapeState.AnimationInterval / 2;

    /// <summary>The unit whose attack is shown, -1 for one that the side does not see; null for no attack.</summary>
    private int? _attacker;

    /// <summary>It has fired, so its next shot is a further one of a burst, which begins in a call of its own (ProjectileFlyBState::think), whatever was shown between them.</summary>
    private bool _fired;

    /// <summary>The unit that panics or is berserk, whose shots the camera does not come back from.</summary>
    private int? _panics;

    /// <summary>The camera when the attack began (<c>BattleAction::cameraPosition</c>), and whether it goes back there.</summary>
    private BattlePosition? _view;
    private bool _returns;

    /// <summary>Map::getFollowProjectile: the camera goes to what the attack hits.</summary>
    private bool _follows = true;

    /// <summary>The last shot has flown: its impact lowers the weapon.</summary>
    private bool _lowers;

    private bool _showsEffects;

    /// <summary>Whether what follows the event that is played shows from now on, while it is still played: what an impact did, or the body of a unit that has collapsed. Says so once.</summary>
    public bool TakesEffects() => (_showsEffects, _showsEffects = false).Item1;

    /// <summary>
    /// Whether an event tells what an impact did where it landed. The rules have done all that when the reference begins to animate it (<c>TileEngine::explode</c>, <c>hit</c>, <c>psiAttack</c> in
    /// <c>ExplosionBState::init</c>); the casualties, further explosions and what falls come after it.
    /// </summary>
    public static bool IsEffect(ICampaignEvent raised) => raised is UnitHit or UnitIgnited or UnitMindControlled or TileIgnited or TilePartChanged or TileDoorChanged or TileSmokeChanged or TileItemsChanged
        or BattleSightChanged or BattleDarkTerrainChanged or BattleItemsChanged or BattleUnitsChanged or BattleScriptValuesChanged or BattleMessageFlashed or UnitPelletLanded;

    /// <summary>One more of a shotgun's pellets, which hit together.</summary>
    public void Join(UnitPelletLanded pellet) => Map.Explode(pellet.Voxel, LookOf(pellet));

    private static BattleImpactLook LookOf(UnitPelletLanded pellet) => new(BattleImpactKind.Hit, pellet.Sprite, pellet.Frames, ImpactInterval);

    /// <summary>
    /// An attack of a unit, or its next shot. The camera comes back after what a player's unit does on its own turn and after a reaction (<c>TileEngine::tryReaction</c>), but not after what the AI or a panic makes a
    /// unit do. A unit that the side does not see reacts on X-COM's turn, and acts on its own.
    /// </summary>
    private void BeginAttack(int unitId)
    {
        if (_attacker == unitId) return;
        _attacker = unitId;
        _view ??= Map.Camera.MapOffset;
        var faction = Model.Units.TryGetValue(unitId, out var unit) ? unit.Faction : (BattleFaction?)null;
        _returns = unitId != _panics && (Model.Side == BattleFaction.Player || faction is { } known && known != Model.Side);
    }

    private bool IsAnothers(int unitId) => _attacker is { } attacker && attacker != unitId;

    /// <summary>The attack is over, with all that it did.</summary>
    private void EndAttack()
    {
        Lower();
        ReturnView();
        (_attacker, _view, _returns, _follows, _fired) = (null, null, false, true, false);
    }

    private void ReturnView()
    {
        if (!_returns || _view is not { } view) return;
        Map.Camera.MapOffset = view;
        Map.Invalidate();
    }

    /// <summary>The camera shows a unit of X-COM's that is hit by hand or mind on the aliens' turn.</summary>
    private bool IsStruckByAliens(int unitId) => Model.Side == BattleFaction.Hostile && Model.Units.TryGetValue(unitId, out var unit) && unit is { Faction: BattleFaction.Player, Position: not null };

    /// <summary>ExplosionBState: the sprites of an impact, a frame at each call; one without any takes a call.</summary>
    private sealed class Impact : Animation
    {
        private readonly BattleAnimator _stage;
        private readonly BattleImpactLook? _look;
        private readonly BattlePosition? _center;
        private readonly BattleSound? _sound;
        private bool _started;

        /// <param name="stage">The sequencer.</param>
        /// <param name="look">The animation, null for none.</param>
        /// <param name="center">The voxel, null for one that the side does not see.</param>
        /// <param name="sound">The sound.</param>
        /// <param name="waits">The strike after another begins in a call of its own (MeleeAttackBState::think).</param>
        public Impact(BattleAnimator stage, BattleImpactLook? look, BattlePosition? center, BattleSound? sound, bool waits = false)
        {
            (_stage, _look, _center, _sound) = (stage, look, center, sound);
            Waits = waits;
        }

        public bool Waits { get; }

        /// <summary>The unit that strikes, which has its weapon up meanwhile (MeleeAttackBState::performMeleeAttack).</summary>
        public int? StrikerId { get; init; }

        /// <summary>The sound of a strike that hurt, after the animation.</summary>
        public BattleSound? Then { get; init; }

        /// <summary>The camera goes to it, and not to its level alone.</summary>
        public bool Centers { get; init; }

        public void Start()
        {
            if (_started) return;
            (_started, _stage._showsEffects) = (true, true);
            var (map, camera) = (_stage.Map, _stage.Map.Camera);
            _stage._timer.Interval = _look?.Interval ?? ImpactInterval;
            if (StrikerId is { } striker) _stage.Aim(striker);
            if (_center is { } center)
            {
                if (_look is not null) map.Explode(center, _look);
                var tile = Projectile.TileOf(center);
                if (_look?.Kind != BattleImpactKind.Blast && _stage._follows) camera.SetViewLevel(tile.Z);
                if (Centers) camera.CenterOnPosition(tile, redraw: false);
            }
            if (_sound is { } sound) _stage.Play(sound);
            map.Invalidate();
        }

        public override bool Think()
        {
            if (!_started)
            {
                Start();
                return false;
            }
            if (_stage.Map.AnimateExplosions()) return false;
            End();
            return true;
        }

        public override void Finish()
        {
            Start();
            End();
        }

        /// <summary>ExplosionBState::explode.</summary>
        private void End()
        {
            _stage.Map.EndExplosions();
            if (Then is { } sound) _stage.Play(sound);
            if (StrikerId is not null || _stage._lowers) _stage.Lower();
        }
    }

    /// <summary>The way a unit faces when it collapses, the only one that its frames show.</summary>
    private const int CollapseDirection = 3;

    /// <summary>
    /// UnitDieBState: a unit turns by eighths, collapses a frame a call and lies there for two calls more. One that a blast took is out already and not drawn (<c>UnitSprite::draw</c>); its body comes in the first of
    /// its three calls. What the host tells next puts the body in its place.
    /// </summary>
    private sealed class Collapse : Animation
    {
        private const int CallsLying = 2;

        private readonly BattleAnimator _stage;
        private readonly UnitCollapsed _fallen;
        private int _frame = -1, _lies = -1;

        public Collapse(BattleAnimator stage, UnitCollapsed fallen)
        {
            (_stage, _fallen) = (stage, fallen);
            if (!fallen.Instant) stage._timer.Interval = Direction == CollapseDirection ? BattlescapeState.AnimationInterval : BattlescapeState.AnimationInterval / 3;
            // It is burnt already while it turns, also for a side that did not see the hit.
            if (fallen.Burn.Count != 0) stage.Model.SetMotion(fallen.UnitId, stage.Model.MotionOf(fallen.UnitId) with { Burn = fallen.Burn[0] });
        }

        private int Direction => _stage.Model.Units[_fallen.UnitId].Direction;

        public override bool Think()
        {
            if (_lies >= 0) return ++_lies == CallsLying;
            if (!_fallen.Instant && _frame < 0 && Direction != CollapseDirection)
            {
                var unit = _stage.Model.Units[_fallen.UnitId];
                _stage.Model.Pose(unit.Id, unit.Direction + 1 & 7, unit.Look?.TurretType > -1 ? unit.TurretDirection + 1 & 7 : unit.TurretDirection, unit.Floating, unit.Kneeled);
                if (Direction == CollapseDirection) _stage._timer.Interval = BattlescapeState.AnimationInterval;
                return false;
            }
            if (_frame < 0) Cry();
            // (Without frames another unit or the body takes its place at once.)
            if (++_frame >= _fallen.Frames) (_lies, _stage._showsEffects) = (0, true);
            else
                _stage.Model.SetMotion(_fallen.UnitId, _stage.Model.MotionOf(_fallen.UnitId) with
                {
                    Motion = BattleMotion.Collapsing,
                    FallingPhase = _frame,
                    Burn = _fallen.Burn.Count == 0 ? 0 : _fallen.Burn[_frame],
                });
            return false;
        }

        /// <summary>(What the host tells next takes the unit off the map.)</summary>
        public override void Finish()
        {
            if (_frame < 0) Cry();
        }

        private void Cry()
        {
            if (_fallen.Sound is { } sound) _stage.Play(sound);
        }
    }

    /// <summary>A strike that nobody sees, for as long as the default animation takes.</summary>
    private sealed class Unseen : Animation
    {
        private const int Frames = 4;

        private readonly BattleAnimator _stage;
        private readonly BattleSound _then;
        private int _calls;

        public Unseen(BattleAnimator stage, BattleSound then)
        {
            (_stage, _then) = (stage, then);
            stage._timer.Interval = ImpactInterval;
        }

        public override bool Think()
        {
            if (++_calls < Frames) return false;
            Finish();
            return true;
        }

        public override void Finish() => _stage.Play(_then);
    }
}
