using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Oxce.Scripting.Runtime;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The presentation scripts run over the live battle with the bindings of the battle's own scripts, as the reference runs them: what <see cref="BattlePresentationScripts"/> must answer from the views alone. The few bindings that
/// only a screen has are those of a screen at rest with no key held.
/// </summary>
internal sealed class BattleLiveScripts(BattleState battle, BattlePresentationScripts content)
{
    private readonly BattleScriptHost _host = new(battle, content.Tags);
    private readonly Dictionary<(string, string), (BattleScript Script, ScriptHostBindings Providers)> _scripts = [];

    private (BattleScript Script, ScriptHostBindings Providers) Linked(string parser, string owner)
    {
        if (_scripts.TryGetValue((parser, owner), out var run)) return run;
        var script = content.Runner.Create(parser, content.Runner.Plan(parser), content.ProgramOf(parser, owner));
        return _scripts[(parser, owner)] = (script, Providers(script));
    }

    /// <summary><c>UnitWalkBState::playMovementSound</c>'s call of the script.</summary>
    public int MoveSound(string owner, BattleUnit unit, int phase, BattleStepSounds sounds, bool arrived)
    {
        var (script, providers) = Linked("selectMoveSoundUnit", owner);
        script.Outputs[0] = ScriptRuntimeValue.FromScalar(sounds.DefaultAt(phase, arrived));
        script.Inputs[script.InputIndex("unit")] = ScriptRuntimeValue.FromReference(unit);
        script.Inputs[script.InputIndex("rules")] = ScriptRuntimeValue.FromReference(battle.RequiredRules);
        foreach (var (name, value) in new[] { ("walking_phase", phase), ("unit_sound_index", sounds.UnitSound), ("tile_sound_index", sounds.FootstepAt(phase, arrived)), ("base_tile_sound_index", sounds.WalkOffset),
            ("base_tile_sound_offset", arrived ? sounds.ToFootstep : sounds.FromFootstep), ("base_fly_sound_index", sounds.FlyingSound), ("move", (int)sounds.Move) })
            script.Inputs[script.InputIndex(name)] = ScriptRuntimeValue.FromScalar(value);
        Assert.Null(script.RunEach(providers));
        return script.Outputs[0].Scalar;
    }

    /// <summary><c>Projectile::addVaporCloud</c>'s two calls for a particle: the ammunition's script, then the weapon's.</summary>
    public BattleVaporParticle Vapor(string ammoOwner, string weaponOwner, BattleItem weapon, BattleItem ammo, BattleVaporCloud cloud, int number, BattleVaporParticle start, IRandomSource random)
    {
        foreach (var (parser, owner) in new[] { ("vaporParticleAmmo", ammoOwner), ("vaporParticleWeapon", weaponOwner) })
        {
            var (script, providers) = Linked(parser, owner);
            foreach (var (place, value) in new[] { (0, start.Color), (4, start.Drift), (5, start.Density), (6, start.Lifetime) }) script.Outputs[place] = ScriptRuntimeValue.FromScalar(value);
            foreach (var (place, value) in new[] { (1, start.Offset), (2, start.Velocity), (3, start.Acceleration) }) script.Outputs[place] = Place(value);
            foreach (var (name, value) in new[] { ("weapon", weapon), ("ammo", ammo), ("random", new BattleScriptRandom(null) { Given = random }), ("rules", (object)battle.RequiredRules) })
                script.Inputs[script.InputIndex(name)] = ScriptRuntimeValue.FromReference(value);
            foreach (var (name, value) in new[] { ("particle_number", number), ("particle_number_max", cloud.Count), ("subvoxel_trajectory_distance", cloud.Distance), ("subvoxel_trajectory_distance_max", cloud.DistanceMax) })
                script.Inputs[script.InputIndex(name)] = ScriptRuntimeValue.FromScalar(value);
            foreach (var (name, value) in new[] { ("subvoxel_trajectory_forward", cloud.Forward), ("subvoxel_trajectory_right", cloud.Right), ("subvoxel_trajectory_up", cloud.Up) })
                script.Inputs[script.InputIndex(name)] = Place(value);
            Assert.Null(script.RunEach(providers));
            var made = script.Outputs;
            start = new BattleVaporParticle(made[0].Scalar, At(made[1]), At(made[2]), At(made[3]), made[4].Scalar, made[5].Scalar, made[6].Scalar);
        }
        return start;

        static ScriptRuntimeValue Place(BattlePosition at) => ScriptRuntimeValue.FromPosition((short)at.X, (short)at.Y, (short)at.Z);
        static BattlePosition At(ScriptRuntimeValue value) => new(value.Scalar, value.Y, value.Z);
    }

    public int Run(string parser, string owner, object drawn, int value, int second, int part, int frame, int shade, int burn = 0)
    {
        var run = Linked(parser, owner);
        var unit = parser.Contains("Unit", StringComparison.Ordinal);
        battle.AnimFrame = frame;
        run.Script.Outputs[0] = ScriptRuntimeValue.FromScalar(value);
        Set(unit ? "unit" : "item", ScriptRuntimeValue.FromReference(drawn));
        Set("battle_game", ScriptRuntimeValue.FromReference(battle));
        Set("rules", ScriptRuntimeValue.FromReference(battle.RequiredRules));
        Set(parser.StartsWith("select", StringComparison.Ordinal) ? "sprite_offset" : "old_pixel", ScriptRuntimeValue.FromScalar(second));
        Set("blit_part", ScriptRuntimeValue.FromScalar(part));
        Set("anim_frame", ScriptRuntimeValue.FromScalar(frame));
        Set("shade", ScriptRuntimeValue.FromScalar(shade));
        if (parser == "recolorUnitSprite") Set("burn", ScriptRuntimeValue.FromScalar(burn));
        Assert.Null(run.Script.RunEach(run.Providers));
        return run.Script.Outputs[0].Scalar;

        void Set(string name, ScriptRuntimeValue to) => run.Script.Inputs[run.Script.InputIndex(name)] = to;
    }

    private ScriptHostBindings Providers(BattleScript script)
    {
        var builder = new ScriptHostBindingsBuilder();
        foreach (var binding in script.Programs.SelectMany(static program => program.Bindings).DistinctBy(static binding => binding.Id))
        {
            var known = BattleScriptBindings.TryGet(binding.Name, out var handler);
            if (binding.Name == "GeoscapeGame.getTag") Assert.True(known);
            builder.Add(binding.Id, (_, arguments) =>
            {
                if (known) handler(_host, binding, arguments);
                else if (binding.Name == "add_burn_shade") arguments[0] = ScriptRuntimeValue.FromScalar(BurnShade(arguments[0].Scalar, arguments[1].Scalar, arguments[2].Scalar));
                else if (binding.Name == "BattleGame.getSelectedUnit") arguments[1] = ScriptRuntimeValue.FromReference(null);
                else arguments[1] = ScriptRuntimeValue.FromScalar(binding.Name.Contains("Breath", StringComparison.Ordinal) ? -1 : 0);
                return ScriptBindingResult.Success;
            });
        }
        return builder.Build();
    }

    /// <summary>ShaderDraw.h's BurnShade::func(d, s) with both the pixel, line by line.</summary>
    internal static int BurnShade(int current, int burn, int shade)
    {
        var (n, src) = ((byte)current, (byte)current);
        if (src == 0) return n;
        if (burn != 0)
        {
            var tempBurn = (byte)((src & 15) + burn);
            if (tempBurn > 26) return n;
            Shade(ref n, tempBurn > 15 ? (byte)15 : (byte)((src & 0xF0) + tempBurn), shade);
        }
        else Shade(ref n, src, shade);
        return n;

        static void Shade(ref byte dest, byte src, int shade)
        {
            if (src == 0) return;
            var newShade = (byte)(src + shade);
            dest = ((newShade ^ src) & 0xF0) != 0 ? (byte)15 : newShade;
        }
    }
}
