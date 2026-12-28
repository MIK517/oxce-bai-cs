using Oxce.Core.Random;
using Oxce.Formats.Yaml;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

public sealed class CampaignSaveRegressionFixtureTests
{
    [Fact]
    public void MalformedCountryCollectionFailsBeforeCampaignPublication()
    {
        var yaml = ReadFixture();
        var start = yaml.IndexOf("countries:", StringComparison.Ordinal);
        var end = yaml.IndexOf("regions:", start, StringComparison.Ordinal);
        yaml = yaml[..start] + "countries: malformed\n" + yaml[end..];
        var error = Assert.Throws<InvalidDataException>(() => OxceSaveAdapter.Load(
            yaml, "malformed.sav", LoadContent(), new SplitMix64RandomSource(0), Options()));
        Assert.Equal("OXCE save 'countries' must be a sequence.", error.Message);
    }

    [Fact]
    public void ASoldierSavedWithoutAnArmorTakesTheDefaultOneAndTheMonthBoundaryPassesAndSurvivesReload()
    {
        // Soldier::load gives a soldier without an armor the first soldier type's default, so the monthly accounting has a known armor.
        var content = LoadContent();
        var loaded = OxceSaveAdapter.Load(ReadFixture(), "legacy-soldier.sav", content,
            new SplitMix64RandomSource(0), Options());
        var armor = content.RuntimeRules.Armors.GetExternalId(content.RuntimeRules.Soldiers.Rules[0].Value.Armor);
        Assert.Equal(armor, Assert.Single(loaded.Campaign.Capture().Bases[0].Soldiers).Personal!.Armor);
        var result = loaded.Campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Empty(result.Events.OfType<CampaignActionBlocked>());
        Assert.Single(result.Events.OfType<MonthlyReportReady>());
        var yaml = OxceSaveAdapter.EmitLoadedCampaign(loaded.Campaign.Capture(), loaded.Source);
        var restored = OxceSaveAdapter.Load(yaml, "advanced.sav", content,
            new SplitMix64RandomSource(0), Options()).Campaign.Capture();
        Assert.Equal(0, restored.MonthsPassed);
        Assert.Equal(new CampaignTime(2, 1, 2, 1999, 0, 0, 0), restored.Time);
        Assert.Equal(armor, Assert.Single(restored.Bases[0].Soldiers).Personal!.Armor);
    }

    [Fact]
    public void SoldierSidecarFollowsTransitReorderAndArrivalAcrossRepeatedRewrites()
    {
        var content = LoadContent();
        var loaded = OxceSaveAdapter.Load(ReadFixture(), "mobile.sav", content, new SplitMix64RandomSource(0), Options());
        var snapshot = loaded.Campaign.Capture();
        var first = snapshot.Bases[0];
        var soldier = Assert.Single(first.Soldiers);
        var second = first with { Id = 2, Name = "Beta", Soldiers = [], Transfers = [new(1, 6, CampaignTransferKind.Soldier, soldier.RuleId, 1, soldier)] };
        snapshot = snapshot with { Bases = [second, first with { Soldiers = [] }] };
        var yaml = OxceSaveAdapter.EmitLoadedCampaign(snapshot, loaded.Source);
        Assert.Contains("name: Legacy Soldier", yaml, StringComparison.Ordinal);
        loaded = OxceSaveAdapter.Load(yaml, "transit.sav", content, new SplitMix64RandomSource(0), Options());
        var transit = loaded.Campaign.Capture();
        var incoming = Assert.Single(transit.Bases[0].Transfers);
        Assert.Equivalent(soldier, incoming.Soldier, strict: true);
        snapshot = transit with { Bases = [transit.Bases[1], transit.Bases[0] with { Soldiers = [incoming.Soldier!], Transfers = [] }] };
        for (var cycle = 0; cycle < 3; cycle++)
        {
            yaml = OxceSaveAdapter.EmitLoadedCampaign(snapshot, loaded.Source);
            loaded = OxceSaveAdapter.Load(yaml, "arrived.sav", content, new SplitMix64RandomSource(0), Options());
            snapshot = loaded.Campaign.Capture();
            Assert.Contains("name: Legacy Soldier", yaml, StringComparison.Ordinal);
            // The fixture content has no inventory sections, so the load drops the layout entry as Soldier::load does and the save writes none (S11-H1).
            Assert.DoesNotContain("slot: STR_RIGHT_HAND", yaml, StringComparison.Ordinal);
            Assert.Empty(snapshot.Bases.SelectMany(b => b.Transfers));
            Assert.Single(snapshot.Bases.SelectMany(b => b.Soldiers));
        }
    }

    [Fact]
    public void RecreatedSoldierCannotInheritDeletedSoldiersOpaqueFields()
    {
        var content = LoadContent();
        var loaded = OxceSaveAdapter.Load(ReadFixture(), "recreated.sav", content, new SplitMix64RandomSource(0), Options());
        var snapshot = loaded.Campaign.Capture();
        var original = snapshot.Bases[0];
        var oldSoldier = Assert.Single(original.Soldiers);
        snapshot = snapshot with { Bases = [original with { Soldiers = [new(oldSoldier.RuleId, oldSoldier.Id)] }] };
        var yaml = OxceSaveAdapter.EmitLoadedCampaign(snapshot, loaded.Source);
        Assert.DoesNotContain("Legacy Soldier", yaml, StringComparison.Ordinal);
        Assert.DoesNotContain("equipmentLayout", yaml, StringComparison.Ordinal);
    }

    [Fact]
    public void DuplicateOwnershipAcrossBaseAndTransitFailsBeforePublication()
    {
        var content = LoadContent();
        var loaded = OxceSaveAdapter.Load(ReadFixture(), "duplicate.sav", content, new SplitMix64RandomSource(0), Options());
        var snapshot = loaded.Campaign.Capture();
        var first = snapshot.Bases[0];
        var soldier = Assert.Single(first.Soldiers);
        var invalid = snapshot with { Bases = [first with { Transfers = [new(1, 6, CampaignTransferKind.Soldier, soldier.RuleId, 1, soldier)] }] };
        Assert.Throws<InvalidDataException>(() => CampaignState.Restore(invalid, content, new SplitMix64RandomSource(0)));
        Assert.Throws<InvalidDataException>(() => OxceSaveAdapter.EmitLoadedCampaign(invalid, loaded.Source));
    }

    [Fact]
    public void LegacySoldierFieldsSurviveTwoRewriteCycles()
    {
        var content = LoadContent();
        var yaml = ReadFixture();
        for (var cycle = 0; cycle < 2; cycle++)
        {
            var loaded = OxceSaveAdapter.Load(yaml, "legacy-soldier.sav", content,
                new SplitMix64RandomSource(0), Options());
            yaml = OxceSaveAdapter.EmitLoadedCampaign(loaded.Campaign.Capture(), loaded.Source);
            Assert.Contains("name: Legacy Soldier", yaml, StringComparison.Ordinal);
            Assert.Contains("tu: 60", yaml, StringComparison.Ordinal);
            // The fixture content has no inventory sections, so the load drops the layout entry as Soldier::load does and the save writes none (S11-H1).
            Assert.DoesNotContain("slot: STR_RIGHT_HAND", yaml, StringComparison.Ordinal);
            Assert.Single(loaded.Campaign.Capture().Bases[0].Soldiers);
        }
    }

    [Fact]
    public void LayoutEntriesNamingMissingRulesAreDroppedOnLoadAndNotWrittenBack()
    {
        // Soldier::load logs and skips a layout entry whose item, section or ammunition does not exist. The fixture's
        // content has ITEM but no inventory sections, so every entry here names a missing rule.
        var content = LoadContent();
        Assert.True(content.RuntimeRules.Items.TryGet("ITEM", out _));
        Assert.False(content.RuntimeRules.Inventories.TryGet("STR_RIGHT_HAND", out _));
        var yaml = ReadFixture().Replace("equipmentLayout: [{itemType: ITEM, slot: STR_RIGHT_HAND}]",
            "equipmentLayout: [{itemType: ITEM, slot: STR_RIGHT_HAND, ammoItemSlots: [NONE, ITEM]}, {itemType: MISSING, slot: STR_RIGHT_HAND}]",
            StringComparison.Ordinal);
        var loaded = OxceSaveAdapter.Load(yaml, "layout.sav", content, new SplitMix64RandomSource(0), Options());
        Assert.Empty(Assert.Single(loaded.Campaign.Capture().Bases[0].Soldiers).Personal!.EquipmentLayout);
        // Soldier::save writes the layout in memory and no key for an empty one: the entries the load dropped are not kept from the source node (S11-H1).
        var emitted = OxceSaveAdapter.EmitLoadedCampaign(loaded.Campaign.Capture(), loaded.Source);
        Assert.DoesNotContain("MISSING", emitted, StringComparison.Ordinal);
        Assert.DoesNotContain("equipmentLayout", emitted, StringComparison.Ordinal);
    }

    [Fact]
    public void ASoldiersLayoutIsWrittenAsEquipmentLayoutItemSavesIt()
    {
        // Soldier::save writes the layout the closing inventory made (a new campaign's soldier has no source node to keep it in): position and fuse only when set, the first
        // ammunition as ammoItem, the slots up to the last loaded one with NONE for an empty one, fixed only when set.
        var content = LoadContent();
        var loaded = OxceSaveAdapter.Load(ReadFixture(), "layout-write.sav", content, new SplitMix64RandomSource(0), Options());
        var snapshot = loaded.Campaign.Capture();
        var owner = snapshot.Bases[0];
        var soldier = Assert.Single(owner.Soldiers);
        var layout = new SoldierLayoutItem[]
        {
            new("ITEM", "STR_RIGHT_HAND", 0, 0, ["", "", "", ""], -1, false),
            new("ITEM", "STR_BELT", 2, 1, ["ITEM", "", "ITEM", ""], 3, true),
            new("ITEM", "STR_BACK_PACK", 0, 0, [""], 0, false),
        };
        snapshot = snapshot with { Bases = [owner with { Soldiers = [soldier with { Personal = soldier.Personal! with { EquipmentLayout = layout } }] }] };
        var yaml = OxceSaveAdapter.EmitLoadedCampaign(snapshot, loaded.Source);
        var text = yaml.Replace(Convert.ToString((char)13), "");
        Assert.Contains("STR_RIGHT_HAND", text, StringComparison.Ordinal);
        Assert.Contains("slotX: 2", text, StringComparison.Ordinal);
        Assert.Contains("slotY: 1", text, StringComparison.Ordinal);
        Assert.Contains("ammoItem: ITEM", text, StringComparison.Ordinal);
        Assert.Contains("fuseTimer: 3", text, StringComparison.Ordinal);
        Assert.Contains("fixed: true", text, StringComparison.Ordinal);
        // The slots stop at the last loaded one: ITEM, NONE, ITEM and no trailing NONE.
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Count(text, "NONE"));
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Count(text, "ammoItemSlots:"));
        // The first entry is at 0,0 with no ammunition and no fuse: nothing but its item and section.
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Count(text, "slotX:"));
        // A fuse of 0 is written (set), -1 is not.
        Assert.Contains("fuseTimer: 0", text, StringComparison.Ordinal);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(text, "fuseTimer:"));
    }

    private static string ReadFixture() => File.ReadAllText(Path.Combine(
        Oxce.FixtureSupport.FixturePaths.FindRepositoryRoot(), "fixtures", "public", "savegames", "legacy-soldier.sav"));

    private static OxceSaveLoadOptions Options() => new("runtime-master",
        new HashSet<string>(["runtime-master", "runtime-addon"], StringComparer.Ordinal));

    private static RuntimeContent LoadContent() =>
        ContentSnapshotBuilder.Build(TestFixtures.CreateRuntimeRuleLinkingPlan()).Content;
}
