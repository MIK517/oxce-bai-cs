using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.Scripting.Api;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Events;
using Oxce.Scripting.Runtime;
using Oxce.Scripting.Types;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The presentation scripts of the loaded content (ADR 0055, "Presentation scripts", Phase 8 branch 3 S12). A program that asks for something the client does not know, or that fails while it runs, is not run (again): its
/// parser's default takes the place of an owner's, an event is passed over, and it is named once. The other programs of the run stay. <paramref name="warn"/> gets those messages.
/// </summary>
public sealed class BattlePresentationScripts : IBattlePresentationScripts
{
    private readonly Action<string> _warn;
    private readonly Dictionary<(string Parser, string Owner), ContentScriptArtifact> _programs = [];

    public BattlePresentationScripts(ScriptTagTable tags, Action<string> warn)
    {
        ArgumentNullException.ThrowIfNull(tags);
        ArgumentNullException.ThrowIfNull(warn);
        (Tags, _warn, Fields) = (tags, warn, BattleScriptFields.Of(tags));
        Runner = new BattleScriptRunner(tags);
        foreach (var script in tags.Content.Scripts)
        {
            if (script.Scope != ContentScriptScope.Rule || !BattleScriptFields.Parsers.Contains(script.ParserName)) continue;
            if (Fields.Unsupported(script.Program) is { } why) warn($"The {script.ParserName} script of {script.OwnerId} is not run, its default is: {why}.");
            else _programs.TryAdd((script.ParserName, script.OwnerId), script);
        }
        foreach (var parser in BattleScriptFields.Parsers)
        {
            if (Runner.Plan(parser) is not { } plan) continue;
            foreach (var item in plan.Before.Concat(plan.After))
                if (Fields.Unsupported(item.Program) is { } why) warn($"The global {parser} script '{item.Name}' at offset {item.Offset} is not run: {why}.");
            Plans[parser] = plan.Where(item => Fields.Unsupported(item.Program) is null);
        }
    }

    internal ScriptTagTable Tags { get; }
    internal BattleScriptFields Fields { get; }
    internal BattleScriptRunner Runner { get; }

    /// <summary>The events of each parser that has any the client can run.</summary>
    internal Dictionary<string, ScriptEventPlan?> Plans { get; } = [];

    /// <summary>The program of an owner that is still run.</summary>
    internal ScriptProgram? ProgramOf(string parser, string owner) => _programs.GetValueOrDefault((parser, owner))?.Program;

    /// <summary>Goes up when a program that failed is taken out: scripts that were linked before are linked again.</summary>
    internal int Version { get; private set; }

    /// <summary>The program of an owner failed.</summary>
    internal void Fail(string parser, string owner, string failure)
    {
        if (!_programs.Remove((parser, owner))) return;
        Version++;
        _warn($"The {parser} script of {owner} failed and is replaced by its default: {failure}");
    }

    /// <summary>An event failed, which ran for every owner.</summary>
    internal void Fail(string parser, ScriptGlobalEvent failed, string failure)
    {
        if (Plans.GetValueOrDefault(parser) is not { } plan || !plan.Before.Concat(plan.After).Any(item => ReferenceEquals(item, failed))) return;
        Plans[parser] = plan.Where(item => !ReferenceEquals(item, failed));
        Version++;
        _warn($"The global {parser} script '{failed.Name}' at offset {failed.Offset} failed and is not run any more: {failure}");
    }

    public IBattleSceneScripts Over(IBattleScriptScene scene) => new BattleSceneScripts(this, scene ?? throw new ArgumentNullException(nameof(scene)));
}

/// <summary>The scripts over one scene, with the objects that stand for its units, items and tiles in them. Its bindings are in <c>BattleSceneScriptBindings.cs</c>.</summary>
internal sealed partial class BattleSceneScripts : IBattleSceneScripts
{
    private const string AnimationFrameBinding = "BattleGame.getAnimFrame";

    /// <summary>What of the scene, beside the object itself, a script's answer depends on.</summary>
    [Flags]
    private enum Reads
    {
        Nothing = 0,
        Object = 1,
        BattleValues = 2,
        Screen = 4,
        Frame = 8,
        OtherObjects = 16,

        /// <summary>A unit's motion: its own, or with <see cref="OtherObjects"/> perhaps another's.</summary>
        Motion = 32,
    }

    /// <summary>An owner's script of a parser: null programs run nothing.</summary>
    private sealed class OwnedScript(BattleSceneScripts scripts, string parser, string owner)
    {
        public string Parser { get; } = parser;
        public string Owner { get; } = owner;
        private ScriptProgram? _program;
        private ScriptEventPlan? _plan;

        public BattleScript? Script { get; private set; }
        public ScriptHostBindings Providers { get; private set; } = ScriptHostBindings.Empty;
        public Reads Reads { get; private set; }

        /// <summary>The <see cref="BattlePresentationScripts.Version"/> it was linked at.</summary>
        public int Version { get; private set; }

        /// <summary>Neither the owner nor an event has a program: the default alone runs.</summary>
        public bool IsDefault { get; private set; }

        /// <summary>The inputs the programs look at, by name.</summary>
        public HashSet<string> Inputs { get; } = [];

        public OwnedScript Link()
        {
            var content = scripts._content;
            (_program, _plan, Version) = (content.ProgramOf(Parser, Owner), content.Plans.GetValueOrDefault(Parser), content.Version);
            IsDefault = _program is null && _plan is null;
            Script = content.Runner.Create(Parser, _plan, _program);
            (Reads, Providers) = (Reads.Nothing, scripts.ProvidersOf(Script.Programs));
            Inputs.Clear();
            foreach (var part in Script.Programs)
            {
                foreach (var binding in part.Bindings) Reads |= ReadsOf(binding);
                foreach (var register in part.Registers)
                    if (register.IsInput && part.Instructions.Any(instruction => instruction.Operands.Any(operand => operand.Kind == ScriptOperandKind.Register && operand.Scalar == register.Offset))) Inputs.Add(register.Name);
            }
            // What of a colour depends on the frame and on the pixel under it is followed run by run, as nearly all runs of a mod's events end at a tag that is not set.
            if (Parser.StartsWith("recolor", StringComparison.Ordinal) && ((Reads & Reads.Frame) != 0 || Inputs.Contains("anim_frame") || Inputs.Contains("old_pixel")))
                Script.Follow(static input => (byte)(input switch { "anim_frame" => BattleColorInfluence.Frame, "old_pixel" => BattleColorInfluence.Destination, _ => BattleColorInfluence.None }),
                    static binding => (byte)(binding == AnimationFrameBinding ? BattleColorInfluence.Frame : BattleColorInfluence.None));
            return this;
        }

        public void Set(string input, ScriptRuntimeValue value) => Script!.Inputs[Script.InputIndex(input)] = value;

        public void Set(string input, int value) => Set(input, ScriptRuntimeValue.FromScalar(value));

        public void Set(string input, object? value) => Set(input, ScriptRuntimeValue.FromReference(value));

        /// <summary>Runs the programs on what was set; one that fails is left out from now on, for an owner's the default takes its place, and false tells to set all again.</summary>
        public bool TryRun()
        {
            string? failure;
            try
            {
                failure = Script!.RunEach(Providers);
            }
            // A mod's program must not stop the drawing: a handler that finds a rule missing throws, where the reference reads on.
            catch (Exception error) when (error is InvalidOperationException or KeyNotFoundException or ArgumentException or IndexOutOfRangeException or InvalidCastException or ArithmeticException or NullReferenceException)
            {
                failure = error.Message;
            }
            if (failure is null) return true;
            var after = Script!.Running - (_plan?.Before.Count ?? 0) - 1;
            if (after >= 0) scripts._content.Fail(Parser, _plan!.After[after], failure);
            else if (after < -1) scripts._content.Fail(Parser, _plan!.Before[Script.Running], failure);
            else if (_program is null) throw new InvalidOperationException($"The default {Parser} script failed: {failure}");
            else scripts._content.Fail(Parser, Owner, failure);
            Link();
            return false;
        }
    }

    private readonly BattlePresentationScripts _content;
    private readonly IBattleScriptScene _scene;
    private readonly BattleScriptHost _rules;
    private readonly Dictionary<(string Parser, string Owner), OwnedScript> _scripts = [];
    private readonly Dictionary<(OwnedScript Script, int Id, int Part, int Shade), PixelColors> _colors = [];

    /// <summary>What the tables of colours are made of.</summary>
    internal BattleColorPages ColorPages { get; } = new();

    internal BattleSceneScripts(BattlePresentationScripts content, IBattleScriptScene scene)
    {
        (_content, _scene) = (content, scene);
        _rules = new BattleScriptHost(null, content.Tags);
        (_game, _geoscape, _time) = (new SceneGame(), new SceneGeoscape(), new SceneTime());
    }

    private OwnedScript ScriptOf(string parser, string owner)
    {
        if (!_scripts.TryGetValue((parser, owner), out var script)) _scripts[(parser, owner)] = script = new OwnedScript(this, parser, owner).Link();
        // One of its programs may have failed for another owner or scene.
        if (script.Version != _content.Version) script.Link();
        return script;
    }

    public int UnitSprite(int unitId, int sprite, int offset, int part, int animationFrame, int shade) =>
        UnitSprite(null, unitId, sprite, offset, part, animationFrame, shade);

    /// <summary>With the script of another armor than the unit's, for the tests, which run every program of a content over a battle's units.</summary>
    internal int UnitSprite(string? armorId, int unitId, int sprite, int offset, int part, int animationFrame, int shade) =>
        Unit(unitId) is { } unit ? Sprite(ScriptOf("selectUnitSprite", armorId ?? unit.ArmorId), "unit", unit, sprite, offset, part, animationFrame, shade) : sprite + offset;

    public int ItemSprite(int itemId, string itemType, int sprite, int offset, int part, int animationFrame, int shade) =>
        ItemSprite(itemType, itemId, itemType, sprite, offset, part, animationFrame, shade);

    internal int ItemSprite(string owner, int itemId, string itemType, int sprite, int offset, int part, int animationFrame, int shade) =>
        Sprite(ScriptOf("selectItemSprite", owner), "item", Item(itemId, itemType), sprite, offset, part, animationFrame, shade);

    private int Sprite(OwnedScript script, string kind, object drawn, int sprite, int offset, int part, int animationFrame, int shade)
    {
        // setDefault's "add sprite_index sprite_offset".
        while (!script.IsDefault)
        {
            _frame = animationFrame;
            script.Script!.Outputs[0] = ScriptRuntimeValue.FromScalar(sprite);
            script.Set("sprite_offset", offset);
            SetDrawn(script, kind, drawn, part, animationFrame, shade);
            if (script.TryRun()) return script.Script!.Outputs[0].Scalar;
        }
        return sprite + offset;
    }

    private void SetDrawn(OwnedScript script, string kind, object? drawn, int part, int animationFrame, int shade)
    {
        script.Set(kind, drawn);
        script.Set("battle_game", _game);
        script.Set("rules", _rules.Rules);
        script.Set("blit_part", part);
        script.Set("anim_frame", animationFrame);
        script.Set("shade", shade);
    }

    public BattlePixelColors UnitColors(int unitId, int part, int animationFrame, int shade, int burn) => UnitColors(null, unitId, part, animationFrame, shade, burn);

    internal BattlePixelColors UnitColors(string? armorId, int unitId, int part, int animationFrame, int shade, int burn)
    {
        var unit = Unit(unitId);
        return Colors(ScriptOf("recolorUnitSprite", armorId ?? unit?.ArmorId ?? ""), "unit", unit, unitId, part, animationFrame, shade, burn);
    }

    public BattlePixelColors ItemColors(int itemId, string itemType, int part, int animationFrame, int shade) =>
        ItemColors(itemType, itemId, itemType, part, animationFrame, shade);

    internal BattlePixelColors ItemColors(string owner, int itemId, string itemType, int part, int animationFrame, int shade) =>
        Colors(ScriptOf("recolorItemSprite", owner), "item", Item(itemId, itemType), itemId, part, animationFrame, shade, burn: null);

    private PixelColors Colors(OwnedScript script, string kind, object? drawn, int id, int part, int animationFrame, int shade, int? burn)
    {
        // A script that looks at nothing but the pixel and the shade, as most items' does, has one table for each shade.
        if (script.Reads == Reads.Nothing && !script.Inputs.Contains("burn")) id = -1;
        // The parts of a large unit have shades of their own, and so has a unit in the light of two tiles.
        var key = (script, id, script.Inputs.Contains("blit_part") ? part : -1, script.Inputs.Contains("shade") ? shade : -1);
        if (!_colors.TryGetValue(key, out var colors)) _colors[key] = colors = new PixelColors(this, script, kind);
        colors.Take(drawn, part, animationFrame, shade, burn);
        return colors;
    }

    /// <summary>What a table was made from beside the animation's frame: with the same it is still good.</summary>
    private readonly record struct Made(object? View, object? Values, BattleUnitMotion Motion, object? Battle, BattleScreenState Screen, long Revision, long MotionRevision, int? Burn, int Version);

    private sealed class PixelColors(BattleSceneScripts scripts, OwnedScript script, string kind) : BattlePixelColors(scripts.ColorPages)
    {
        private Made _made;
        private object? _drawn;
        private int _part, _frame, _shade;

        public void Take(object? drawn, int part, int animationFrame, int shade, int? burn)
        {
            (_drawn, _part, _shade) = (drawn, part, shade);
            var scene = scripts._scene;
            var reads = script.Reads;
            var made = new Made(null, null, default, (reads & Reads.BattleValues) != 0 ? scene.ScriptBattleValues : null, (reads & Reads.Screen) != 0 ? scene.Screen with { AnimationFrame = 0 } : default,
                (reads & Reads.OtherObjects) != 0 ? scene.Revision : 0, (reads & (Reads.OtherObjects | Reads.Motion)) == (Reads.OtherObjects | Reads.Motion) ? scene.MotionRevision : 0, burn, script.Version);
            if ((reads & Reads.Object) != 0)
                made = drawn switch
                {
                    SceneUnit unit => made with { View = unit.View, Values = unit.Values, Motion = (reads & Reads.Motion) != 0 ? scene.MotionOf(unit.Id) : default },
                    SceneItem item => made with { Values = item.Values },
                    _ => made,
                };
            if (_made != made) Forget();
            else if (_frame != animationFrame) ForgetFrame();
            (_made, _frame) = (made, animationFrame);
        }

        protected override int Run(byte source, byte destination, out BattleColorInfluence influence)
        {
            while (true)
            {
                scripts._frame = _frame;
                script.Script!.Outputs[0] = ScriptRuntimeValue.FromScalar(source);
                script.Set("old_pixel", destination);
                scripts.SetDrawn(script, kind, _drawn, _part, _frame, _shade);
                if (_made.Burn is { } burn) script.Set("burn", burn);
                if (script.TryRun())
                {
                    influence = (BattleColorInfluence)(script.Script!.Influence?.Answer ?? 0);
                    return script.Script!.Outputs[0].Scalar;
                }
                Forget();
            }
        }
    }

    public int MoveSound(int unitId, int phase, BattleStepSounds sounds, bool arrived, bool standing = false) => MoveSound(null, unitId, phase, sounds, arrived, standing);

    internal int MoveSound(string? armorId, int unitId, int phase, BattleStepSounds sounds, bool arrived, bool standing)
    {
        ArgumentNullException.ThrowIfNull(sounds);
        var usual = sounds.DefaultAt(phase, arrived, standing);
        if (Unit(unitId) is not { } unit) return usual;
        var script = ScriptOf("selectMoveSoundUnit", armorId ?? unit.ArmorId);
        while (!script.IsDefault)
        {
            _frame = _scene.Screen.AnimationFrame;
            script.Script!.Outputs[0] = ScriptRuntimeValue.FromScalar(usual);
            script.Set("unit", unit);
            script.Set("rules", _rules.Rules);
            script.Set("walking_phase", phase);
            script.Set("unit_sound_index", sounds.UnitSound);
            script.Set("tile_sound_index", sounds.FootstepAt(phase, arrived));
            script.Set("base_tile_sound_index", sounds.WalkOffset);
            script.Set("base_tile_sound_offset", arrived ? sounds.ToFootstep : sounds.FromFootstep);
            script.Set("base_fly_sound_index", sounds.FlyingSound);
            script.Set("move", (int)sounds.Move);
            if (script.TryRun()) return script.Script!.Outputs[0].Scalar;
        }
        return usual;
    }

    public BattleVaporParticle Vapor(BattleVaporCloud cloud, int number, BattleVaporParticle start, IRandomSource random) => Vapor(null, null, cloud, number, start, random);

    internal BattleVaporParticle Vapor(string? ammoOwner, string? weaponOwner, BattleVaporCloud cloud, int number, BattleVaporParticle start, IRandomSource random)
    {
        ArgumentNullException.ThrowIfNull(cloud);
        ArgumentNullException.ThrowIfNull(random);
        // The ammunition's program or its default, then the weapon's, which has no default.
        var particle = Vapor(ScriptOf("vaporParticleAmmo", ammoOwner ?? cloud.AmmoType), cloud, number, start, random);
        var weapon = ScriptOf("vaporParticleWeapon", weaponOwner ?? cloud.WeaponType);
        return weapon.IsDefault ? particle : Vapor(weapon, cloud, number, particle, random);
    }

    private BattleVaporParticle Vapor(OwnedScript script, BattleVaporCloud cloud, int number, BattleVaporParticle start, IRandomSource random)
    {
        _random.Given = random;
        do
        {
            _frame = _scene.Screen.AnimationFrame;
            var outputs = script.Script!.Outputs;
            (outputs[0], outputs[1], outputs[2], outputs[3]) = (ScriptRuntimeValue.FromScalar(start.Color), ValueOf(start.Offset), ValueOf(start.Velocity), ValueOf(start.Acceleration));
            (outputs[4], outputs[5], outputs[6]) = (ScriptRuntimeValue.FromScalar(start.Drift), ScriptRuntimeValue.FromScalar(start.Density), ScriptRuntimeValue.FromScalar(start.Lifetime));
            script.Set("particle_number", number);
            script.Set("particle_number_max", cloud.Count);
            script.Set("weapon", Item(cloud.WeaponId, cloud.WeaponType));
            script.Set("ammo", Item(cloud.AmmoId, cloud.AmmoType));
            script.Set("subvoxel_trajectory_distance", cloud.Distance);
            script.Set("subvoxel_trajectory_distance_max", cloud.DistanceMax);
            script.Set("subvoxel_trajectory_forward", ValueOf(cloud.Forward));
            script.Set("subvoxel_trajectory_right", ValueOf(cloud.Right));
            script.Set("subvoxel_trajectory_up", ValueOf(cloud.Up));
            script.Set("random", _random);
            script.Set("rules", _rules.Rules);
        }
        while (!script.TryRun());
        var made = script.Script!.Outputs;
        return new BattleVaporParticle(made[0].Scalar, PositionOf(made[1]), PositionOf(made[2]), PositionOf(made[3]), made[4].Scalar, made[5].Scalar, made[6].Scalar);
    }

    private static ScriptRuntimeValue ValueOf(BattlePosition at) => ScriptRuntimeValue.FromPosition((short)at.X, (short)at.Y, (short)at.Z);

    private static BattlePosition PositionOf(ScriptRuntimeValue value) => new(value.Scalar, value.Y, value.Z);

    private static Reads ReadsOf(ScriptBindingDeclaration binding)
    {
        var name = binding.Name;
        if (name is "BattleGame.isAltPressed" or "BattleGame.isCtrlPressed" or "BattleGame.isShiftPressed" or "BattleGame.getDebugVisionMode" or "BattleGame.isNightVisionEnabled" or "BattleGame.getNightVisionColor") return Reads.Screen;
        if (name == AnimationFrameBinding) return Reads.Frame;
        if (name is "BattleGame.getTag" or "RuleMod.getTag" || name.StartsWith("GeoscapeGame.", StringComparison.Ordinal) || name.StartsWith("Time.", StringComparison.Ordinal)) return Reads.BattleValues;
        if (IsOfMotion(name)) return Reads.Object | Reads.Motion;
        if (name.StartsWith("BattleGame.", StringComparison.Ordinal) || name.StartsWith("Tile.", StringComparison.Ordinal) || name == "BattleUnit.getTileShade") return Reads.OtherObjects | Reads.BattleValues;
        if (!name.StartsWith("Battle", StringComparison.Ordinal) && !name.StartsWith("GeoscapeSoldier.", StringComparison.Ordinal)) return Reads.Nothing;
        return BattleScriptFields.ReferenceOf(binding) is "BattleUnit" or "BattleItem" ? Reads.Object | Reads.OtherObjects : Reads.Object;
    }
}
