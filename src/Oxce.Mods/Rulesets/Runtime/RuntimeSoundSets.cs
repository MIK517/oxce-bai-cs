using System.Collections.Frozen;
using Oxce.Core.Compatibility;
using Oxce.Core.Diagnostics;
using Oxce.Formats.Audio;
using Oxce.Mods.Files;
using Oxce.Mods.Resources;
using Oxce.Mods.Rulesets.Presentation;

namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>Options.h's SoundFormat, by the values of the option <c>preferredSound</c>.</summary>
public enum RuntimeSoundFormat
{
    /// <summary>No preference; as the format found, that neither pair of files was looked for or there.</summary>
    Automatic,

    /// <summary>The Windows edition's files, <c>SAMPLE.CAT</c> and <c>SAMPLE2.CAT</c>.</summary>
    Version14,

    /// <summary>The DOS edition's files, <c>SOUND2.CAT</c> and <c>SOUND1.CAT</c>.</summary>
    Version10,
}

/// <summary>Where a sound of a set is read from: a file of its own, or an entry of a CAT file.</summary>
/// <param name="File">The file.</param>
/// <param name="CatEntry">The entry of the CAT file; null for a file of its own. A <c>soundDefs</c> rule may name one that the file does not have, whose sound is silent.</param>
/// <param name="Variant">How the raw samples of the CAT file are written.</param>
public sealed record RuntimeSoundSource(VirtualFileEntry File, int? CatEntry, XcomSoundVariant Variant);

/// <summary>
/// <c>Mod::_sounds</c>: the sound sets of the game (<c>Mod::loadVanillaResources</c>) with the mods' <c>extraSounds</c> over them (<c>ExtraSounds::loadSoundSet</c>), by the source of each sound. Nothing is decoded here
/// (ADR 0057).
/// </summary>
public sealed class RuntimeSoundSets
{
    private const string LandSet = "BATTLE.CAT";
    private const string UnderwaterSet = "BATTLE2.CAT";

    private static readonly string[] GameSets = ["GEO.CAT", LandSet, UnderwaterSet, "SAMPLE3.CAT", "INTRO.CAT"];

    private readonly FrozenDictionary<string, FrozenDictionary<int, RuntimeSoundSource>> _sets;
    private readonly bool _disableUnderwaterSounds;

    private RuntimeSoundSets(Dictionary<string, Dictionary<int, RuntimeSoundSource>> sets, RuntimeSoundFormat format, bool disableUnderwaterSounds, InputValidationMode validationMode)
    {
        _sets = sets.ToFrozenDictionary(static set => set.Key, static set => set.Value.ToFrozenDictionary(), StringComparer.Ordinal);
        _disableUnderwaterSounds = disableUnderwaterSounds;
        Format = format;
        ValidationMode = validationMode;
    }

    /// <summary>Options::currentSound: the edition whose files were found; <see cref="RuntimeSoundFormat.Automatic"/> with <c>soundDefs</c>.</summary>
    public RuntimeSoundFormat Format { get; }

    /// <summary>How strictly the CAT files are read.</summary>
    public InputValidationMode ValidationMode { get; }

    /// <summary>The names of the sets.</summary>
    public IEnumerable<string> Names => _sets.Keys;

    /// <summary>The indices of a set's sounds in order; none for a set that is not there.</summary>
    public IReadOnlyList<int> IndexesOf(string set) => _sets.TryGetValue(set, out var sounds) ? [.. sounds.Keys.Order()] : [];

    /// <summary>Mod::getSound: the source of a sound, or null for one that no set has.</summary>
    public RuntimeSoundSource? Find(string set, int index) => _sets.TryGetValue(set, out var sounds) && sounds.TryGetValue(index, out var sound) ? sound : null;

    /// <summary>Mod::getSoundByDepth: the set of a battle's sounds, which is another one under water unless the rules have <c>disableUnderwaterSounds</c>.</summary>
    /// <param name="depth">The battle's depth, 0 on the surface.</param>
    public string BattleSet(int depth) => BattleSet(depth, _disableUnderwaterSounds);

    internal static string BattleSet(int depth, bool disableUnderwaterSounds) => depth == 0 || disableUnderwaterSounds ? LandSet : UnderwaterSet;

    internal static RuntimeSoundSets Load(VirtualFileCatalog? files, ResolvedResourceCatalog? resources, IReadOnlyList<TypedRule<SoundDefinitionRule>> definitions,
        RuntimeSoundFormat preferred, bool disableUnderwaterSounds, IDiagnosticSink diagnostics)
    {
        var sets = GameSets.ToDictionary(static set => set, static _ => new Dictionary<int, RuntimeSoundSource>(), StringComparer.Ordinal);
        var format = RuntimeSoundFormat.Automatic;
        if (files is null) return new RuntimeSoundSets(sets, format, disableUnderwaterSounds, InputValidationMode.Strict);

        if (definitions.Count == 0)
        {
            foreach (var (set, windows, dos) in SharedResourceInputs.Sounds)
            {
                // The preferred edition's file first, then the Windows one's, then the DOS one's. The last set that is found tells the format.
                (string Path, RuntimeSoundFormat Format)[] candidates = preferred == RuntimeSoundFormat.Version10
                    ? [(dos, RuntimeSoundFormat.Version10), (windows, RuntimeSoundFormat.Version14)]
                    : [(windows, RuntimeSoundFormat.Version14), (dos, RuntimeSoundFormat.Version10)];
                var found = candidates.FirstOrDefault(candidate => files.TryGet(candidate.Path, out _));
                if (found.Path is not null)
                {
                    format = found.Format;
                    AddCat(set, found.Path);
                }
                // Also of a file that has no sounds.
                if (sets[set].Count == 0) diagnostics.Report(new DiagnosticEvent(ModDiagnosticCodes.MissingSound, DiagnosticSeverity.Error, $"{set} not found: {windows} or {dos} required"));
            }
        }
        else
        {
            foreach (var definition in definitions)
            {
                if (!sets.TryGetValue(definition.Id, out var sounds)) sets.Add(definition.Id, sounds = []);
                if (SharedResourceInputs.FindDefined(files, definition.Value) is not { } file)
                {
                    diagnostics.Report(new DiagnosticEvent(ModDiagnosticCodes.MissingSound, DiagnosticSeverity.Error, $"TFTD sound file not found: SOUND/{definition.Value.File}"));
                    continue;
                }
                // SoundSet::loadCatByIndex: the set's own indices run on, whatever the entries are.
                foreach (var entry in definition.Value.GetSoundList()) sounds[sounds.Count] = new RuntimeSoundSource(file, entry, XcomSoundVariant.Tftd);
            }
        }
        AddCat("INTRO.CAT", "SOUND/INTRO.CAT");
        AddCat("SAMPLE3.CAT", "SOUND/SAMPLE3.CAT");

        if (resources is not null)
        {
            // Not Descriptors, which would build every cell of the mods' sprite sheets.
            foreach (var (sound, _, _) in resources.DescriptorRuns)
            {
                if (sound is not { Kind: ResourceKind.Sound, OwnerSection: "extraSounds", RuntimeIndex: { } index }) continue;
                if (!sets.TryGetValue(sound.OwnerId, out var sounds)) sets.Add(sound.OwnerId, sounds = []);
                sounds[index] = new RuntimeSoundSource(files.GetRequired(sound.CanonicalPath), null, default);
            }
        }
        return new RuntimeSoundSets(sets, format, disableUnderwaterSounds, files.ValidationMode);

        // SoundSet::loadCat: every entry of the file, a silent one too.
        void AddCat(string set, string path)
        {
            if (!files.TryGet(path, out var file)) return;
            try
            {
                var count = SharedResourceInputs.ReadCatCount(file!, files.ValidationMode);
                for (var entry = 0; entry < count; entry++) sets[set][entry] = new RuntimeSoundSource(file!, entry, XcomSoundVariant.Ufo);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                diagnostics.Report(new DiagnosticEvent(ModDiagnosticCodes.UndecodableSound, DiagnosticSeverity.Error, $"The sounds of '{path}' cannot be read: {error.Message}"));
            }
        }
    }
}
