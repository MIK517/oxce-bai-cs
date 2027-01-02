using Oxce.Mods.Bootstrap;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

internal static class StrategicReadinessTestContent
{
    /// <summary>The vehicles of strategic-bases.rul, which have no battleType, on the craft's equipment screen.</summary>
    public const string EquippableVehicles = "items:\n  - {type: VEHICLE, ignoreInCraftEquip: false}\n  - {type: VEHICLE_B, ignoreInCraftEquip: false}\n";

    public static RuntimeContent Load(string overlay = "strategic-bases.rul")
        => Load([overlay]);

    public static RuntimeContent Load(IReadOnlyList<string> overlays, string? extraRules = null,
        bool extraRulesAfterOverlays = false, string? finalRules = null, IReadOnlyDictionary<string, byte[]>? files = null)
    {
        var key = KeyOf(overlays, extraRules, extraRulesAfterOverlays, finalRules, files);
        Lazy<Entry> entry;
        var built = false;
        lock (Recent)
        {
            if (Recent.TryGetValue(key, out var node)) Order.Remove(node);
            else
            {
                node = new((key, new Lazy<Entry>(() =>
                {
                    built = true;
                    return Build(overlays, extraRules, extraRulesAfterOverlays, finalRules, files);
                })));
                Recent.Add(key, node);
                if (Order.Count >= MaximumRecent)
                {
                    Recent.Remove(Order.Last!.Value.Key);
                    Order.RemoveLast();
                }
            }
            Order.AddFirst(node);
            entry = node.Value.Entry;
        }
        Entry loaded;
        try { loaded = entry.Value; }
        catch
        {
            // A failed load is not kept.
            lock (Recent)
                if (Recent.TryGetValue(key, out var node) && ReferenceEquals(node.Value.Entry, entry))
                {
                    Recent.Remove(key);
                    Order.Remove(node);
                }
            throw;
        }
        if (VerifyShared && !built) Assert.Equal(loaded.Dump, ContentStateDump.Of(loaded.Content));
        // The one thing of the content that can be set. It would be told of the images of every test that shares the content.
        Assert.Null(loaded.Content.Presentation.ImageWarning);
        // A content of its own over the same immutable rules. What scripts write to tags is not in it: each campaign keeps its own (CampaignState.ScriptTags).
        return (RuntimeContent)Shell.Invoke(loaded.Content, null)!;
    }

    private sealed record Entry(RuntimeContent Content, string? Dump);

    private const int MaximumRecent = 128;

    /// <summary><c>OXCE_VERIFY_SHARED_CONTENT=1</c>: every reuse checks that no earlier test changed the shared content.</summary>
    private static readonly bool VerifyShared = Environment.GetEnvironmentVariable("OXCE_VERIFY_SHARED_CONTENT") == "1";

    private static readonly System.Reflection.MethodInfo Shell =
        typeof(object).GetMethod(nameof(MemberwiseClone), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

    /// <summary>The contents loaded last by their inputs, the most recent first: tests of a class ask for the same rules again and again.</summary>
    private static readonly Dictionary<string, LinkedListNode<(string Key, Lazy<Entry> Entry)>> Recent = new(StringComparer.Ordinal);

    private static readonly LinkedList<(string Key, Lazy<Entry> Entry)> Order = [];

    private static string KeyOf(IReadOnlyList<string> overlays, string? extraRules, bool extraRulesAfterOverlays, string? finalRules, IReadOnlyDictionary<string, byte[]>? files)
    {
        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        void Bytes(ReadOnlySpan<byte> data)
        {
            hash.AppendData(BitConverter.GetBytes(data.Length));
            hash.AppendData(data);
        }
        void Text(string? text)
        {
            hash.AppendData([text is null ? (byte)0 : (byte)1]);
            Bytes(System.Text.Encoding.UTF8.GetBytes(text ?? ""));
        }
        hash.AppendData(BitConverter.GetBytes(overlays.Count));
        foreach (var overlay in overlays) Text(overlay);
        Text(extraRules);
        hash.AppendData([extraRulesAfterOverlays ? (byte)1 : (byte)0]);
        Text(finalRules);
        foreach (var (path, data) in (files ?? new Dictionary<string, byte[]>()).OrderBy(static file => file.Key, StringComparer.Ordinal))
        {
            Text(path);
            Bytes(data);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static Entry Build(IReadOnlyList<string> overlays, string? extraRules, bool extraRulesAfterOverlays, string? finalRules, IReadOnlyDictionary<string, byte[]>? files)
    {
        var repository = Oxce.FixtureSupport.FixturePaths.FindRepositoryRoot();
        var root = Path.Combine(Path.GetTempPath(), $"oxce-readiness-content-{Guid.NewGuid():N}");
        try
        {
            TestFixtures.CopyDirectory(Path.Combine(repository, "fixtures/public/mods/strategic-logistics"), Path.Combine(root, "standard"));
            Directory.CreateDirectory(Path.Combine(root, "user/mods"));
            foreach (var overlay in overlays)
            {
                var targetName = $"aa-{Path.GetFileName(overlay).Replace("strategic-", "", StringComparison.Ordinal)}";
                File.Copy(Path.Combine(repository, "fixtures/public/savegames", overlay),
                    Path.Combine(root, "standard/logistics/Ruleset", targetName));
            }
            if (extraRules is not null)
                // The reference loads ruleset filenames in descending order.
                File.WriteAllText(Path.Combine(root, "standard/logistics/Ruleset",
                    extraRulesAfterOverlays ? "a0-generated-test.rul" : "zz-generated-test.rul"), extraRules);
            if (finalRules is not null)
                File.WriteAllText(Path.Combine(root, "standard/logistics/Ruleset", "a--final-test.rul"), finalRules);
            // Extra installation files (for example terrain data), by path below the master mod.
            foreach (var (path, data) in files ?? new Dictionary<string, byte[]>())
            {
                var target = Path.Combine(root, "standard/logistics", path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllBytes(target, data);
            }
            var request = InstallationLoadRequest.ForMasterAndAddOn(root, "logistics", "-", TestFixtures.Engine);
            // Every load is built fresh, then restored from the compiled cache it wrote. The restored content
            // must be indistinguishable from the fresh build; tests then run against the restored content.
            // No test's cancellation stops it: others may wait for the same content.
            var fresh = InstallationContentLoader.Load(request, cancellationToken: CancellationToken.None);
            Assert.True(fresh.IsSuccess, fresh.DescribeFailure());
            var loaded = InstallationContentLoader.Load(request, cancellationToken: CancellationToken.None);
            Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
            Assert.Equal(CompiledContentCacheStatus.Hit, loaded.CacheStatus);
            AssertSameContent(fresh.Content!, loaded.Content!);
            return new Entry(loaded.Content!, VerifyShared ? ContentStateDump.Of(loaded.Content!) : null);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    internal static void AssertSameContent(RuntimeContent fresh, RuntimeContent restored)
    {
        // The RuleList tag value type names the mods in load order; the dump does not cover the tag catalog.
        Assert.NotEmpty(fresh.Tags.RuleList);
        Assert.Equal(fresh.Tags.RuleList, restored.Tags.RuleList);
        // Scripts add these offsets to indices that the resources moved by theirs.
        Assert.All(fresh.Tags.RuleList, mod => Assert.Equal(mod.Offset, fresh.Resources.ModOffsets[mod.Name]));
        var expected = ContentStateDump.Of(fresh);
        var actual = ContentStateDump.Of(restored);
        if (expected == actual) return;
        var index = 0;
        while (index < Math.Min(expected.Length, actual.Length) && expected[index] == actual[index]) index++;
        var start = Math.Max(0, index - 300);
        Assert.Fail($"Cached content differs from the fresh build at {index}:\nfresh:  {expected[start..Math.Min(expected.Length, index + 200)]}\ncached: {actual[start..Math.Min(actual.Length, index + 200)]}");
    }
}
