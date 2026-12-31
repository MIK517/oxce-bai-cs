using System.Collections.Frozen;
using Oxce.Core.Compatibility;
using Oxce.Core.Diagnostics;
using Oxce.Mods.Files;
using Oxce.Mods.Resources;
using Oxce.Mods.Rulesets.Presentation;

namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>Options.h's MusicFormat, by the values of the option <c>preferredMusic</c>.</summary>
public enum RuntimeMusicFormat
{
    /// <summary>No preference; as a track's format, a file whose rule names it with its extension.</summary>
    Automatic,
    Flac,
    Ogg,
    Mp3,

    /// <summary>A tracker module, which the port does not play (ADR 0052).</summary>
    Mod,
    Wave,

    /// <summary><c>ADLIB.CAT</c> and <c>AINTRO.CAT</c>.</summary>
    Adlib,

    /// <summary><c>GM.CAT</c>.</summary>
    GeneralMidi,
    Midi,
}

/// <summary>Where a track may be read from.</summary>
/// <param name="Format">The step of the lookup that found it. What the file really is, its content tells.</param>
/// <param name="File">The file.</param>
/// <param name="CatEntry">The entry of the CAT file; null for a file of its own.</param>
/// <param name="Normalization">The rule's <c>normalization</c>, which only AdLib uses.</param>
public sealed record RuntimeMusicSource(RuntimeMusicFormat Format, VirtualFileEntry File, int? CatEntry = null, float Normalization = 1);

/// <summary>
/// <c>Mod::_musics</c> before anything is opened (ADR 0057, "The lookup goes on until a track opens"): the files that each track of the <c>musics</c> rules has, in the order in which <c>Mod::loadExtraResources</c> tries them. A track
/// without any is not here.
/// </summary>
public sealed class RuntimeMusicTracks
{
    // The priority of Mod::loadExtraResources behind the preferred format, with loadMusic's extensions.
    private static readonly (RuntimeMusicFormat Format, string Extension)[] Priority =
        [(RuntimeMusicFormat.Flac, ".flac"), (RuntimeMusicFormat.Ogg, ".ogg"), (RuntimeMusicFormat.Mp3, ".mp3"), (RuntimeMusicFormat.Mod, ".mod"), (RuntimeMusicFormat.Wave, ".wav"),
            (RuntimeMusicFormat.Adlib, ""), (RuntimeMusicFormat.GeneralMidi, ""), (RuntimeMusicFormat.Midi, ".mid")];

    private readonly FrozenDictionary<string, IReadOnlyList<RuntimeMusicSource>> _tracks;

    private RuntimeMusicTracks(Dictionary<string, IReadOnlyList<RuntimeMusicSource>> tracks, InputValidationMode validationMode)
    {
        ValidationMode = validationMode;
        _tracks = tracks.ToFrozenDictionary(StringComparer.Ordinal);
        Names = [.. tracks.Keys.Order(StringComparer.Ordinal)];
    }

    /// <summary>The tracks in the order of <c>std::map</c>.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>How strictly the CAT files are read.</summary>
    public InputValidationMode ValidationMode { get; }

    /// <summary>A track's files, the one to try first at the start; none for a track that is not here.</summary>
    public IReadOnlyList<RuntimeMusicSource> SourcesOf(string track) => _tracks.GetValueOrDefault(track, []);

    internal static RuntimeMusicTracks Load(VirtualFileCatalog? files, IReadOnlyList<TypedRule<MusicRule>> rules, RuntimeMusicFormat preferred, bool playsAdlib, IDiagnosticSink diagnostics)
    {
        var tracks = new Dictionary<string, IReadOnlyList<RuntimeMusicSource>>(StringComparer.Ordinal);
        if (files is null) return new RuntimeMusicTracks(tracks, InputValidationMode.Strict);
        // FileMap::getVFolderContents: the names in the folder itself, in lower case.
        var names = files.List("SOUND").ToHashSet(StringComparer.Ordinal);
        // MUSIC_AUTO is a step of its own there, without an extension.
        var first = Priority.Where(step => step.Format == preferred);
        if (preferred == RuntimeMusicFormat.Automatic) first = [(RuntimeMusicFormat.Automatic, "")];
        (RuntimeMusicFormat Format, string Extension)[] order = [.. first.Concat(Priority).Distinct()];
        // The second file's tracks are counted on from the first one's, and without that one nobody looks for them.
        var adlib = playsAdlib ? CountEntries("adlib.cat") : null;
        var intro = adlib is null ? null : CountEntries("aintro.cat");
        var generalMidi = CountEntries("gm.cat");
        foreach (var rule in rules)
        {
            var sources = new List<RuntimeMusicSource>();
            foreach (var (format, extension) in order)
            {
                if (format == RuntimeMusicFormat.Adlib)
                {
                    if (FindAdlib(rule.Value.CatalogPosition) is var (file, entry)) sources.Add(new RuntimeMusicSource(format, file, entry, rule.Value.Normalization));
                    continue;
                }
                if (format == RuntimeMusicFormat.GeneralMidi)
                {
                    var position = rule.Value.CatalogPosition;
                    if (generalMidi is var (file, count) && position >= 0 && position < count) sources.Add(new RuntimeMusicSource(format, file, position));
                    continue;
                }
                var name = (rule.Value.ResolveName(rule.Id) + extension).ToLowerInvariant();
                if (!names.Contains(name)) continue;
                if (format == RuntimeMusicFormat.Mod)
                {
                    diagnostics.Report(new DiagnosticEvent(ModDiagnosticCodes.UndecodableMusic, DiagnosticSeverity.Warning, $"Music track {rule.Id}: 'SOUND/{name}' is passed over, since tracker modules are not played"));
                    continue;
                }
                sources.Add(new RuntimeMusicSource(format, files.GetRequired("SOUND/" + name)));
            }
            if (sources.Count != 0) tracks[rule.Id] = sources.AsReadOnly();
        }
        return new RuntimeMusicTracks(tracks, files.ValidationMode);

        (VirtualFileEntry File, int Entry)? FindAdlib(int position)
        {
            if (position < 0 || adlib is not { } first) return null;
            if (position < first.Count) return (first.File, position);
            return intro is { } second && position - first.Count < second.Count ? (second.File, position - first.Count) : null;
        }

        (VirtualFileEntry File, int Count)? CountEntries(string name)
        {
            if (!names.Contains(name)) return null;
            try
            {
                var file = files.GetRequired("SOUND/" + name);
                return (file, SharedResourceInputs.ReadCatCount(file, files.ValidationMode));
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                diagnostics.Report(new DiagnosticEvent(ModDiagnosticCodes.UndecodableMusic, DiagnosticSeverity.Warning, $"The music of 'SOUND/{name}' cannot be read: {error.Message}"));
                return null;
            }
        }
    }
}
