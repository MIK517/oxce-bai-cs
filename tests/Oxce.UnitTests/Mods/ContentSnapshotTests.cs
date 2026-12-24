using System.IO.Compression;
using System.Runtime.CompilerServices;
using Oxce.Core.Diagnostics;
using Oxce.FixtureSupport;
using Oxce.Mods;
using Oxce.Mods.Loading;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;
using Oxce.Scripting.Diagnostics;
using Oxce.Scripting.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Mods;

public sealed class ContentSnapshotTests
{
    [Theory]
    [InlineData("var int value ufo;")]
    [InlineData("var ptr int value null;")]
    [InlineData("var ptr text value null;")]
    [InlineData("var ptr RuleItem.Tag value null;")]
    public void InvalidDetectionDeclarationsCannotPublishCompiledContent(string declaration)
    {
        using var fixture = new TemporaryModFixture($$"""
            ufos:
              - type: BAD_DECLARATION
                scripts:
                  detectUfoFromBase: '{{declaration}} return 1 100;'
            """);
        var snapshot = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root));
        Assert.False(snapshot.Capabilities.Has(ContentLoadStage.ScriptsCompiled));
        Assert.False(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked));
        Assert.Contains(snapshot.Diagnostics, diagnostic => diagnostic.Code == ScriptDiagnosticCodes.InvalidDeclaration);
    }

    [Fact]
    public void EmptyGraphCompilesReferenceDefaultsAndReachesScriptsCompiled()
    {
        using var fixture = new TemporaryModFixture("{}");

        var snapshot = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root));

        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.ScriptsCompiled), Diagnostics(snapshot));
        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked), Diagnostics(snapshot));
        Assert.Equal(7, snapshot.Scripts.Count(script => script.Scope == ContentScriptScope.Default));
        Assert.Equal(1, snapshot.Content.ParsedFileCount);
        Assert.Equal(snapshot.Content.Resources.Generation, snapshot.Content.RuntimeRules.Generation);
        Assert.True(snapshot.Measurements.RuntimeRuleLinking.AllocatedBytes > 0);
        Assert.Null(snapshot.AuditArtifact);
    }

    [Fact]
    public void PreservedDocumentsCompileTagsEventsRuleScriptsStatsAndInitialValues()
    {
        const string rules = """
            extended:
              tags:
                RuleMod:
                  GLOBAL_POWER: int
                RuleItem:
                  POWER: int
              globals:
                GLOBAL_POWER: 3
              scripts:
                newTurnItem:
                  - new: fixture-event
                    offset: 1.25
                    code: return;
            items:
              - type: ITEM
                damageBonus:
                  strength: 0.25
                  healthCurrent: [0.1, 0.2]
                tags:
                  POWER: 7
                scripts:
                  newTurnItem: return;
                  selectItemSprite: add sprite_index RuleList.current; return sprite_index;
            """;
        using var fixture = new TemporaryModFixture(rules);

        var snapshot = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root));

        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.ScriptsCompiled), Diagnostics(snapshot));
        Assert.Collection(snapshot.Tags.Tags, static _ => { }, static _ => { });
        Assert.Contains(snapshot.Scripts, script => script.Scope == ContentScriptScope.GlobalEvent &&
            script.ParserName == "newTurnItem");
        Assert.Contains(snapshot.Scripts, script => script.Scope == ContentScriptScope.Rule &&
            script.OwnerId == "ITEM" && script.ParserName == "newTurnItem");
        Assert.Contains(snapshot.Scripts, script => script.Scope == ContentScriptScope.Rule &&
            script.OwnerId == "ITEM" && script.ParserName == "selectItemSprite");
        Assert.Contains(snapshot.Scripts, script => script.Scope == ContentScriptScope.StatBonus &&
            script.OwnerId == "ITEM" && script.ParserName == "damageBonusBonusStats");
        Assert.Single(snapshot.EventPlans);
        Assert.Collection(snapshot.InitialValues, static _ => { }, static _ => { });
        var value = Assert.Single(snapshot.InitialValues, item => item.OwnerId == "ITEM");
        Assert.Equal("Tag.POWER", value.TagName);
        Assert.Equal(7, value.Value);
        Assert.Contains(snapshot.InitialValues,
            item => item.OwnerSection == "extended" && item.TagName == "Tag.GLOBAL_POWER" && item.Value == 3);
    }

    [Fact]
    public void ATagGivenAgainHasTheValueReadLast()
    {
        // ScriptValuesBase::loadBase (Script.cpp:4316) sets each tag of the map in the map's order, over what the rule has, and leaves
        // the tags that the map does not name. RuleItem::load reads refNode's tags first; an item listed again, and an item of a
        // file read later, is loaded over the same rule; the files are read from the last name to the first.
        using var fixture = new TemporaryModFixture(
            ("z-first.rul", """
                extended:
                  tags:
                    RuleMod: {GLOBAL: int}
                    RuleItem: {POWER: int, KEPT: int}
                  globals: {GLOBAL: 1}
                items:
                  - {type: ONE_MAP, tags: {POWER: 1, KEPT: 2, POWER: 3}}
                  - {type: LISTED_TWICE, tags: {POWER: 4, KEPT: 5}}
                  - {type: OTHER, tags: {POWER: 6}}
                  - {type: LISTED_TWICE, tags: {POWER: 7}}
                  - {type: TWO_FILES, tags: {KEPT: 8, POWER: 9}}
                  - {type: OVER_PARENT, refNode: {tags: {POWER: 10, KEPT: 11}}, tags: {POWER: 12}}
                """),
            ("a-last.rul", """
                extended:
                  globals: {GLOBAL: 13}
                items:
                  - {type: TWO_FILES, tags: {POWER: 14}}
                """));

        var snapshot = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root));

        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.ScriptsCompiled), Diagnostics(snapshot));
        Assert.Equal(
            [
                ("GLOBAL", "Tag.GLOBAL", 13),
                ("LISTED_TWICE", "Tag.KEPT", 5), ("LISTED_TWICE", "Tag.POWER", 7),
                ("ONE_MAP", "Tag.KEPT", 2), ("ONE_MAP", "Tag.POWER", 3),
                ("OTHER", "Tag.POWER", 6),
                ("OVER_PARENT", "Tag.KEPT", 11), ("OVER_PARENT", "Tag.POWER", 12),
                ("TWO_FILES", "Tag.KEPT", 8), ("TWO_FILES", "Tag.POWER", 14),
            ],
            snapshot.InitialValues.Select(static value => (value.OwnerSection == "extended" ? "GLOBAL" : value.OwnerId, value.TagName, value.Value))
                .Order());
    }

    [Fact]
    public void CountryNewMonthScriptsCompileOnTheirCountry()
    {
        // RuleCountry::load reads newMonthCountry from the rule's scripts node (ScriptGroup::load).
        const string rules = """
            countries:
              - type: COUNTRY_A
                scripts:
                  newMonthCountry: |
                    var int funding;
                    country.getCurrentFunding funding;
                    if gt totalXcomScore totalAlienScore;
                      add fundingChange funding;
                    end;
                    return;
            """;
        using var fixture = new TemporaryModFixture(rules);

        var snapshot = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root));

        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked), Diagnostics(snapshot));
        var script = Assert.Single(snapshot.Scripts, script => script.Scope == ContentScriptScope.Rule &&
            script.OwnerId == "COUNTRY_A" && script.ParserName == "newMonthCountry");
        var countries = snapshot.Content.RuntimeRules.Countries;
        var country = countries[countries.GetRequired("COUNTRY_A")].Value;
        Assert.Contains(country.Scripts, handle => snapshot.Content.RuntimeRules.Scripts[handle].Value.Artifact == script);
    }

    [Fact]
    public void AnEventResearchListMustNameKnownResearch()
    {
        // RuleEvent::afterLoad links researchList and fails the load on an unknown topic, once.
        using var fixture = new TemporaryModFixture("""
            events:
              - name: STR_GIFT
                researchList: [STR_MISSING]
            """);

        var snapshot = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root));

        Assert.False(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked));
        Assert.Single(snapshot.Diagnostics, diagnostic => diagnostic.Code == ModDiagnosticCodes.MissingRuleReference &&
            diagnostic.Message.Contains("researchList", StringComparison.Ordinal));
    }

    [Fact]
    public void EventPayloadNamesAreCheckedOnceAndEmptyNamesNameNoRule()
    {
        // Mod::isEmptyRuleName ("" and STR_NULL) and STR_NONE for items name no rule; an unknown payload item or
        // soldier only fails when the payload runs (one deferred warning each); spawnedPersonType is looked up
        // without an error, so an unknown or special type is not reported.
        using var fixture = new TemporaryModFixture("""
            events:
              - name: STR_GIFT
                researchList: ["", STR_NULL]
                regionList: [STR_NULL]
                everyItemList: [STR_NONE, "", STR_MISSING_ITEM]
                everyMultiSoldierList: {STR_MISSING_SOLDIER: 1}
                spawnedPersonType: STR_SCIENTIST
                spawnedPersons: 2
              - name: STR_PERSON
                spawnedPersonType: STR_NOBODY
            """);

        var snapshot = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root));

        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked), Diagnostics(snapshot));
        var deferred = snapshot.Diagnostics.Where(static diagnostic => diagnostic.Code == ModDiagnosticCodes.DeferredRuleReference &&
            diagnostic.Message.Contains("STR_", StringComparison.Ordinal)).Select(static diagnostic => diagnostic.Message).ToArray();
        Assert.Single(deferred, message => message.Contains("STR_MISSING_ITEM", StringComparison.Ordinal));
        Assert.Single(deferred, message => message.Contains("STR_MISSING_SOLDIER", StringComparison.Ordinal));
        Assert.DoesNotContain(deferred, message => message.Contains("STR_NOBODY", StringComparison.Ordinal) ||
            message.Contains("STR_SCIENTIST", StringComparison.Ordinal) || message.Contains("STR_NONE", StringComparison.Ordinal) ||
            message.Contains("STR_NULL", StringComparison.Ordinal));
    }

    [Fact]
    public void ScriptErrorsAndDroppedDiagnosticsCannotPublishFalseSuccess()
    {
        const string rules = """
            items:
              - type: FIRST
                scripts: {newTurnItem: "missing_operation; return;"}
              - type: SECOND
                scripts: {newTurnItem: "also_missing; return;"}
            """;
        using var fixture = new TemporaryModFixture(rules);

        var snapshot = ContentSnapshotBuilder.Build(
            TestFixtures.CreatePlan(fixture.Root),
            options: new ContentSnapshotOptions { MaximumDiagnostics = 1 });

        Assert.False(snapshot.Capabilities.Has(ContentLoadStage.ScriptsCompiled));
        Assert.True(snapshot.ReportedDiagnosticCount > 1);
        Assert.Single(snapshot.Diagnostics);
        Assert.True(snapshot.DroppedDiagnosticCount > 0);
    }

    [Fact]
    public void MissingTagsFileFailsIntentionally()
    {
        using var fixture = new TemporaryModFixture("extended: {tagsFile: Ruleset/missing.rul}");

        var snapshot = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root));

        Assert.False(snapshot.Capabilities.Has(ContentLoadStage.ScriptsCompiled));
        Assert.Contains(snapshot.Diagnostics, diagnostic =>
            diagnostic.Code == ModDiagnosticCodes.InvalidScriptContent &&
            diagnostic.Message.Contains("Unknown file name", StringComparison.Ordinal));
    }

    [Fact]
    public void MultiModScopesPreserveFileVisibilityAndAuditOwnershipIsExplicit()
    {
        var plan = TestFixtures.CreatePlan(
            TestFixtures.PublicModsPath("content-ownership"),
            "ownership-master",
            ["ownership-master", "ownership-addon"]);

        var runtimeOnly = ContentSnapshotBuilder.Build(plan);

        Assert.Null(runtimeOnly.AuditArtifact);
        Assert.Equal(4, runtimeOnly.Content.ParsedFileCount);
        Assert.Equal(4, runtimeOnly.SourceScopeCount);
        Assert.Equal(2, runtimeOnly.ApiScopeCount);
        Assert.Equal(runtimeOnly.ApiScopeCount + 1, runtimeOnly.TagCatalogBuildCount);
        Assert.True(runtimeOnly.Measurements.Parse.AllocatedBytes > 0);
        Assert.True(runtimeOnly.Measurements.ScriptCompilation.AllocatedBytes > 0);
        Assert.Contains(runtimeOnly.InitialValues,
            value => value.OwnerId == "MASTER_ONLY" && value.TagName == "Tag.MASTER_POWER" && value.Value == 0);
        Assert.Contains(runtimeOnly.InitialValues,
            value => value.OwnerId == "ADDON_ONLY" && value.TagName == "Tag.ADDON_POWER" && value.Value == 1000);
        Assert.Equal(0, ExecuteSpriteScript(runtimeOnly, "MASTER_ONLY"));
        Assert.Equal(1000, ExecuteSpriteScript(runtimeOnly, "ADDON_ONLY"));
        Assert.True(runtimeOnly.CompatibilityData.Catalog.Items.Items.TryGet("SHARED_ITEM", out var shared));
        Assert.Contains(shared!.CompatibilityData.DeferredProperties,
            property => property.Key == "customCompatibilityPayload");

        var audited = ContentSnapshotBuilder.Build(
            plan,
            options: new ContentSnapshotOptions { RetainAuditArtifact = true });
        var audit = Assert.IsType<ContentAuditArtifact>(audited.AuditArtifact);
        Assert.Equal(4, audit.Documents.ParsedFileCount);
        Assert.NotEmpty(audit.ComposedRules.Sections);
        audit.Dispose();
        Assert.True(audit.IsDisposed);
        Assert.Throws<ObjectDisposedException>(() => audit.Documents);
        Assert.True(audited.Content.Capabilities.Has(ContentLoadStage.ScriptsCompiled));
    }

    [Fact]
    public void ScriptScopesUseDocumentIdentityWhenArchivePathsDifferOnlyByCase()
    {
        using var fixture = new TemporaryArchiveMod(
            """
            items:
              - type: EARLY
                scripts:
                  selectItemSprite: add sprite_index Tag.LATE; return sprite_index;
            """,
            """
            extended:
              tags:
                RuleItem:
                  LATE: int
            """);

        var snapshot = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root));

        Assert.Equal(2, snapshot.Content.ParsedFileCount);
        Assert.Equal(2, snapshot.SourceScopeCount);
        Assert.False(snapshot.Capabilities.Has(ContentLoadStage.ScriptsCompiled));
        Assert.Contains(snapshot.Diagnostics, static diagnostic =>
            diagnostic.Code == ScriptDiagnosticCodes.UnknownSymbol &&
            diagnostic.Message.Contains("Tag.LATE", StringComparison.Ordinal));
    }

    [Fact]
    public void ReleasedAuditGraphsAreNotReachableFromRuntimeContent()
    {
        using var fixture = new TemporaryModFixture("items: [{type: ITEM, customPayload: {value: 1}}]");
        var (runtime, compatibility, documents, composed) = BuildRuntimeAndReleaseAudit(TestFixtures.CreatePlan(fixture.Root));

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(compatibility.IsAlive);
        Assert.False(documents.IsAlive);
        Assert.False(composed.IsAlive);
        Assert.True(runtime.Capabilities.Has(ContentLoadStage.ScriptsCompiled));
        GC.KeepAlive(runtime);
    }

    private static string Diagnostics(ContentSnapshot snapshot) => string.Join(
        Environment.NewLine,
        snapshot.Diagnostics.Select(static diagnostic => diagnostic.Message));

    private static int ExecuteSpriteScript(ContentSnapshot snapshot, string ownerId)
    {
        var artifact = Assert.Single(snapshot.Scripts,
            script => script.OwnerId == ownerId && script.ParserName == "selectItemSprite");
        var result = ScriptVm.Execute(
            artifact.Program,
            new Dictionary<string, int> { ["sprite_index"] = 0 });
        Assert.True(result.Succeeded);
        return result.Outputs["sprite_index"];
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (
        RuntimeContent Runtime,
        WeakReference Compatibility,
        WeakReference Documents,
        WeakReference Composed)
        BuildRuntimeAndReleaseAudit(ModLoadPlan plan)
    {
        var snapshot = ContentSnapshotBuilder.Build(
            plan,
            options: new ContentSnapshotOptions { RetainAuditArtifact = true });
        var audit = snapshot.AuditArtifact!;
        var compatibility = new WeakReference(snapshot.CompatibilityData);
        var documents = new WeakReference(audit.Documents);
        var composed = new WeakReference(audit.ComposedRules);
        audit.Dispose();
        return (snapshot.Content, compatibility, documents, composed);
    }

    private sealed class TemporaryArchiveMod : IDisposable
    {
        public TemporaryArchiveMod(string firstRules, string secondRules)
        {
            Root = Path.Combine(Path.GetTempPath(), "oxce-content-archive-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
            using var archive = ZipFile.Open(Path.Combine(Root, "fixture.zip"), ZipArchiveMode.Create);
            Write(archive, "metadata.yml", "id: fixture\nname: Fixture\nversion: 1.0\nisMaster: true\n");
            Write(archive, "Ruleset/a.rul", firstRules);
            Write(archive, "Ruleset/A.rul", secondRules);
        }

        public string Root { get; }

        public void Dispose() => Directory.Delete(Root, recursive: true);

        private static void Write(ZipArchive archive, string path, string content)
        {
            var entry = archive.CreateEntry(path);
            using var writer = new StreamWriter(entry.Open());
            writer.Write(content);
        }
    }
}
