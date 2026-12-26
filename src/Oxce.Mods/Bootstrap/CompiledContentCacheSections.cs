using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.CampaignStart;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.EquipmentProduction;
using Oxce.Mods.Rulesets.Items;
using Oxce.Mods.Rulesets.MissionEvents;
using Oxce.Mods.Rulesets.PersonnelTactical;
using Oxce.Mods.Rulesets.Phase3;
using Oxce.Mods.Rulesets.Presentation;
using Oxce.Mods.Rulesets.TerrainDeployment;

namespace Oxce.Mods.Bootstrap;

/// <summary>What a <see cref="Phase3ContentCatalog"/> holds beside its families, each of which is a section of its own.</summary>
internal sealed record CachedCatalogHead(Phase3ContentValidation Validation, ContentLoadCapabilities Capabilities);

/// <summary>
/// The payload of the compiled content cache: independent sections, each its length and a gzip of JSON, written and read at the same time on as
/// many cores as there are. The expanded limit is for all sections together.
/// </summary>
internal sealed class CompiledContentCacheSections(JsonSerializerOptions serializer, long maximumExpandedBytes)
{
    private long _expanded;

    public void Write(Stream output, CompiledContentCacheEnvelope envelope, Phase3ContentCatalog catalog, CachedScripts scripts)
    {
        Task<MemoryStream>[] sections =
        [
            Compress(envelope), Compress(new CachedCatalogHead(catalog.Validation, catalog.Capabilities)), Compress(scripts),
            Compress(catalog.Presentation), Compress(catalog.CampaignStart), Compress(catalog.Items), Compress(catalog.EquipmentProduction),
            Compress(catalog.PersonnelTactical), Compress(catalog.TerrainDeployment), Compress(catalog.MissionEvents),
        ];
        Wait(sections);
        Span<byte> length = stackalloc byte[sizeof(int)];
        foreach (var section in sections)
        {
            BinaryPrimitives.WriteInt32LittleEndian(length, checked((int)section.Result.Length));
            output.Write(length);
            section.Result.WriteTo(output);
        }
    }

    public (CompiledContentCacheEnvelope Envelope, Phase3ContentCatalog Catalog, IReadOnlyList<ContentScriptArtifact> Scripts) Read(Stream input)
    {
        var envelope = Expand<CompiledContentCacheEnvelope>(input);
        var head = Expand<CachedCatalogHead>(input);
        var scripts = Expand<CachedScripts, IReadOnlyList<ContentScriptArtifact>>(input, static cached => cached.Restore());
        var presentation = Expand<PresentationRuleCatalog>(input);
        var campaignStart = Expand<CampaignStartRuleCatalog>(input);
        var items = Expand<ItemRuleCatalog>(input);
        var equipment = Expand<EquipmentProductionRuleCatalog>(input);
        var personnel = Expand<PersonnelTacticalRuleCatalog>(input);
        var terrain = Expand<TerrainDeploymentRuleCatalog>(input);
        var missions = Expand<MissionEventRuleCatalog>(input);
        Wait([envelope, head, scripts, presentation, campaignStart, items, equipment, personnel, terrain, missions]);
        return (envelope.Result,
            new Phase3ContentCatalog(presentation.Result, campaignStart.Result, items.Result, equipment.Result, personnel.Result, terrain.Result,
                missions.Result, head.Result.Validation, head.Result.Capabilities),
            scripts.Result);
    }

    private Task<MemoryStream> Compress<T>(T value) => Task.Run(() =>
    {
        var section = new MemoryStream();
        using var gzip = new GZipStream(section, CompressionLevel.Fastest, leaveOpen: true);
        using var bounded = new BoundedStream(gzip, this);
        JsonSerializer.Serialize(bounded, value, serializer);
        return section;
    });

    private Task<T> Expand<T>(Stream input) => Expand<T, T>(input, static value => value);

    /// <summary>Reads the next section's bytes here, in the file's order, and starts what expands them.</summary>
    private Task<TResult> Expand<T, TResult>(Stream input, Func<T, TResult> restore)
    {
        Span<byte> length = stackalloc byte[sizeof(int)];
        input.ReadExactly(length);
        var count = BinaryPrimitives.ReadInt32LittleEndian(length);
        if (count <= 0 || count > input.Length - input.Position) throw new InvalidDataException("A section of the compiled content cache is not whole.");
        var section = new byte[count];
        input.ReadExactly(section);
        return Task.Run(() =>
        {
            using var gzip = new GZipStream(new MemoryStream(section), CompressionMode.Decompress);
            using var bounded = new BoundedStream(gzip, this);
            return restore(JsonSerializer.Deserialize<T>(bounded, serializer) ?? throw new InvalidDataException("A section of the compiled content cache is empty."));
        });
    }

    /// <summary>Waits for every section, then throws the first failure as it was thrown.</summary>
    private static void Wait(Task[] sections)
    {
        try { Task.WaitAll(sections); }
        catch (AggregateException failures) { ExceptionDispatchInfo.Throw(failures.InnerExceptions[0]); }
    }

    private void Count(int bytes)
    {
        if (Interlocked.Add(ref _expanded, bytes) > maximumExpandedBytes)
            throw new InvalidDataException($"Compiled content cache exceeds the {maximumExpandedBytes}-byte limit.");
    }

    private sealed class BoundedStream(Stream inner, CompiledContentCacheSections owner) : Stream
    {
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var count = inner.Read(buffer);
            owner.Count(count);
            return count;
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            owner.Count(buffer.Length);
            inner.Write(buffer);
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
