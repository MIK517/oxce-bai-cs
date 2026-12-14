using System.Collections.Frozen;
using System.Collections.Immutable;
using Oxce.Core.Diagnostics;
using Oxce.Mods.Files;
using Oxce.Mods.Rulesets.Presentation;

namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>
/// What the screens read of the presentation rules (ADR 0049). Each family is linked by its own registration in
/// <see cref="PresentationFamilyLinks.Registered"/>, not by a case in <see cref="RuntimeRuleLinker"/> (ST8).
/// </summary>
public sealed class RuntimePresentationContent
{
    /// <param name="diagnostics">
    /// Told of each refused rule (<see cref="ModDiagnosticCodes.RefusedPresentationRule"/>); without it a refusal throws
    /// <see cref="InvalidDataException"/>, as a cache restore of content that linked cleanly expects none.
    /// </param>
    internal RuntimePresentationContent(PresentationRuleCatalog catalog, VirtualFileCatalog? files, IDiagnosticSink? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var source = catalog.Special;
        FontName = source.FontName;
        Strings = source.Strings.ToFrozenDictionary(p => p.Key,
            p => (IReadOnlyDictionary<string, string>)p.Value.ToFrozenDictionary(StringComparer.Ordinal), StringComparer.Ordinal);
        var target = new PresentationLinkTarget();
        var context = new PresentationLinkContext(catalog, files, diagnostics);
        foreach (var family in PresentationFamilyLinks.Registered) family.Link(context, target);
        Interfaces = target.Interfaces ?? FrozenDictionary<string, RuntimeInterface>.Empty;
        Palettes = target.Palettes ?? FrozenDictionary<string, RuntimePalette>.Empty;
        _files = files;
        RefusedRules = context.RefusedRules;
    }

    private readonly VirtualFileCatalog? _files;

    /// <summary>The rules the families refused, reported to the build's diagnostics.</summary>
    public int RefusedRules { get; }

    public string FontName { get; }
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Strings { get; }

    /// <summary>The <c>interfaces</c> rules by ID.</summary>
    public FrozenDictionary<string, RuntimeInterface> Interfaces { get; }

    /// <summary><c>Mod::_palettes</c> by name: the game's, the background palettes, custom ones and the backups.</summary>
    public FrozenDictionary<string, RuntimePalette> Palettes { get; }

    /// <summary>
    /// Mod::getInterface with <c>error</c>: an unknown ID is the reference's missing-rule exception. The reference
    /// returns null for an empty ID or <c>STR_NULL</c>, which its callers then dereference; the port throws for them too.
    /// </summary>
    public RuntimeInterface GetInterface(string id) =>
        Interfaces.TryGetValue(id, out var rule) ? rule : throw new InvalidOperationException($"Interface {id} not found");

    /// <summary>
    /// Mod::getPalette with <c>error</c>: an unknown name is the reference's missing-rule exception. A game palette whose
    /// file the installation lacks is the file map's exception instead, which the reference throws while loading: the
    /// port's build goes on without game files, since rule-only builds and fixture mods have none (ADR 0049).
    /// </summary>
    public RuntimePalette GetPalette(string name)
    {
        if (Palettes.TryGetValue(name, out var palette)) return palette;
        if (RuntimePalettes.GameFileOf(name) is { } file && (_files is null || !_files.TryGet(file, out _)))
            throw new InvalidOperationException($"FileRecord::at({file}): requested file not found.");
        throw new InvalidOperationException($"Palette {name} not found");
    }
}

/// <summary>What a presentation family's link reads: the typed rules and the virtual files (absent in rule-only builds).</summary>
internal sealed record PresentationLinkContext(PresentationRuleCatalog Catalog, VirtualFileCatalog? Files, IDiagnosticSink? Diagnostics)
{
    public int RefusedRules { get; private set; }

    /// <summary>The bytes of a file, or <see langword="null"/> when absent or when its path is not a valid lookup path.</summary>
    public byte[]? ReadFile(string path)
    {
        VirtualFileEntry? entry;
        try
        {
            if (Files is null || !Files.TryGet(path, out entry) || entry is null) return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
        using var input = entry.OpenRead();
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>Reports a refused rule, or throws without a diagnostic sink.</summary>
    public void Refuse(string family, string id, string reason)
    {
        if (Diagnostics is null) throw new InvalidDataException(reason);
        RefusedRules++;
        var source = family == "customPalettes" && Catalog.CustomPalettes.TryGet(id, out var rule) ? rule!.LastUpdateSource : null;
        Diagnostics.Report(new DiagnosticEvent(ModDiagnosticCodes.RefusedPresentationRule, DiagnosticSeverity.Error,
            $"Presentation {family} rule '{id}' is refused: {reason}", source?.Span,
            new DiagnosticContext(source?.LayerId, source?.ModId, family, id, string.Empty)));
    }
}

/// <summary>Where the presentation families write their projections; each family owns its slot.</summary>
internal sealed class PresentationLinkTarget
{
    public FrozenDictionary<string, RuntimeInterface>? Interfaces { get; set; }
    public FrozenDictionary<string, RuntimePalette>? Palettes { get; set; }
}

/// <summary>One presentation rule family's link into <see cref="RuntimePresentationContent"/>.</summary>
internal interface IPresentationFamilyLink
{
    /// <summary>The rule section the family reads, named in its refusals.</summary>
    string Family { get; }

    void Link(PresentationLinkContext context, PresentationLinkTarget target);
}

/// <summary>The per-family registrations of the presentation projection (ST8); a new family adds one entry here.</summary>
internal static class PresentationFamilyLinks
{
    public static ImmutableArray<IPresentationFamilyLink> Registered { get; } =
        [new InterfaceFamilyLink(), new PaletteFamilyLink()];

    private sealed class InterfaceFamilyLink : IPresentationFamilyLink
    {
        public string Family => "interfaces";

        public void Link(PresentationLinkContext context, PresentationLinkTarget target) =>
            target.Interfaces = context.Catalog.Interfaces.Rules.ToFrozenDictionary(static rule => rule.Id,
                static rule => new RuntimeInterface(rule.Id, rule.Value), StringComparer.Ordinal);
    }

    private sealed class PaletteFamilyLink : IPresentationFamilyLink
    {
        public string Family => "customPalettes";

        public void Link(PresentationLinkContext context, PresentationLinkTarget target) =>
            target.Palettes = RuntimePalettes.Load(context.ReadFile,
                context.Catalog.CustomPalettes.Rules.Select(static rule => KeyValuePair.Create(rule.Id, rule.Value)),
                (id, reason) => context.Refuse(Family, id, reason));
    }
}
