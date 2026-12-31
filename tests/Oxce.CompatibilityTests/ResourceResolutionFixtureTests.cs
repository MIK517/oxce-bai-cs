using System.Text.Json;
using Oxce.Core.Options;
using Oxce.FixtureSupport;
using Oxce.Mods.Discovery;
using Oxce.Mods.Loading;
using Oxce.Mods.Resources;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

public sealed class ResourceResolutionFixtureTests
{
    [Fact]
    public void MultiModResourcesResolveToPinnedDescriptorsAndOffsets()
    {
        var (root, manifest) = TestFixtures.LoadVerifiedManifest("resource-resolution");
        var fixture = Path.Combine(root, "fixtures", "public", "mods", "resource-resolution");
        var discovery = ModDiscovery.ScanDirectory(fixture);
        var plan = ModLoadPlanner.Create(
            ModCatalog.Create(discovery),
            [new ModActivation("resource-master", true), new ModActivation("resource-addon", true)],
            "resource-master",
            new ModEngineIdentity("Extended", "8.6.1.0"));

        var snapshot = ContentSnapshotBuilder.Build(plan, options: new ContentSnapshotOptions
        {
            ResourceResolution = new ResourceResolutionOptions
            {
                SharedSpriteCounts = new Dictionary<string, int> { ["SET.PCK"] = 2 },
                SharedSoundCounts = new Dictionary<string, int> { ["SET.CAT"] = 1 },
            },
        });
        // Mod::loadMusic's lookup is on its own, by the options (ADR 0057): the file that it tries. This one is no music, so that Mod::_musics would stay without the track.
        var tracks = snapshot.Content.Presentation.LoadMusicTracks(UserOptions.Defaults);
        var actual = JsonSerializer.SerializeToUtf8Bytes(new
        {
            stage = snapshot.Capabilities.Has(ContentLoadStage.ResourcesResolved) ? "resources-resolved" : "failed",
            descriptors = snapshot.Content.Resources.Descriptors.Select(descriptor => new
            {
                descriptor.Id,
                kind = descriptor.Kind.ToString(),
                descriptor.CanonicalPath,
                descriptor.Provenance.ModId,
                policy = descriptor.LoadPolicy.ToString(),
                descriptor.RuntimeIndex,
                descriptor.Width,
                descriptor.Height,
                descriptor.OwnerSection,
                descriptor.OwnerId,
            }),
            music = tracks.Names.SelectMany(track => tracks.SourcesOf(track).Select(source => new
            {
                track,
                format = source.Format.ToString(),
                source.File.CanonicalPath,
                source.File.Provenance.ModId,
            })),
        });
        var expected = File.ReadAllBytes(Path.GetFullPath(manifest.Expected, root));

        Assert.DoesNotContain(snapshot.Diagnostics,
            item => item.Severity >= Oxce.Core.Diagnostics.DiagnosticSeverity.Error);
        Assert.Equal(CanonicalJson.Normalize(expected), CanonicalJson.Normalize(actual));
    }
}
