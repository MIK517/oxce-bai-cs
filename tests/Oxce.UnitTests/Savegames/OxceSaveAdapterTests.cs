using Oxce.Core.Diagnostics;
using System.Text;
using Oxce.Core.Random;
using Oxce.Formats.Yaml;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Oxce.UnitTests.Gameplay;
using System.Text.RegularExpressions;
using Xunit;

namespace Oxce.UnitTests.Savegames;

public sealed class OxceSaveAdapterTests
{
    [Theory]
    [InlineData("mods")]
    [InlineData("countries")]
    [InlineData("regions")]
    [InlineData("bases")]
    [InlineData("facilities")]
    [InlineData("crafts")]
    [InlineData("soldiers")]
    public void PresentSaveCollectionsRejectNonSequences(string field)
    {
        var content = CampaignFoundationTests.LoadFixture();
        var campaign = CampaignFoundationTests.Create(content);
        var yaml = OxceSaveAdapter.EmitNewCampaign(campaign.Capture());
        var pattern = CollectionPattern(field);
        Assert.Single(pattern.Matches(yaml));
        foreach (var invalid in new[] { "malformed", "{}", "null" })
        {
            var modified = pattern.Replace(yaml, match => $"{match.Groups["indent"].Value}{field}: {invalid}");
            var random = new SplitMix64RandomSource(99);
            var previous = random.State;
            var error = Assert.Throws<InvalidDataException>(() =>
                OxceSaveAdapter.Load(modified, "malformed.sav", content, random, Options()));
            Assert.Equal($"OXCE save '{field}' must be a sequence.", error.Message);
            Assert.Equal(previous, random.State);
        }
    }

    [Theory]
    [InlineData("countries")]
    [InlineData("regions")]
    [InlineData("facilities")]
    [InlineData("crafts")]
    [InlineData("soldiers")]
    public void MissingOptionalCollectionsMatchExplicitEmptySequences(string field)
    {
        var content = CampaignFoundationTests.LoadFixture();
        var campaign = CampaignFoundationTests.Create(content);
        var snapshot = campaign.Capture();
        // Removing craft must not turn this collection-default test into a dangling-crew test.
        if (field == "crafts") snapshot = snapshot with
        {
            Bases = snapshot.Bases.Select(b => b with
            {
                Soldiers = b.Soldiers.Select(s => s with
                {
                    Personal = s.Personal is { } p ? p with { CraftType = "", CraftId = 0 } : null,
                }).ToArray(),
            }).ToArray(),
        };
        var yaml = OxceSaveAdapter.EmitNewCampaign(snapshot);
        var pattern = CollectionPattern(field);
        Assert.Single(pattern.Matches(yaml));
        var missing = pattern.Replace(yaml, string.Empty);
        var empty = pattern.Replace(yaml, match => $"{match.Groups["indent"].Value}{field}: []");
        var first = OxceSaveAdapter.Load(missing, "optional.sav", content, new SplitMix64RandomSource(0), Options());
        var second = OxceSaveAdapter.Load(empty, "optional.sav", content, new SplitMix64RandomSource(0), Options());
        Assert.Equivalent(first.Campaign.Capture(), second.Campaign.Capture(), strict: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SoldierOpaqueFieldsFollowIdsWithExplicitOrLegacyTypes(bool omitType)
    {
        var content = CampaignFoundationTests.LoadFixture();
        var campaign = CampaignFoundationTests.Create(content);
        var initial = campaign.Capture();
        var yaml = OxceSaveAdapter.EmitNewCampaign(initial);
        foreach (var soldier in initial.Bases[0].Soldiers)
        {
            var identity = $"type: {soldier.RuleId}\n        id: {soldier.Id}";
            yaml = yaml.Replace(identity,
                (omitType ? string.Empty : $"type: {soldier.RuleId}\n        ") +
                $"id: {soldier.Id}\n        name: Soldier {soldier.Id}\n        initialStats: {{tu: 60}}\n        futureSoldierField: retained",
                StringComparison.Ordinal);
        }
        var loaded = OxceSaveAdapter.Load(yaml, "soldiers.sav", content, new SplitMix64RandomSource(0), Options());
        var snapshot = loaded.Campaign.Capture();
        var originalBase = snapshot.Bases[0];
        var survivors = originalBase.Soldiers.Skip(1).Reverse().ToArray();
        var added = originalBase.Soldiers[0] with { Id = 99 };
        var changed = snapshot with
        {
            Bases = Array.AsReadOnly([originalBase with { Soldiers = Array.AsReadOnly(survivors.Append(added).ToArray()) }]),
        };
        var emitted = OxceSaveAdapter.EmitLoadedCampaign(changed, loaded.Source);
        var soldiers = ReadMaps(ReadMaps(ReadBody(emitted), "bases")[0], "soldiers");
        foreach (var survivor in survivors)
        {
            var node = Assert.Single(soldiers, node => ReadId(node) == survivor.Id);
            Assert.Equal($"Soldier {survivor.Id}", ReadString(node, "name"));
            Assert.Equal("retained", ReadString(node, "futureSoldierField"));
            Assert.Equal(60, YamlValueReader.ReadInt32(Required(Assert.IsType<YamlMappingNode>(Required(node, "initialStats")), "tu")));
        }
        var addedNode = Assert.Single(soldiers, node => ReadId(node) == 99);
        Assert.Equal(added.Personal!.Name, ReadString(addedNode, "name"));
        Assert.False(addedNode.TryGet("futureSoldierField", out _));
        Assert.DoesNotContain(soldiers, node => ReadId(node) == originalBase.Soldiers[0].Id);
    }

    [Fact]
    public void NewCampaignSaveReloadsSemanticallyAndUsesTwoDocumentSchema()
    {
        var content = CampaignFoundationTests.LoadFixture();
        var campaign = CampaignFoundationTests.Create(content);
        campaign.Execute(new PlaceStartingBase(0, "Alpha", 1.25, -0.5));
        var before = campaign.Capture();

        var yaml = OxceSaveAdapter.EmitNewCampaign(before);
        var loaded = OxceSaveAdapter.Load(
            yaml,
            "campaign.sav",
            content,
            new SplitMix64RandomSource(0),
            Options());

        Assert.Contains("\n---\n", yaml, StringComparison.Ordinal);
        Assert.Equivalent(before, loaded.Campaign.Capture(), strict: true);
        Assert.Equal(yaml, OxceSaveAdapter.EmitLoadedCampaign(loaded.Campaign.Capture(), loaded.Source));
    }

    [Fact]
    public void UnicodeSaveDirectoryAndFilenameRoundTrip()
    {
        var content = CampaignFoundationTests.LoadFixture();
        var campaign = CampaignFoundationTests.Create(content);
        var directory = Path.Combine(
            Path.GetTempPath(),
            "oxce-save-MÖD-Δ-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "Кампания-CAFÉ.sav");
            OxceSaveAdapter.WriteNewCampaignAtomic(
                path,
                campaign.Capture(),
                cancellationToken: TestContext.Current.CancellationToken);
            var loaded = OxceSaveAdapter.LoadFile(
                path,
                content,
                new SplitMix64RandomSource(0),
                Options());

            Assert.Equivalent(campaign.Capture(), loaded.Campaign.Capture(), strict: true);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ACampaignWithoutANameKeepsItEmptyThroughASave()
    {
        var content = CampaignFoundationTests.LoadFixture();
        var snapshot = CampaignFoundationTests.Create(content).Capture();
        snapshot = snapshot with { Identity = snapshot.Identity with { Name = "" } };
        var loaded = OxceSaveAdapter.Load(OxceSaveAdapter.EmitNewCampaign(snapshot), "campaign.sav", content, new SplitMix64RandomSource(0), Options());
        Assert.Equal("", loaded.Campaign.Capture().Identity.Name);
    }

    [Fact]
    public void LegacyEncodedSaveLoadsWithWarning()
    {
        var content = CampaignFoundationTests.LoadFixture();
        var yaml = OxceSaveAdapter.EmitNewCampaign(CampaignFoundationTests.Create(content).Capture());
        var marker = Encoding.UTF8.GetBytes("name: Campaign");
        var bytes = Encoding.UTF8.GetBytes(yaml);
        var index = bytes.AsSpan().IndexOf(marker);
        Assert.True(index >= 0);
        byte[] legacy = [.. bytes[..(index + marker.Length)], 0xE9, .. bytes[(index + marker.Length)..]];
        var path = Path.Combine(Path.GetTempPath(), $"oxce-legacy-{Guid.NewGuid():N}.sav");
        try
        {
            var diagnostics = new DiagnosticCollector();
            File.WriteAllBytes(path, bytes);
            OxceSaveAdapter.LoadFile(path, content, new SplitMix64RandomSource(0), Options() with { Diagnostics = diagnostics });
            Assert.Empty(diagnostics.Snapshot());

            File.WriteAllBytes(path, legacy);
            var loaded = OxceSaveAdapter.LoadFile(path, content, new SplitMix64RandomSource(0),
                Options() with { Diagnostics = diagnostics });

            Assert.Equal("Campaigné", loaded.Campaign.Capture().Identity.Name);
            var warning = Assert.Single(diagnostics.Snapshot());
            Assert.Equal(YamlCompatibilityReader.LegacyEncodingCode, warning.Code);
            Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void EligibleUnknownFieldsSurviveKnownFieldOverlay()
    {
        var content = CampaignFoundationTests.LoadFixture();
        var campaign = CampaignFoundationTests.Create(content);
        var yaml = OxceSaveAdapter.EmitNewCampaign(campaign.Capture())
            .Replace("name: Campaign", "futureHeader: retained\nname: Campaign", StringComparison.Ordinal)
            .Replace("difficulty: 0", "futureBody: {answer: 42}\ndifficulty: 0", StringComparison.Ordinal)
            .Replace("type: COUNTRY", "type: COUNTRY\n    futureCountry: yes", StringComparison.Ordinal);

        var loaded = OxceSaveAdapter.Load(
            yaml, "future.sav", content, new SplitMix64RandomSource(0), Options());
        loaded.Campaign.Execute(new AdvanceCampaignTime(1));
        var emitted = OxceSaveAdapter.EmitLoadedCampaign(loaded.Campaign.Capture(), loaded.Source);

        Assert.Contains("futureHeader: retained", emitted, StringComparison.Ordinal);
        Assert.Contains("futureBody:", emitted, StringComparison.Ordinal);
        Assert.Contains("futureCountry: yes", emitted, StringComparison.Ordinal);
    }

    [Fact]
    public void RepeatedDiscoveredTopicsAreAcceptedOnce()
    {
        var content = LoadLogistics("research: [{name: TOPIC_A}, {name: TOPIC_B}]");
        var campaign = CampaignLogisticsTests.CreateUnplaced(content);
        var yaml = OxceSaveAdapter.EmitNewCampaign(campaign.Capture())
            .Replace("difficulty: 0", "discovered: [TOPIC_B, TOPIC_A, TOPIC_B]\ndifficulty: 0", StringComparison.Ordinal);

        var loaded = OxceSaveAdapter.Load(yaml, "repeated.sav", content, new SplitMix64RandomSource(0), TestFixtures.LogisticsSaveOptions());

        Assert.Equal(["TOPIC_A", "TOPIC_B"], loaded.Campaign.Capture().CompletedResearch);
    }

    [Fact]
    public void CountedMapsAreWrittenInReferenceKeyOrder()
    {
        // ItemContainer::save and std::map fields write keys in byte order.
        var content = CampaignFoundationTests.LoadFixture();
        var snapshot = CampaignFoundationTests.Create(content).Capture();
        var items = new Dictionary<string, int>(StringComparer.Ordinal) { ["zulu"] = 1, ["ALPHA"] = 2, ["Mike"] = 3 };
        snapshot = snapshot with
        {
            Bases = [snapshot.Bases[0] with { Items = items }],
            ResearchRuleStatus = new Dictionary<string, int>(StringComparer.Ordinal) { ["b"] = 1, ["a"] = 2 },
        };

        var body = ReadBody(OxceSaveAdapter.EmitNewCampaign(snapshot));

        var baseItems = Assert.IsType<YamlMappingNode>(Required(ReadMaps(body, "bases")[0], "items"));
        Assert.Equal(["ALPHA", "Mike", "zulu"], baseItems.Entries.Select(static entry => entry.ScalarKey));
        var status = Assert.IsType<YamlMappingNode>(Required(body, "researchRuleStatus"));
        Assert.Equal(["a", "b"], status.Entries.Select(static entry => entry.ScalarKey));
    }

    [Fact]
    public void LoadedAtomicRewriteRequiresAndPreservesSourceDocument()
    {
        var content = CampaignFoundationTests.LoadFixture();
        var campaign = CampaignFoundationTests.Create(content);
        var yaml = OxceSaveAdapter.EmitNewCampaign(campaign.Capture())
            .Replace("name: Campaign", "futureHeader: retained\nname: Campaign", StringComparison.Ordinal);
        var loaded = OxceSaveAdapter.Load(
            yaml, "rewrite.sav", content, new SplitMix64RandomSource(0), Options());
        var directory = Path.Combine(Path.GetTempPath(), "oxce-save-rewrite-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "campaign.sav");
            OxceSaveAdapter.RewriteLoadedCampaignAtomic(
                path,
                loaded.Campaign.Capture(),
                loaded.Source,
                cancellationToken: TestContext.Current.CancellationToken);

            Assert.Contains("futureHeader: retained", File.ReadAllText(path), StringComparison.Ordinal);
            // A second write replaces the file and leaves nothing beside it.
            OxceSaveAdapter.WriteNewCampaignAtomic(path, loaded.Campaign.Capture(), cancellationToken: TestContext.Current.CancellationToken);
            Assert.DoesNotContain("futureHeader", File.ReadAllText(path), StringComparison.Ordinal);
            Assert.Equal([path], Directory.GetFiles(directory));
            Assert.Throws<ArgumentNullException>(() =>
                OxceSaveAdapter.EmitLoadedCampaign(loaded.Campaign.Capture(), null!));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void BaseAndFacilityOpaqueFieldsFollowSemanticIdentityAcrossMutations()
    {
        var content = CampaignFoundationTests.LoadFixture();
        var campaign = CampaignFoundationTests.Create(content);
        var snapshot = campaign.Capture();
        var templateBase = Assert.Single(snapshot.Bases);
        var templateFacility = Assert.Single(templateBase.Facilities);
        var alpha = templateBase with
        {
            Id = 7,
            Name = "Alpha",
            Facilities = Array.AsReadOnly([
                templateFacility with { X = 0, Y = 0 },
                templateFacility with { X = 2, Y = 0, BuildTime = 3 },
            ]),
        };
        var beta = new BaseSnapshot(
            12,
            "Beta",
            2.5,
            0.5,
            Array.AsReadOnly([templateFacility with { X = 4, Y = 4 }]),
            Array.AsReadOnly(Array.Empty<CraftSnapshot>()),
            Array.AsReadOnly(Array.Empty<SoldierSnapshot>()),
            new Dictionary<string, int>(StringComparer.Ordinal),
            0,
            0);
        var initial = snapshot with { Bases = Array.AsReadOnly([alpha, beta]) };
        var yaml = OxceSaveAdapter.EmitNewCampaign(initial)
            .Replace("name: Alpha", "name: Alpha\n    opaqueBase: alpha", StringComparison.Ordinal)
            .Replace("name: Beta", "name: Beta\n    opaqueBase: beta", StringComparison.Ordinal)
            .Replace(
                $"type: {templateFacility.RuleId}\n        x: 0\n        y: 0",
                $"type: {templateFacility.RuleId}\n        x: 0\n        y: 0\n        opaqueFacility: alpha-zero",
                StringComparison.Ordinal)
            .Replace(
                $"type: {templateFacility.RuleId}\n        x: 2\n        y: 0",
                $"type: {templateFacility.RuleId}\n        x: 2\n        y: 0\n        opaqueFacility: alpha-two",
                StringComparison.Ordinal)
            .Replace(
                $"type: {templateFacility.RuleId}\n        x: 4\n        y: 4",
                $"type: {templateFacility.RuleId}\n        x: 4\n        y: 4\n        opaqueFacility: beta-four",
                StringComparison.Ordinal);
        Assert.Contains("opaqueFacility: alpha-two", yaml, StringComparison.Ordinal);
        var loaded = OxceSaveAdapter.Load(
            yaml, "identity.sav", content, new SplitMix64RandomSource(0), Options());
        var loadedSnapshot = loaded.Campaign.Capture();
        var loadedAlpha = Assert.Single(loadedSnapshot.Bases, item => item.Id == 7);
        var loadedBeta = Assert.Single(loadedSnapshot.Bases, item => item.Id == 12);
        var retainedFacility = Assert.Single(loadedAlpha.Facilities, item => item.X == 2 && item.Y == 0);
        var changedAlpha = loadedAlpha with
        {
            Facilities = Array.AsReadOnly([
                retainedFacility,
                templateFacility with { X = 3, Y = 0 },
            ]),
        };
        var gamma = beta with { Id = 20, Name = "Gamma", Facilities = Array.AsReadOnly(Array.Empty<FacilitySnapshot>()) };
        var changed = loadedSnapshot with { Bases = Array.AsReadOnly([loadedBeta, gamma, changedAlpha]) };

        var emitted = OxceSaveAdapter.EmitLoadedCampaign(changed, loaded.Source);
        var emittedBases = ReadMaps(ReadBody(emitted), "bases").ToDictionary(ReadId);
        var emittedBeta = emittedBases[12];
        var emittedGamma = emittedBases[20];
        var emittedAlpha = emittedBases[7];

        Assert.Equal("beta", ReadString(emittedBeta, "opaqueBase"));
        Assert.False(emittedGamma.TryGet("opaqueBase", out _));
        Assert.Equal("alpha", ReadString(emittedAlpha, "opaqueBase"));
        var alphaFacilities = ReadMaps(emittedAlpha, "facilities").ToDictionary(FacilityKey);
        Assert.Equal("alpha-two", ReadString(alphaFacilities[(templateFacility.RuleId, 2, 0)], "opaqueFacility"));
        Assert.False(alphaFacilities[(templateFacility.RuleId, 3, 0)].TryGet("opaqueFacility", out _));
        Assert.DoesNotContain("alpha-zero", emitted, StringComparison.Ordinal);

        var afterRemoval = OxceSaveAdapter.EmitLoadedCampaign(
            loadedSnapshot with { Bases = Array.AsReadOnly([loadedAlpha]) }, loaded.Source);
        Assert.DoesNotContain("opaqueBase: beta", afterRemoval, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingReferenceBaseIdsBecomeStableAndDuplicateIdsAreRejected()
    {
        var content = CampaignFoundationTests.LoadFixture();
        var campaign = CampaignFoundationTests.Create(content);
        var snapshot = campaign.Capture();
        var original = Assert.Single(snapshot.Bases);
        var second = original with
        {
            Id = 1,
            Name = "Second",
            Facilities = Array.AsReadOnly(Array.Empty<FacilitySnapshot>()),
            Crafts = Array.AsReadOnly(Array.Empty<CraftSnapshot>()),
            Soldiers = Array.AsReadOnly(Array.Empty<SoldierSnapshot>()),
            Items = new Dictionary<string, int>(StringComparer.Ordinal),
        };
        var yaml = Regex.Replace(
            OxceSaveAdapter.EmitNewCampaign(snapshot with { Bases = Array.AsReadOnly([original, second]) }),
            "^    id: [01]\\r?$",
            string.Empty,
            RegexOptions.Multiline | RegexOptions.CultureInvariant);

        var loaded = OxceSaveAdapter.Load(
            yaml, "legacy-bases.sav", content, new SplitMix64RandomSource(0), Options());
        var ids = loaded.Campaign.Capture().Bases.Select(static item => item.Id).ToArray();
        var emitted = OxceSaveAdapter.EmitLoadedCampaign(loaded.Campaign.Capture(), loaded.Source);

        Assert.Equal([0, 1], ids);
        Assert.Contains("    id: 0", emitted, StringComparison.Ordinal);
        Assert.Contains("    id: 1", emitted, StringComparison.Ordinal);
        var duplicate = Regex.Replace(
            emitted,
            "^    id: 1\\r?$",
            "    id: 0",
            RegexOptions.Multiline | RegexOptions.CultureInvariant);
        Assert.Throws<InvalidDataException>(() => OxceSaveAdapter.Load(
            duplicate, "duplicate-bases.sav", content, new SplitMix64RandomSource(0), Options()));
    }

    [Fact]
    public void MissingModsAndIdentityCollisionsFailTransactionally()
    {
        var content = CampaignFoundationTests.LoadFixture();
        var campaign = CampaignFoundationTests.Create(content);
        var yaml = OxceSaveAdapter.EmitNewCampaign(campaign.Capture());
        var missing = new OxceSaveLoadOptions(
            "runtime-master", new HashSet<string>(["runtime-master"], StringComparer.Ordinal));
        Assert.Throws<InvalidDataException>(() =>
            OxceSaveAdapter.Load(yaml, "missing.sav", content, new SplitMix64RandomSource(0), missing));

        var snapshot = campaign.Capture();
        var baseState = Assert.Single(snapshot.Bases);
        var soldier = Assert.Single(baseState.Soldiers, item => item.Id == 4);
        var duplicate = baseState with
        {
            Soldiers = Array.AsReadOnly(baseState.Soldiers.Append(soldier).ToArray()),
        };
        Assert.Throws<InvalidDataException>(() => CampaignState.Restore(
            snapshot with { Bases = Array.AsReadOnly(new[] { duplicate }) },
            content,
            new SplitMix64RandomSource(0)));
    }

    [Fact]
    public void CancelledAtomicWriteLeavesExistingSaveUntouched()
    {
        var content = CampaignFoundationTests.LoadFixture();
        var campaign = CampaignFoundationTests.Create(content);
        var directory = Path.Combine(Path.GetTempPath(), "oxce-save-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "campaign.sav");
            File.WriteAllText(path, "original");
            Assert.Throws<OperationCanceledException>(() => OxceSaveAdapter.WriteNewCampaignAtomic(
                path, campaign.Capture(), cancellationToken: new CancellationToken(canceled: true)));
            Assert.Equal("original", File.ReadAllText(path));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void OversizedFileIsRejectedBeforeParsing()
    {
        var path = Path.Combine(Path.GetTempPath(), "oxce-oversized-save-" + Guid.NewGuid().ToString("N"));
        try
        {
            File.WriteAllText(path, "0123456789");
            var options = Options() with { Yaml = new YamlReadOptions { MaxBytes = 5 } };
            Assert.Throws<InvalidDataException>(() => OxceSaveAdapter.LoadFile(
                path,
                CampaignFoundationTests.LoadFixture(),
                new SplitMix64RandomSource(0),
                options));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void RepeatedSaveCyclesRemainSemanticallyAndByteStable()
    {
        var content = CampaignFoundationTests.LoadFixture();
        var campaign = CampaignFoundationTests.Create(content);
        campaign.Execute(new PlaceStartingBase(0, "Alpha", 1.25, -0.5));
        var expected = campaign.Capture();
        string? stable = null;

        for (var index = 0; index < 100; index++)
        {
            var yaml = OxceSaveAdapter.EmitNewCampaign(campaign.Capture());
            stable ??= yaml;
            Assert.Equal(stable, yaml);
            campaign = OxceSaveAdapter.Load(
                yaml, "cycle.sav", content, new SplitMix64RandomSource(0), Options()).Campaign;
            Assert.Equivalent(expected, campaign.Capture(), strict: true);
        }
    }

    [Fact]
    public void VehicleOpaqueFieldsFollowStableIdentityAfterRemoval()
    {
        var content = LoadLogistics("""
            items: [{type: TANK, fixedWeapon: true}]
            units: [{type: TANK, armor: ARMOR}]
            """);
        var campaign = CampaignLogisticsTests.CreateUnplaced(content);
        var snapshot = campaign.Capture();
        var baseState = Assert.Single(snapshot.Bases);
        var craft = new CraftSnapshot("SHIP", 1)
        {
            PreservationKey = "review-craft",
            Logistics = new(100, 0, "STR_READY", [], new Dictionary<string, int>(),
                [new("TANK", 11), new("TANK", 22)]),
        };
        snapshot = snapshot with { Bases = [baseState with { Crafts = [craft], Soldiers = [] }] };
        var yaml = OxceSaveAdapter.EmitNewCampaign(snapshot)
            .Replace("ammo: 11", "ammo: 11\n            futureVehicleField: first", StringComparison.Ordinal)
            .Replace("ammo: 22", "ammo: 22\n            futureVehicleField: second", StringComparison.Ordinal);
        var options = TestFixtures.LogisticsSaveOptions();
        var loaded = OxceSaveAdapter.Load(yaml, "vehicles.sav", content, new SplitMix64RandomSource(0), options);
        snapshot = loaded.Campaign.Capture();
        baseState = snapshot.Bases[0];
        craft = baseState.Crafts[0];
        craft = craft with { Logistics = craft.Logistics! with { Vehicles = [craft.Logistics.Vehicles[1]] } };
        snapshot = snapshot with { Bases = [baseState with { Crafts = [craft] }] };

        var rewritten = OxceSaveAdapter.EmitLoadedCampaign(snapshot, loaded.Source);

        Assert.Contains("ammo: 22", rewritten, StringComparison.Ordinal);
        Assert.Contains("futureVehicleField: second", rewritten, StringComparison.Ordinal);
        Assert.DoesNotContain("futureVehicleField: first", rewritten, StringComparison.Ordinal);
    }

    // The logistics fixture with more rules.
    private static RuntimeContent LoadLogistics(string rules)
    {
        var root = Directory.CreateTempSubdirectory("oxce-save-rules-").FullName;
        try
        {
            TestFixtures.CopyDirectory(TestFixtures.PublicModsPath("strategic-logistics"), root);
            File.WriteAllText(Path.Combine(root, "logistics", "Ruleset", "more.rul"), rules);
            return ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(root, TestFixtures.LogisticsModId)).Content;
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    // Matches a YAML collection key together with its more-indented body lines.
    private static Regex CollectionPattern(string field) =>
        new($@"(?m)^(?<indent> *){Regex.Escape(field)}:[^\r\n]*(?:\r?\n\k<indent> +[^\r\n]*)*");

    private static OxceSaveLoadOptions Options() => new(
        "runtime-master",
        new HashSet<string>(["runtime-master", "runtime-addon"], StringComparer.Ordinal));

    private static YamlMappingNode ReadBody(string yaml) => Assert.IsType<YamlMappingNode>(
        Assert.Single(YamlCompatibilityReader.Parse(yaml, "emitted.sav").Documents.Skip(1)).Root);

    private static YamlMappingNode[] ReadMaps(YamlMappingNode owner, string key)
    {
        Assert.True(owner.TryGet(key, out var node));
        return YamlValueReader.ReadSequence(node!, item => Assert.IsType<YamlMappingNode>(item));
    }

    private static int ReadId(YamlMappingNode value) =>
        YamlValueReader.ReadInt32(Required(value, "id"));

    private static (string Type, int X, int Y) FacilityKey(YamlMappingNode value) => (
        YamlValueReader.ReadString(Required(value, "type")),
        YamlValueReader.ReadInt32(Required(value, "x")),
        YamlValueReader.ReadInt32(Required(value, "y")));

    private static string ReadString(YamlMappingNode owner, string key) =>
        YamlValueReader.ReadString(Required(owner, key));

    private static YamlNode Required(YamlMappingNode owner, string key)
    {
        Assert.True(owner.TryGet(key, out var node));
        return node!;
    }
}
