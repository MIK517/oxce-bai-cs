using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Runtime.ExceptionServices;
using Oxce.Core.Compatibility;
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
    /// <param name="resources">Each mod's offset and each surface set's count of shared frames.</param>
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
        var context = new PresentationLinkContext(catalog, files, diagnostics) { Resources = resources, ManaEnabled = manaEnabled, Warn = message => ImageWarning?.Invoke(message) };
        foreach (var family in PresentationFamilyLinks.Registered) family.Link(context, target);
        Interfaces = target.Interfaces ?? FrozenDictionary<string, RuntimeInterface>.Empty;
        Palettes = target.Palettes ?? FrozenDictionary<string, RuntimePalette>.Empty;
        Constants = target.Constants ?? PresentationConstants.Default;
        InterfaceSounds = target.InterfaceSounds ?? RuntimeInterfaceSounds.Default;
        _fonts = target.Fonts ?? new(FrozenDictionary<string, RuntimeFont>.Empty);
        _surfaces = target.Surfaces ?? (static _ => null);
        _surfaceSets = target.SurfaceSets!;
        // TFTD's palettes are read again for them, so not before a battle asks.
        _transparencies = new(() => RuntimeTransparencyTable.Load(
            RuntimeTransparencyTable.Compose(source.Transparencies, resources?.ModOffsets ?? FrozenDictionary<string, int>.Empty),
            [.. RuntimePalettes.LoadTftdBattlescape(context.ReadFile).Select(static palette => palette.Value)], Palettes));
        _files = files;
        _resources = resources;
        _soundDefinitions = catalog.ResourceConfigSoundDefinitions;
        _music = catalog.Music;
        _disableUnderwaterSounds = source.DisableUnderwaterSounds;
        (HasUnitResponses, UnitResponseChances) = (source.UnitResponses.Enabled, source.UnitResponses.Frequencies);
        HasSoundDefinitions = catalog.ResourceConfigSoundDefinitions.Rules.Count != 0;
        RefusedRules = context.RefusedRules;
    }

    /// <summary>The content of no mod and no file: what a screen that draws with nothing of the game's is shown with.</summary>
    public static RuntimePresentationContent Empty { get; } = new(PresentationRuleCatalog.Empty(), files: null);

    private readonly VirtualFileCatalog? _files;
    private readonly ResolvedResourceCatalog? _resources;
    private readonly TypedRuleSection<SoundDefinitionRule> _soundDefinitions;
    private readonly TypedRuleSection<MusicRule> _music;
    private readonly bool _disableUnderwaterSounds;
    private readonly Lazy<FrozenDictionary<string, RuntimeFont>> _fonts;
    private readonly Func<string, RuntimeImage?> _surfaces;
    private readonly RuntimeSurfaceSetLoader _surfaceSets;
    private readonly ConcurrentDictionary<(string Name, bool HairBleach), Lazy<RuntimeSurfaceSet?>> _loadedSets = new();
    private readonly Lazy<IReadOnlyList<Lazy<RuntimeTransparencyTable>>> _transparencies;

    /// <summary>Told of a folder's image that cannot be read and is left out, when a set is first asked for; the application gives it its log.</summary>
    public Action<string>? ImageWarning { get; set; }

    /// <summary>Mod::getEnableUnitResponseSounds: the units answer the player.</summary>
    public bool HasUnitResponses { get; }

    /// <summary><c>Mod::UNIT_RESPONSE_SOUNDS_FREQUENCY</c>: the chance in percent of each of a unit's responses (<see cref="RuntimeUnitResponses"/>).</summary>
    public IReadOnlyList<int> UnitResponseChances { get; }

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

    /// <summary>
    /// The sound sets of <c>Mod::loadVanillaResources</c> and the mods' <c>extraSounds</c> over them, by the option <c>preferredSound</c>. No sound is decoded.
    /// </summary>
    /// <param name="options">The user options.</param>
    /// <param name="diagnostics">Told of a set of the game's without its file and of a file that is damaged.</param>
    public RuntimeSoundSets LoadSoundSets(UserOptions options, IDiagnosticSink? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        return RuntimeSoundSets.Load(_files, _resources, _soundDefinitions.Rules, (RuntimeSoundFormat)options.GetInt("preferredSound"), _disableUnderwaterSounds,
            diagnostics ?? NullDiagnosticSink.Instance);
    }

    /// <summary><see cref="RuntimeSoundSets.BattleSet"/>, which a game without sounds logs its cues by too.</summary>
    /// <param name="depth">The battle's depth, 0 on the surface.</param>
    public string BattleSoundSet(int depth) => RuntimeSoundSets.BattleSet(depth, _disableUnderwaterSounds);

    /// <summary>The files of the <c>musics</c> rules' tracks in the order of the lookup, by the option <c>preferredMusic</c>, and without AdLib if <c>audioBitDepth</c> is not 16. No track is opened.</summary>
    /// <param name="options">The user options.</param>
    /// <param name="diagnostics">Told of files that are passed over.</param>
    public RuntimeMusicTracks LoadMusicTracks(UserOptions options, IDiagnosticSink? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        return RuntimeMusicTracks.Load(_files, _music.Rules, (RuntimeMusicFormat)options.GetInt("preferredMusic"), options.GetInt("audioBitDepth") == 16, diagnostics ?? NullDiagnosticSink.Instance);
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

    /// <summary>The sounds of <c>GEO.CAT</c> in the <c>constants</c> section, in their mod's range.</summary>
    public RuntimeInterfaceSounds InterfaceSounds { get; }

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
    /// Mod::getSurface with <c>error</c>: a window background, a panel or another surface of <c>Mod::_surfaces</c>, built on first use (<see cref="RuntimeSurfaceCatalog"/>). An unknown name is the reference's missing-rule
    /// exception, a surface whose game file the reference opens by name (<c>INTERWIN.DAT</c>, <c>TAC00.SCR</c>) the file map's
    /// (ADR 0049).
    /// </summary>
    public RuntimeImage GetSurface(string name) => _surfaces(name) ?? throw RuntimeSurfaces.SpriteNotFound(name);

    /// <summary>Mod::getSurface without <c>error</c>: null for an image that neither the game nor a mod has.</summary>
    public RuntimeImage? FindSurface(string name) => _surfaces(name);

    /// <summary>
    /// Mod::getSurfaceSet with <c>error</c>: a set of the game's or the mods' sprites, loaded on first use. An unknown name is the
    /// reference's missing-rule exception.
    /// </summary>
    /// <param name="name">The set.</param>
    /// <param name="hairBleach">The option <c>battleHairBleach</c>, on unless the player turned it off; only the soldiers' sheets differ, and any other set is loaded once.</param>
    public RuntimeSurfaceSet GetSurfaceSet(string name, bool hairBleach = true) => FindSurfaceSet(name, hairBleach) ?? throw RuntimeSurfaces.SetNotFound(name);

    /// <summary>Mod::getSurfaceSet without <c>error</c>: null for a set that neither the game nor a mod has.</summary>
    public RuntimeSurfaceSet? FindSurfaceSet(string name, bool hairBleach = true) =>
        _loadedSets.GetOrAdd((name, hairBleach && RuntimeHairBleach.Changes(name)), key => new Lazy<RuntimeSurfaceSet?>(() => _surfaceSets.Load(key.Name, key.HairBleach))).Value;

    /// <summary>
    /// What the reference needs of the game's and the mods' images before its main menu, so that a missing or broken one stops the
    /// start: the files that <c>Mod::loadVanillaResources</c> opens by name, and all of what <c>Mod::modResources</c> asks for, which
    /// <c>lazyLoadResources</c> does not put off. A build without the game's files does not call it (ADR 0049).
    /// </summary>
    public void RequireGameResources()
    {
        _surfaceSets.RequireGameFiles(FileExists);
        foreach (var name in SurfacesOfTheStart) GetSurface(name);
        var images = SetsOfTheStart.Select(name => GetSurfaceSet(name)).SelectMany(static set => set.Indexes.Select(index => (set, index)));
        try
        {
            Parallel.ForEach(images, AllCores, static image => image.set.Find(image.index));
        }
        catch (AggregateException error)
        {
            ExceptionDispatchInfo.Throw(error.InnerExceptions[0]);
        }
    }

    private static readonly ParallelOptions AllCores = new() { TaskScheduler = new WaiterRunsTaskScheduler() };
    private static readonly string[] SurfacesOfTheStart = ["GEOBORD.SCR", "ALTGEOBORD.SCR", "BACK07.SCR", "ALTBACK07.SCR", "BACK06.SCR", "UNIBORD.PCK"];
    private static readonly string[] SetsOfTheStart = ["HANDOB.PCK", "FLOOROB.PCK", "BIGOBS.PCK"];

    /// <summary>MapDataSet::loadData's sprites of a terrain's data set. They are read at each call: whoever draws the battle keeps them while it lasts.</summary>
    public RuntimeSurfaceSet LoadTerrainSet(string dataSet) => _surfaceSets.LoadTerrain(dataSet);

    /// <summary>MapDataSet::loadData's objects of a terrain's data set, as the drawing reads them; <paramref name="patch"/> is the rules' <c>MCDPatches</c> entry for it.</summary>
    internal IReadOnlyList<RuntimeTerrainObject> LoadTerrainObjects(string dataSet, RuntimeMcdPatch? patch) => _surfaceSets.LoadTerrainObjects(dataSet, patch);

    /// <summary>Mod::getLUTs at a battle's depth, made on first use; null at a depth without one, where no vapour is drawn.</summary>
    public RuntimeTransparencyTable? FindTransparencies(int depth) =>
        depth >= 0 && depth < _transparencies.Value.Count ? _transparencies.Value[depth].Value : null;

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

    /// <summary>The resolved resources, for the mods' offsets in a surface set.</summary>
    public ResolvedResourceCatalog? Resources { get; init; }

    /// <summary>The <c>mana</c> section's <c>enabled</c>.</summary>
    public bool ManaEnabled { get; init; }

    /// <summary>Told of an image that is left out.</summary>
    public Action<string>? Warn { get; init; }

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

    /// <summary>Mod::loadSoundOffset into <c>GEO.CAT</c>; an index of a mod that is not loaded, below -1 or past its mod's size is refused.</summary>
    public int Sound(string family, string id, RuleIndexReference sound)
    {
        if (Resources is null) return sound.Index;
        try
        {
            return RuntimeItemPresentation.GeoSound(sound, Resources);
        }
        catch (InvalidDataException error)
        {
            Refuse(family, id, error.Message);
            return RuntimeInterfaceSounds.None;
        }
    }

    /// <summary>Mod::loadSoundOffset into <c>BATTLE.CAT</c> for a list; an index of a mod that is not loaded refuses it.</summary>
    public IReadOnlyList<int> BattleSounds(string family, string id, IReadOnlyList<RuleIndexReference> sounds)
    {
        if (Resources is null) return Array.AsReadOnly(sounds.Select(static sound => sound.Index).ToArray());
        try
        {
            return RuntimeItemPresentation.Sounds(sounds, Resources);
        }
        catch (InvalidDataException error)
        {
            Refuse(family, id, error.Message);
            return [];
        }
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
    public RuntimeInterfaceSounds? InterfaceSounds { get; set; }
    public Lazy<FrozenDictionary<string, RuntimeFont>>? Fonts { get; set; }
    public Func<string, RuntimeImage?>? Surfaces { get; set; }
    public RuntimeSurfaceSetLoader? SurfaceSets { get; set; }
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

        public void Link(PresentationLinkContext context, PresentationLinkTarget target)
        {
            target.Constants = context.Catalog.Special.Constants;
            var special = context.Catalog.Special;
            target.InterfaceSounds = RuntimeInterfaceSounds.Of(target.Constants, context.BattleSounds(Family, "startDogfightSound", special.DogfightStartSounds),
                context.BattleSounds(Family, "selectBaseSound", special.BaseSelectSounds), (key, sound) => context.Sound(Family, key, sound));
        }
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
            target.SurfaceSets = new RuntimeSurfaceSetLoader(context.ReadFile, context.ListFiles, sprites, context.Resources,
                context.Files?.ValidationMode ?? InputValidationMode.Strict, context.Warn);
        }
    }

    private sealed class InterfaceFamilyLink : IPresentationFamilyLink
    {
        public string Family => "interfaces";

        public void Link(PresentationLinkContext context, PresentationLinkTarget target) =>
            target.Interfaces = context.Catalog.Interfaces.Rules.ToFrozenDictionary(static rule => rule.Id,
                rule => new RuntimeInterface(rule.Id, rule.Value, rule.Value.Sound is { } sound ? context.Sound(Family, rule.Id, sound) : RuntimeInterfaceSounds.None), StringComparer.Ordinal);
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
