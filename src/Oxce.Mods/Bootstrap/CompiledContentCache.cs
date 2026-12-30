using System.Buffers;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Oxce.Core.Diagnostics;
using Oxce.Formats.Yaml;
using Oxce.Mods.Files;
using Oxce.Mods.Loading;
using Oxce.Mods.Resources;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.CampaignStart;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.EquipmentProduction;
using Oxce.Mods.Rulesets.Items;
using Oxce.Mods.Rulesets.MissionEvents;
using Oxce.Mods.Rulesets.PersonnelTactical;
using Oxce.Mods.Rulesets.Phase3;
using Oxce.Mods.Rulesets.Presentation;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Mods.Rulesets.TerrainDeployment;
using Oxce.Scripting.Api;
using Oxce.Scripting.Events;
using Oxce.Scripting.Globals;

namespace Oxce.Mods.Bootstrap;

public enum CompiledContentCacheStatus
{
    Disabled,
    Miss,
    Hit,
    Rejected,
}

public sealed record CompiledContentCacheOptions
{
    public const long DefaultMaximumCompressedBytes = 512L * 1024 * 1024;
    public const long DefaultMaximumExpandedBytes = 512L * 1024 * 1024;

    public bool Enabled { get; init; } = true;
    public string? DirectoryPath { get; init; }
    public long MaximumCompressedBytes { get; init; } = DefaultMaximumCompressedBytes;
    public long MaximumExpandedBytes { get; init; } = DefaultMaximumExpandedBytes;

    internal void Validate()
    {
        if (DirectoryPath is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(DirectoryPath);
        }
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumCompressedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumExpandedBytes);
    }

    internal CompiledContentCacheOptions Resolve(string userFolder) => this with
    {
        DirectoryPath = Enabled
            ? Path.GetFullPath(DirectoryPath ??
                Path.Combine(userFolder, "cache", "compiled-content"))
            : null,
    };
}

internal sealed record CompiledContentCacheReadResult(
    RuntimeContent? Content,
    ContentCompatibilityData? CompatibilityData,
    IReadOnlyList<DiagnosticEvent> Diagnostics,
    int CompiledScriptCount,
    CompiledContentCacheStatus Status,
    string? RejectionReason = null)
{
    public static CompiledContentCacheReadResult Miss(CompiledContentCacheStatus status = CompiledContentCacheStatus.Miss) =>
        new(null, null, [], 0, status);

    public static CompiledContentCacheReadResult Rejected(string reason) =>
        new(null, null, [], 0, CompiledContentCacheStatus.Rejected, reason);
}

internal static class CompiledContentCache
{
    internal const int FormatVersion = 7;
    internal const int CompilerRevision = 93;
    private const string FileName = "content-v1.json.gz";
    private const int CacheKeyLength = 64;
    private static ReadOnlySpan<byte> HeaderMagic => "OXCECC1\n"u8;

    private static readonly JsonSerializerOptions SerializerOptions = CreateSerializerOptions();

    public static string? ComputeKey(
        InstallationLoadRequest request,
        ModLoadPlan plan,
        ContentSnapshotOptions contentOptions,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(contentOptions);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var writer = new HashWriter(hash);
        writer.String("OXCE compiled content cache");
        writer.Int32(FormatVersion);
        writer.Int32(CompilerRevision);
        writer.Int32(VirtualPath.CanonicalizationVersion);
        writer.Int32(RulesetCatalogNormalizer.SchemaVersion);
        writer.Int32(Phase3ContentManifestNormalizer.SchemaVersion);
        writer.Int32(ReferenceScriptApiCatalog.SchemaVersion);
        writer.String(typeof(ContentSnapshot).Assembly.ManifestModule.ModuleVersionId.ToString("N"));
        writer.String(typeof(Oxce.Scripting.Compilation.ScriptProgram).Assembly.ManifestModule.ModuleVersionId
            .ToString("N"));
        writer.String(typeof(YamlNode).Assembly.ManifestModule.ModuleVersionId.ToString("N"));
        writer.String(request.EngineIdentity.Name);
        writer.String(request.EngineIdentity.Version);
        writer.Int32(IntPtr.Size);
        writer.Int32(BitConverter.IsLittleEndian ? 1 : 0);
        writer.String(RuntimeInformation.ProcessArchitecture.ToString());
        writer.String(request.MasterId);
        writer.Int32((int)plan.ValidationMode);
        writer.Strings(request.ActiveMods);
        writer.Int32(contentOptions.MaximumScripts);
        writer.Int32(contentOptions.MaximumDiagnostics);
        writer.Int32(contentOptions.ResourceResolution.MaximumDescriptors);
        writer.Int32(contentOptions.ResourceResolution.MaximumDimension);
        writer.Pairs(contentOptions.ResourceResolution.SharedSpriteCounts);
        writer.Pairs(contentOptions.ResourceResolution.SharedSoundCounts);
        writer.Int32(plan.Groups.Count);
        foreach (var group in plan.Groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            writer.String(group.Mod.Metadata.Id);
            writer.String(group.Mod.Metadata.Version.ToString());
            writer.String(group.Mod.Metadata.MasterId);
            writer.String(group.Mod.Metadata.ResourceConfigFile);
            writer.String(group.Mod.Metadata.RequiredExtendedEngine);
            writer.String(group.Mod.Metadata.RequiredExtendedVersion);
            writer.Int32(group.Mod.Metadata.IsMaster ? 1 : 0);
            writer.Int32(group.Mod.Metadata.ReservedSpace);
            writer.Strings(group.Mod.Metadata.ExternalResourceDirectories);
            writer.Int32(group.Rulesets.Count);
            foreach (var ruleset in group.Rulesets)
            {
                cancellationToken.ThrowIfCancellationRequested();
                writer.String(ruleset.Provenance.LayerId);
                writer.String(ruleset.Provenance.ModId ?? string.Empty);
                writer.String(ruleset.CanonicalPath);
                writer.String(ruleset.SourcePath);
                using var input = ruleset.OpenRead();
                writer.Stream(input, cancellationToken);
            }
            writer.Int32(group.Mod.Layers.Count);
            foreach (var layer in group.Mod.Layers)
            {
                writer.String(layer.Provenance.LayerId);
                writer.String(layer.Provenance.ModId ?? string.Empty);
                writer.String(layer.Provenance.Origin);
                var entries = layer.Entries
                    .OrderBy(static entry => entry.CanonicalPath, StringComparer.Ordinal)
                    .ToArray();
                writer.Int32(entries.Length);
                foreach (var entry in entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    writer.String(entry.CanonicalPath);
                    writer.String(entry.SourcePath);
                    if (entry.CanonicalPath.EndsWith(".nam", StringComparison.OrdinalIgnoreCase))
                    {
                        using var nameInput = entry.OpenRead();
                        writer.Stream(nameInput, cancellationToken);
                    }
                }
            }
        }
        writer.Int32(plan.CommonLayers.Count);
        foreach (var layer in plan.CommonLayers)
        {
            writer.String(layer.Provenance.LayerId);
            writer.String(layer.Provenance.Origin);
            var entries = layer.Entries
                .OrderBy(static entry => entry.CanonicalPath, StringComparer.Ordinal)
                .ToArray();
            writer.Int32(entries.Length);
            foreach (var entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                writer.String(entry.CanonicalPath);
                writer.String(entry.SourcePath);
                if (entry.CanonicalPath.EndsWith(".nam", StringComparison.OrdinalIgnoreCase))
                {
                    using var nameInput = entry.OpenRead();
                    writer.Stream(nameInput, cancellationToken);
                }
            }
        }
        // A conservative pre-composition inventory: configured soundDefs can suppress
        // CAT reads, but cannot introduce other asset inputs. Payload bytes beyond the
        // header are decoded lazily and do not affect the compiled graph.
        try
        {
            foreach (var (setId, path) in SharedResourceInputs.Sprites)
            {
                if (contentOptions.ResourceResolution.SharedSpriteCounts.ContainsKey(setId)) continue;
                ResourceInput(setId, FindResource(path), sound: false);
            }
            foreach (var (setId, preferred, fallback) in SharedResourceInputs.Sounds)
            {
                if (contentOptions.ResourceResolution.SharedSoundCounts.ContainsKey(setId)) continue;
                ResourceInput(setId, FindResource(preferred) ?? FindResource(fallback), sound: true);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // Do not let an optional cache probe reject an otherwise valid build (for
            // example a CAT ignored by resource-config soundDefs). Fresh resolution
            // remains authoritative and rejects unreadable inputs when actually used.
            return null;
        }
        return Convert.ToHexString(hash.GetHashAndReset());

        VirtualFileEntry? FindResource(string path)
        {
            // VirtualFileCatalog's last-layer-wins rule, without allocating its full
            // resource and directory indexes for at most nine metadata dependencies.
            for (var group = plan.Groups.Count - 1; group >= 0; group--)
            {
                var layers = plan.Groups[group].Mod.Layers;
                for (var layer = layers.Count - 1; layer >= 0; layer--)
                    if (layers[layer].TryGet(path, out var entry)) return entry;
            }

            for (var layer = plan.CommonLayers.Count - 1; layer >= 0; layer--)
                if (plan.CommonLayers[layer].TryGet(path, out var entry)) return entry;
            return null;
        }

        void ResourceInput(string setId, VirtualFileEntry? entry, bool sound)
        {
            cancellationToken.ThrowIfCancellationRequested();
            writer.String(setId);
            writer.Int32(entry is null ? 0 : 1);
            if (entry is null) return;
            writer.String(entry.CanonicalPath);
            writer.String(entry.SourcePath);
            writer.String(entry.Provenance.LayerId);
            var header = SharedResourceInputs.ReadHeader(entry);
            writer.Int64(header.Length);
            writer.Int32(unchecked((int)header.FirstWord));
            // CAT counts depend on the whole offset table and on the validation mode.
            if (sound) writer.Int32(SharedResourceInputs.ReadCatCount(entry, plan.ValidationMode));
        }
    }

    public static CompiledContentCacheReadResult TryRead(
        string key,
        ModLoadPlan plan,
        CompiledContentCacheOptions options,
        ContentSnapshotOptions contentOptions,
        StartupMeasurementCollector measurements,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(contentOptions);
        if (options.DirectoryPath is null)
        {
            return CompiledContentCacheReadResult.Miss(CompiledContentCacheStatus.Disabled);
        }
        try
        {
            using var reading = measurements.Measure(InstallationStartupStage.CacheRead);
            cancellationToken.ThrowIfCancellationRequested();
            var path = Path.Combine(Path.GetFullPath(options.DirectoryPath), FileName);
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return CompiledContentCacheReadResult.Miss();
            }
            if (info.Length <= 0 || info.Length > options.MaximumCompressedBytes)
            {
                return CompiledContentCacheReadResult.Rejected("Cache file size is outside the configured limits.");
            }
            using var input = new FileStream(
                path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.SequentialScan);
            if (!ReadHeader(input, key))
            {
                return CompiledContentCacheReadResult.Rejected("Cache format or input identity does not match.");
            }
            var sections = new CompiledContentCacheSections(SerializerOptions, options.MaximumExpandedBytes);
            var (envelope, catalog, scripts) = sections.Read(input);
            cancellationToken.ThrowIfCancellationRequested();
            if (envelope.FormatVersion != FormatVersion ||
                !string.Equals(envelope.Key, key, StringComparison.Ordinal))
            {
                return CompiledContentCacheReadResult.Rejected("Cache format or input identity does not match.");
            }
            if (envelope.Diagnostics.Any(static diagnostic =>
                    diagnostic.Severity >= DiagnosticSeverity.Error))
            {
                return CompiledContentCacheReadResult.Rejected("Cache contains build-error diagnostics.");
            }
            reading.Dispose();
            var namePools = envelope.Content.SoldierNamePools.Values.SelectMany(p => p).DistinctBy(p => p.Source).ToArray();
            if (namePools.Length != 0)
            {
                var files = plan.VirtualFiles;
                foreach (var pool in namePools)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!files.TryGet(pool.Source, out var file) || RuntimeSoldierNamePoolLoader.ComputeHash(file!) != pool.ContentHash)
                        return CompiledContentCacheReadResult.Rejected("Soldier name pool content changed.");
                }
            }
            var restored = envelope.Content.Restore(catalog, scripts, contentOptions, measurements, plan.VirtualFiles, cancellationToken);
            return new CompiledContentCacheReadResult(
                restored.Content,
                restored.CompatibilityData,
                envelope.Diagnostics,
                envelope.CompiledScriptCount,
                CompiledContentCacheStatus.Hit);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (IsRecoverableReadFailure(exception))
        {
            return CompiledContentCacheReadResult.Rejected(exception.Message);
        }
    }

    /// <summary>Publishes the snapshot; the reason when it could not be, which leaves every start a slow one but the content valid.</summary>
    public static string? TryWrite(
        string key,
        ContentSnapshot snapshot,
        CompiledContentCacheOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(options);
        if (options.DirectoryPath is null) return null;
        var directory = Path.GetFullPath(options.DirectoryPath);
        var path = Path.Combine(directory, FileName);
        var temporaryPath = Path.Combine(directory, $".{FileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(directory);
            var scripts = CachedScripts.Capture(snapshot.Content.Scripts);
            var envelope = new CompiledContentCacheEnvelope(
                FormatVersion,
                key,
                CachedRuntimeContent.Capture(snapshot),
                snapshot.Diagnostics,
                snapshot.CompiledScriptCount);
            using (var output = new FileStream(
                       temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920,
                       FileOptions.SequentialScan))
            {
                WriteHeader(output, key);
                new CompiledContentCacheSections(SerializerOptions, options.MaximumExpandedBytes).Write(output, envelope, snapshot.CompatibilityData.Catalog, scripts);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (new FileInfo(temporaryPath).Length > options.MaximumCompressedBytes) return $"Compiled content cache exceeds the {options.MaximumCompressedBytes}-byte limit.";
            if (File.Exists(path))
            {
                File.Replace(temporaryPath, path, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(temporaryPath, path);
            }
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is
            IOException or InvalidDataException or UnauthorizedAccessException or JsonException or
            NotSupportedException or InvalidOperationException or ArgumentException or OverflowException)
        {
            // The cache is optional. A failed publication never invalidates fresh runtime content.
            return exception.Message;
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // The cache is optional and a stale uniquely named temporary file is harmless.
                }
            }
        }
    }

    private static JsonSerializerOptions CreateSerializerOptions()
    {
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = CompiledContentCacheJsonContext.Default,
        };
        options.Converters.Add(new ReadOnlyCollectionJsonConverterFactory());
        options.Converters.Add(new YamlMappingNodeJsonConverter());
        options.Converters.Add(new YamlNodeJsonConverter());
        options.Converters.Add(new ScriptTypeRefJsonConverter());
        options.Converters.Add(new ScriptBindingIdJsonConverter());
        options.Converters.Add(new ScriptTagTypeIdJsonConverter());
        options.Converters.Add(new ScriptBindingDeclarationJsonConverter());
        return options;
    }

    private static bool IsRecoverableReadFailure(Exception exception) => exception is not
        OutOfMemoryException and not StackOverflowException and not AccessViolationException and
        not OperationCanceledException;

    private static bool ReadHeader(Stream input, string key)
    {
        Span<byte> header = stackalloc byte[HeaderMagic.Length + CacheKeyLength + 1];
        input.ReadExactly(header);
        return header[..HeaderMagic.Length].SequenceEqual(HeaderMagic) &&
            header[^1] == (byte)'\n' &&
            Encoding.ASCII.GetString(header.Slice(HeaderMagic.Length, CacheKeyLength)) == key;
    }

    private static void WriteHeader(Stream output, string key)
    {
        if (key.Length != CacheKeyLength)
        {
            throw new ArgumentException("Compiled content cache key has an invalid length.", nameof(key));
        }
        output.Write(HeaderMagic);
        Span<byte> encodedKey = stackalloc byte[CacheKeyLength];
        if (Encoding.ASCII.GetBytes(key, encodedKey) != CacheKeyLength)
        {
            throw new ArgumentException("Compiled content cache key has an invalid encoding.", nameof(key));
        }
        output.Write(encodedKey);
        output.WriteByte((byte)'\n');
    }

    private sealed class HashWriter(IncrementalHash hash)
    {
        private readonly byte[] _integer = new byte[sizeof(long)];

        public void Int32(int value)
        {
            BitConverter.TryWriteBytes(_integer, value);
            hash.AppendData(_integer, 0, sizeof(int));
        }

        public void Int64(long value)
        {
            BitConverter.TryWriteBytes(_integer, value);
            hash.AppendData(_integer);
        }

        public void String(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            Int32(bytes.Length);
            hash.AppendData(bytes);
        }

        public void Strings(IEnumerable<string> values)
        {
            var materialized = values.ToArray();
            Int32(materialized.Length);
            foreach (var value in materialized) String(value);
        }

        public void Pairs(IReadOnlyDictionary<string, int> values)
        {
            Int32(values.Count);
            foreach (var pair in values.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
            {
                String(pair.Key);
                Int32(pair.Value);
            }
        }

        public void Stream(Stream input, CancellationToken cancellationToken)
        {
            var buffer = ArrayPool<byte>.Shared.Rent(81920);
            long length = 0;
            using var contentHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            try
            {
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    contentHash.AppendData(buffer, 0, read);
                    length = checked(length + read);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
            BitConverter.TryWriteBytes(_integer, length);
            hash.AppendData(_integer);
            hash.AppendData(contentHash.GetHashAndReset());
        }
    }
}

internal sealed record CompiledContentCacheEnvelope(
    int FormatVersion,
    string Key,
    CachedRuntimeContent Content,
    IReadOnlyList<DiagnosticEvent> Diagnostics,
    int CompiledScriptCount);

internal sealed record CachedRuntimeContent(
    ContentLoadCapabilities Capabilities,
    int ParsedFileCount,
    CachedScriptTagCatalog Tags,
    IReadOnlyList<CachedScriptEventPlan> EventPlans,
    IReadOnlyList<ContentInitialScriptValue> InitialValues,
    IReadOnlyList<CachedResourceSource> ResourceSources,
    IReadOnlyList<CachedResourceRun> Resources,
    IReadOnlyList<ResolvedResourceCatalog.IndexRun> ResourceIndexes,
    IReadOnlyDictionary<string, IReadOnlyList<RuntimeSoldierNamePool>> SoldierNamePools,
    IReadOnlyDictionary<string, int>? ModOffsets = null,
    IReadOnlyDictionary<string, int>? ModSizes = null,
    IReadOnlyDictionary<string, int>? SharedSoundCounts = null,
    IReadOnlyDictionary<string, int>? SharedSpriteCounts = null)
{
    public static CachedRuntimeContent Capture(ContentSnapshot snapshot) => new(
        snapshot.Content.Capabilities,
        snapshot.Content.ParsedFileCount,
        CachedScriptTagCatalog.Capture(snapshot.Content.Tags),
        snapshot.Content.EventPlans.Select(CachedScriptEventPlan.Capture).ToArray(),
        snapshot.Content.InitialValues,
        CachedResourceSource.Table(snapshot.Content.Resources, out var resourceDescriptors),
        resourceDescriptors,
        snapshot.Content.Resources.IndexRuns,
        snapshot.Content.RuntimeRules.Soldiers.Rules.ToDictionary(r => r.Id, r => r.Value.NamePools, StringComparer.Ordinal),
        snapshot.Content.Resources.ModOffsets,
        snapshot.Content.Resources.ModSizes,
        snapshot.Content.Resources.SharedSoundCounts,
        snapshot.Content.Resources.SharedSpriteCounts);

    public CachedRuntimeContentRestore Restore(
        Phase3ContentCatalog catalog,
        IReadOnlyList<ContentScriptArtifact> scripts,
        ContentSnapshotOptions options,
        StartupMeasurementCollector measurements,
        Oxce.Mods.Files.VirtualFileCatalog files,
        CancellationToken cancellationToken)
    {
        using var resourceMeasurement = measurements.Measure(InstallationStartupStage.ResourceRestoration);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        if (scripts.Count > options.MaximumScripts)
        {
            throw new InvalidDataException("Compiled content cache exceeds the configured script limit.");
        }
        if (Resources.Any(static run => run.Count < 1) || Resources.Sum(static run => (long)run.Count) > options.ResourceResolution.MaximumDescriptors)
        {
            throw new InvalidDataException("Compiled content cache exceeds the configured resource limit.");
        }
        if (!Capabilities.Has(ContentLoadStage.RuntimeLinked) ||
            !catalog.Capabilities.Has(ContentLoadStage.Linked))
        {
            throw new InvalidDataException("Compiled content cache does not contain linked runtime content.");
        }
        var generation = ContentGenerationId.Next();
        var descriptors = new List<(ResolvedResourceDescriptor First, int Count, int Columns)>(Resources.Count);
        var count = 0;
        foreach (var run in Resources)
        {
            if ((uint)run.Source >= (uint)ResourceSources.Count)
                throw new InvalidDataException("Compiled resource descriptor refers outside its source table.");
            var source = ResourceSources[run.Source];
            descriptors.Add((new ResolvedResourceDescriptor(
                new ResourceHandle(generation, count, source.Kind),
                run.Id,
                source.Kind,
                source.CanonicalPath,
                source.SourcePath,
                source.Provenance,
                source.LoadPolicy,
                run.RuntimeIndex,
                source.Width,
                source.Height,
                source.OwnerSection,
                source.OwnerId)
            { SubFrame = run.SubFrame }, run.Count, run.Columns));
            count += run.Count;
        }
        foreach (var run in ResourceIndexes)
        {
            if (run.Count < 1 || (long)run.FirstHandle + run.Count > count || run.FirstHandle < 0 ||
                (long)run.FirstDeclared + run.Count - 1 > int.MaxValue || (long)run.FirstRuntime + run.Count - 1 > int.MaxValue)
            {
                throw new InvalidDataException("Compiled resource index refers outside its descriptor table.");
            }
        }
        if (ResourceIndexes.Sum(static run => (long)run.Count) > options.ResourceResolution.MaximumDescriptors)
            throw new InvalidDataException("Compiled content cache exceeds the configured resource limit.");
        var resources = new ResolvedResourceCatalog(generation, descriptors, ResourceIndexes, ModOffsets, SharedSoundCounts, SharedSpriteCounts, ModSizes);
        resourceMeasurement.Dispose();
        using var linkingMeasurement = measurements.Measure(InstallationStartupStage.RuntimeRuleLinking);
        var runtimeRules = RuntimeRuleLinker.Link(
            catalog,
            resources,
            scripts,
            options: new RuntimeRuleLinkOptions { CancellationToken = cancellationToken, SoldierNamePools = SoldierNamePools, Files = files });
        if (!runtimeRules.IsValid)
        {
            throw new InvalidDataException("Compiled content cache failed runtime-rule relinking.");
        }
        linkingMeasurement.Dispose();
        using var publicationMeasurement = measurements.Measure(InstallationStartupStage.RuntimePublication);
        return new CachedRuntimeContentRestore(
            new RuntimeContent(
                Capabilities,
                ParsedFileCount,
                Tags.Restore(),
                scripts,
                EventPlans.Select(static plan => plan.Restore()).ToArray(),
                InitialValues,
                resources,
                runtimeRules.Catalog,
                new RuntimePresentationContent(catalog.Presentation, files, null, resources,
                    catalog.CampaignStart.Settings.Combat.ManaEnabled)),
            new ContentCompatibilityData(catalog, runtimeRules.Compatibility));
    }
}

internal sealed record CachedRuntimeContentRestore(
    RuntimeContent Content,
    ContentCompatibilityData CompatibilityData);

internal sealed record CachedScriptTagCatalog(
    IReadOnlyList<ScriptTagTypeDefinition> Types,
    IReadOnlyList<string> ValueTypes,
    IReadOnlyList<ScriptTagDefinition> Tags,
    IReadOnlyList<ScriptRuleListMod> RuleList)
{
    public static CachedScriptTagCatalog Capture(ScriptTagCatalog catalog) =>
        new(catalog.Types, catalog.ValueTypes, catalog.Tags, catalog.RuleList);

    public ScriptTagCatalog Restore()
    {
        var builder = new ScriptTagCatalogBuilder();
        builder.SetRuleList(RuleList);
        foreach (var type in Types) builder.AddType(type);
        foreach (var valueType in ValueTypes)
        {
            if (!string.Equals(valueType, "int", StringComparison.Ordinal)) builder.AddValueType(valueType);
        }
        foreach (var tag in Tags)
        {
            var restored = builder.AddTag(tag.OwnerType, tag.Name, tag.ValueType, tag.SourceFile);
            if (restored.Index != tag.Index)
            {
                throw new InvalidDataException("Compiled script-tag indexes are not dense and owner ordered.");
            }
        }
        return builder.Build();
    }
}

internal sealed record CachedScriptEventPlan(
    string ParserName,
    IReadOnlyList<CachedScriptEvent> Before,
    IReadOnlyList<CachedScriptEvent> After,
    IReadOnlyList<ScriptBindingDeclaration> Bindings)
{
    public static CachedScriptEventPlan Capture(ContentScriptEventPlan plan)
    {
        var bindings = new CachedScriptBindings();
        return new(plan.ParserName, Events(plan.Plan.Before), Events(plan.Plan.After), bindings.Declarations);

        CachedScriptEvent[] Events(IReadOnlyList<ScriptGlobalEvent> events) =>
            events.Select(item => new CachedScriptEvent(item.Name, item.Offset, CachedScriptProgram.Capture(item.Program, bindings))).ToArray();
    }

    public ContentScriptEventPlan Restore()
    {
        var mutations = Before.Concat(After).Select(item => new ScriptEventMutation(
            ScriptEventMutationKind.Append,
            item.Name,
            item.Offset,
            item.Program.Restore(Bindings),
            item.Program.ParserName,
            1));
        var result = ScriptEventComposer.Compose(mutations);
        if (!result.Succeeded)
        {
            throw new InvalidDataException("Compiled script-event plan is invalid.");
        }
        return new ContentScriptEventPlan(ParserName, result.Plan!);
    }
}

/// <summary>
/// What descriptors of one file share. Every cell of a subdivided sprite sheet is its own
/// descriptor, so large mods hold hundreds of thousands of them; the cache stores the shared part
/// once and the cells as runs.
/// </summary>
internal sealed record CachedResourceSource(
    ResourceKind Kind,
    string CanonicalPath,
    string SourcePath,
    VirtualFileProvenance Provenance,
    ResourceLoadPolicy LoadPolicy,
    int Width,
    int Height,
    string OwnerSection,
    string OwnerId)
{
    public static IReadOnlyList<CachedResourceSource> Table(ResolvedResourceCatalog resources, out IReadOnlyList<CachedResourceRun> runs)
    {
        var sources = new List<CachedResourceSource>();
        var indexes = new Dictionary<CachedResourceSource, int>();
        var entries = new List<CachedResourceRun>();
        foreach (var (first, count, columns) in resources.DescriptorRuns)
        {
            var source = new CachedResourceSource(first.Kind, first.CanonicalPath, first.SourcePath,
                first.Provenance, first.LoadPolicy, first.Width, first.Height,
                first.OwnerSection, first.OwnerId);
            if (!indexes.TryGetValue(source, out var sourceIndex))
            {
                sourceIndex = sources.Count;
                sources.Add(source);
                indexes.Add(source, sourceIndex);
            }
            entries.Add(new CachedResourceRun(first.Id, sourceIndex, first.RuntimeIndex, first.SubFrame, count, columns));
        }
        runs = entries;
        return sources;
    }
}

/// <summary>One descriptor, or the first of a run of cells (<see cref="ResolvedResourceCatalog.DescriptorRuns"/>) and what the others follow from.</summary>
internal sealed record CachedResourceRun(
    string Id,
    int Source,
    int? RuntimeIndex,
    ResourceSubFrame? SubFrame,
    int Count,
    int Columns);

/// <summary>
/// A node as one array: kind, source name (null for the parent's), the span's six numbers, tag, anchor, then the spelling, the value and style,
/// or the children. Large mods keep hundreds of thousands of nodes, so nothing is named and nothing is read twice.
/// </summary>
internal sealed class YamlNodeJsonConverter : JsonConverter<YamlNode>
{
    public override YamlNode Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => Read(ref reader, null);

    public override void Write(Utf8JsonWriter writer, YamlNode value, JsonSerializerOptions options) => Write(writer, value, null);

    private static void Write(Utf8JsonWriter writer, YamlNode value, string? parentSource)
    {
        writer.WriteStartArray();
        writer.WriteNumberValue((int)value.Kind);
        var (source, start, end) = value.Span;
        writer.WriteStringValue(source == parentSource ? null : source);
        writer.WriteNumberValue(start.Line);
        writer.WriteNumberValue(start.Column);
        writer.WriteNumberValue(start.Offset);
        writer.WriteNumberValue(end.Line);
        writer.WriteNumberValue(end.Column);
        writer.WriteNumberValue(end.Offset);
        writer.WriteStringValue(value.Tag);
        writer.WriteStringValue(value.Anchor);
        switch (value)
        {
            case YamlNullNode nullNode:
                writer.WriteStringValue(nullNode.Spelling);
                break;
            case YamlScalarNode scalar:
                writer.WriteStringValue(scalar.Value);
                writer.WriteNumberValue((int)scalar.Style);
                break;
            case YamlSequenceNode sequence:
                foreach (var item in sequence.Items) Write(writer, item, source);
                break;
            case YamlMappingNode mapping:
                foreach (var entry in mapping.Entries)
                {
                    Write(writer, entry.Key, source);
                    Write(writer, entry.Value, source);
                }
                break;
            default:
                throw new JsonException($"Unsupported YAML node type '{value.GetType().Name}'.");
        }
        writer.WriteEndArray();
    }

    private static YamlNode Read(ref Utf8JsonReader reader, string? parentSource)
    {
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("Expected a cached YAML node.");
        var kind = (YamlNodeKind)Int(ref reader);
        var source = Text(ref reader) ?? parentSource ?? throw new JsonException("A cached YAML node has no source.");
        var span = new SourceSpan(source, Position(ref reader), Position(ref reader));
        var tag = Text(ref reader);
        var anchor = Text(ref reader);
        switch (kind)
        {
            case YamlNodeKind.Null:
                var spelling = Required(ref reader);
                End(ref reader);
                return new YamlNullNode(span, spelling, tag, anchor);
            case YamlNodeKind.Scalar:
                var value = Required(ref reader);
                var style = (YamlScalarStyle)Int(ref reader);
                End(ref reader);
                return new YamlScalarNode(span, value, style, tag, anchor);
            case YamlNodeKind.Sequence:
                var items = new List<YamlNode>();
                while (Next(ref reader) != JsonTokenType.EndArray) items.Add(Read(ref reader, source));
                return new YamlSequenceNode(span, items, tag, anchor);
            case YamlNodeKind.Mapping:
                var entries = new List<YamlMappingEntry>();
                while (Next(ref reader) != JsonTokenType.EndArray)
                {
                    var key = Read(ref reader, source);
                    Next(ref reader);
                    entries.Add(new YamlMappingEntry(key, Read(ref reader, source)));
                }
                return new YamlMappingNode(span, entries, tag, anchor);
            default:
                throw new JsonException($"Unknown YAML node kind '{kind}'.");
        }
    }

    private static JsonTokenType Next(ref Utf8JsonReader reader) =>
        reader.Read() ? reader.TokenType : throw new JsonException("A cached YAML node ends early.");

    private static int Int(ref Utf8JsonReader reader)
    {
        Next(ref reader);
        return reader.GetInt32();
    }

    private static SourcePosition Position(ref Utf8JsonReader reader)
    {
        var (line, column) = (Int(ref reader), Int(ref reader));
        Next(ref reader);
        return new SourcePosition(line, column, reader.GetInt64());
    }

    private static string? Text(ref Utf8JsonReader reader)
    {
        Next(ref reader);
        return reader.GetString();
    }

    private static string Required(ref Utf8JsonReader reader) => Text(ref reader) ?? throw new JsonException("A cached YAML node has no value.");

    private static void End(ref Utf8JsonReader reader)
    {
        if (Next(ref reader) != JsonTokenType.EndArray) throw new JsonException("A cached YAML node has more values than its kind.");
    }
}

internal sealed class YamlMappingNodeJsonConverter : JsonConverter<YamlMappingNode>
{
    private static readonly YamlNodeJsonConverter Converter = new();

    public override YamlMappingNode Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options) =>
        Converter.Read(ref reader, typeof(YamlNode), options) as YamlMappingNode ??
        throw new JsonException("Expected a YAML mapping node.");

    public override void Write(Utf8JsonWriter writer, YamlMappingNode value, JsonSerializerOptions options) =>
        Converter.Write(writer, value, options);
}

internal sealed class ScriptTypeRefJsonConverter : JsonConverter<Oxce.Scripting.Types.ScriptTypeRef>
{
    public override Oxce.Scripting.Types.ScriptTypeRef Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        return new Oxce.Scripting.Types.ScriptTypeRef(
            new Oxce.Scripting.Types.ScriptTypeId(root.GetProperty("id").GetUInt16()),
            (Oxce.Scripting.Types.ScriptTypeModifier)root.GetProperty("modifiers").GetByte());
    }

    public override void Write(
        Utf8JsonWriter writer,
        Oxce.Scripting.Types.ScriptTypeRef value,
        JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteNumber("id", value.Id.Value);
        writer.WriteNumber("modifiers", (byte)value.Modifiers);
        writer.WriteEndObject();
    }
}

internal sealed class ScriptBindingIdJsonConverter : JsonConverter<Oxce.Scripting.Api.ScriptBindingId>
{
    public override Oxce.Scripting.Api.ScriptBindingId Read(
        ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(reader.GetInt32());

    public override void Write(
        Utf8JsonWriter writer, Oxce.Scripting.Api.ScriptBindingId value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value.Value);
}

internal sealed class ScriptTagTypeIdJsonConverter : JsonConverter<ScriptTagTypeId>
{
    public override ScriptTagTypeId Read(
        ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(reader.GetUInt16());

    public override void Write(Utf8JsonWriter writer, ScriptTagTypeId value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value.Value);
}

internal sealed class ScriptBindingDeclarationJsonConverter :
    JsonConverter<Oxce.Scripting.Api.ScriptBindingDeclaration>
{
    public override Oxce.Scripting.Api.ScriptBindingDeclaration Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        return new Oxce.Scripting.Api.ScriptBindingDeclaration(
            root.GetProperty("id").Deserialize<Oxce.Scripting.Api.ScriptBindingId>(options),
            root.GetProperty("name").GetString()!,
            root.GetProperty("parameters").Deserialize<
                IReadOnlyList<Oxce.Scripting.Api.ScriptBindingParameter>>(options)!,
            root.GetProperty("parserGroups").Deserialize<IReadOnlyList<string>>(options)!,
            root.GetProperty("reference").Deserialize<Oxce.Scripting.Api.ScriptReferenceLocation>(options)!);
    }

    public override void Write(
        Utf8JsonWriter writer,
        Oxce.Scripting.Api.ScriptBindingDeclaration value,
        JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WritePropertyName("id");
        JsonSerializer.Serialize(writer, value.Id, options);
        writer.WriteString("name", value.Name);
        writer.WritePropertyName("parameters");
        JsonSerializer.Serialize(writer, value.Parameters, options);
        writer.WritePropertyName("parserGroups");
        JsonSerializer.Serialize(writer, value.ParserGroups, options);
        writer.WritePropertyName("reference");
        JsonSerializer.Serialize(writer, value.Reference, options);
        writer.WriteEndObject();
    }
}

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(CompiledContentCacheEnvelope))]
[JsonSerializable(typeof(CachedCatalogHead))]
[JsonSerializable(typeof(CachedScripts))]
[JsonSerializable(typeof(PresentationRuleCatalog))]
[JsonSerializable(typeof(CampaignStartRuleCatalog))]
[JsonSerializable(typeof(ItemRuleCatalog))]
[JsonSerializable(typeof(EquipmentProductionRuleCatalog))]
[JsonSerializable(typeof(PersonnelTacticalRuleCatalog))]
[JsonSerializable(typeof(TerrainDeploymentRuleCatalog))]
[JsonSerializable(typeof(MissionEventRuleCatalog))]
internal sealed partial class CompiledContentCacheJsonContext : JsonSerializerContext;
