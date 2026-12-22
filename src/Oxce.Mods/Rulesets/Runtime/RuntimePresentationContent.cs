using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Immutable;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Mods.Files;
using Oxce.Mods.Resources;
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
    /// <param name="resources">The resolved <c>extraSprites</c> frames of the globe's surface sets.</param>
    /// <param name="manaEnabled">The <c>mana</c> section's <c>enabled</c>, which <c>Mod::modResources</c> reads.</param>
    internal RuntimePresentationContent(PresentationRuleCatalog catalog, VirtualFileCatalog? files, IDiagnosticSink? diagnostics = null,
        ResolvedResourceCatalog? resources = null, bool manaEnabled = false)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var source = catalog.Special;
        FontName = source.FontName;
        HiddenMovementBackgrounds = source.HiddenMovementBackgrounds;
        Strings = source.Strings.ToFrozenDictionary(p => p.Key,
            p => (IReadOnlyDictionary<string, string>)p.Value.ToFrozenDictionary(StringComparer.Ordinal), StringComparer.Ordinal);
        var target = new PresentationLinkTarget();
        var context = new PresentationLinkContext(catalog, files, diagnostics) { Resources = resources, ManaEnabled = manaEnabled };
        foreach (var family in PresentationFamilyLinks.Registered) family.Link(context, target);
        Interfaces = target.Interfaces ?? FrozenDictionary<string, RuntimeInterface>.Empty;
        Palettes = target.Palettes ?? FrozenDictionary<string, RuntimePalette>.Empty;
        Constants = target.Constants ?? PresentationConstants.Default;
        _fonts = target.Fonts ?? new(FrozenDictionary<string, RuntimeFont>.Empty);
        _surfaces = target.Surfaces ?? (static _ => null);
        _surfaceSets = target.SurfaceSets ?? (static name => new RuntimeSurfaceSet(name, FrozenDictionary<int, RuntimeImage>.Empty));
        _isBattlescapeSurface = name => RuntimeSurfaces.IsBattlescapeSurface(name, context.ListFiles);
        _files = files;
        HasSoundDefinitions = catalog.ResourceConfigSoundDefinitions.Rules.Count != 0;
        RefusedRules = context.RefusedRules;
    }

    /// <summary>The content of no mod and no file: what a screen that draws with nothing of the game's is shown with.</summary>
    public static RuntimePresentationContent Empty { get; } = new(PresentationRuleCatalog.Empty(), files: null);

    private readonly VirtualFileCatalog? _files;
    private readonly Lazy<FrozenDictionary<string, RuntimeFont>> _fonts;
    private readonly Func<string, RuntimeImage?> _surfaces;
    private readonly Func<string, RuntimeSurfaceSet> _surfaceSets;
    private readonly ConcurrentDictionary<string, Lazy<RuntimeSurfaceSet>> _loadedSets = new(StringComparer.Ordinal);
    private readonly Func<string, bool> _isBattlescapeSurface;

    /// <summary>The rules the families refused, reported to the build's diagnostics.</summary>
    public int RefusedRules { get; }

    /// <summary>Whether <c>Mod::getSoundDefinitions</c> has any: the sounds are then the rules' and not one of UFO's two sets. Only a mod's <c>resourceConfig</c> file gives them; the reference ignores <c>soundDefs</c> elsewhere.</summary>
    public bool HasSoundDefinitions { get; }

    public string FontName { get; }

    /// <summary>Mod::getHiddenMovementBackgrounds: the surfaces <c>SavedBattleGame::setRandomHiddenMovementBackground</c> picks from; empty for <c>TAC00.SCR</c>.</summary>
    public IReadOnlyList<string> HiddenMovementBackgrounds { get; }

    /// <summary>The <c>extraStrings</c> rules by language.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Strings { get; }

    /// <summary>
    /// Game::loadLanguages: the language of the <c>language</c> and <c>wordwrap</c> options from the virtual files and
    /// <see cref="Strings"/>; the caller writes <see cref="RuntimeLanguage.Id"/> back to the <c>language</c> option.
    /// </summary>
    /// <param name="options">The user options.</param>
    /// <param name="systemLocale">The system's locale name, read when the <c>language</c> option is empty.</param>
    /// <param name="diagnostics">Told of a language file that is not UTF-8.</param>
    /// <param name="warnings">Told of the keys the language does not have.</param>
    public RuntimeLanguage LoadLanguage(UserOptions options, string systemLocale, IDiagnosticSink? diagnostics = null, LanguageWarnings? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        return RuntimeLanguage.Load(options.GetString("language"), options.GetInt("wordwrap"), systemLocale, ReadSlice,
            LanguageFileExists, Strings, diagnostics, warnings);
    }

    /// <summary><c>Language::getList</c>: the IDs and names of the languages, which are the files of the first layer, <c>common</c>.</summary>
    public IReadOnlyList<(string Id, string Name)> ListLanguages() =>
        RuntimeLanguage.GetList(_files is { Layers.Count: > 0 } ? _files.List("Language", 0) : []);

    /// <summary><c>FileMap::getVFolderContents</c>: the names of a folder's files over all layers, in lower case.</summary>
    public IReadOnlyList<string> ListFiles(string folder) => _files?.List(folder) ?? [];

    // FileMap::fileExists: a path the catalog cannot look up (a ':' or a '..' segment from a hand-edited option) is
    // a miss, as the reference's lower-casing lookup finds no such file.
    private bool LanguageFileExists(string path)
    {
        try
        {
            return _files is not null && _files.TryGet(path, out var entry) && entry is not null;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private IReadOnlyList<byte[]?> ReadSlice(string path)
    {
        if (_files is null) return [];
        IReadOnlyList<VirtualFileEntry?> slice;
        try
        {
            slice = _files.GetSlice(path);
        }
        catch (ArgumentException)
        {
            return [];
        }
        return slice.Select(static entry =>
        {
            if (entry is null) return null;
            using var input = entry.OpenRead();
            using var buffer = new MemoryStream();
            input.CopyTo(buffer);
            return buffer.ToArray();
        }).ToArray();
    }

    /// <summary>The <c>interfaces</c> rules by ID.</summary>
    public FrozenDictionary<string, RuntimeInterface> Interfaces { get; }

    /// <summary><c>Mod::_palettes</c> by name: the game's, the background palettes, custom ones and the backups.</summary>
    public FrozenDictionary<string, RuntimePalette> Palettes { get; }

    /// <summary>The presentation keys of the <c>constants</c> section: the cursor colours, the interface sounds, the currency symbol.</summary>
    public PresentationConstants Constants { get; }

    /// <summary>
    /// <c>Mod::_fonts</c> by ID, read from <c>Language/&lt;fontName&gt;</c> on first use (the font images are large); none
    /// when the installation lacks the font file.
    /// </summary>
    public FrozenDictionary<string, RuntimeFont> Fonts => _fonts.Value;

    /// <summary>
    /// Mod::getFont with <c>error</c>: an unknown ID is the reference's missing-rule exception, or the file map's when the
    /// installation lacks <c>Language/&lt;fontName&gt;</c>, which the reference throws for while loading (ADR 0049).
    /// </summary>
    public RuntimeFont GetFont(string id)
    {
        if (Fonts.TryGetValue(id, out var font)) return font;
        if (!FileExists("Language/" + FontName)) throw RuntimeSurfaces.FileNotFound("Language/" + FontName);
        throw new InvalidOperationException($"Font {id} not found");
    }

    private bool FileExists(string path)
    {
        try
        {
            return _files is not null && _files.TryGet(path, out _);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Mod::getSurface with <c>error</c>: a window background or another surface of <c>Mod::_surfaces</c> the geoscape's screens
    /// read, built on first use (<see cref="RuntimeSurfaceCatalog"/>). An unknown name is the reference's missing-rule
    /// exception, a surface whose game file the reference opens by name (<c>INTERWIN.DAT</c>, <c>TAC00.SCR</c>) the file map's
    /// (ADR 0049). A surface <c>Mod::loadBattlescapeResources</c> owns is refused: the battle renderer's resources are branch 3's.
    /// </summary>
    public RuntimeImage GetSurface(string name)
    {
        if (_isBattlescapeSurface(name))
            throw new NotSupportedException($"Surface {name} requires the battlescape resources (Phase 8 branch 3).");
        return _surfaces(name) ?? throw RuntimeSurfaces.SpriteNotFound(name);
    }

    /// <summary>
    /// Mod::getSurfaceSet for the globe's sets (<see cref="RuntimeSurfaces.TextureSet"/>, <see cref="RuntimeSurfaces.MarkerSet"/>),
    /// loaded on first use; any other set is refused (the geoscape's and basescape's for branches 7 and 8, the rest for 3).
    /// </summary>
    public RuntimeSurfaceSet GetSurfaceSet(string name) =>
        _loadedSets.GetOrAdd(name, key => new Lazy<RuntimeSurfaceSet>(() => _surfaceSets(key))).Value;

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

    /// <summary>The resolved resources, for the <c>extraSprites</c> frames of a surface set.</summary>
    public ResolvedResourceCatalog? Resources { get; init; }

    /// <summary>The <c>mana</c> section's <c>enabled</c>.</summary>
    public bool ManaEnabled { get; init; }

    /// <summary>The file names of a virtual folder; none without files.</summary>
    public IReadOnlyList<string> ListFiles(string directory) => Files?.List(directory) ?? [];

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
    public PresentationConstants? Constants { get; set; }
    public Lazy<FrozenDictionary<string, RuntimeFont>>? Fonts { get; set; }
    public Func<string, RuntimeImage?>? Surfaces { get; set; }
    public Func<string, RuntimeSurfaceSet>? SurfaceSets { get; set; }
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
        [new InterfaceFamilyLink(), new PaletteFamilyLink(), new ConstantsFamilyLink(), new FontFamilyLink(), new SurfaceFamilyLink()];

    private sealed class ConstantsFamilyLink : IPresentationFamilyLink
    {
        public string Family => "constants";

        public void Link(PresentationLinkContext context, PresentationLinkTarget target) =>
            target.Constants = context.Catalog.Special.Constants;
    }

    private sealed class FontFamilyLink : IPresentationFamilyLink
    {
        public string Family => "fontName";

        public void Link(PresentationLinkContext context, PresentationLinkTarget target) =>
            target.Fonts = new(() => RuntimeFonts.Load(context.Catalog.Special.FontName, context.ReadFile));
    }

    private sealed class SurfaceFamilyLink : IPresentationFamilyLink
    {
        public string Family => "extraSprites";

        public void Link(PresentationLinkContext context, PresentationLinkTarget target)
        {
            var sprites = context.Catalog.Special.Sprites;
            target.Surfaces = new RuntimeSurfaceCatalog(context.ReadFile, context.ListFiles, sprites, context.ManaEnabled).Find;
            target.SurfaceSets = name => RuntimeSurfaces.LoadGlobeSet(name, context.ReadFile, context.Resources, sprites.GetValueOrDefault(name));
        }
    }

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
