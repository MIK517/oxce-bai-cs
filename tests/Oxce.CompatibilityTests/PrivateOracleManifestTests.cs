using System.Text.Json;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S19a: the private manifest root of the oracle helpers (<see cref="TestFixtures.LoadVerifiedManifest(string, bool)"/>): an oracle under <c>fixtures/private/manifests/</c> is read
/// the way a public one is, its pinned inputs checked, and its absence skips the test, while a public manifest that is missing stays a failure. The checks run in a scratch repository root.
/// </summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateOracleManifestTests : IDisposable
{
    private static readonly string[] Normalization = ["canonical-json-v1"];

    private readonly string _root = Directory.CreateTempSubdirectory("oxce-private-oracle-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void Write(string relative, string text)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private void WriteManifest(string folder, string input)
    {
        var digest = Oxce.FixtureSupport.FileDigest.Calculate(Path.Combine(_root, input));
        Write(Path.Combine(folder, "oracle.json"), JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            id = "oracle",
            description = "a scratch oracle",
            reference = new { kind = "cpp-reference", repository = "oxce-bai", commit = new string('a', 40), buildOptions = new Dictionary<string, string> { ["capture"] = "none: a scratch oracle" } },
            inputs = new[] { new { path = input, size = digest.Size, sha256 = digest.Sha256 } },
            normalization = Normalization,
            expected = "fixtures/private/expected/oracle.json",
        }));
    }

    [Fact]
    public void APrivateOracleIsReadFromThePrivateRootWithItsInputsChecked()
    {
        Write("fixtures/private/saves/a.sav", "save");
        Write("fixtures/private/expected/oracle.json", "{}");
        WriteManifest("fixtures/private/manifests", "fixtures/private/saves/a.sav");
        var (root, manifest) = TestFixtures.LoadVerifiedManifest(_root, "oracle", privateOracle: true);
        Assert.Equal((_root, "oracle"), (root, manifest.Id));
        // The pinned input changed: the oracle is refused.
        Write("fixtures/private/saves/a.sav", "another save");
        Assert.Throws<InvalidDataException>(() => TestFixtures.LoadVerifiedManifest(_root, "oracle", privateOracle: true));
    }

    private static void AssertSkips(Action action)
    {
        try { action(); }
        catch (Exception error) when (error.GetType().Name.Contains("Skip", StringComparison.Ordinal)) { return; }
        Assert.Fail("The helper did not skip.");
    }

    [Fact]
    public void APrivateOracleThatPinsAnUnstagedArtifactSkipsInsteadOfFailingOnTheMissingFile()
    {
        Write("fixtures/private/expected/oracle.json", "{}");
        Write("artifacts/private-install/.oxce-private-install-manifest.json", "{}");
        WriteManifest("fixtures/private/manifests", "artifacts/private-install/.oxce-private-install-manifest.json");
        Assert.Equal("oracle", TestFixtures.LoadVerifiedManifest(_root, "oracle", privateOracle: true).Manifest.Id);
        File.Delete(Path.Combine(_root, "artifacts", "private-install", ".oxce-private-install-manifest.json"));
        AssertSkips(() => TestFixtures.LoadVerifiedManifest(_root, "oracle", privateOracle: true));
    }

    [Fact]
    public void AnAbsentPrivateOracleSkipsTheTestAndAnAbsentPublicOneFails()
    {
        // The private root holds no manifest: the helper's skip condition (the manifest file) is false, so the test is skipped, not failed by a missing file.
        Assert.False(File.Exists(TestFixtures.ManifestPath(_root, "oracle", privateOracle: true)));
        AssertSkips(() => TestFixtures.LoadVerifiedManifest(_root, "oracle", privateOracle: true));
        // A public manifest is never skipped: a missing one is a failure, and a private manifest is not looked up for it.
        Write("fixtures/private/saves/a.sav", "save");
        Write("fixtures/private/expected/oracle.json", "{}");
        WriteManifest("fixtures/private/manifests", "fixtures/private/saves/a.sav");
        Assert.True(File.Exists(TestFixtures.ManifestPath(_root, "oracle", privateOracle: true)));
        Assert.ThrowsAny<IOException>(() => TestFixtures.LoadVerifiedManifest(_root, "oracle", privateOracle: false));
    }
}
