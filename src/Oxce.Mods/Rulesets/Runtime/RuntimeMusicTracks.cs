using System.Collections.Frozen;
using Oxce.Core.Diagnostics;
using Oxce.Mods.Files;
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
public sealed record RuntimeMusicSource(RuntimeMusicFormat Format, VirtualFileEntry File);

/// <summary>
/// <c>Mod::_musics</c> before anything is opened (ADR 0057, "The lookup goes on until a track opens"): the files that each track of the <c>musics</c> rules has, in the order in which <c>Mod::loadExtraResources</c> tries them. A track
/// without any is not here.
/// </summary>
public sealed class RuntimeMusicTracks
{
    // The priority of Mod::loadExtraResources behind the preferred format, with loadMusic's extensions. AdLib, GM CAT and MIDI follow, once they have a source.
    private static readonly (RuntimeMusicFormat Format, string Extension)[] Priority =
        [(RuntimeMusicFormat.Flac, ".flac"), (RuntimeMusicFormat.Ogg, ".ogg"), (RuntimeMusicFormat.Mp3, ".mp3"), (RuntimeMusicFormat.Mod, ".mod"), (RuntimeMusicFormat.Wave, ".wav")];

    private readonly FrozenDictionary<string, IReadOnlyList<RuntimeMusicSource>> _tracks;

    private RuntimeMusicTracks(Dictionary<string, IReadOnlyList<RuntimeMusicSource>> tracks)
    {
        _tracks = tracks.ToFrozenDictionary(StringComparer.Ordinal);
        Names = [.. tracks.Keys.Order(StringComparer.Ordinal)];
    }

    /// <summary>The tracks in the order of <c>std::map</c>.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>A track's files, the one to try first at the start; none for a track that is not here.</summary>
    public IReadOnlyList<RuntimeMusicSource> SourcesOf(string track) => _tracks.GetValueOrDefault(track, []);

    internal static RuntimeMusicTracks Load(VirtualFileCatalog? files, IReadOnlyList<TypedRule<MusicRule>> rules, RuntimeMusicFormat preferred, IDiagnosticSink diagnostics)
    {
        var tracks = new Dictionary<string, IReadOnlyList<RuntimeMusicSource>>(StringComparer.Ordinal);
        if (files is null) return new RuntimeMusicTracks(tracks);
        // FileMap::getVFolderContents: the names in the folder itself, in lower case.
        var names = files.List("SOUND").ToHashSet(StringComparer.Ordinal);
        // MUSIC_AUTO is a step of its own there, without an extension.
        var first = Priority.Where(step => step.Format == preferred);
        if (preferred == RuntimeMusicFormat.Automatic) first = [(RuntimeMusicFormat.Automatic, "")];
        (RuntimeMusicFormat Format, string Extension)[] order = [.. first.Concat(Priority).Distinct()];
        foreach (var rule in rules)
        {
            var sources = new List<RuntimeMusicSource>();
            foreach (var (format, extension) in order)
            {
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
        return new RuntimeMusicTracks(tracks);
    }
}
