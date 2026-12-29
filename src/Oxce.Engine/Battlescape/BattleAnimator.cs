using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>A sound of what the battlescape shows: its index in <c>BATTLE.CAT</c> (<c>BATTLE2.CAT</c> in the depths) and the angle it is heard from (<see cref="Map.SoundAngle"/>).</summary>
/// <param name="Sound">The index.</param>
/// <param name="Angle">The angle.</param>
/// <param name="OnSurface">Whether it is the one of <c>BATTLE.CAT</c> in the depths too.</param>
public readonly record struct BattleSoundCue(int Sound, int Angle, bool OnSurface = false);

/// <summary>
/// The sequencer of ADR 0050: plays one event of a battle at a time as the reference's state for it does (<c>UnitWalkBState</c>, <c>UnitTurnBState</c>, <c>UnitFallBState</c>, <c>ProjectileFlyBState</c>, <c>ExplosionBState</c>, <c>UnitDieBState</c>), a step at each call of the
/// timer that <c>BattlescapeState::handleState</c> runs on. It moves the client's model and the map's view, and decides nothing.
/// </summary>
/// <remarks>
/// One call of the reference's <c>think</c> may end a step and start the next, so a walk's steps follow each other without a pause; from rest, and after a turn, the start takes a call of its own.
/// <see cref="_thinks"/> is that a call which ended something can still start what follows.
/// </remarks>
internal sealed partial class BattleAnimator(Map map, Action<BattleSound> play)
{
    private const int StepPhases = 8;

    /// <summary>The phases of a step that nobody sees (<c>keepWalking</c> without <c>fullWalkCycle</c>).</summary>
    private const int HiddenPhases = 2;

    private readonly WidgetTimer _timer = new(BattlescapeState.AnimationInterval, () => map.Context.Clock());
    private Animation? _current;
    private bool _thinks, _turning, _doorTried;

    /// <summary>A flight or something that it led to ended in this call, so the next shot or strike begins in a call of its own.</summary>
    private bool _landed;

    /// <summary>The unit that has raised its weapon (<c>BattleUnit::aim</c>).</summary>
    private int? _aims;

    private Map Map => map;

    private BattlePresentationModel Model => map.Model;

    /// <summary>Units of every side move at the quick mode's speed, from the next step on.</summary>
    public bool Hurries { get; set; }

    /// <summary>Whether an event is played.</summary>
    public bool IsPlaying => _current is not null;

    /// <summary>A walk has begun with a turn and has taken no step yet (<c>UnitWalkBState::_beforeFirstStep</c>).</summary>
    public bool TurnsBeforeFirstStep { get; private set; }

    public void Start() => _timer.Start();

    /// <summary>The timer, which goes on while nothing plays: <paramref name="tick"/> is <c>BattlescapeState::handleState</c>.</summary>
    public void Think(Action tick) => _timer.Think(tick);

    /// <summary>Begins to play an event.</summary>
    /// <returns>False for one that is shown at once: whoever asks applies it to the model.</returns>
    public bool Begin(ICampaignEvent raised)
    {
        if (EndsAttack(raised)) EndAttack();
        switch (raised)
        {
            case AiUnitSelected:
                EndWalk();
                break;
            case UnitFired shot when shot is { Look: not null, Trajectory.Count: > 0 } or { Unseen: not null }:
                EndWalk();
                BeginAttack(shot.UnitId);
                _current = new Flight(this, shot, waits: _landed || _fired, returns: _fired && shot.Kind != BattleAimKind.Launch);
                _fired = true;
                break;
            case BattleExploded { Look: { } look } blast:
                EndWalk();
                _current = new Impact(this, look, blast.Center, blast.Sound) { Centers = _follows || blast.Chained };
                break;
            case AttackLanded landed:
                EndWalk();
                _current = new Impact(this, landed.Look, landed.Voxel, landed.Sound);
                break;
            case UnitPelletLanded pellet:
                EndWalk();
                _current = new Impact(this, LookOf(pellet), pellet.Voxel, null);
                break;
            case UnitMeleeAttacked strike:
                EndWalk();
                BeginAttack(strike.UnitId);
                _current = new Impact(this, strike.Look, strike.Voxel, strike.Sound, waits: _landed) { StrikerId = strike.UnitId, Then = strike.HitSound, Time = strike.Time, Centers = IsStruckByAliens(strike.TargetUnitId) };
                break;
            // A psi amp's use shows its effect, which has an event of its own.
            case UnitPsiAttacked { Kind: BattleAimKind.Use } use:
                BeginAttack(use.UnitId);
                if (IsStruckByAliens(use.TargetUnitId)) Map.Camera.CenterOnPosition(Model.Units[use.TargetUnitId].Position!.Value);
                break;
            case UnitPsiAttacked psi:
                EndWalk();
                BeginAttack(psi.UnitId);
                // (A unit that the attack has won is no longer X-COM's when the camera asks.)
                _current = new Impact(this, psi.Look, psi.Voxel, psi.Sound) { Time = psi.Time, Centers = psi is not { Kind: BattleAimKind.MindControl, Success: true } && IsStruckByAliens(psi.TargetUnitId) };
                break;
            case BattleSoundHeard { Time.Calls: > 0 } heard:
                EndWalk();
                _current = new Unseen(this, heard);
                break;
            case UnitStepped step when Shown(step.UnitId):
                BeginWalk(step.UnitId);
                _current = new Step(this, step);
                break;
            case UnitWalkTurned turned when Shown(turned.UnitId):
                BeginWalk(turned.UnitId);
                _current = new WalkTurn(this);
                break;
            case UnitWalkOpenedDoor door when Shown(door.UnitId):
                BeginWalk(door.UnitId);
                if (!_thinks) _current = new WalkDoor(this, door);
                else Open(door);
                break;
            case UnitWalkEnded { Stop: not BattleWalkStop.StepLimit } ended when ended.UnitId == Map.MovingUnitId:
                EndWalk();
                break;
            case UnitTurned { AtOnce: false, Eighths: > 0 } turned when Shown(turned.UnitId):
                EndWalk();
                // The camera comes back to where it was before the turn towards the target.
                _view = Map.Camera.MapOffset;
                SetSpeed(Model.Units[turned.UnitId].Faction);
                _current = new Turn(this, turned);
                break;
            case UnitFell fell when Shown(fell.UnitId) && fell.From != fell.To:
                SetSpeed(Model.Side);
                _current = new Fall(this, fell);
                break;
            case UnitCollapsed fallen when fallen.Instant ? Model.Units.ContainsKey(fallen.UnitId) : Shown(fallen.UnitId):
                EndWalk();
                _current = new Collapse(this, fallen);
                break;
            // The unit went out of sight before it went down.
            case UnitCollapsed gone:
                EndWalk();
                _current = new Unseen(this, new BattleSoundHeard(gone.Sound) { Time = gone.Time });
                break;
            case UnitPanicked panicked:
                _panics = panicked.UnitId;
                break;
            // BattlescapeGame::kneel in a walk takes a call.
            case UnitKneeled:
                _thinks = false;
                break;
        }
        if (_current is Impact { Waits: false } impact) impact.Start();
        return IsPlaying;
    }

    /// <summary>
    /// Whether an event tells that the attack that was shown is over, with all it did: a walk, a turn or another unit's attack are states that begin after its own. A unit whose burst something stopped has not fired
    /// its last shot, and lowers its weapon then (ProjectileFlyBState::deinit). Between two shots of a burst come a turn at once (a spray's) and what a shot does, such as a unit's fall (the shooter's own has its own
    /// motion meanwhile).
    /// </summary>
    private bool EndsAttack(ICampaignEvent raised) => raised switch
    {
        UnitFired fired => IsAnothers(fired.UnitId),
        UnitMeleeAttacked strike => IsAnothers(strike.UnitId),
        UnitPsiAttacked psi => IsAnothers(psi.UnitId),
        UnitTurned turned => !turned.AtOnce,
        _ => raised is UnitStepped or UnitWalkTurned or UnitWalkOpenedDoor or UnitPanicked or AiUnitSelected or BattleSideChanged or NextTurnScreenPushed,
    };

    /// <summary>Whether the camera stops gliding at the end of a flight, seen or not (Map::resetCameraSmoothing): not at a waypoint that a launch flies on from.</summary>
    public static bool EndsShot(UnitFired shot) => shot.IsLast || shot.Kind != BattleAimKind.Launch;

    /// <summary>BattlescapeGame::handleState: the next step of what plays, with the map drawn anew.</summary>
    /// <returns>Whether it is over: what follows may begin now, until <see cref="EndThink"/>.</returns>
    public bool Tick()
    {
        if (_current is not { } playing) return false;
        Map.Invalidate();
        if (!playing.Think()) return false;
        _current = null;
        (_thinks, _landed) = (playing.ThinksOn, playing is Flight or Impact or Collapse or Unseen or Fall);
        return true;
    }

    /// <summary>Nothing more begins in the call that ended the last animation.</summary>
    public void EndThink() => (_thinks, _landed) = (false, false);

    /// <summary>Shows the end of what plays.</summary>
    public void Finish()
    {
        if (_current is not { } playing) return;
        (_current, _thinks) = (null, false);
        playing.Finish();
        // What it did follows with the rest that is still to show.
        _showsEffects = false;
        Map.Invalidate();
    }

    /// <summary>The right button's <c>cancel</c> of the state that runs: a projectile in the air goes to its end, and nothing else that is shown can be cancelled so.</summary>
    public void Cancel()
    {
        if (_current is not Flight flight) return;
        flight.Cancel();
        Map.Invalidate();
    }

    /// <summary>Nothing is left to play.</summary>
    public void Rest()
    {
        EndWalk();
        EndAttack();
        _panics = null;
    }

    /// <summary>BattleUnit::aim(true).</summary>
    private void Aim(int unitId)
    {
        if (!Shown(unitId)) return;
        _aims = unitId;
        Model.SetMotion(unitId, Model.MotionOf(unitId) with { Motion = BattleMotion.Aiming });
    }

    /// <summary>BattleUnit::aim(false).</summary>
    private void Lower()
    {
        _lowers = false;
        if (_aims is not { } unitId) return;
        _aims = null;
        if (Model.MotionOf(unitId) is { Motion: BattleMotion.Aiming } motion) Model.SetMotion(unitId, motion with { Motion = BattleMotion.None });
    }

    /// <summary>UnitWalkBState::deinit, also for a walk whose end the player is not told.</summary>
    public void EndWalk() => (Map.MovingUnitId, _thinks, _turning, _doorTried, TurnsBeforeFirstStep) = (null, false, false, false, false);

    private bool Shown(int unitId) => Model.Units.TryGetValue(unitId, out var unit) && unit is { Position: not null, IsOut: false };

    /// <summary>UnitWalkBState::init, for the first event of a walk.</summary>
    private void BeginWalk(int unitId)
    {
        if (Map.MovingUnitId == unitId) return;
        EndWalk();
        Map.MovingUnitId = unitId;
        _walked = false;
        SetSpeed(Model.Units[unitId].Faction);
    }

    /// <summary>Whether the walk has taken a step.</summary>
    private bool _walked;

    /// <summary>UnitWalkBState's setNormalWalkSpeed; a unit that the screen does not show goes as fast as the application runs.</summary>
    private void SetWalkSpeed(int unitId)
    {
        var unit = Model.Units[unitId];
        if (IsOnScreen(unit, boundary: false)) SetSpeed(unit.Faction);
        else _timer.Interval = 0;
    }

    private void SetSpeed(BattleFaction faction) =>
        _timer.Interval = Hurries ? UiOptions.QuickSpeed : faction == BattleFaction.Player ? Map.Context.Ui.PlayerSpeed : Map.Context.Ui.AlienSpeed;

    private bool IsOnScreen(BattleUnitView unit, bool boundary) => unit.Position is { } at && Map.Camera.IsOnScreen(at, true, (unit.Look?.Size ?? 1) - 1, boundary);

    private void Open(UnitWalkOpenedDoor door)
    {
        _turning = false;
        // The unit walks through a swinging door in the same call, and so through one that the reserve left unpaid. A UFO's it tries again until it is open.
        _thinks = _doorTried = door.Door != BattleDoorResult.UfoDoorOpened;
        if (door.Sound is { } sound) play(sound);
    }

    private abstract class Animation
    {
        /// <summary>One call of the timer.</summary>
        /// <returns>Whether that was the last one.</returns>
        public abstract bool Think();

        /// <summary>Goes to the end at once.</summary>
        public virtual void Finish()
        {
        }

        /// <summary>What follows begins in the call that ended this.</summary>
        public virtual bool ThinksOn => false;
    }

    /// <summary>
    /// BattleUnit::startWalking and keepWalking: a unit between two tiles. The model has it on the new one from the middle on. Its direction, and whether it floats or kneels, are put back at the end,
    /// where the events that follow tell what has changed.
    /// </summary>
    private sealed class Stride(BattleAnimator stage, int unitId, int direction, BattlePosition from, BattlePosition to, bool walksFrom, bool walksTo, Action arrive)
    {
        private BattleUnitView? _told;
        private int _phase;

        public bool Arrived { get; private set; }

        /// <summary>The phase of the walk's cycle that is shown (getWalkingPhase); 0 once the step is over.</summary>
        public int CyclePhase => _phase % StepPhases;

        private bool IsVertical => direction >= StepPhases;

        public void Start()
        {
            _told = stage.Model.Units[unitId];
            stage.Map.HoldBreath(unitId);
            Show(walksFrom);
        }

        /// <returns>Whether the unit has reached its tile.</returns>
        public bool Advance(bool wholeCycle)
        {
            if (_told is null) Start();
            var end = wholeCycle ? IsVertical ? StepPhases : StepPhases + StepPhases * (direction % 2) : HiddenPhases;
            _phase++;
            if (!Arrived && (!wholeCycle || _phase >= Middle)) Arrive();
            if (_phase >= end)
            {
                End();
                return true;
            }
            Show(Arrived ? walksTo : walksFrom);
            return false;
        }

        public void Finish()
        {
            if (_told is null) Start();
            if (!Arrived) Arrive();
            End();
        }

        private int Middle => IsVertical ? StepPhases / 2 : _told!.Look?.Size > 1
            ? direction switch { 0 or 6 or 7 => StepPhases + StepPhases * (direction % 2), 5 => 12, 1 => 5, _ => 1 }
            : StepPhases / 2 + StepPhases / 2 * (direction % 2);

        private void Arrive()
        {
            Arrived = true;
            arrive();
        }

        private void Show(bool walks)
        {
            var flies = IsVertical || !walks;
            stage.Model.Pose(unitId, IsVertical ? _told!.Direction : direction, _told!.TurretDirection, floating: flies, kneeled: false);
            stage.Model.SetMotion(unitId, stage.Model.MotionOf(unitId) with
            {
                Motion = flies ? BattleMotion.Flying : BattleMotion.Walking,
                WalkingPhase = CyclePhase,
                DiagonalPhase = _phase / StepPhases * StepPhases,
                VerticalDirection = IsVertical ? direction : 0,
                Destination = to,
                LastPosition = from,
            });
        }

        private void End()
        {
            _phase = 0;
            stage.Model.Pose(unitId, _told!.Direction, _told.TurretDirection, _told.Floating, _told.Kneeled);
            stage.Model.SetMotion(unitId, stage.Model.MotionOf(unitId) with
            {
                Motion = BattleMotion.None,
                WalkingPhase = 0,
                DiagonalPhase = 0,
                VerticalDirection = 0,
                Destination = default,
                LastPosition = default,
            });
        }
    }

    /// <summary>A step of UnitWalkBState.</summary>
    private sealed class Step : Animation
    {
        private readonly BattleAnimator _stage;
        private readonly UnitStepped _step;
        private readonly Stride _stride;
        private bool _started;

        public Step(BattleAnimator stage, UnitStepped step)
        {
            (_stage, _step) = (stage, step);
            _stride = new Stride(stage, step.UnitId, step.Direction, step.From, step.To, step.Sounds?.WalksFrom ?? true, step.Sounds?.WalksTo ?? true, () => stage.Model.Apply(step));
            if (stage._thinks && !WaitsForDoor) Start();
        }

        public override bool ThinksOn => true;

        private bool WaitsForDoor => !_stage._doorTried && _stage.Map.IsDoorOpening(_step.From, _step.Direction, _stage.Model.Units[_step.UnitId].Look?.Size ?? 1);

        public override bool Think()
        {
            if (!_started)
            {
                if (WaitsForDoor) return false;
                Start();
                return false;
            }
            var ended = _stride.Advance(_stage.IsOnScreen(_stage.Model.Units[_step.UnitId], boundary: true));
            PlaySound(ended);
            if (_stride.Arrived) Follow();
            return ended;
        }

        public override void Finish()
        {
            if (!_started) Start();
            _stride.Finish();
            Follow();
        }

        private void Start()
        {
            _started = true;
            (_stage._doorTried, _stage._turning, _stage._walked, _stage.TurnsBeforeFirstStep) = (false, false, true, false);
            _stage.SetWalkSpeed(_step.UnitId);
            _stride.Start();
        }

        /// <summary>UnitWalkBState::playMovementSound.</summary>
        private void PlaySound(bool standing)
        {
            if (_step.Sounds is not { } sounds || !_stage.IsOnScreen(_stage.Model.Units[_step.UnitId], boundary: false)) return;
            var sound = _stage.Map.Scripts.MoveSound(_step.UnitId, _stride.CyclePhase, sounds, _stride.Arrived, standing);
            var at = _stride.Arrived ? _step.To : _step.From;
            if (sound >= 0) _stage.Play(new BattleSound(sound, at.X - at.Y));
        }

        /// <summary>UnitWalkBState::think once the unit is on another tile: a unit of another side that the screen does not show is centred on, and the map shows the walker's level.</summary>
        private void Follow()
        {
            var (unit, camera) = (_stage.Model.Units[_step.UnitId], _stage.Map.Camera);
            if (unit.Faction != BattleFaction.Player && !_stage.IsOnScreen(unit, boundary: false)) camera.CenterOnPosition(_step.To);
            camera.SetViewLevel(_step.To.Z);
        }
    }

    private void Play(BattleSound sound) => play(sound);

    /// <summary>STATUS_TURNING, from BattleUnit::lookAt to the eighth that ends the turn, after which the unit stands (BattleUnit::turn).</summary>
    private void SetTurning(int unitId, bool turning)
    {
        var motion = Model.MotionOf(unitId);
        if (turning) Model.SetMotion(unitId, motion with { Motion = BattleMotion.Turning });
        else if (motion.Motion == BattleMotion.Turning) Model.SetMotion(unitId, motion with { Motion = BattleMotion.None });
    }

    /// <summary>An eighth of a turn in a walk. The events that follow it tell the new direction with what the unit saw then.</summary>
    private sealed class WalkTurn : Animation
    {
        private readonly BattleAnimator _stage;
        private readonly int _unitId;
        private bool _looks;

        public WalkTurn(BattleAnimator stage)
        {
            _stage = stage;
            // lookAt in the call before, for the first eighth.
            _looks = !stage._turning && !stage._thinks;
            _unitId = stage.Map.MovingUnitId!.Value;
            if (!_looks && !stage._turning) stage.SetWalkSpeed(_unitId);
            if (!_looks) stage.SetTurning(_unitId, true);
            stage._turning = true;
            stage.TurnsBeforeFirstStep |= !stage._walked;
        }

        public override bool Think()
        {
            if (!_looks)
            {
                _stage.SetTurning(_unitId, false);
                return true;
            }
            _looks = false;
            _stage.SetWalkSpeed(_unitId);
            _stage.SetTurning(_unitId, true);
            return false;
        }

        public override void Finish()
        {
            while (!Think())
            {
            }
        }
    }

    /// <summary>A door on the way that opens in a call of its own, as no step ended before it.</summary>
    private sealed class WalkDoor(BattleAnimator stage, UnitWalkOpenedDoor door) : Animation
    {
        public override bool ThinksOn => door.Door != BattleDoorResult.UfoDoorOpened;

        public override bool Think()
        {
            stage.Open(door);
            return true;
        }
    }

    /// <summary>UnitTurnBState: an eighth at each call.</summary>
    private sealed class Turn : Animation
    {
        private readonly BattleAnimator _stage;
        private readonly UnitTurned _turned;
        private int _eighths;

        public Turn(BattleAnimator stage, UnitTurned turned)
        {
            (_stage, _turned) = (stage, turned);
            // UnitTurnBState::init: lookAt.
            stage.SetTurning(turned.UnitId, true);
        }

        public override bool Think()
        {
            var unit = _stage.Model.Units[_turned.UnitId];
            // BattleUnit::turn: clockwise for up to four eighths, and a turret turns along with the body.
            var to = _turned.Direction - (_turned.Turret ? unit.TurretDirection : unit.Direction);
            var by = to is > 0 and <= 4 or <= -4 ? 1 : to == 0 ? 0 : -1;
            _stage.Model.Pose(unit.Id, _turned.Turret ? unit.Direction : unit.Direction + by & 7, _turned.Turret || unit.Look?.TurretType > -1 ? unit.TurretDirection + by & 7 : unit.TurretDirection,
                unit.Floating, unit.Kneeled);
            if (++_eighths < _turned.Eighths) return false;
            _stage.SetTurning(_turned.UnitId, false);
            return true;
        }

        public override void Finish()
        {
            while (!Think())
            {
            }
        }
    }

    /// <summary>UnitFallBState: a unit that makes room goes a tile aside, and one that falls goes down a level at a time, each as a step of eight phases; a call more ends the fall.</summary>
    private sealed class Fall : Animation
    {
        private readonly Queue<Stride> _strides = new();

        public Fall(BattleAnimator stage, UnitFell fell)
        {
            var at = fell.From;
            if ((at.X, at.Y) != (fell.To.X, fell.To.Y))
            {
                var direction = (Math.Sign(fell.To.X - at.X), Math.Sign(fell.To.Y - at.Y)) switch
                {
                    (0, -1) => 0,
                    (1, -1) => 1,
                    (1, 0) => 2,
                    (1, 1) => 3,
                    (0, 1) => 4,
                    (-1, 1) => 5,
                    (-1, 0) => 6,
                    _ => 7,
                };
                Add(direction, fell.To with { Z = Math.Max(at.Z, fell.To.Z) });
            }
            while (at.Z > fell.To.Z) Add(BattleDown, at with { Z = at.Z - 1 });

            void Add(int direction, BattlePosition to)
            {
                var part = fell with { From = at, To = to };
                _strides.Enqueue(new Stride(stage, fell.UnitId, direction, at, to, walksFrom: true, walksTo: true, () => stage.Model.Apply(part)));
                at = to;
            }
        }

        public override bool Think()
        {
            if (!_strides.TryPeek(out var stride)) return true;
            if (stride.Advance(wholeCycle: true)) _strides.Dequeue();
            return false;
        }

        public override void Finish()
        {
            while (_strides.TryDequeue(out var stride)) stride.Finish();
        }
    }

    /// <summary>
    /// ProjectileFlyBState: a shot or a throw, from the call that makes the projectile (<c>createNewProjectile</c>) to the one that finds it at its end. The events that follow tell what it hits, and the weapon
    /// is lowered after that, or here when the shot has left the map.
    /// </summary>
    private sealed class Flight : Animation
    {
        /// <summary>1000/60: about a call for each frame.</summary>
        private const int Interval = 16;

        /// <summary>V_OUTOFBOUNDS: nothing is hit.</summary>
        private const int OutOfMap = 5;

        private readonly BattleAnimator _stage;
        private readonly UnitFired _shot;
        private readonly bool _returns;
        private Projectile? _projectile;
        private BattleUnitView? _thrower;

        /// <param name="stage">The sequencer.</param>
        /// <param name="shot">The shot.</param>
        /// <param name="waits">It begins in a call of its own.</param>
        /// <param name="returns">A further shot of the attack goes back to where the first was aimed from.</param>
        public Flight(BattleAnimator stage, UnitFired shot, bool waits, bool returns)
        {
            (_stage, _shot, _returns) = (stage, shot, returns);
            if (!waits) Start();
        }

        private bool IsThrow => _shot.Look is { } look ? look.ItemType.Length != 0 : _shot.Unseen!.Thrown;

        public override bool Think()
        {
            if (_projectile is null)
            {
                Start();
                return false;
            }
            if (_shot.Look?.Instant ?? _shot.Unseen!.Instant) _projectile.Skip();
            if (_projectile.Move()) return false;
            End();
            return true;
        }

        public override void Finish()
        {
            if (_projectile is null) Start();
            Cancel();
            End();
        }

        /// <summary>ProjectileFlyBState::cancel: the next call finds the projectile at its end.</summary>
        public void Cancel()
        {
            if (_projectile is null) return;
            _projectile.Skip();
            // (The camera does not tell where a shot ends of which the side sees nothing.)
            var camera = _stage.Map.Camera;
            if (_shot.Trajectory.Count != 0 && Projectile.TileOf(_projectile.Position) is var at && !camera.IsOnScreen(at, unitWalking: false, 0, boundary: false)) camera.CenterOnPosition(at);
        }

        private void Start()
        {
            var map = _stage.Map;
            _stage._timer.Interval = Interval;
            map.Camera.StopMouseScrolling();
            map.DisableObstacles();
            if (_returns) _stage.ReturnView();
            _projectile = map.Launch(_shot);
            _stage._follows = _projectile.CameraFollows;
            if (!IsThrow) _stage.Aim(_shot.UnitId);
            else if (_stage.Model.Units.TryGetValue(_shot.UnitId, out _thrower))
                _stage.Model.Hold(_shot.UnitId, Kept(_thrower.RightHand), Kept(_thrower.LeftHand));
            if (_shot.FireSound is { } sound) _stage.Play(sound);

            BattleHeldItemView? Kept(BattleHeldItemView? held) => held?.ItemId == _shot.ItemId ? null : held;
        }

        private void End()
        {
            if (_shot.LandingSound is { } sound) _stage.Play(sound);
            _stage.Map.EndFlight(resetsCamera: EndsShot(_shot));
            // The host tells next that the item has left the hand.
            if (_thrower is not null) _stage.Model.Hold(_shot.UnitId, _thrower.RightHand, _thrower.LeftHand);
            _stage._lowers = _shot.IsLast;
            if (_shot.IsLast && _shot.Impact == OutOfMap) _stage.Lower();
        }
    }

    /// <summary>Pathfinding::DIR_DOWN.</summary>
    private const int BattleDown = 9;
}
