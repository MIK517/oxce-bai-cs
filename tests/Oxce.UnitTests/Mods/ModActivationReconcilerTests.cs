using Oxce.Core.Compatibility;
using Oxce.Core.Diagnostics;
using Oxce.Mods;
using Oxce.Mods.Discovery;
using Oxce.Mods.Files;
using Oxce.Mods.Loading;
using Oxce.Mods.Metadata;
using Xunit;

namespace Oxce.UnitTests.Mods;

public sealed class ModActivationReconcilerTests
{
    /// <summary><c>Options::refreshMods</c> (<c>Options.cpp:975-1102</c>). A master is <c>m*</c> or <c>xcom*</c>; a leading minus is a mod that is off.</summary>
    [Theory]
    // :980-985: a missing mod leaves the list. :1032-1047: the masters are visited in ID order, so xcom1 stays and not the first of the list.
    [InlineData("xcom1 xcom2 addon", "missing xcom2 xcom1 addon", null, "-xcom2 xcom1 addon")]
    // :986-997, :1008-1012: a master after an add-on goes to the front with its state, each before the last (a std::map's order).
    [InlineData("m1 m2 m3 addon", "m2 addon -m1 -m3", null, "-m3 -m1 m2 addon")]
    [InlineData("m1 addon", "addon m1", null, "m1 addon")]
    // :1071-1088: a new master goes to the front, a new add-on to the end, both off.
    [InlineData("m1 m2 m3 a b c", "m2 b", null, "-m3 -m1 m2 b -a -c")]
    // :1051-1056: with none active, the last of xcom1 and xcom2 that the list holds.
    [InlineData("m1 xcom1 xcom2", "-m1 -xcom1 -xcom2", null, "-m1 -xcom1 xcom2")]
    [InlineData("a1 xcom1 z9", "-z9 -xcom1", null, "-a1 -z9 xcom1")]
    // The first listed one when neither is there, and the first by ID when the list is empty (:1078-1081), even before xcom1.
    [InlineData("m1 m2", "-m2 -m1", null, "-m2 m1")]
    [InlineData("m1 xcom1", "", null, "-xcom1 m1")]
    // :1033-1036: -master switches every listed master.
    [InlineData("m1 xcom1 addon", "xcom1 -m1 addon", "m1", "-xcom1 m1 addon")]
    // A master that is not in the list yet is not chosen by -master: the listed xcom2 is off and comes back as the default.
    [InlineData("xcom1 xcom2", "xcom2", "xcom1", "-xcom1 xcom2")]
    [InlineData("xcom1 m1", "m1 -xcom1", "unknown", "-m1 xcom1")]
    // An ID named twice counts at its first place.
    [InlineData("m1 addon", "m1 -addon addon m1", null, "m1 -addon")]
    public void RefreshesTheListAsTheReferenceDoes(string available, string saved, string? preferred, string expected)
    {
        static string[] Split(string list) => list.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var catalog = ModCatalog.Create(
            Split(available).Select(id => Candidate(id, isMaster: id.StartsWith('m') || id.StartsWith("xcom", StringComparison.Ordinal) || id is "a1" or "z9")), []);

        var state = ModActivationReconciler.Reconcile(
            catalog, Split(saved).Select(static id => new ModActivation(id.TrimStart('-'), !id.StartsWith('-'))), preferred);

        Assert.Equal(expected, string.Join(' ', state.Activations.Select(static mod => (mod.Enabled ? "" : "-") + mod.Id)));
        Assert.Equal(state.ActiveMasterId, Assert.Single(state.Activations, mod => mod.Enabled && catalog.Mods[mod.Id].Metadata.IsMaster).Id);
    }

    [Fact]
    public void RepairsAreReportedAndNoMasterAtAllIsTheReferencesError()
    {
        var diagnostics = new DiagnosticCollector();
        ModActivationReconciler.Reconcile(
            ModCatalog.Create([Candidate("xcom1", isMaster: true), Candidate("xcom2", isMaster: true)], []),
            [new("missing", true), new("xcom1", true), new("xcom2", true)],
            diagnostics: diagnostics);
        Assert.Equal([ModDiagnosticCodes.MissingActivation, ModDiagnosticCodes.MultipleActiveMasters], diagnostics.Snapshot().Select(static item => item.Code));

        // The levels are the reference's: a missing mod only with verboseLogging, a misplaced master an error, the choice of a master a plain line.
        Assert.Equal(DiagnosticSeverity.Trace, diagnostics.Snapshot()[0].Severity);
        var repairs = new DiagnosticCollector();
        ModActivationReconciler.Reconcile(
            ModCatalog.Create([Candidate("xcom1", isMaster: true), Candidate("addon")], []), [new("addon", true), new("xcom1", false)], diagnostics: repairs);
        Assert.Equal(
            [(ModDiagnosticCodes.MisplacedMaster, DiagnosticSeverity.Error), (ModDiagnosticCodes.MasterActivated, DiagnosticSeverity.Information)],
            repairs.Snapshot().Select(static item => (item.Code, item.Severity)));

        var error = Assert.Throws<InvalidDataException>(() => ModActivationReconciler.Reconcile(ModCatalog.Create([Candidate("addon")], []), [], diagnostics: diagnostics));
        Assert.Equal("No X-COM installations found", error.Message);
        Assert.Equal((ModDiagnosticCodes.NoAvailableMaster, DiagnosticSeverity.Error), (diagnostics.Snapshot()[^1].Code, diagnostics.Snapshot()[^1].Severity));
    }

    [Theory]
    [InlineData("Extended", "8.6.1.0", "Extended", "8.6.1", true)]
    [InlineData("Extended", "8.6.1.0", "Extended", "8.7", false)]
    [InlineData("Extended", "8.6.1.0", "Other", "1.0", false)]
    [InlineData("Extended", "8.6.1.0", "", "", true)]
    [InlineData("Extended", "8.6.1.0", "", "1", false)]
    [InlineData("Extended", "1.A.2", "Extended", "1.0.2.0", true)]
    public void EngineIdentityMatchesReferenceEngineAndFourComponentVersionRules(
        string currentEngine,
        string currentVersion,
        string requiredEngine,
        string requiredVersion,
        bool expected)
    {
        var identity = new ModEngineIdentity(currentEngine, currentVersion);
        var metadata = Metadata("mod", string.Empty, isMaster: true) with
        {
            RequiredExtendedEngine = requiredEngine,
            RequiredExtendedVersion = requiredVersion,
        };

        Assert.Equal(expected, identity.Supports(metadata));
    }

    [Fact]
    public void LoadPlanRejectsAnIncompatibleEngineRequirement()
    {
        var diagnostics = new DiagnosticCollector();
        var catalog = ModCatalog.Create(
            [Candidate("xcom1", isMaster: true), Candidate("addon", master: "xcom1", requiredEngine: "Other")], []);

        var plan = ModLoadPlanner.Create(
            catalog,
            [new ModActivation("addon", true)],
            "xcom1",
            new ModEngineIdentity("Extended", "8.6.1.0"),
            diagnostics);

        Assert.False(plan.IsValid);
        Assert.Contains(diagnostics.Snapshot(), item => item.Code == ModDiagnosticCodes.RequiredExtendedEngine);
    }

    /// <summary><c>Options::updateMods</c>'s checks (<c>Options.cpp:1114-1145</c>) over <c>isModNotValid</c>, which skips masters; strict mode refuses every misfit.</summary>
    [Theory]
    [InlineData("xcom1", "Other", null, true, null)]
    [InlineData("addon", "Other", null, false, DiagnosticSeverity.Error)]
    [InlineData("addon", "", "2.0", true, DiagnosticSeverity.Warning)]
    [InlineData("addon", "", "1.0", true, null)]
    public void ThePlanInCompatibilityModeChecksTheAddOnsOnly(string mod, string engine, string? masterVersion, bool valid, DiagnosticSeverity? severity)
    {
        var master = Candidate("xcom1", isMaster: true, requiredEngine: mod == "xcom1" ? engine : "");
        var addOn = Candidate("addon", "xcom1", requiredEngine: mod == "addon" ? engine : "", requiredMasterVersion: masterVersion);
        var catalog = ModCatalog.Create([master, addOn], []);
        ModLoadPlan Plan(InputValidationMode mode, DiagnosticCollector diagnostics) => ModLoadPlanner.Create(
            catalog, [new("xcom1", true), new("addon", true)], "xcom1", new ModEngineIdentity("Extended", "8.6.1.0"), diagnostics, mode);

        var diagnostics = new DiagnosticCollector();
        var plan = Plan(InputValidationMode.Compatibility, diagnostics);
        Assert.Equal(valid, plan.IsValid);
        Assert.Equal(["xcom1", "addon"], plan.Groups.Select(static group => group.Mod.Metadata.Id));
        if (severity is null) Assert.Empty(diagnostics.Snapshot());
        else Assert.Equal(severity, Assert.Single(diagnostics.Snapshot()).Severity);
        Assert.Equal(masterVersion == "1.0", Plan(InputValidationMode.Strict, new DiagnosticCollector()).IsValid);
    }

    private static ModCandidate Candidate(
        string id,
        string master = "",
        bool isMaster = false,
        string requiredEngine = "",
        string? requiredMasterVersion = null)
    {
        var metadata = Metadata(id, master, isMaster) with
        {
            RequiredExtendedEngine = requiredEngine,
            RequiredExtendedVersion = requiredEngine.Length == 0 ? string.Empty : "1.0",
            RequiredMasterVersion = requiredMasterVersion is null ? null : ModVersion.Parse(requiredMasterVersion),
        };
        return new ModCandidate(
            metadata,
            VirtualFileLayer.FromEntries(new VirtualFileProvenance(id, id, id), []));
    }

    private static ModMetadata Metadata(string id, string master, bool isMaster) => new()
    {
        Path = Path.GetFullPath(id),
        Id = id,
        Name = id,
        Description = string.Empty,
        Author = string.Empty,
        MasterId = master,
        Version = ModVersion.Parse("1.0"),
        VersionDisplay = "1.0",
        IsMaster = isMaster,
        ReservedSpace = 1,
        RequiredExtendedEngine = string.Empty,
        RequiredExtendedVersion = string.Empty,
        ResourceConfigFile = string.Empty,
        ExternalResourceDirectories = [],
    };
}
