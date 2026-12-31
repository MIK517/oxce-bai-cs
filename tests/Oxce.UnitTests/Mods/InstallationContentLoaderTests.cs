using Oxce.Core.Compatibility;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Mods;
using Oxce.Mods.Bootstrap;
using Oxce.Mods.Loading;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Formats.Yaml;
using Oxce.Scripting.Runtime;
using System.IO.Compression;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Mods;

public sealed class InstallationContentLoaderTests
{
    [Fact]
    public void OverflowingCraftInitializationIsUnavailableBeforeRecruitmentDraws()
    {
        using var installation = new TemporaryInstallation("strategic-logistics");
        File.WriteAllText(installation.FirstRuleset, File.ReadAllText(installation.FirstRuleset)
            .Replace("fixedWeapons: [FIXED]", "fixedWeapons: [FIXED, FIXED]", StringComparison.Ordinal)
            .Replace("  - type: FIXED", "  - type: FIXED\n    stats: {soldiers: 2147483647}", StringComparison.Ordinal));
        var content = InstallationContentLoader.Load(installation.Request("logistics", "-"), cancellationToken: TestContext.Current.CancellationToken).Content!;
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "Overflow");
        Assert.IsType<Oxce.Gameplay.Campaigns.StartingBasePlaced>(Assert.Single(campaign.Execute(
            new Oxce.Gameplay.Campaigns.PlaceStartingBase(0, "Alpha", 0, 0)).Events));
        var before = campaign.Capture();
        var quote = Assert.IsType<Oxce.Gameplay.Campaigns.LogisticsQuoted>(Assert.Single(campaign.Execute(
            new Oxce.Gameplay.Campaigns.PrepareLogisticsQuote(0, Oxce.Gameplay.Campaigns.LogisticsOperation.Purchase)).Events)).Quote;
        var craft = quote.Rows.Single(r => r.RuleId == "SHIP");
        Assert.Equal(0, craft.MaximumQuantity);
        var recruit = quote.Rows.Single(r => r.RuleId == "RECRUIT");
        Assert.IsType<Oxce.Gameplay.Campaigns.CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new Oxce.Gameplay.Campaigns.SubmitLogisticsOrder(quote.Id, [new(recruit.Id, 1), new(craft.Id, 1)])).Events));
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("2147483648")]
    [InlineData("2147483647")]
    public void SoldierBonusWeightsRejectNegativeAndOverflowingRandomRanges(string weight)
    {
        using var installation = new TemporaryInstallation("strategic-logistics");
        File.WriteAllText(installation.FirstRuleset, File.ReadAllText(installation.FirstRuleset)
            .Replace("BONUS_B: 1", "BONUS_B: " + weight, StringComparison.Ordinal));
        var result = InstallationContentLoader.Load(installation.Request("logistics", "-"),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(result.IsSuccess);
        Assert.NotNull(result.Failure);
    }

    [Fact]
    public void FontMetadataOverrideSurvivesCompiledCache()
    {
        using var installation = new TemporaryInstallation("strategic-logistics");
        File.AppendAllText(installation.FirstRuleset, "\nfontName: InterfaceFonts.dat\n");
        var request = installation.Request("logistics", "-");
        var first = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        var cached = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(first.IsSuccess, first.DescribeFailure());
        Assert.True(cached.IsSuccess, cached.DescribeFailure());
        Assert.Equal(CompiledContentCacheStatus.Hit, cached.CacheStatus);
        Assert.Equal("InterfaceFonts.dat", first.Content!.Presentation.FontName);
        Assert.Equal("InterfaceFonts.dat", cached.Content!.Presentation.FontName);
    }

    [Fact]
    public void PresentationInterfacesAndPalettesSurviveCompiledCache()
    {
        using var installation = new TemporaryInstallation("strategic-logistics");
        File.AppendAllText(installation.FirstRuleset,
            "\ninterfaces: [{type: IFACE, palette: PAL_BASESCAPE, elements: [{id: window, pos: [3, 4]}]}]\n" +
            "customPalettes: [{type: CUSTOM, target: PAL_NEW, palette: {1: [10, 20, 30]}}]\n" +
            "constants: {geoscapeCursor: 7, windowPopup: [5]}\nmana: {enabled: true}\n" +
            "hiddenMovementBackgrounds: [A.SCR, B.SCR]\n");
        var modRoot = Path.GetDirectoryName(installation.FirstRuleset)!;
        while (!File.Exists(Path.Combine(modRoot, "metadata.yml"))) modRoot = Path.GetDirectoryName(modRoot)!;
        File.AppendAllText(Path.Combine(modRoot, "metadata.yml"), "\nversionDisplay: 7.5 beta\n");
        Directory.CreateDirectory(Path.Combine(modRoot, "GEODATA"));
        File.WriteAllBytes(Path.Combine(modRoot, "GEODATA", "PALETTES.DAT"), RuntimePresentationContentTests.PalettesDat());
        // The mana setting reaches the restored projection: BACK06.SCR's row 99 is a redrawn stat row only with mana.
        Directory.CreateDirectory(Path.Combine(modRoot, "GEOGRAPH"));
        var back06 = new byte[320 * 200];
        back06[199 * 320] = 6;
        File.WriteAllBytes(Path.Combine(modRoot, "GEOGRAPH", "BACK06.SCR"), back06);
        File.WriteAllBytes(Path.Combine(modRoot, "GEOGRAPH", "TEXTURE.DAT"), new byte[32 * 32]);
        var request = installation.Request("logistics", "-");
        var first = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        var cached = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(first.IsSuccess, first.DescribeFailure());
        Assert.True(cached.IsSuccess, cached.DescribeFailure());
        Assert.Equal(CompiledContentCacheStatus.Hit, cached.CacheStatus);
        Assert.Equal(("7.5 beta", "7.5 beta"), (first.MasterVersionDisplay, cached.MasterVersionDisplay));
        foreach (var presentation in new[] { first.Content!.Presentation, cached.Content!.Presentation })
        {
            Assert.Equal(["A.SCR", "B.SCR"], presentation.HiddenMovementBackgrounds);
            Assert.Equal(3, presentation.GetInterface("IFACE").GetElement("window").X);
            Assert.Equal(new Oxce.Core.Graphics.Rgba32(4, 8, 12), presentation.GetPalette("PAL_BASESCAPE").Colors[1]);
            Assert.Equal(new Oxce.Core.Graphics.Rgba32(10, 20, 30), presentation.GetPalette("BACKUP_PAL_NEW").Colors[1]);
            Assert.Equal(7, presentation.Constants.GeoscapeCursor);
            Assert.Equal(5, presentation.Constants.WindowPopup[0]!.Index);
            Assert.Equal(6, presentation.GetSurface("BACK06.SCR").GetPixel(0, 99));
            Assert.Equal([0], presentation.GetSurfaceSet("TEXTURE.DAT").Indexes);
        }
    }

    [Fact]
    public void TheMastersVersionIsTheActiveMastersAndNotItsParents()
    {
        using var installation = new TemporaryInstallation("strategic-logistics");
        var child = Path.Combine(installation.Root, "user", "mods", "child");
        Directory.CreateDirectory(child);
        File.WriteAllText(Path.Combine(child, "metadata.yml"), "id: child\nname: Child\nversion: 9.9\nisMaster: true\nmaster: logistics\n");
        // Options::getActiveMasterInfo, on a fresh build and from the cache; the parent loads first.
        foreach (var status in new[] { CompiledContentCacheStatus.Miss, CompiledContentCacheStatus.Hit })
        {
            var loaded = InstallationContentLoader.Load(installation.Request("child", "-"), cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
            Assert.Equal((status, "9.9"), (loaded.CacheStatus, loaded.MasterVersionDisplay));
        }
        Assert.Equal("1.0", InstallationContentLoader.Load(installation.Request("logistics", "-"), cancellationToken: TestContext.Current.CancellationToken).MasterVersionDisplay);
    }

    [Fact]
    public void SubdividedSpriteCellsAndModOffsetsSurviveCompiledCache()
    {
        using var installation = new TemporaryInstallation("strategic-logistics");
        File.AppendAllText(installation.FirstRuleset, """

            extraSprites:
              - type: GlobeMarkers
                width: 6
                height: 3
                subX: 3
                subY: 3
                files: {9: Resources/markers.png}
            """);
        var image = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(installation.FirstRuleset)!)!, "Resources", "markers.png");
        Directory.CreateDirectory(Path.GetDirectoryName(image)!);
        File.WriteAllText(image, "cells");
        var request = installation.Request("logistics", "-");
        var first = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        var cached = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(first.IsSuccess, first.DescribeFailure());
        Assert.True(cached.IsSuccess, cached.DescribeFailure());
        Assert.Equal(CompiledContentCacheStatus.Hit, cached.CacheStatus);

        static object[] Cells(InstallationContentLoadResult result) => result.Content!.Resources.Descriptors
            .Where(static descriptor => descriptor.OwnerId == "GlobeMarkers")
            .Select(static object (descriptor) => new { descriptor.RuntimeIndex, descriptor.SubFrame, descriptor.Width })
            .ToArray();
        Assert.Equal(2, Cells(first).Length);
        Assert.Equivalent(Cells(first), Cells(cached), strict: true);
        Assert.Equal(new Oxce.Mods.Resources.ResourceSubFrame(3, 0, 3, 3),
            first.Content!.Resources.Descriptors.Single(static descriptor => descriptor.RuntimeIndex == 10).SubFrame);
        Assert.NotEmpty(first.Content.Resources.ModOffsets);
        Assert.Equal(first.Content.Resources.ModOffsets, cached.Content!.Resources.ModOffsets);

        // The cache stores shared descriptor fields once and index runs; every descriptor and
        // index comes back identical apart from the generation-scoped handle.
        static object[] Descriptors(InstallationContentLoadResult result) => result.Content!.Resources.Descriptors
            .Select(static object (descriptor) => descriptor with { Handle = default }).ToArray();
        static object[] Indexes(InstallationContentLoadResult result) => result.Content!.Resources.Indexes
            .Select(static object (index) => (index with { Handle = default }, index.Handle.Index, index.Handle.Kind)).ToArray();
        Assert.Equal(Descriptors(first), Descriptors(cached));
        Assert.Equal(Indexes(first), Indexes(cached));
        Assert.Contains(first.Content.Resources.Indexes, static index => index.SetId == "GlobeMarkers" && index.DeclaredIndex == 10);
    }

    [Fact]
    public void SharedSoundCountsAndOffsetTerrainAmbienceSurviveCompiledCache()
    {
        // RuntimeBattleRules offsets a terrain's ambience past BATTLE.CAT's shared sounds (here two, from SAMPLE2.CAT)
        // into the declaring add-on's range; a cached installation must restore the count it offsets against.
        using var installation = new TemporaryInstallation();
        var cat = Path.Combine(installation.Root, "standard", "runtime-master", "SOUND", "SAMPLE2.CAT");
        Directory.CreateDirectory(Path.GetDirectoryName(cat)!);
        File.WriteAllBytes(cat, [16, 0, 0, 0, 1, 0, 0, 0, 17, 0, 0, 0, 1, 0, 0, 0, 0xAA, 0xBB]);
        File.AppendAllText(Path.Combine(installation.Root, "standard", "runtime-addon", "Ruleset", "patch.rul"), """

            terrains:
              - name: AMBIENT
                ambience: 3
                ambienceRandom: [1, 2]
            """);
        var request = installation.Request(addOnId: "runtime-addon");
        var first = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        var cached = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(first.IsSuccess, first.DescribeFailure());
        Assert.True(cached.IsSuccess, cached.DescribeFailure());
        Assert.Equal(CompiledContentCacheStatus.Hit, cached.CacheStatus);

        Assert.Equal(2, first.Content!.Resources.SharedSoundCounts["BATTLE.CAT"]);
        Assert.Equal(first.Content.Resources.SharedSoundCounts, cached.Content!.Resources.SharedSoundCounts);
        foreach (var result in new[] { first, cached })
        {
            var terrain = result.Content!.RuntimeRules.Battle.Terrains["AMBIENT"];
            Assert.Equal(1003, terrain.Ambience);
            Assert.Equal([1, 1002], terrain.RandomAmbience);
        }
    }

    [Fact]
    public void AnItemsSpritesAndSoundsAreMovedIntoItsModsRange()
    {
        // RuleItem::load: an index past its set's shared count is the mod's own (a thousand on for the second mod here, a hundredth of that for a transparency table); -1 and a shared one stay.
        using var installation = new TemporaryInstallation();
        var cat = Path.Combine(installation.Root, "standard", "runtime-master", "SOUND", "SAMPLE2.CAT");
        Directory.CreateDirectory(Path.GetDirectoryName(cat)!);
        File.WriteAllBytes(cat, [16, 0, 0, 0, 1, 0, 0, 0, 17, 0, 0, 0, 1, 0, 0, 0, 0xAA, 0xBB]);
        File.AppendAllText(Path.Combine(installation.Root, "standard", "runtime-addon", "Ruleset", "patch.rul"), """

            items:
              - type: SHARED_LOOK
                bulletSprite: 10
                bulletSpeed: 3
                explosionSpeed: 4
                fireSound: 1
                psiAnimation: 0
              - type: PLAIN_LOOK
              - type: OWN_LOOK
                bulletSprite: 11
                primeActionMessage: STR_ARMED
                unprimeActionMessage: STR_SAFE
                vaporColor: 2
                vaporDensity: 6
                vaporProbability: 7
                vaporColorSurface: 0
                fireSound: [1, 2]
                hitSound: 3
                hitMissSound: 4
                meleeSound: 5
                meleeHitSound: 6
                meleeMissSound: 7
                psiSound: 8
                psiMissSound: 9
                explosionHitSound: 10
                primeSound: 11
                unprimeSound: 12
                hitAnimation: 20
                hitAnimFrames: 2
                hitMissAnimation: 21
                hitMissAnimFrames: 3
                meleeAnimation: 22
                meleeAnimFrames: 4
                meleeMissAnimation: 23
                meleeMissAnimFrames: 5
                psiAnimation: 24
                psiAnimFrames: 6
                psiMissAnimation: 25
                psiMissAnimFrames: 7
            """);
        var result = InstallationContentLoader.Load(installation.Request(addOnId: "runtime-addon"), cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess, result.DescribeFailure());
        RuntimeItemPresentation Of(string type)
        {
            Assert.True(result.Content!.RuntimeRules.TryGetBattleItem(type, out var item));
            return item!.Presentation;
        }

        var shared = Of("SHARED_LOOK");
        Assert.Equal((350, 3, 4), (shared.BulletSprite, shared.BulletSpeed, shared.ExplosionSpeed)); // the first frame of the eleventh and last shared bullet
        Assert.Equal([1], shared.FireSounds);
        Assert.Equal((RuntimeItemVapor.None, RuntimeItemVapor.None), (shared.VaporAt(0), shared.VaporAt(1)));
        Assert.Equal((RuntimeItemAnimation.None, RuntimeItemAnimation.None, RuntimeItemAnimation.None), (shared.HitMiss, shared.MeleeMiss, shared.PsiMiss));
        Assert.Equal((new RuntimeItemAnimation(0, -1), new RuntimeItemAnimation(0, -1)), (shared.Hit, shared.Melee));
        Assert.Equal(-1, Of("PLAIN_LOOK").BulletSprite);
        // RuleItem's own.
        Assert.Equal(("STR_GRENADE_IS_ACTIVATED", "STR_GRENADE_IS_DEACTIVATED"), (shared.PrimedMessage, shared.UnprimedMessage));
        var own = Of("OWN_LOOK");
        Assert.Equal(("STR_ARMED", "STR_SAFE"), (own.PrimedMessage, own.UnprimedMessage));
        Assert.Equal(385 + 1000, own.BulletSprite);
        Assert.Equal((new RuntimeItemVapor(12, 6, 7), new RuntimeItemVapor(10, 0, 15)), (own.VaporAt(3), own.VaporAt(0)));
        Assert.Equal([1, 1002], own.FireSounds);
        Assert.Equal([1003, 1004, 1005, 1006, 1007, 1008, 1009, 1010, 1011, 1012],
            new[] { own.HitSounds, own.HitMissSounds, own.MeleeSounds, own.MeleeHitSounds, own.MeleeMissSounds, own.PsiSounds, own.PsiMissSounds, own.ExplosionHitSounds, own.PrimeSounds, own.UnprimeSounds }.Select(Assert.Single));
        Assert.Equal([new(1020, 2), new(1021, 3), new(1022, 4), new(1023, 5), new(1024, 6), new(1025, 7)],
            new[] { own.Hit, own.HitMiss, own.Melee, own.MeleeMiss, own.Psi, own.PsiMiss });
    }

    [Fact]
    public void TheSoundsOfTheInterfaceAndTheDogfightsAreMovedIntoTheirModsRangeAndSurviveTheCache()
    {
        using var installation = new TemporaryInstallation();
        void Write(string file, int entries)
        {
            var path = Path.Combine(installation.Root, "standard", "runtime-master", "SOUND", file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, [.. Enumerable.Range(0, entries).SelectMany(entry => new byte[] { (byte)(entries * 8 + entry), 0, 0, 0, 1, 0, 0, 0 }), .. new byte[entries]]);
        }
        // Four shared sounds in GEO.CAT and one in BATTLE.CAT, whose count these are not measured by.
        Write("SAMPLE.CAT", 4);
        Write("SAMPLE2.CAT", 1);
        RuntimeContent LoadAll(CompiledContentCacheStatus? status = null)
        {
            var result = InstallationContentLoader.Load(installation.Request(addOnId: "runtime-addon"), cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(result.IsSuccess, result.DescribeFailure());
            if (status is { } expected) Assert.Equal(expected, result.CacheStatus);
            return result.Content!;
        }
        RuntimePresentationContent Load(CompiledContentCacheStatus? status = null) => LoadAll(status).Presentation;
        static int[] Values(RuntimeInterfaceSounds sounds) =>
            [sounds.ButtonPress, .. sounds.WindowPopup, sounds.UfoFire, sounds.UfoHit, sounds.UfoCrash, sounds.UfoExplode, sounds.InterceptorHit, sounds.InterceptorExplode];

        // Mod::resetGlobalStatics.
        Assert.Equal([0, 1, 2, 3, 8, 12, 10, 11, 10, 13], Values(Load().InterfaceSounds));
        Assert.Empty(Load().InterfaceSounds.DogfightStart);

        var rules = Path.Combine(installation.Root, "standard", "runtime-addon", "Ruleset", "patch.rul");
        File.AppendAllText(rules, """

            disableUnderwaterSounds: true
            interfaces:
              - {type: SHARED, sound: 3}
              - {type: OWN, sound: 4}
              - {type: OTHER, sound: {index: 4, mod: master}}
              - {type: FIRST, sound: 0}
              - {type: NONE}
            constants:
              - buttonPress: 5
                windowPopup: [3, 6]
                ufoFire: 7
                ufoHit: 1
                ufoCrash: 8
              - ufoCrash: 9
                ufoExplode: -1
                interceptorHit: {index: 10, mod: master}
                interceptorExplode: 11
            startDogfightSound: [0, 3, {index: 2, mod: master}]
            selectBaseSound: [2, {index: 1, mod: master}]
            items: [{type: LAUNCHER}]
            craftWeapons:
              - {type: LOUD_WEAPON, launcher: LAUNCHER, sound: 4}
              - {type: QUIET_WEAPON, launcher: LAUNCHER}
            ufos:
              - {type: LOUD_UFO, fireSound: 3}
              - {type: OWN_UFO, fireSound: 5, hitSound: 6, alertSound: 7, huntAlertSound: 2}
              - {type: QUIET_UFO}
            """);
        // The other file has facilities already.
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(rules)!, "facilities.rul"), """
            crafts:
              - {type: LOUD_CRAFT, selectSound: [5, {index: 1, mod: master}], takeoffSound: 4}
              - {type: QUIET_CRAFT}
            alienDeployments:
              - {type: LOUD_SITE, alertSound: 5}
              - {type: MASTER_SITE, alertSound: {index: 3, mod: master}}
              - {type: QUIET_SITE}
            facilities:
              - {type: LOUD_FACILITY, mapName: MAP, fireSound: 4, hitSound: 2, placeSound: 5}
              - {type: QUIET_FACILITY, mapName: MAP, hitSound: -1}
            """);
        foreach (var status in new[] { CompiledContentCacheStatus.Rejected, CompiledContentCacheStatus.Hit })
        {
            var content = LoadAll(status);
            var presentation = content.Presentation;
            // The start's are in the range of BATTLE.CAT, which has one shared sound here.
            Assert.Equal([0, 1003, 2], presentation.InterfaceSounds.DogfightStart);
            Assert.Equal([1002, 1], presentation.InterfaceSounds.BaseSelect);
            var runtime = content.RuntimeRules;
            Assert.Equal([1005, 1], runtime.Crafts.GetRequiredValue("LOUD_CRAFT").SelectSounds);
            Assert.Equal([1004], runtime.Crafts.GetRequiredValue("LOUD_CRAFT").TakeoffSounds);
            Assert.Empty(runtime.Crafts.GetRequiredValue("QUIET_CRAFT").SelectSounds);
            Assert.Empty(runtime.Crafts.GetRequiredValue("QUIET_CRAFT").TakeoffSounds);
            Assert.Equal((1005, 3, -1), (Site("LOUD_SITE"), Site("MASTER_SITE"), Site("QUIET_SITE")));
            int Site(string id) => runtime.AlienDeployments.GetRequiredValue(id).AlertSound;
            Assert.Equal((1006, -1), (runtime.Ufos.GetRequiredValue("OWN_UFO").HitSound, runtime.Ufos.GetRequiredValue("QUIET_UFO").HitSound));
            Assert.Equal((1004, -1), (runtime.CraftWeapons.GetRequiredValue("LOUD_WEAPON").Sound, runtime.CraftWeapons.GetRequiredValue("QUIET_WEAPON").Sound));
            Assert.Equal((3, 1005, -1), (Ufo("LOUD_UFO"), Ufo("OWN_UFO"), Ufo("QUIET_UFO")));
            int Ufo(string id) => runtime.Ufos.GetRequiredValue(id).FireSound;
            Assert.Equal((1007, 2, -1, -1), (runtime.Ufos.GetRequiredValue("OWN_UFO").AlertSound, runtime.Ufos.GetRequiredValue("OWN_UFO").HuntAlertSound,
                runtime.Ufos.GetRequiredValue("QUIET_UFO").AlertSound, runtime.Ufos.GetRequiredValue("QUIET_UFO").HuntAlertSound));
            // RuleBaseFacility's fire and hit sounds are the set's first one without a rule, not none.
            Assert.Equal((1004, 2, 1005), Facility("LOUD_FACILITY"));
            Assert.Equal((0, -1, -1), Facility("QUIET_FACILITY"));
            (int, int, int) Facility(string id) => runtime.Facilities.GetRequiredValue(id) is var facility ? (facility.FireSound, facility.HitSound, facility.PlaceSound) : default;
            Assert.Equal([1005, 3, 1006, 3, 1007, 1, 1009, -1, 10, 1011], Values(presentation.InterfaceSounds));
            Assert.Equal((3, 1004, 4, 0, -1), (Interface("SHARED"), Interface("OWN"), Interface("OTHER"), Interface("FIRST"), Interface("NONE")));
            int Interface(string id) => presentation.GetInterface(id).Sound;
            Assert.Equal("BATTLE.CAT", presentation.BattleSoundSet(1));
        }

        // The mod's size itself is still taken.
        var accepted = File.ReadAllText(rules);
        File.WriteAllText(rules, "constants: [{ufoHit: 1000, buttonPress: {index: 1000, mod: master}}]\n");
        Assert.Equal((2000, 1000), (Load().InterfaceSounds.UfoHit, Load().InterfaceSounds.ButtonPress));
        File.WriteAllText(rules, accepted);

        // Mod::loadOffsetNode: an unknown mod, an index below -1 and one past the mod's size stop the load.
        foreach (var (rule, reason) in new[]
        {
            ("interfaces: [{type: BAD, sound: {index: 1, mod: nobody}}]", "nobody"), ("constants: [{ufoHit: {index: 1, mod: nobody}}]", "nobody"),
            ("interfaces: [{type: BAD, sound: -2}]", "-2"), ("constants: [{ufoHit: -2}]", "-2"),
            ("interfaces: [{type: BAD, sound: 1001}]", "limit 1000"), ("constants: [{windowPopup: [0, {index: 1001, mod: master}]}]", "limit 1000"),
            ("startDogfightSound: {index: 1, mod: nobody}", "nobody"), ("selectBaseSound: [{index: 1, mod: nobody}]", "nobody"),
            ("crafts: [{type: BAD, selectSound: 1001}]", "limit 1000"), ("crafts: [{type: BAD, takeoffSound: [1, {index: 1, mod: nobody}]}]", "nobody"),
            ("alienDeployments: [{type: BAD, alertSound: -2}]", "-2"), ("alienDeployments: [{type: BAD, alertSound: 1001}]", "limit 1000"),
            ("items: [{type: LAUNCHER}]\ncraftWeapons: [{type: BAD, launcher: LAUNCHER, sound: 1001}]", "limit 1000"), ("ufos: [{type: BAD, fireSound: -2}]", "-2"),
            ("ufos: [{type: BAD, hitSound: 1001}]", "limit 1000"), ("ufos: [{type: BAD, alertSound: -2}]", "-2"), ("ufos: [{type: BAD, huntAlertSound: {index: 1, mod: nobody}}]", "nobody"),
            ("facilities: [{type: BAD, mapName: MAP, hitSound: {index: 1, mod: nobody}}]", "nobody"),
            // The largest number has no room for the mod's offset. The size is looked at first where there is one.
            ("ufos: [{type: BAD, fireSound: 2147483647}]", "limit 1000"), ("constants: [{ufoHit: 2147483647}]", "limit 1000"), ("selectBaseSound: 2147483647", "too large"),
        })
        {
            var before = File.ReadAllText(rules);
            File.WriteAllText(rules, "disableUnderwaterSounds: true\n" + rule + "\n");
            var refused = InstallationContentLoader.Load(installation.Request(addOnId: "runtime-addon"), cancellationToken: TestContext.Current.CancellationToken);
            Assert.False(refused.IsSuccess);
            // The linker tells of the rules of the game itself.
            var code = rule.Contains("type: BAD", StringComparison.Ordinal) && !rule.StartsWith("interfaces", StringComparison.Ordinal) ? ModDiagnosticCodes.InvalidRuntimeRuleLink : ModDiagnosticCodes.RefusedPresentationRule;
            Assert.Contains(refused.Diagnostics, item => item.Code == code && item.Message.Contains(reason, StringComparison.Ordinal));
            File.WriteAllText(rules, before);
        }
        // An item's sounds and sprites have no limit but this one, which is a failure of the load and not of the game.
        File.WriteAllText(rules, "items: [{type: BAD, fireSound: 2147483647}]\n");
        var failed = InstallationContentLoader.Load(installation.Request(addOnId: "runtime-addon"), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains("2147483647 is too large", failed.Failure!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheEntriesOfSoundDefinitionsSurviveTheCacheAndTooManyAreAFailureOfTheLoad()
    {
        using var installation = new TemporaryInstallation();
        var mod = Path.Combine(installation.Root, "standard", "runtime-master");
        File.AppendAllText(Path.Combine(mod, "metadata.yml"), "\nresourceConfig: Ruleset/sounds.rul\n");
        Directory.CreateDirectory(Path.Combine(mod, "SOUND"));
        File.WriteAllBytes(Path.Combine(mod, "SOUND", "SAMPLE.CAT"), [8, 0, 0, 0, 1, 0, 0, 0, 0]);
        var rules = Path.Combine(mod, "Ruleset", "sounds.rul");
        File.WriteAllText(rules, """
            soundDefs:
              - {type: GEO.CAT, file: SAMPLE.CAT, sounds: [9, 4]}
              - {type: GEO.CAT, soundRanges: [[2, 3], [7, 7]], sounds: [5]}
            """);
        foreach (var status in new[] { CompiledContentCacheStatus.Miss, CompiledContentCacheStatus.Hit })
        {
            var result = InstallationContentLoader.Load(installation.Request(), cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(result.IsSuccess, result.DescribeFailure());
            Assert.Equal(status, result.CacheStatus);
            var sets = result.Content!.Presentation.LoadSoundSets(UserOptions.Defaults);
            Assert.Equal([9, 4, 2, 3, 7, 5], sets.IndexesOf("GEO.CAT").Select(index => sets.Find("GEO.CAT", index)!.CatEntry));
        }

        File.WriteAllText(rules, "soundDefs: [{type: OWN.CAT, file: SAMPLE.CAT, soundRanges: [[1, 65537]]}]");
        var refused = InstallationContentLoader.Load(installation.Request(), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(InstallationLoadFailureKind.ContentBuild, refused.Failure!.Kind);
        Assert.Contains("65537 sounds", refused.Failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NoTypeThatTheCompiledCacheWritesHoldsATuple()
    {
        // System.Text.Json writes a tuple without its values, and what comes back is zeros.
        var context = typeof(InstallationContentLoader).Assembly.GetType("Oxce.Mods.Bootstrap.CompiledContentCacheJsonContext", throwOnError: true)!;
        var pending = new Queue<(Type Type, string Path)>(context.CustomAttributes.Where(static attribute => attribute.AttributeType.Name == "JsonSerializableAttribute")
            .Select(static attribute => (Type)attribute.ConstructorArguments[0].Value!).Select(static type => (type, type.Name)));
        Assert.NotEmpty(pending);
        var seen = new HashSet<Type>();
        var tuples = new List<string>();
        while (pending.TryDequeue(out var next))
        {
            if (next.Type.FullName?.StartsWith("System.ValueTuple`", StringComparison.Ordinal) == true) tuples.Add(next.Path);
            if (!seen.Add(next.Type)) continue;
            foreach (var argument in next.Type.GetGenericArguments()) pending.Enqueue((argument, next.Path));
            if (next.Type.GetElementType() is { } element) pending.Enqueue((element, next.Path));
            if (next.Type.Namespace?.StartsWith("Oxce.", StringComparison.Ordinal) != true) continue;
            foreach (var property in next.Type.GetProperties()) pending.Enqueue((property.PropertyType, next.Path + "." + property.Name));
        }
        Assert.Contains(typeof(Oxce.Mods.Rulesets.Presentation.SoundRange), seen);
        Assert.Empty(tuples);
    }

    [Fact]
    public void TheBattlesSoundsAndSpritesOfTheConstantsAndUnitsAreMovedIntoTheirModsRangeAndSurviveTheCache()
    {
        using var installation = new TemporaryInstallation();
        var cat = Path.Combine(installation.Root, "standard", "runtime-master", "SOUND", "SAMPLE2.CAT");
        Directory.CreateDirectory(Path.GetDirectoryName(cat)!);
        File.WriteAllBytes(cat, [16, 0, 0, 0, 1, 0, 0, 0, 17, 0, 0, 0, 1, 0, 0, 0, 0xAA, 0xBB]);
        IReadOnlyList<int> chances = [];
        RuntimeRuleCatalog Load(CompiledContentCacheStatus? status = null)
        {
            var result = InstallationContentLoader.Load(installation.Request(addOnId: "runtime-addon"), cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(result.IsSuccess, result.DescribeFailure());
            if (status is { } expected) Assert.Equal(expected, result.CacheStatus);
            chances = result.Content!.Presentation.UnitResponseChances;
            return result.Content.RuntimeRules;
        }

        // Mod::resetGlobalStatics.
        Assert.Equal(new RuntimeBattlePresentation(), Load().Battle.Presentation);
        Assert.Equal([100, 100, 100, 20], chances);
        Assert.Equal((3, 20, 21, 2, 5, 38, 39, 17, 22, 15), Load().Battle.Presentation is var none
            ? (none.DoorOpenSound, none.SlidingDoorOpenSound, none.SlidingDoorCloseSound, none.SmallExplosionSound, none.LargeExplosionSound, none.ItemDropSound, none.ItemThrowSound, none.ItemReloadSound,
                none.WalkSound, none.FlyingSound) : default);
        Assert.Equal((0, 8, 0), (RuntimeBattlePresentation.Default.ExplosionSprite, RuntimeBattlePresentation.Default.SmokeSprite, RuntimeBattlePresentation.Default.UnderwaterSmokeSprite));
        File.AppendAllText(Path.Combine(installation.Root, "standard", "runtime-addon", "Ruleset", "patch.rul"), """

            constants:
              - doorSound: 1
                slidingDoorSound: 3
                slidingDoorClose: 4
                smallExplosion: 5
                largeExplosion: 6
                itemDrop: 7
                itemThrow: 8
                itemReload: 9
                walkOffset: 10
                flyingSound: -1
                explosionOffset: 500
                smokeOffset: 501
                underwaterSmokeOffset: 502
                extendedSmokeOffset: 2
            soldiers:
              - type: NOISY_SOLDIER
                armor: QUIET_ARMOR
                deathMale: [1, 11]
                deathFemale: 12
                panicMale: 19
                berserkFemale: [1, 20]
                selectUnitMale: [1, 21]
                annoyedFemale: 22
            enableUnitResponseSounds: true
            unitResponseSoundsFrequency: [90, 80]
            unitResponseSounds:
              - name: A Soldier
                selectUnitSound: [1, 23]
                selectWeaponSound: 24
              - name: A Soldier
                selectWeaponSound: 25
                annoyedSound: []
            units:
              - type: NOISY_UNIT
                armor: NOISY_ARMOR
                deathSound: [1, 13]
                aggroSound: [1, 18]
                moveSound: 14
                panicSound: [1, 26]
                berserkSound: 27
                startMovingSound: 28
              - type: QUIET_UNIT
                armor: QUIET_ARMOR
            armors:
              - type: NOISY_ARMOR
                corpseBattle: [NOISY_CORPSE]
                corpseGeo: NOISY_CORPSE
                loftempsSet: [1]
                spriteSheet: NOISY.PCK
                forcedTorso: 2
                moveSound: 15
                deathMale: 16
                deathFemale: [1, 17]
                selectWeaponFemale: 29
              - type: QUIET_ARMOR
                corpseBattle: [NOISY_CORPSE]
                corpseGeo: NOISY_CORPSE
                loftempsSet: [1]
            items:
              - type: NOISY_CORPSE
              - type: SHOWN_POWER
                powerForAnimation: 44
                floorSprite: 80
                handSprite: 8
                fixedWeapon: true
                fixedWeaponShow: true
            """);
        foreach (var status in new[] { CompiledContentCacheStatus.Rejected, CompiledContentCacheStatus.Hit })
        {
            var rules = Load(status);
            Assert.Equal(new RuntimeBattlePresentation
            {
                DoorOpenSound = 1,
                SlidingDoorOpenSound = 1003,
                SlidingDoorCloseSound = 1004,
                SmallExplosionSound = 1005,
                LargeExplosionSound = 1006,
                ItemDropSound = 1007,
                ItemThrowSound = 1008,
                ItemReloadSound = 1009,
                WalkSound = 1010,
                FlyingSound = -1,
                ExplosionSprite = 1500,
                SmokeSprite = 1501,
                UnderwaterSmokeSprite = 1502,
                ExtendedSmokeOffset = 2,
            }, rules.Battle.Presentation);
            var soldier = rules.Battle.Equipment.SoldierDeathSounds["NOISY_SOLDIER"];
            Assert.Equal([1, 1011], soldier.For(female: false));
            Assert.Equal([1012], soldier.For(female: true));
            var unit = rules.BattleUnit("NOISY_UNIT");
            Assert.Equal([1, 1013], unit.DeathSounds);
            Assert.Equal([1, 1018], unit.AggroSounds);
            Assert.Equal((1014, -1), (unit.MoveSound, rules.BattleUnit("QUIET_UNIT").MoveSound));
            Assert.Equal([1, 1026], unit.PanicSounds);
            Assert.Equal([1027], unit.BerserkSounds);
            Assert.Equal([0, 1, 0, 0], unit.Responses.Select(static list => list.Count));
            Assert.Equal([1028], unit.Responses[1]);
            var equipment = rules.Battle.Equipment;
            Assert.Equal([1019], equipment.SoldierPanicSounds["NOISY_SOLDIER"].Male);
            Assert.Equal([1, 1020], equipment.SoldierBerserkSounds["NOISY_SOLDIER"].Female);
            Assert.Empty(equipment.SoldierPanicSounds["NOISY_SOLDIER"].Female);
            Assert.Equal([1, 1021], equipment.SoldierResponses["NOISY_SOLDIER"][0].Male);
            Assert.Equal([1022], equipment.SoldierResponses["NOISY_SOLDIER"][3].Female);
            Assert.Equal([1029], rules.BattleArmor("NOISY_ARMOR").Presentation.Responses[2].Female);
            Assert.True(rules.Battle.Responses.Enabled);
            // A list that is too short leaves the rest as they were.
            Assert.Equal([90, 80, 100, 20], chances);
            var (name, named) = Assert.Single(rules.Battle.Responses.ByName);
            // The second entry replaces only what it has; a missing list is none, and an empty one is one.
            Assert.Equal(("A Soldier", "1 1023||1025|"), (name, string.Join('|', named.Select(static list => list is null ? "" : string.Join(' ', list)))));
            Assert.Equal([false, true, false, false], named.Select(static list => list is null));
            var armor = rules.BattleArmor("NOISY_ARMOR").Presentation;
            Assert.Equal(("NOISY.PCK", 2, 1015), (armor.SpriteSheet, armor.ForcedTorso, armor.MoveSound));
            Assert.Equal([1016], armor.DeathSounds.Male);
            Assert.Equal([1, 1017], armor.DeathSounds.Female);
            var quiet = rules.BattleArmor("QUIET_ARMOR").Presentation;
            Assert.Equal((0, -1, 0, 0), (quiet.ForcedTorso, quiet.MoveSound, quiet.DeathSounds.Male.Count, quiet.DeathSounds.Female.Count));
            Assert.True(rules.TryGetBattleItem("SHOWN_POWER", out var item));
            Assert.Equal(44, item!.Presentation.PowerForAnimation);
            // Above the game's shared frames of FLOOROB.PCK it is the mod's.
            Assert.Equal(1080, item.Presentation.FloorSprite);
            Assert.True(rules.TryGetBattleItem("NOISY_CORPSE", out var corpse));
            Assert.Equal(-1, corpse!.Presentation.FloorSprite);
            // Above HANDOB.PCK's shared frames, of which this game has none.
            Assert.Equal((1008, true), (item.Presentation.HandSprite, item.Presentation.ShowsFixed));
            Assert.Equal((120, false), (corpse.Presentation.HandSprite, corpse.Presentation.ShowsFixed));
        }
    }

    [Theory]
    // Three densities a frame apart; three of four frames each; one more for every five points.
    [InlineData(0, 1, 0)]
    [InlineData(0, 6, 0)]
    [InlineData(0, 7, 1)]
    [InlineData(0, 12, 1)]
    [InlineData(0, 13, 2)]
    [InlineData(0, 15, 2)]
    [InlineData(1, 7, 4)]
    [InlineData(1, 15, 8)]
    [InlineData(2, 5, 0)]
    [InlineData(2, 6, 4)]
    [InlineData(2, 11, 8)]
    [InlineData(3, 15, 8)]
    public void TheSmokesFirstFrameIsThatOfItsDensity(int extended, int smoke, int frame)
    {
        var presentation = new RuntimeBattlePresentation { SmokeSprite = 100, UnderwaterSmokeSprite = 200, ExtendedSmokeOffset = extended };
        Assert.Equal((100 + frame, 200 + frame), (presentation.SmokeFrame(smoke, 0), presentation.SmokeFrame(smoke, 2)));
    }

    [Fact]
    public void TheGamesVersionOneStopsTheLoadWhateverTheCacheHolds()
    {
        // Mod::loadBattlescapeResources: a CHRYS.PCK without frame 225.
        using var installation = new TemporaryInstallation("strategic-logistics");
        var request = installation.Request("logistics", "-");
        var units = Path.Combine(installation.Root, "standard", "logistics", "UNITS");
        Directory.CreateDirectory(units);
        File.WriteAllBytes(Path.Combine(units, "CHRYS.PCK"), []);
        foreach (var (frames, width, loads) in new[] { (226, 2, true), (225, 2, false), (226, 4, true), (225, 4, false), (226, 2, true) })
        {
            var offsets = new byte[frames * width];
            if (width == 2) offsets[2] = 1;
            File.WriteAllBytes(Path.Combine(units, "CHRYS.TAB"), offsets);
            var loaded = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(loads == loaded.IsSuccess, $"{frames} frames of {width}: {loaded.DescribeFailure()}");
            if (loads) continue;
            Assert.Equal("Invalid CHRYS.PCK, please patch your X-COM data to the latest version", loaded.Failure!.Message);
            Assert.Contains("OXCE-MOD-0040: Version 1.0 data detected", loaded.DescribeFailure(), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(InputValidationMode.Compatibility)]
    [InlineData(InputValidationMode.Strict)]
    public void SpritesThatEndEarlyAreReadAsTheReferenceDoesInCompatibilityMode(InputValidationMode mode)
    {
        using var installation = new TemporaryInstallation("strategic-logistics");
        var mod = Path.Combine(installation.Root, "standard", "logistics");
        foreach (var file in new[] { "TERRAIN/ROCKS", "UNITS/HANDOB" })
        {
            Directory.CreateDirectory(Path.Combine(mod, Path.GetDirectoryName(file)!));
            File.WriteAllBytes(Path.Combine(mod, file + ".PCK"), [0, 7]);
            // Two offsets, of which the second has no image; the shared count is read from HANDOB's, with a byte too many.
            File.WriteAllBytes(Path.Combine(mod, file + ".TAB"), file == "UNITS/HANDOB" && mode == InputValidationMode.Compatibility ? [1, 0, 1, 0, 0] : [1, 0, 1, 0]);
        }
        var loaded = InstallationContentLoader.Load(InstallationLoadRequest.ForMasterAndAddOn(installation.Root, "logistics", "-", EngineIdentity(), mode),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
        var presentation = loaded.Content!.Presentation;
        if (mode == InputValidationMode.Strict)
        {
            Assert.Throws<InvalidDataException>(() => presentation.LoadTerrainSet("ROCKS"));
            Assert.Throws<InvalidDataException>(() => presentation.GetSurfaceSet("HANDOB.PCK"));
            return;
        }
        Assert.Equal(2, loaded.Content.Resources.SharedSpriteCounts["HANDOB.PCK"]);
        foreach (var set in new[] { presentation.LoadTerrainSet("ROCKS"), presentation.GetSurfaceSet("HANDOB.PCK") })
            Assert.Equal((7, 0), (set.Find(0)!.GetPixel(0, 0), set.Find(1)!.GetPixel(0, 0)));
    }

    [Fact]
    public void TransparenciesSurviveCompiledCache()
    {
        using var installation = new TemporaryInstallation("strategic-logistics");
        File.AppendAllText(installation.FirstRuleset, "\ntransparencyLUTs: [{colors: [[0, 9, 0]]}]\n");
        var mod = Path.Combine(installation.Root, "standard", "logistics");
        File.AppendAllText(Path.Combine(mod, "metadata.yml"), $"\nresourceConfig: {Path.GetRelativePath(mod, installation.FirstRuleset).Replace('\\', '/')}\n");
        Directory.CreateDirectory(Path.Combine(mod, "GEODATA"));
        File.WriteAllBytes(Path.Combine(mod, "GEODATA", "PALETTES.DAT"), RuntimePresentationContentTests.PalettesDat());
        foreach (var status in new[] { CompiledContentCacheStatus.Miss, CompiledContentCacheStatus.Hit })
        {
            var loaded = InstallationContentLoader.Load(installation.Request("logistics", "-"), cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
            Assert.Equal(status, loaded.CacheStatus);
            Assert.True(loaded.Content!.Presentation.FindTransparencies(0)!.Tints > 0);
        }
    }

    [Fact]
    public void SharedSpriteCountsSurviveCompiledCache()
    {
        // RuleMod.getSpriteOffset* moves a sprite index at or above its set's shared count into a mod's range; a cached installation must restore the counts.
        using var installation = new TemporaryInstallation("strategic-logistics");
        var request = installation.Request("logistics", "-");
        var first = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        var cached = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(first.IsSuccess, first.DescribeFailure());
        Assert.True(cached.IsSuccess, cached.DescribeFailure());
        Assert.Equal(CompiledContentCacheStatus.Hit, cached.CacheStatus);
        Assert.Equal(385, first.Content!.Resources.SharedSpriteCounts["Projectiles"]);
        Assert.Equal(6, first.Content.Resources.SharedSpriteCounts["TinyRanks"]);
        Assert.Equal(first.Content.Resources.SharedSpriteCounts, cached.Content!.Resources.SharedSpriteCounts);
    }

    [Fact]
    public void NamePoolsSurviveCacheAndContentChangesInvalidateIt()
    {
        using var installation = new TemporaryInstallation("strategic-logistics");
        var nameDirectory = Path.Combine(installation.Root, "standard", "logistics", "SoldierName");
        File.Move(Path.Combine(nameDirectory, "test.nam"), Path.Combine(nameDirectory, "test.pool"));
        File.WriteAllText(installation.FirstRuleset, File.ReadAllText(installation.FirstRuleset).Replace("test.nam", "test.pool", StringComparison.Ordinal));
        var request = installation.Request("logistics", "-");
        var first = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        var cached = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(first.IsSuccess, first.DescribeFailure());
        Assert.True(cached.IsSuccess, cached.DescribeFailure());
        Assert.Equal(CompiledContentCacheStatus.Hit, cached.CacheStatus);
        Assert.Equivalent(first.Content!.RuntimeRules.Soldiers.Rules[0].Value.NamePools,
            cached.Content!.RuntimeRules.Soldiers.Rules[0].Value.NamePools, strict: true);
        var template = cached.Content.RuntimeRules.Soldiers.Rules.Single(r => r.Id == "TEMPLATE_RECRUIT").Value.SpawnedTemplate!;
        Assert.Equal(3, template.TransformationBonuses!["BONUS_A"]);
        Assert.Equal(5, template.TransformationBonusesCount);
        Assert.Equal(4, template.RandomTransformationBonuses!.Count);
        var path = Path.Combine(nameDirectory, "test.pool");
        File.WriteAllText(path, File.ReadAllText(path).Replace("Alex", "Blair", StringComparison.Ordinal));
        var changed = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(changed.IsSuccess, changed.DescribeFailure());
        Assert.NotEqual(CompiledContentCacheStatus.Hit, changed.CacheStatus);
        Assert.Equal("Blair", changed.Content!.RuntimeRules.Soldiers.Rules[0].Value.NamePools[0].MaleFirst[0]);
    }

    [Fact]
    public void RecommendedAndFixedUserOptionsSurviveCompiledCache()
    {
        using var installation = new TemporaryInstallation("strategic-logistics");
        File.AppendAllText(installation.FirstRuleset, "\nrecommendedUserOptions:\n  strafe: true\n  autosaveFrequency: 3\nfixedUserOptions:\n  forceFire: false\n");
        var request = installation.Request("logistics", "-");
        var first = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        var cached = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(first.IsSuccess, first.DescribeFailure());
        Assert.True(cached.IsSuccess, cached.DescribeFailure());
        Assert.Equal(CompiledContentCacheStatus.Hit, cached.CacheStatus);
        Assert.Equal(["autosaveFrequency=3", "strafe=true"], cached.Content!.RuntimeRules.Campaign.RecommendedUserOptions.Select(pair => $"{pair.Key}={pair.Value}"));
        Assert.Equal(["forceFire=false"], cached.Content.RuntimeRules.Campaign.FixedUserOptions.Select(pair => $"{pair.Key}={pair.Value}"));
        Assert.Equal(first.Content!.RuntimeRules.Campaign.RecommendedUserOptions, cached.Content.RuntimeRules.Campaign.RecommendedUserOptions);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StartupMeasurementsDistinguishCacheRestorationFromFreshBuild(bool enabled)
    {
        using var installation = new TemporaryInstallation();
        var request = installation.Request(addOnId: "runtime-addon");
        var options = new InstallationContentLoadOptions { Cache = new CompiledContentCacheOptions { Enabled = enabled } };
        var first = InstallationContentLoader.Load(request, options, cancellationToken: TestContext.Current.CancellationToken);
        var second = InstallationContentLoader.Load(request, options, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(first.IsSuccess, first.DescribeFailure());
        Assert.True(second.IsSuccess, second.DescribeFailure());
        Assert.Contains(first.StartupMeasurements.Stages, stage => stage.Stage == InstallationStartupStage.FreshBuild);
        var stages = second.StartupMeasurements.Stages.Select(stage => stage.Stage).ToArray();
        Assert.Contains(InstallationStartupStage.DiscoveryAndPlanning, stages);
        if (enabled)
        {
            Assert.Equal(CompiledContentCacheStatus.Hit, second.CacheStatus);
            Assert.Equal(ContentBuildMeasurements.Empty, second.Measurements);
            Assert.DoesNotContain(InstallationStartupStage.FreshBuild, stages);
            Assert.DoesNotContain(InstallationStartupStage.CacheWrite, stages);
            Assert.Contains(InstallationStartupStage.CacheRead, stages);
            Assert.Contains(InstallationStartupStage.ResourceRestoration, stages);
            Assert.Contains(InstallationStartupStage.RuntimeRuleLinking, stages);
            Assert.Contains(InstallationStartupStage.RuntimePublication, stages);
        }
        else
        {
            Assert.Equal([InstallationStartupStage.DiscoveryAndPlanning, InstallationStartupStage.FreshBuild], stages);
        }
        foreach (var result in new[] { first, second })
        {
            var measured = result.StartupMeasurements;
            Assert.All(measured.Stages, stage =>
            {
                Assert.True(double.IsFinite(stage.Measurement.ElapsedMilliseconds));
                Assert.True(stage.Measurement.ElapsedMilliseconds >= 0);
                Assert.True(stage.Measurement.AllocatedBytes >= 0);
            });
            Assert.True(measured.Total.ElapsedMilliseconds >= measured.Stages.Sum(stage => stage.Measurement.ElapsedMilliseconds));
            Assert.True(measured.Total.AllocatedBytes >= measured.Stages.Sum(stage => stage.Measurement.AllocatedBytes));
        }
    }

    [Fact]
    public void AssetOnlySharedCountChangeRejectsCachedContent()
    {
        using var installation = new TemporaryInstallation();
        var path = Path.Combine(installation.Root, "standard", "runtime-master", "GEOGRAPH", "BASEBITS.TAB");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, []);
        var request = installation.Request(addOnId: "runtime-addon");
        var first = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(first.IsSuccess, first.DescribeFailure());
        Assert.Equal(1000, Assert.Single(first.Content!.Resources.Indexes).RuntimeIndex);

        File.WriteAllBytes(path, new byte[4]);
        var changed = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(changed.IsSuccess, changed.DescribeFailure());
        Assert.Equal(CompiledContentCacheStatus.Rejected, changed.CacheStatus);
        Assert.Equal(0, Assert.Single(changed.Content!.Resources.Indexes).RuntimeIndex);
        Assert.Equal(CompiledContentCacheStatus.Hit, InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken).CacheStatus);
    }

    [Fact]
    public void ValidationModeControlsMalformedCatTablesAndCacheIdentity()
    {
        using var installation = new TemporaryInstallation();
        var path = Path.Combine(installation.Root, "standard", "runtime-master", "SOUND", "SAMPLE.CAT");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Two entries; the second points past the end of the 17-byte file.
        File.WriteAllBytes(path, Convert.FromHexString("1000000000000000FF00000000000000AA"));
        var token = TestContext.Current.CancellationToken;

        var strict = InstallationContentLoader.Load(installation.Request(addOnId: "runtime-addon"), cancellationToken: token);
        var compatibilityRequest = InstallationLoadRequest.ForMasterAndAddOn(installation.Root, "runtime-master",
            "runtime-addon", EngineIdentity(), InputValidationMode.Compatibility);
        var compatibility = InstallationContentLoader.Load(compatibilityRequest, cancellationToken: token);
        var cached = InstallationContentLoader.Load(compatibilityRequest, cancellationToken: token);

        Assert.False(strict.IsSuccess);
        Assert.True(compatibility.IsSuccess, compatibility.DescribeFailure());
        Assert.Equal(InputValidationMode.Compatibility, compatibility.VirtualFiles!.ValidationMode);
        Assert.NotEqual(CompiledContentCacheStatus.Hit, compatibility.CacheStatus);
        Assert.Equal(CompiledContentCacheStatus.Hit, cached.CacheStatus);

        File.Delete(path);
        var strictAfterRepair = InstallationContentLoader.Load(installation.Request(addOnId: "runtime-addon"), cancellationToken: token);
        Assert.True(strictAfterRepair.IsSuccess, strictAfterRepair.DescribeFailure());
        Assert.NotEqual(CompiledContentCacheStatus.Hit, strictAfterRepair.CacheStatus);
        Assert.Equal(InputValidationMode.Strict, strictAfterRepair.VirtualFiles!.ValidationMode);
    }

    [Fact]
    public void LegacyEncodedRulesetWarningSurvivesCompiledCache()
    {
        using var installation = new TemporaryInstallation();
        File.AppendAllBytes(installation.FirstRuleset, [.. "\n# caf"u8, 0xE9, .. "\n"u8]);
        var modId = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(installation.FirstRuleset)));
        var request = installation.Request(addOnId: "runtime-addon");

        var fresh = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);
        var cached = InstallationContentLoader.Load(request, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(fresh.IsSuccess, fresh.DescribeFailure());
        Assert.Equal(CompiledContentCacheStatus.Hit, cached.CacheStatus);
        foreach (var result in new[] { fresh, cached })
        {
            var warning = Assert.Single(result.Diagnostics,
                diagnostic => diagnostic.Code == Oxce.Formats.Yaml.YamlCompatibilityReader.LegacyEncodingCode);
            Assert.Equal(modId, warning.Context.ModId);
        }
    }

    [Fact]
    public void RuntimeLoadPublishesContentAndStableProgressStages()
    {
        using var installation = new TemporaryInstallation();
        var progress = new ProgressCollector();

        var result = InstallationContentLoader.Load(
            installation.Request(addOnId: "runtime-addon"),
            progress: progress,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.DescribeFailure());
        Assert.NotNull(result.Measurements);
        Assert.True(result.Content!.Capabilities.Has(ContentLoadStage.RuntimeLinked));
        Assert.Equal(
            [
                InstallationLoadStage.Discovery,
                InstallationLoadStage.Planning,
                InstallationLoadStage.CacheLookup,
                InstallationLoadStage.Parsing,
                InstallationLoadStage.Composition,
                InstallationLoadStage.TypeAndLink,
                InstallationLoadStage.ResourceResolution,
                InstallationLoadStage.ScriptCompilation,
                InstallationLoadStage.RuntimeRuleLinking,
                InstallationLoadStage.Completed,
            ],
            progress.Stages);
        Assert.Equal(CompiledContentCacheStatus.Miss, result.CacheStatus);
        Assert.Null(result.CompatibilityData);
    }

    [Fact]
    public void WarmLoadRestoresPersistentContentWithFreshGeneration()
    {
        using var installation = new TemporaryInstallation();
        var request = installation.Request(addOnId: "runtime-addon");

        var first = InstallationContentLoader.Load(
            request,
            cancellationToken: TestContext.Current.CancellationToken);
        var second = InstallationContentLoader.Load(
            request,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(first.IsSuccess, first.DescribeFailure());
        Assert.True(second.IsSuccess, second.DescribeFailure());
        Assert.Equal(CompiledContentCacheStatus.Miss, first.CacheStatus);
        Assert.True(second.CacheStatus == CompiledContentCacheStatus.Hit, second.CacheRejectionReason);
        Assert.Null(first.CompatibilityData);
        Assert.Null(second.CompatibilityData);
        Assert.NotEqual(first.Content!.Resources.Generation, second.Content!.Resources.Generation);
        Assert.Equal(first.Content.ParsedFileCount, second.Content.ParsedFileCount);
        Assert.Equal(first.Content.Scripts.Count, second.Content.Scripts.Count);
        Assert.Equal(first.Content.Resources.Descriptors.Count, second.Content.Resources.Descriptors.Count);
        Assert.Equal(first.Content.RuntimeRules.Items.Count, second.Content.RuntimeRules.Items.Count);
        Assert.Equal(
            first.Diagnostics.Select(static item => (item.Code, item.Severity, item.Message)),
            second.Diagnostics.Select(static item => (item.Code, item.Severity, item.Message)));
        Assert.Empty(Directory.EnumerateFiles(installation.CacheDirectory, "*.tmp"));
        // Fresh and restored loads both publish the files their resources resolve against.
        foreach (var descriptor in second.Content.Resources.Descriptors)
        {
            Assert.True(first.VirtualFiles!.TryGet(descriptor.CanonicalPath, out _), descriptor.CanonicalPath);
            Assert.True(second.VirtualFiles!.TryGet(descriptor.CanonicalPath, out _), descriptor.CanonicalPath);
        }
    }

    [Fact]
    public void DisabledCacheDoesNotCreateCacheStorage()
    {
        using var installation = new TemporaryInstallation();

        var result = InstallationContentLoader.Load(
            installation.Request(addOnId: "runtime-addon"),
            new InstallationContentLoadOptions
            {
                Cache = new CompiledContentCacheOptions { Enabled = false },
            },
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.DescribeFailure());
        Assert.Equal(CompiledContentCacheStatus.Disabled, result.CacheStatus);
        Assert.False(Directory.Exists(installation.CacheDirectory));
    }

    [Fact]
    public void ChangedInputAndCorruptPayloadFallBackToFreshBuild()
    {
        using var installation = new TemporaryInstallation();
        var request = installation.Request(addOnId: "runtime-addon");
        var first = InstallationContentLoader.Load(
            request,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(first.IsSuccess, first.DescribeFailure());

        File.AppendAllText(installation.FirstRuleset, Environment.NewLine);
        var changed = InstallationContentLoader.Load(
            request,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(changed.IsSuccess, changed.DescribeFailure());
        Assert.Equal(CompiledContentCacheStatus.Rejected, changed.CacheStatus);

        File.WriteAllText(installation.CacheFile, "not a compiled content cache");
        var corrupt = InstallationContentLoader.Load(
            request,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(corrupt.IsSuccess, corrupt.DescribeFailure());
        Assert.Equal(CompiledContentCacheStatus.Rejected, corrupt.CacheStatus);
        Assert.Contains(corrupt.StartupMeasurements.Stages, stage => stage.Stage == InstallationStartupStage.CacheRead);
        Assert.Contains(corrupt.StartupMeasurements.Stages, stage => stage.Stage == InstallationStartupStage.FreshBuild);
        Assert.DoesNotContain(corrupt.StartupMeasurements.Stages, stage => stage.Stage == InstallationStartupStage.ResourceRestoration);
    }

    [Fact]
    public void StructurallyIncompleteCompressedPayloadFallsBackToFreshBuild()
    {
        using var installation = new TemporaryInstallation();
        var request = installation.Request(addOnId: "runtime-addon");
        var first = InstallationContentLoader.Load(
            request,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(first.IsSuccess, first.DescribeFailure());

        var header = new byte[73];
        using (var input = File.OpenRead(installation.CacheFile))
        {
            input.ReadExactly(header);
        }
        using (var output = File.Create(installation.CacheFile))
        {
            output.Write(header);
            using var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true);
            using var writer = new StreamWriter(gzip);
            writer.Write("{\"formatVersion\":1}");
        }
        var recovered = InstallationContentLoader.Load(
            request,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(recovered.IsSuccess, recovered.DescribeFailure());
        Assert.Equal(CompiledContentCacheStatus.Rejected, recovered.CacheStatus);
    }

    [Fact]
    public void CachedContentPreservesScriptScopesAndDeferredCompatibilityNodes()
    {
        using var installation = new TemporaryInstallation("content-ownership");
        var request = installation.Request("ownership-master", "ownership-addon");
        var options = new InstallationContentLoadOptions { RetainCompatibilityData = true };
        var first = InstallationContentLoader.Load(
            request,
            options,
            cancellationToken: TestContext.Current.CancellationToken);
        var cached = InstallationContentLoader.Load(
            request,
            options,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(first.IsSuccess, first.DescribeFailure());
        Assert.True(cached.IsSuccess, cached.DescribeFailure());
        Assert.True(cached.CacheStatus == CompiledContentCacheStatus.Hit, cached.CacheRejectionReason);
        Assert.Equal(0, ExecuteSpriteScript(cached.Content!, "MASTER_ONLY"));
        // RuleList.current is the add-on's offset, which starts after the thousand that the master reserves.
        Assert.Equal(1000, ExecuteSpriteScript(cached.Content!, "ADDON_ONLY"));
        Assert.NotNull(first.CompatibilityData);
        Assert.NotNull(cached.CompatibilityData);
        Assert.True(cached.CompatibilityData!.Catalog.Items.Items.TryGet("SHARED_ITEM", out var shared));
        var deferred = Assert.Single(shared!.DeferredProperties,
            static property => property.Key == "customCompatibilityPayload" &&
                               property.Source.ModId == "ownership-addon");
        var mapping = Assert.IsType<YamlMappingNode>(deferred.Node);
        Assert.True(mapping.TryGet("nested", out var nested));
        Assert.Equal("addon", YamlValueReader.ReadString(nested!));
    }

    [Fact]
    public void DeferredNodesOfEveryKindSurviveCompiledCache()
    {
        using var installation = new TemporaryInstallation("strategic-logistics");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(installation.FirstRuleset)!, "deferred.rul"), """
            items:
              - type: DEFERRED
                customPayload: &anchored
                  empty: ~
                  tagged: !custom "5"
                  items: [1, 'two', [3, {four: 4}], {}]
                  text: |
                    lines
                      kept
            """);
        var options = new InstallationContentLoadOptions { RetainCompatibilityData = true };
        var loads = new[] { CompiledContentCacheStatus.Miss, CompiledContentCacheStatus.Hit }.Select(status =>
        {
            var loaded = InstallationContentLoader.Load(installation.Request("logistics", "-"), options, cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
            Assert.Equal(status, loaded.CacheStatus);
            Assert.True(loaded.CompatibilityData!.Catalog.Items.Items.TryGet("DEFERRED", out var rule));
            return Describe(Assert.Single(rule!.DeferredProperties).Node).ToArray();
        }).ToArray();
        Assert.Equal(17, loads[0].Length);
        Assert.Contains(loads[0], static line => line.Contains("!custom", StringComparison.Ordinal));
        Assert.Contains(loads[0], static line => line.Contains("anchored", StringComparison.Ordinal));
        Assert.Equal(loads[0], loads[1]);

        static IEnumerable<string> Describe(YamlNode node)
        {
            var own = $"{node.Kind} {node.Span.SourceName} {node.Span.Start} {node.Span.End} {node.Tag ?? "-"} {node.Anchor ?? "-"} ";
            return node switch
            {
                YamlNullNode empty => [own + empty.Spelling],
                YamlScalarNode scalar => [own + scalar.Style + scalar.Value],
                YamlSequenceNode sequence => sequence.Items.SelectMany(Describe).Prepend(own),
                YamlMappingNode mapping => mapping.Entries.SelectMany(static entry => Describe(entry.Key).Concat(Describe(entry.Value))).Prepend(own),
                _ => throw new InvalidOperationException(),
            };
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACacheThatDoesNotFitItsLimitIsReportedAndTheContentUsed(bool compressed)
    {
        using var installation = new TemporaryInstallation();
        var options = new InstallationContentLoadOptions
        {
            Cache = compressed ? new CompiledContentCacheOptions { MaximumCompressedBytes = 1000 } : new CompiledContentCacheOptions { MaximumExpandedBytes = 1000 },
        };
        var loaded = InstallationContentLoader.Load(installation.Request(), options, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
        var warning = Assert.Single(loaded.Diagnostics, static diagnostic => diagnostic.Code == ModDiagnosticCodes.CompiledCacheNotWritten);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Contains("1000-byte limit", warning.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFiles(installation.CacheDirectory));
    }

    [Fact]
    public void ACacheCutShortOrDamagedAnywhereIsRejectedAndBuiltAgain()
    {
        using var installation = new TemporaryInstallation();
        CompiledContentCacheStatus Load()
        {
            var loaded = InstallationContentLoader.Load(installation.Request(), cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
            return loaded.CacheStatus;
        }

        Assert.Equal(CompiledContentCacheStatus.Miss, Load());
        var whole = File.ReadAllBytes(installation.CacheFile);
        foreach (var part in new[] { 0.1, 0.5, 0.9 })
        {
            var at = (int)(whole.Length * part);
            File.WriteAllBytes(installation.CacheFile, whole[..at]);
            Assert.Equal(CompiledContentCacheStatus.Rejected, Load());
            var damaged = (byte[])whole.Clone();
            damaged.AsSpan(at, 8).Fill(0xFF);
            File.WriteAllBytes(installation.CacheFile, damaged);
            Assert.Equal(CompiledContentCacheStatus.Rejected, Load());
        }
        Assert.Equal(CompiledContentCacheStatus.Hit, Load());
    }

    [Fact]
    public void CancellationDuringContentBuildReturnsStructuredFailureBeforePublication()
    {
        using var installation = new TemporaryInstallation();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken);
        var progress = new CancellingProgress(InstallationLoadStage.Composition, cancellation);

        var result = InstallationContentLoader.Load(
            installation.Request(),
            progress: progress,
            cancellationToken: cancellation.Token);

        Assert.False(result.IsSuccess);
        Assert.Null(result.Content);
        Assert.Equal(InstallationLoadFailureKind.Cancelled, result.Failure!.Kind);
        Assert.Equal(InstallationLoadStage.Composition, result.Failure.Stage);
    }

    [Fact]
    public void MissingInstallationReturnsStructuredDiscoveryFailure()
    {
        var root = Path.Combine(Path.GetTempPath(), $"oxce-missing-install-{Guid.NewGuid():N}");
        var request = InstallationLoadRequest.ForMasterAndAddOn(
            root, "runtime-master", "-", EngineIdentity());

        var result = InstallationContentLoader.Load(
            request,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.Equal(InstallationLoadFailureKind.Discovery, result.Failure!.Kind);
        Assert.Contains("standard", result.DescribeFailure(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NoAddOnMarkerDoesNotBecomeAnActivation()
    {
        using var installation = new TemporaryInstallation();
        var request = installation.Request();

        var result = InstallationPlanBuilder.Create(
            request,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.DescribeFailure());
        Assert.Equal(["runtime-master"], request.ActiveMods);
        Assert.Equal(["runtime-master"], result.Plan!.Groups.Select(static group => group.Mod.Metadata.Id));
    }

    private static ModEngineIdentity EngineIdentity() => TestFixtures.Engine;

    private static int ExecuteSpriteScript(RuntimeContent content, string ownerId)
    {
        var artifact = Assert.Single(content.Scripts,
            script => script.OwnerId == ownerId && script.ParserName == "selectItemSprite");
        var result = ScriptVm.Execute(
            artifact.Program,
            new Dictionary<string, int> { ["sprite_index"] = 0 });
        Assert.True(result.Succeeded);
        return result.Outputs["sprite_index"];
    }

    private sealed class ProgressCollector : IProgress<InstallationLoadProgress>
    {
        private readonly List<InstallationLoadStage> _stages = [];

        public IReadOnlyList<InstallationLoadStage> Stages => _stages;

        public void Report(InstallationLoadProgress value) => _stages.Add(value.Stage);
    }

    private sealed class CancellingProgress(
        InstallationLoadStage cancellationStage,
        CancellationTokenSource cancellation) : IProgress<InstallationLoadProgress>
    {
        public void Report(InstallationLoadProgress value)
        {
            if (value.Stage == cancellationStage) cancellation.Cancel();
        }
    }

    private sealed class TemporaryInstallation : IDisposable
    {
        public TemporaryInstallation(string fixtureName = "runtime-rule-linking")
        {
            Root = Path.Combine(Path.GetTempPath(), $"oxce-install-loader-{Guid.NewGuid():N}");
            var standard = Path.Combine(Root, "standard");
            Directory.CreateDirectory(standard);
            Directory.CreateDirectory(Path.Combine(Root, "user", "mods"));
            TestFixtures.CopyDirectory(TestFixtures.PublicModsPath(fixtureName), standard);
        }

        public string Root { get; }

        public InstallationLoadRequest Request(string addOnId = "-") =>
            Request("runtime-master", addOnId);

        public InstallationLoadRequest Request(string masterId, string addOnId) =>
            InstallationLoadRequest.ForMasterAndAddOn(
                Root, masterId, addOnId, EngineIdentity());

        public string CacheDirectory => Path.Combine(Root, "user", "cache", "compiled-content");

        public string CacheFile => Path.Combine(CacheDirectory, "content-v1.json.gz");

        // Ordered so the chosen file does not depend on file-system enumeration order.
        public string FirstRuleset => Directory.EnumerateFiles(
            Path.Combine(Root, "standard"), "*.rul", SearchOption.AllDirectories).Order(StringComparer.Ordinal).First();

        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}
