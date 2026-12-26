using System.Diagnostics;
using Oxce.Core.Compatibility;
using Oxce.Mods.Bootstrap;
using Oxce.Mods.Files;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>The battlescape's surface sets, panels, terrains and vapour tables of the owned games and the large mods (Phase 8 branch 3 S7).</summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleResourcesTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("xcom1", "-", 0)]
    [InlineData("xcom2", "-", 4)]
    [InlineData("40k", "40k_ROSIGMA_edits", 1)]
    public void EverySpriteOfAnInstallationIsRead(string master, string addon, int depths)
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        var request = InstallationLoadRequest.ForMasterAndAddOn(installation, master, addon, new("Extended", "8.6.1.0"), InputValidationMode.Compatibility);
        var loaded = InstallationContentLoader.Load(request, new InstallationContentLoadOptions { RetainCompatibilityData = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
        var (content, files) = (loaded.Content!, loaded.VirtualFiles!);
        // What the application's start asks for, first, as nothing is read or compiled yet there.
        content.Presentation.ImageWarning = output.WriteLine;
        var memory = GC.GetTotalMemory(forceFullCollection: true);
        var startUp = Stopwatch.StartNew();
        content.Presentation.RequireGameResources();
        output.WriteLine($"the start's images in {startUp.Elapsed.TotalMilliseconds:F0} ms, {(GC.GetTotalMemory(forceFullCollection: true) - memory) / 1048576.0:F1} MiB kept");
        var packs = loaded.CompatibilityData!.Catalog.Presentation.Special.Sprites;
        // A loader of its own, so that no set stays in memory after its turn.
        var loader = new RuntimeSurfaceSetLoader(path => Read(files, path), files.List, packs, content.Resources, InputValidationMode.Compatibility);

        var names = files.List("UNITS").Where(static name => name.EndsWith(".pck", StringComparison.OrdinalIgnoreCase)).Select(static name => name.ToUpperInvariant())
            .Concat(packs.Where(static type => type.Value.Any(static pack => !pack.SingleImage)).Select(static type => type.Key))
            .Concat(["SPICONS.DAT", "CURSOR.PCK", "SMOKE.PCK", "HIT.PCK", "X1.PCK", "MEDIBITS.DAT", "DETBLOB.DAT", "BLANKS.PCK", "SCANG.DAT", "TEXTURE.DAT", "BASEBITS.PCK", "INTICON.PCK"])
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var faults = new List<string>();
        var total = 0L;
        foreach (var name in names)
        {
            var clock = Stopwatch.StartNew();
            try
            {
                var set = loader.Load(name, hairBleach: true)!;
                var opened = clock.Elapsed.TotalMilliseconds;
                long bytes = 0;
                foreach (var index in set.Indexes) bytes += set.Find(index)!.Pixels.Length;
                total += bytes;
                if (clock.ElapsedMilliseconds > 100) output.WriteLine($"{name}: {set.Indexes.Count} frames, {bytes / 1048576.0:F1} MiB, opened in {opened:F1} ms, all read in {clock.ElapsedMilliseconds} ms");
            }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException or NotSupportedException)
            {
                faults.Add($"{name}: {error.Message}");
            }
        }
        output.WriteLine($"{names.Length} sets, {total / 1048576.0:F1} MiB");

        foreach (var armor in loaded.CompatibilityData.Catalog.PersonnelTactical.Armors.Rules)
        {
            var sheet = content.RuntimeRules.BattleArmor(armor.Id).Presentation.SpriteSheet;
            // Three armors of the 40k add-on name no sheet.
            if (sheet.Length != 0 && !names.Contains(sheet)) faults.Add($"armor {armor.Id}: no sheet {sheet}");
        }
        foreach (var file in files.List("UFOGRAPH").Where(static name => Path.GetExtension(name).ToUpperInvariant() is ".SPK" or ".BDY"))
        {
            var stem = Path.GetFileNameWithoutExtension(file).ToUpperInvariant();
            var name = file.EndsWith(".spk", StringComparison.OrdinalIgnoreCase) || stem.StartsWith("MAN", StringComparison.Ordinal) ? stem + ".SPK" : stem == "TAC01" ? "TAC01.SCR" : stem + ".PCK";
            if (content.Presentation.GetSurface(name).Pixels.IndexOfAnyExcept((byte)0) < 0) faults.Add($"{name} is empty");
        }
        foreach (var name in new[] { "TAC00.SCR", "TAC01.SCR", "ICONS.PCK", "UNIBORD.PCK", "MEDIBORD.PCK", "SCANBORD.PCK", "DETBORD.PCK", "DETBORD2.PCK" })
            if (content.Presentation.GetSurface(name).Pixels.IndexOfAnyExcept((byte)0) < 0) faults.Add($"{name} is empty");
        var start = Stopwatch.StartNew();
        Read(files, "UNITS/CHRYS.TAB");
        output.WriteLine($"CHRYS.TAB read in {start.Elapsed.TotalMilliseconds:F2} ms");
        start.Restart();
        foreach (var name in new[] { "BLANKS.PCK", "CURSOR.PCK", "SMOKE.PCK", "HIT.PCK", "X1.PCK", "SPICONS.DAT", "MEDIBITS.DAT", "DETBLOB.DAT", "Projectiles" })
            content.Presentation.GetSurfaceSet(name);
        output.WriteLine($"the battle's other common sets opened in {start.Elapsed.TotalMilliseconds:F1} ms");

        var terrains = Stopwatch.StartNew();
        var dataSets = loaded.CompatibilityData.Catalog.TerrainDeployment.Terrains.Rules.SelectMany(static rule => rule.Value.MapDataSets).Distinct(StringComparer.Ordinal).ToArray();
        foreach (var dataSet in dataSets)
        {
            try
            {
                loader.LoadTerrain(dataSet);
            }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException)
            {
                faults.Add($"terrain {dataSet}: {error.Message}");
            }
        }
        output.WriteLine($"{dataSets.Length} data sets in {terrains.ElapsedMilliseconds} ms");
        var clock2 = Stopwatch.StartNew();
        for (var depth = 0; depth < 4; depth++)
        {
            clock2.Restart();
            var table = content.Presentation.FindTransparencies(depth);
            Assert.Equal(depth < depths, table is { Tints: > 0 });
            output.WriteLine($"depth {depth}: {table?.Tints} tints in {clock2.Elapsed.TotalMilliseconds:F1} ms");
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    private static byte[]? Read(VirtualFileCatalog files, string path)
    {
        if (!files.TryGet(path, out var entry)) return null;
        using var input = entry!.OpenRead();
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        return buffer.ToArray();
    }
}
