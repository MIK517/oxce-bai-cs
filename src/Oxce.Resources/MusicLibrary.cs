using System.Collections.Concurrent;
using Oxce.Core.Diagnostics;
using Oxce.Formats.Audio;
using Oxce.Mods;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Resources;

/// <summary>
/// The music of the loaded content (ADR 0057, "The lookup goes on until a track opens"): which tracks a name stands for, and a track's first file that opens. A file that does not is one diagnostic and never tried again, and a track
/// without any other is gone, as the reference never had it. Any thread may ask.
/// </summary>
public sealed class MusicLibrary
{
    private readonly RuntimeMusicTracks _tracks;
    private readonly IDiagnosticSink _diagnostics;
    private readonly ConcurrentDictionary<string, bool> _failed = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> _missing = new(StringComparer.Ordinal);

    public MusicLibrary(RuntimeMusicTracks tracks, IDiagnosticSink? diagnostics = null)
    {
        _tracks = tracks ?? throw new ArgumentNullException(nameof(tracks));
        _diagnostics = diagnostics ?? NullDiagnosticSink.Instance;
    }

    /// <summary><c>Mod::getMusicTrackList</c>: the tracks that have a file which is not known to be damaged, in order.</summary>
    public IReadOnlyList<string> Tracks => [.. _tracks.Names.Where(IsThere)];

    /// <summary><c>Mod::getRandomMusic</c>: one of the tracks whose name has <paramref name="name"/> in it; with a number <c>Mod::getMusic</c>'s track of that name and number. Null when there is none.</summary>
    /// <param name="name">The name that is asked for.</param>
    /// <param name="number">The track's number, 0 for any.</param>
    /// <param name="random">A number from 0 to below its argument.</param>
    public string? Draw(string name, int number, Func<int, int> random)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(random);
        if (number != 0) return IsThere(name + Number(number)) ? name + Number(number) : null;
        string[] tracks = [.. _tracks.Names.Where(track => track.Contains(name, StringComparison.Ordinal) && IsThere(track))];
        return tracks.Length == 0 ? null : tracks[random(tracks.Length)];
    }

    /// <summary>Tells once of a name that no track has.</summary>
    public void ReportMissing(string name, int number)
    {
        var track = number == 0 ? name : name + Number(number);
        if (_missing.TryAdd(track, true))
            _diagnostics.Report(new DiagnosticEvent(ModDiagnosticCodes.MissingMusic, DiagnosticSeverity.Warning, $"Music {track} has no file that can be played; AdLib, GM.CAT and MIDI music are not played yet (Phase 8 branch 5, S10 and S11)"));
    }

    /// <summary>The track by its first file that opens; null when none does, and the track is gone then.</summary>
    /// <param name="track">The track.</param>
    /// <param name="begin">Takes the source, which is its own from then on. What it throws of a file counts as a file that does not open.</param>
    public T? Open<T>(string track, Func<PcmAudioSource, T> begin) where T : class
    {
        ArgumentNullException.ThrowIfNull(begin);
        foreach (var source in _tracks.SourcesOf(track))
        {
            var path = source.File.CanonicalPath;
            if (_failed.ContainsKey(path)) continue;
            try
            {
                return begin(SoundFileCodec.OpenStream(source.File.OpenRead));
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or OverflowException)
            {
                if (_failed.TryAdd(path, true))
                    _diagnostics.Report(new DiagnosticEvent(ModDiagnosticCodes.UndecodableMusic, DiagnosticSeverity.Warning, $"Music track {track} ('{path}') cannot be played: {error.Message}"));
            }
        }
        return null;
    }

    private bool IsThere(string track) => _tracks.SourcesOf(track).Any(source => !_failed.ContainsKey(source.File.CanonicalPath));

    private static string Number(int number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
