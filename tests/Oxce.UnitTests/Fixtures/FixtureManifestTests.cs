using Oxce.FixtureSupport;
using Xunit;

namespace Oxce.UnitTests.Fixtures;

public sealed class FixtureManifestTests
{
    [Fact]
    public void RepositoryRootWalksUpFromAnExplicitStartDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), $"oxce-fixture-root-{Guid.NewGuid():N}");
        var nested = Path.Combine(root, "one", "two");
        Directory.CreateDirectory(nested);
        File.WriteAllText(Path.Combine(root, "Oxce.slnx"), "<Solution />");
        try
        {
            Assert.Equal(root, FixturePaths.FindRepositoryRoot(nested));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ValidateRejectsParentDirectoryTraversal()
    {
        var manifest = CreateManifest("../private/input.json");

        Assert.Throws<InvalidDataException>(() => FixtureManifestLoader.Validate(manifest));
    }

    [Fact]
    public void ValidateRequiresFullCommitForCppReference()
    {
        var manifest = CreateManifest("fixtures/public/input.json", "cpp-reference", "abc123");

        Assert.Throws<InvalidDataException>(() => FixtureManifestLoader.Validate(manifest));
    }

    [Fact]
    public void ValidateRequiresTheCaptureScriptForCppReference()
    {
        var manifest = CreateManifest("fixtures/public/input.json", "cpp-reference", new string('a', 40));

        var failure = Assert.Throws<InvalidDataException>(() => FixtureManifestLoader.Validate(manifest));
        Assert.Contains("buildOptions.capture", failure.Message, StringComparison.Ordinal);
        FixtureManifestLoader.Validate(CreateManifest("fixtures/public/input.json", "cpp-reference", new string('a', 40), "tools/capture.ps1"));
    }

    private static FixtureManifest CreateManifest(
        string inputPath,
        string referenceKind = "tool-self-test",
        string commit = "",
        string? capture = null) =>
        new()
        {
            SchemaVersion = 1,
            Id = "manifest-test",
            Description = "Synthetic manifest used by unit tests.",
            Reference = new ReferenceMetadata
            {
                Kind = referenceKind,
                Commit = commit,
                BuildOptions = capture is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["capture"] = capture },
            },
            Inputs =
            [
                new FixtureInput
                {
                    Path = inputPath,
                    Size = 0,
                    Sha256 = new string('0', 64),
                },
            ],
            Expected = "fixtures/expected/output.json",
        };
}
