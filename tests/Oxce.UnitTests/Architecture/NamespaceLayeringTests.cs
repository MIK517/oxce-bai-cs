using System.Reflection;
using System.Reflection.Emit;
using Oxce.Gameplay.Contracts;
using Oxce.UnitTests.Architecture.Planted;
using Xunit;

namespace Oxce.UnitTests.Architecture;

/// <summary>
/// The namespace-level layering of the host boundary (Phase 7 branch 6, audit B5; ADR 0037). The commands, events, views and reasons that
/// the session, the battle and the clients share live in <c>Oxce.Gameplay.Contracts</c>; the contracts depend on no implementation
/// namespace, <c>Sessions</c> and <c>Battles</c> do not reference each other, and <c>Oxce.Engine</c> reads the game through the contracts
/// and the session only. The check reads the compiled assemblies: every type's base types, interfaces, members' signatures and the types
/// named in method bodies (calls, constructions, field accesses, type tests), including the closures and state machines nested in a type.
/// </summary>
public sealed class NamespaceLayeringTests
{
    private const string Contracts = "Oxce.Gameplay.Contracts";
    private const string Sessions = "Oxce.Gameplay.Sessions";
    private const string Battles = "Oxce.Gameplay.Battles";
    private const string Campaigns = "Oxce.Gameplay.Campaigns";
    private const string CampaignWorld = "Oxce.Gameplay.Campaigns.World";

    /// <summary>
    /// Rules over the types of <c>Oxce.Gameplay</c>: types in <paramref name="From"/> (the namespace and below) may not reference
    /// <paramref name="Forbidden"/> (each a namespace and below) nor the named types in <paramref name="ForbiddenTypes"/>; and when
    /// <paramref name="Allowed"/> is set it is an allow-list: a referenced type must be in one of those namespaces (and below) or be one of
    /// <paramref name="AllowedTypes"/>. Not seen by the scan: custom attributes, generic constraints and inlined constants (an enum literal or
    /// a <c>const</c> of an internal type leaves no token).
    /// </summary>
    private sealed record Rule(string From, string[] Forbidden, string[] ForbiddenTypes, string Why, string[]? Allowed = null, string[]? AllowedTypes = null);

    /// <summary>The campaign's base command, event and reason types the contracts are built on (the rest of <c>Campaigns</c> is implementation).</summary>
    private static readonly string[] ContractCampaignTypes =
    [
        "Oxce.Gameplay.Campaigns.ICampaignCommand",
        "Oxce.Gameplay.Campaigns.ICampaignEvent",
        "Oxce.Gameplay.Campaigns.ICampaignCommandTarget",
        "Oxce.Gameplay.Campaigns.CampaignCommandResult",
        "Oxce.Gameplay.Campaigns.CampaignReason",
        "Oxce.Gameplay.Campaigns.CampaignTimeSpeed",
        // The session port (ADR 0053): typed queries and the clock view's time.
        "Oxce.Gameplay.Campaigns.ICampaignQueryProvider",
        "Oxce.Gameplay.Campaigns.CampaignTime",
    ];

    private static readonly string[] ImplementationNamespaces = [Battles, Sessions, CampaignWorld];

    private static readonly Rule[] ProductionRules =
    [
        new(Contracts, ImplementationNamespaces, ["Oxce.Gameplay.Campaigns.CampaignState"],
            "the contracts are shared immutable data: commands, events, views and reasons name no implementation",
            Allowed: [Contracts], AllowedTypes: ContractCampaignTypes),
        new(Sessions, [Battles], [],
            "the session reaches the battle through its contracts (ICampaignQueryProvider, IBattleHostQueries and the like)"),
        new(Battles, [Sessions], [],
            "the battle knows nothing of the session; a unit command is the contracts' IUnitCommand"),

        // Oxce.Engine: contracts and the session only. Exemption: the geoscape screens use the campaign's commands, events and views
        // (Oxce.Gameplay.Campaigns, in 17 files) and the world's (Oxce.Gameplay.Campaigns.World, in 10); those are the campaign's contracts and are
        // not moved yet. Phase 8's client work finishes the geoscape screens' contracts and removes both from this list (plan, branch 6 B5).
        // The host types (ADR 0053): a screen reaches the host through ISessionPort only, and the app composes the session and
        // pumps it (its GameSession).
        new("Oxce.Engine", [Battles], ["Oxce.Gameplay.Campaigns.CampaignState", "Oxce.Gameplay.Sessions.CampaignSession", "Oxce.Gameplay.Sessions.SessionHandle", "Oxce.Gameplay.Sessions.SessionRun",
                "Oxce.Gameplay.Sessions.SessionClock"],
            "the engine reads the battle through the contracts and the session port, holds no campaign and builds no host",
            Allowed: [Contracts, Sessions, Campaigns, CampaignWorld]),
    ];

    [Fact]
    public void ProductionNamespacesFollowTheLayering()
    {
        var gameplay = typeof(Oxce.Gameplay.AssemblyMarker).Assembly;
        var engine = typeof(Oxce.Engine.ScreenNavigator).Assembly;

        var violations = new List<string>();
        foreach (var rule in ProductionRules)
            violations.AddRange(Check(rule.From == "Oxce.Engine" ? engine : gameplay, rule, gameplay));

        Assert.True(violations.Count == 0, "Layering violations:\n" + string.Join("\n", violations.Distinct().Order()));
    }

    /// <summary>
    /// The runtime content projections of <c>Oxce.Mods</c> the screens read (ADR 0053); any other type of the assembly (the YAML layer, the
    /// loader, the rule definitions) is the host's. A type comes off the list when no screen names it (<see cref="TheEngineModsListIsStillUsed"/>).
    /// </summary>
    private static readonly string[] EngineModsTypes =
    [
        // The linked rules (Oxce.Mods.Rulesets.Runtime) and the mission zones the globe draws.
        "Oxce.Mods.Rulesets.Runtime.AlienDeploymentRuleFamily",
        "Oxce.Mods.Rulesets.Runtime.CountryRuleFamily",
        "Oxce.Mods.Rulesets.Runtime.CraftRuleFamily",
        "Oxce.Mods.Rulesets.Runtime.EventRuleFamily",
        "Oxce.Mods.Rulesets.Runtime.FacilityRuleFamily",
        "Oxce.Mods.Rulesets.Runtime.RegionRuleFamily",
        "Oxce.Mods.Rulesets.Runtime.RuleHandle`1",
        "Oxce.Mods.Rulesets.Runtime.RuntimeAlienDeploymentRule",
        "Oxce.Mods.Rulesets.Runtime.RuntimeCampaignSettings",
        "Oxce.Mods.Rulesets.Runtime.RuntimeCountryRule",
        "Oxce.Mods.Rulesets.Runtime.RuntimeCraftRule",
        "Oxce.Mods.Rulesets.Runtime.RuntimeEventPayload",
        "Oxce.Mods.Rulesets.Runtime.RuntimeEventRule",
        "Oxce.Mods.Rulesets.Runtime.RuntimeFacilityRule",
        "Oxce.Mods.Rulesets.Runtime.RuntimeGlobe",
        "Oxce.Mods.Rulesets.Runtime.RuntimeGlobeColors",
        "Oxce.Mods.Rulesets.Runtime.RuntimeGlobeLabel",
        "Oxce.Mods.Rulesets.Runtime.RuntimeGlobePolyline",
        "Oxce.Mods.Rulesets.Runtime.RuntimeRegionRule",
        "Oxce.Mods.Rulesets.Runtime.RuntimeRuleCatalog",
        "Oxce.Mods.Rulesets.Runtime.RuntimeRuleFamily`2",
        "Oxce.Mods.Rulesets.Runtime.RuntimeRule`1",
        "Oxce.Mods.Rulesets.Runtime.RuntimeUfoRule",
        "Oxce.Mods.Rulesets.Runtime.UfoRuleFamily",
        "Oxce.Mods.Rulesets.CampaignStart.MissionArea",
        "Oxce.Mods.Rulesets.CampaignStart.MissionZone",
        // The presentation projection the geoscape's images read (branch 1 S5).
        "Oxce.Mods.Rulesets.Runtime.RuntimeImage",
        "Oxce.Mods.Rulesets.Runtime.RuntimePalette",
        "Oxce.Mods.Rulesets.Runtime.RuntimeMusicFormat",
        "Oxce.Mods.Rulesets.Runtime.RuntimePresentationContent",
        "Oxce.Mods.Rulesets.Runtime.RuntimeSurfaceSet",
        // The table of the battle's vapour (branch 3 S7).
        "Oxce.Mods.Rulesets.Runtime.RuntimeTransparencyTable",
        // How the battle's things look (branch 3 S11).
        "Oxce.Mods.Rulesets.Runtime.RuntimeBattleLook",
        "Oxce.Mods.Rulesets.Runtime.RuntimeBattlePresentation",
        "Oxce.Mods.Rulesets.Runtime.RuntimeItemPresentation",
        "Oxce.Mods.Rulesets.Runtime.RuntimeTerrainObject",
        // What a unit is drawn from (branch 3 S13).
        "Oxce.Mods.Rulesets.Runtime.RuntimeArmorLook",
        "Oxce.Mods.Rulesets.Runtime.RuntimeHeldItemLook",
        // What the battle's panel shows of a unit and its hands (branch 3 S16).
        "Oxce.Mods.Rulesets.Runtime.RuntimeAvatarLook",
        "Oxce.Mods.Rulesets.Runtime.RuntimeHandItemLook",
        "Oxce.Mods.Rulesets.Runtime.RuntimeSoldierLook",
        // Where the inventory's sections are drawn (branch 4 S6).
        "Oxce.Mods.Rulesets.Runtime.RuntimeInventorySectionLook",
        "Oxce.Mods.Rulesets.Runtime.RuntimeInventorySlot",
        // What a medikit's screen is drawn with (branch 4 S12).
        "Oxce.Mods.Rulesets.Runtime.RuntimeMedikitLook",
        // What the screen base and its surfaces read (branch 1 S8).
        "Oxce.Mods.Rulesets.Runtime.RuntimeFont",
        "Oxce.Mods.Rulesets.Runtime.RuntimeInterface",
        "Oxce.Mods.Rulesets.Runtime.RuntimeInterfaceElement",
        "Oxce.Mods.Rulesets.Runtime.RuntimeLanguage",
        "Oxce.Mods.Rulesets.Presentation.PresentationConstants",
        // What the text widget draws with (branch 1 S9).
        "Oxce.Mods.Rulesets.Runtime.RuntimeFontGlyph",
        "Oxce.Mods.Rulesets.Runtime.RuntimeFontImage",
        "Oxce.Mods.Rulesets.Runtime.TextDirection",
        "Oxce.Mods.Rulesets.Runtime.TextWrapping",
        // The sounds that the audio service names and the edition they are from (branch 5 S2).
        "Oxce.Mods.Rulesets.Runtime.RuntimeInterfaceSounds",
        "Oxce.Mods.Rulesets.Runtime.RuntimeSoundFormat",
        "Oxce.Mods.Rulesets.Runtime.RuntimeSoundSets",
    ];

    [Fact]
    public void TheEngineReadsOnlyTheModsProjectionsAndNoSave()
    {
        var engine = typeof(Oxce.Engine.ScreenNavigator).Assembly;
        var violations = Check(engine, new Rule("Oxce.Engine", [], [], "the screens read the runtime content projections only", Allowed: [], AllowedTypes: EngineModsTypes),
                typeof(Oxce.Mods.AssemblyMarker).Assembly)
            .Concat(Check(engine, new Rule("Oxce.Engine", ["Oxce.Savegames"], [], "saves are the host's"), typeof(Oxce.Savegames.AssemblyMarker).Assembly))
            .Distinct().Order().ToArray();
        Assert.True(violations.Length == 0, "Layering violations:\n" + string.Join("\n", violations));
    }

    [Fact]
    public void TheEngineModsListIsStillUsed()
    {
        var engine = typeof(Oxce.Engine.ScreenNavigator).Assembly;
        var named = Check(engine, new Rule("Oxce.Engine", [], [], "probe", Allowed: []), typeof(Oxce.Mods.AssemblyMarker).Assembly).ToArray();
        foreach (var type in EngineModsTypes)
            Assert.True(named.Any(line => line.Contains("-> " + type + " ", StringComparison.Ordinal)), $"{type} is listed but no Engine type names it.");
    }

    [Fact]
    public void ContractsAreNotEmptyAndHoldTheSessionAndBattleBoundary()
    {
        var gameplay = typeof(Oxce.Gameplay.AssemblyMarker).Assembly;
        var names = gameplay.GetTypes().Where(static type => type.Namespace == Contracts).Select(static type => type.Name).ToHashSet();

        foreach (var expected in new[] { "PlayerId", "IUnitCommand", "IUnitControllers", "SessionEvents", "SessionReasons", "ISessionClient",
                     "SelectClockSpeed", "HostNotice", "ISessionPort", "IPendingCommand", "SessionClockView", "IBattleHostQueries", "IBattlePlayerQueries", "WalkUnit", "UnitHit", "BattleOverview",
                     "BattleMovementReasons", "BattleShotReasons" })
            Assert.Contains(expected, names);

        // The implementations stay where they are.
        Assert.DoesNotContain("CampaignSession", names);
        Assert.DoesNotContain("BattleState", names);
        Assert.DoesNotContain("BattleEventSink", names);
    }

    [Fact]
    public void EveryBattleReasonClassLivesInTheContracts()
    {
        // The plan's B5: reasons are contracts. A class of CampaignReason fields in Battles (S15's skill reasons were once) fails here.
        var gameplay = typeof(Oxce.Gameplay.AssemblyMarker).Assembly;
        var strays = gameplay.GetTypes()
            .Where(static type => type.Namespace == Battles && type.IsAbstract && type.IsSealed &&
                type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Any(static field => field.FieldType == typeof(Oxce.Gameplay.Campaigns.CampaignReason)))
            .Select(static type => type.Name).ToArray();
        Assert.Empty(strays);
        Assert.Contains("BattleSkillReasons", gameplay.GetTypes().Where(static type => type.Namespace == Contracts).Select(static type => type.Name));
    }

    [Fact]
    public void TheCheckFindsPlantedReferences()
    {
        // The planted types stand in the namespace "Oxce.UnitTests.Architecture.Planted" and each names Battles in one way; the rule must find all of
        // them, so a check that stopped looking at signatures or at method bodies fails here.
        var rule = new Rule("Oxce.UnitTests.Architecture.Planted", [Battles], [], "planted");
        var found = Check(typeof(NamespaceLayeringTests).Assembly, rule, typeof(Oxce.Gameplay.AssemblyMarker).Assembly).ToArray();
        var text = string.Join("\n", found);

        foreach (var planted in new[] { nameof(PlantedInterface), nameof(PlantedImplements), nameof(PlantedField), nameof(PlantedProperty), nameof(PlantedLocal),
                     nameof(PlantedParameter), nameof(PlantedGeneric), nameof(PlantedBody), nameof(PlantedStaticCall),
                     nameof(PlantedLambda), nameof(PlantedTypeTest) })
            Assert.True(text.Contains("Planted." + planted + " ", StringComparison.Ordinal), $"{planted} was not found; found:\n{text}");

        Assert.DoesNotContain("PlantedClean", text);

        // An allow-list: a type of a namespace that is not listed is found, one of a listed namespace or a listed type is not.
        var allow = new Rule("Oxce.UnitTests.Architecture.Planted", [], [], "planted", Allowed: [Contracts], AllowedTypes: ["Oxce.Gameplay.Campaigns.ICampaignEvent"]);
        var allowText = string.Join('\n', Check(typeof(NamespaceLayeringTests).Assembly, allow, typeof(Oxce.Gameplay.AssemblyMarker).Assembly));
        Assert.Contains("Planted.PlantedRoot ", allowText, StringComparison.Ordinal);
        Assert.Contains("Planted.PlantedCampaign ", allowText, StringComparison.Ordinal);
        Assert.DoesNotContain("PlantedAllowed", allowText);

        // A forbidden type name is found too, whatever its namespace.
        var typeRule = new Rule("Oxce.UnitTests.Architecture.Planted", [], [typeof(Oxce.Gameplay.Campaigns.CampaignState).FullName!], "planted");
        var typeFound = Check(typeof(NamespaceLayeringTests).Assembly, typeRule, typeof(Oxce.Gameplay.AssemblyMarker).Assembly).ToArray();
        Assert.Contains(typeFound, static line => line.Contains("Planted.PlantedCampaign ", StringComparison.Ordinal));
        Assert.DoesNotContain(typeFound, static line => line.Contains("PlantedField ", StringComparison.Ordinal));
    }

    [Fact]
    public void TheEngineExemptionsAreStillUsed()
    {
        // The two campaign namespaces are exempt for the geoscape screens; when a screen stops using one, the exemption goes (and the plan's B5 note with it).
        var engine = typeof(Oxce.Engine.ScreenNavigator).Assembly;
        var gameplay = typeof(Oxce.Gameplay.AssemblyMarker).Assembly;
        foreach (var exempt in new[] { Campaigns, CampaignWorld })
        {
            var rule = new Rule("Oxce.Engine", [exempt], [], "probe");
            Assert.NotEmpty(Check(engine, rule, gameplay));
        }
    }

    /// <summary>
    /// ADR 0055: after a map is generated or loaded, its tiles are written by the map and sight component alone (<c>BattleField</c>), which is where the map's events are raised. The list is exact, so a writer that goes is taken off it.
    /// </summary>
    [Fact]
    public void OnlyTheMapComponentWritesTheMapsTiles()
    {
        Assert.Equal(["BattleField", "BattleMapGenerator", "BattleState.RestoreMap"], Writers(typeof(Oxce.Gameplay.Battles.BattleMap),
        [
            "SetPart", "SetDoorFrame", "SetSmoke", "SetFire", "SetUnitAt", "SetDiscovered", "SetLastExplored", "SetVisibility",
            "AddLight", "ResetLightMulti", "SetLightCache",
        ]));
    }

    /// <summary>ADR 0055: a unit changes sides through <c>BattleState.ChangeFaction</c>, which tells both sides what they see by it; a load and the debriefing, which no side watches, write it themselves.</summary>
    [Fact]
    public void AUnitChangesSidesInOnePlace() => Assert.Equal(["BattleState.ChangeFaction", "BattleState.Load", "BattleState.TransformSpawningUnits"],
        Writers(typeof(Oxce.Gameplay.Battles.BattleUnit), ["set_Faction"]));

    /// <summary>The types whose compiled code calls the methods of <paramref name="owner"/> named, itself aside.</summary>
    private static SortedSet<string> Writers(Type owner, string[] written)
    {
        foreach (var name in written) Assert.Contains(owner.GetMethods(AllMembers), method => method.Name == name);
        var writers = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var type in owner.Assembly.GetTypes())
        {
            if (Outermost(type) == owner) continue;
            var typeArguments = type.IsGenericTypeDefinition ? type.GetGenericArguments() : null;
            foreach (var method in type.GetMethods(AllMembers).Cast<MethodBase>().Concat(type.GetConstructors(AllMembers)))
            {
                if (method.GetMethodBody()?.GetILAsByteArray() is not { } il) continue;
                var methodArguments = method.IsGenericMethodDefinition ? method.GetGenericArguments() : null;
                foreach (var token in MemberTokens(il))
                {
                    MemberInfo? member;
                    try { member = type.Module.ResolveMember(token, typeArguments, methodArguments); }
                    catch (ArgumentException) { continue; }
                    // A battle's own methods are named one by one: it also reads a saved map in.
                    if (member is MethodInfo called && called.DeclaringType == owner && written.Contains(called.Name))
                        writers.Add(Outermost(type).Name + (Outermost(type).Name == "BattleState" ? "." + method.Name : ""));
                }
            }
        }
        return writers;
    }

    private static IEnumerable<string> Check(Assembly assembly, Rule rule, Assembly gameplay)
    {
        foreach (var type in assembly.GetTypes())
        {
            if (!InNamespace(NamespaceOf(type), rule.From)) continue;
            foreach (var referenced in References(type))
            {
                var target = referenced.IsGenericType && !referenced.IsGenericTypeDefinition ? referenced.GetGenericTypeDefinition() : referenced;
                if (target.Assembly != gameplay) continue;
                var ns = NamespaceOf(target);
                // A coverage run instruments the assembly with a hit tracker of its own that every instrumented method names; it is not the code's.
                if (InNamespace(ns, CoverageTracker)) continue;
                var name = Outermost(target).FullName;
                var forbidden = rule.Forbidden.Any(prefix => InNamespace(ns, prefix)) || rule.ForbiddenTypes.Contains(name)
                    || (rule.Allowed is { } allowed && !allowed.Any(prefix => InNamespace(ns, prefix)) && rule.AllowedTypes?.Contains(name) != true);
                if (forbidden)
                    yield return $"{OutermostName(type)} -> {Outermost(target).FullName} ({rule.Why})";
            }
        }
    }

    private static string OutermostName(Type type) => Outermost(type).FullName!.Replace('+', '.');

    private static Type Outermost(Type type)
    {
        while (type.DeclaringType is { } outer) type = outer;
        return type;
    }

    private static string NamespaceOf(Type type) => Outermost(type).Namespace ?? "";

    private static bool InNamespace(string ns, string prefix) =>
        ns == prefix || ns.StartsWith(prefix + ".", StringComparison.Ordinal);

    private const string CoverageTracker = "Coverlet.Core.Instrumentation.Tracker";

    private const BindingFlags AllMembers = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static List<Type> References(Type type)
    {
        var typeArguments = type.IsGenericTypeDefinition ? type.GetGenericArguments() : null;
        var found = new List<Type>();

        void Add(Type? t)
        {
            if (t is null || t.IsGenericParameter) return;
            if (t.HasElementType) { Add(t.GetElementType()); return; }
            if (t.IsGenericType)
            {
                foreach (var argument in t.GetGenericArguments()) Add(argument);
                found.Add(t);
                return;
            }
            found.Add(t);
        }

        Add(type.BaseType);
        foreach (var contract in type.GetInterfaces()) Add(contract);

        foreach (var field in type.GetFields(AllMembers)) Add(field.FieldType);
        foreach (var property in type.GetProperties(AllMembers))
        {
            Add(property.PropertyType);
            foreach (var parameter in property.GetIndexParameters()) Add(parameter.ParameterType);
        }

        foreach (var method in type.GetMethods(AllMembers).Cast<MethodBase>().Concat(type.GetConstructors(AllMembers)))
        {
            if (method is MethodInfo info) Add(info.ReturnType);
            foreach (var parameter in method.GetParameters()) Add(parameter.ParameterType);

            var body = method.GetMethodBody();
            if (body is null) continue;
            foreach (var local in body.LocalVariables) Add(local.LocalType);
            var methodArguments = method.IsGenericMethodDefinition ? method.GetGenericArguments() : null;
            foreach (var token in MemberTokens(body.GetILAsByteArray() ?? []))
            {
                MemberInfo? member;
                try { member = type.Module.ResolveMember(token, typeArguments, methodArguments); }
                catch (ArgumentException) { continue; }
                switch (member)
                {
                    case Type t: Add(t); break;
                    case FieldInfo f: Add(f.DeclaringType); Add(f.FieldType); break;
                    case MethodBase m:
                        Add(m.DeclaringType);
                        if (m is MethodInfo mi) { Add(mi.ReturnType); foreach (var argument in mi.IsGenericMethod ? mi.GetGenericArguments() : []) Add(argument); }
                        break;
                }
            }
        }

        return found;
    }

    private static readonly Dictionary<short, OpCode> OpCodeTable = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(static field => (OpCode)field.GetValue(null)!)
        .ToDictionary(static code => code.Value);

    /// <summary>The metadata tokens (fields, methods, types, <c>ldtoken</c> operands) an IL body names.</summary>
    private static List<int> MemberTokens(byte[] il)
    {
        var tokens = new List<int>();
        var position = 0;
        while (position < il.Length)
        {
            short value = il[position++];
            if (value == 0xFE) value = (short)(0xFE00 | il[position++]);
            var code = OpCodeTable[value];
            switch (code.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar: position += 1; break;
                case OperandType.InlineVar: position += 2; break;
                case OperandType.InlineI8:
                case OperandType.InlineR: position += 8; break;
                case OperandType.InlineField:
                case OperandType.InlineMethod:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                    tokens.Add(BitConverter.ToInt32(il, position));
                    position += 4;
                    break;
                case OperandType.InlineSwitch:
                    var count = BitConverter.ToInt32(il, position);
                    position += 4 + (4 * count);
                    break;
                default: position += 4; break;
            }
        }

        return tokens;
    }
}
