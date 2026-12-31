using System.Runtime.ExceptionServices;
using Oxce.Core.Diagnostics;
using Oxce.Formats.Audio;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Resources;

namespace Oxce.Engine.Audio;

/// <summary>The music (<c>Music.cpp</c>): one track at a time, opened beside the loop and decoded ahead of the device by a thread of its own.</summary>
public sealed partial class AudioService
{
    public const string TrackFailedCode = "OXCE-UI-0005";

    private readonly Action<StreamedAudio> _decode;
    // All that are not looked at yet; only the one of _opening is still wanted.
    private readonly List<(LoggedCue Cue, Task<OpenedTrack?> Load)> _openings = [];
    // Those whose files may still be open.
    private readonly List<StreamedAudio> _ending = [];
    private LoggedCue? _opening;
    // Mod::_playingMusic, the last name asked for that has a track, and the one before it that was opened.
    private string _playingMusic = "";
    private string _openedMusic = "";
    // The thread that decodes asks for it too.
    private volatile bool _musicAlwaysLoops;
    private (string Name, StreamedAudio Audio, IAudioPlayback Playback, RuntimeMusicFormat? Format)? _track;
    private long _endedEmptyBuffers;

    /// <summary>Whether a track plays, also one that is paused or unheard, and an AdLib track that is over: its last notes may still sound, and it may start again.</summary>
    public bool IsMusicPlaying => _track is { } track && track.Playback.IsPlaying;

    /// <summary><c>Options::musicAlwaysLoop</c>: <c>GMSTORY</c>, <c>GMWIN</c> and <c>GMLOSE</c> are repeated like all others, from the next track on, and an AdLib track that is over starts again, also the one that plays.</summary>
    public bool MusicAlwaysLoops
    {
        get => _musicAlwaysLoops;
        set => _musicAlwaysLoops = value;
    }

    /// <summary><c>Mod::getCurrentMusicTrack</c>: the last track that was opened for a name or as the player's choice, empty for none.</summary>
    public string CurrentTrack { get; private set; } = "";

    /// <summary><c>Mod::getMusicTrackList</c>: the tracks of the content that can be chosen, in order; none in a game that was mute when it was loaded.</summary>
    public IReadOnlyList<string> Tracks => _music?.Tracks ?? [];

    /// <summary><c>Mix_GetMusicType</c>: what the file of the track that plays really is; null without one.</summary>
    public RuntimeMusicFormat? MusicFormat => IsMusicPlaying ? _track!.Value.Format : null;

    /// <summary>The sound font of MIDI music and <c>GM.CAT</c>; null for none.</summary>
    public SoundFontFile? SoundFont => _music?.SoundFont;

    /// <summary>How many of the device's buffers were not filled with music, since its decoder was late.</summary>
    public long EmptyMusicBuffers => _endedEmptyBuffers + (_track?.Audio.EmptyBuffers ?? 0);

    /// <summary>The tracks that are over and whose files may still be open.</summary>
    public int EndingTracks => _ending.Count;

    /// <summary>
    /// <c>Mod::playMusic</c>: one of the content's tracks whose name has <paramref name="name"/> in it, unless this name was asked for last. A name without a track changes nothing. The track is drawn where it is opened, so
    /// that another one is drawn when it cannot be.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="number">The number of the one track that is wanted, 0 for any.</param>
    public void PlayMusic(string name, int number = 0)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (_playingMusic == name) return;
        var loop = MusicAlwaysLoops || name is not ("GMSTORY" or "GMWIN" or "GMLOSE");
        var cue = Log(new LoggedCue(loop ? AudioCueKind.LoopedTrack : AudioCueKind.Track, name, 0, AudioBus.Music, 0) { Named = true });
        if (Mute || _music is not { } library)
        {
            cue.Outcome = AudioCueOutcome.Muted;
            // Logged once, as in a game that is heard.
            _playingMusic = name;
            return;
        }
        if (library.Draw(name, number, static _ => 0) is null)
        {
            cue.Outcome = AudioCueOutcome.Missing;
            library.ReportMissing(name, number);
            return;
        }
        _playingMusic = name;
        Open(cue, () =>
        {
            while (library.Draw(name, number, _random) is { } track)
                if (library.Open(track, source => Prepare(source, loop, track), () => _musicAlwaysLoops) is { } opened) return opened;
            return null;
        });
    }

    /// <summary><c>Music::play</c>: a track from its beginning, in place of the one that plays. That one goes on until this one is open, and longer if it cannot be opened.</summary>
    /// <param name="name">The track's name for the log.</param>
    /// <param name="open">Opens the track, on another thread; null when there is none.</param>
    /// <param name="loop">Whether it is repeated for ever.</param>
    public void PlayMusic(string name, Func<PcmAudioSource?> open, bool loop = true)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(open);
        var cue = Log(new LoggedCue(loop ? AudioCueKind.LoopedTrack : AudioCueKind.Track, name, 0, AudioBus.Music, 0));
        if (Mute)
        {
            cue.Outcome = AudioCueOutcome.Muted;
            return;
        }
        Open(cue, () => open() is { } source ? Prepare(source, loop, "") : null);
    }

    /// <summary>A track that the player chose of <see cref="Tracks"/>, from its beginning and for ever, but one of AdLib, which starts again only by its own data or with <c>musicAlwaysLoop</c>. The name that was asked for last stays, so that asking for it again does not end the choice.</summary>
    public void PlayTrack(string track)
    {
        ArgumentNullException.ThrowIfNull(track);
        var cue = Log(new LoggedCue(AudioCueKind.LoopedTrack, track, 0, AudioBus.Music, 0) { Chosen = true });
        if (Mute || _music is not { } library)
        {
            cue.Outcome = AudioCueOutcome.Muted;
            return;
        }
        Open(cue, () => library.Open(track, source => Prepare(source, loop: true, track), () => _musicAlwaysLoops));
    }

    private void Open(LoggedCue cue, Func<OpenedTrack?> open)
    {
        cue.ReplacesNamed = !cue.Named && _opening is { Named: true } or { ReplacesNamed: true };
        DropOpening(AudioCueOutcome.Dropped);
        _opening = cue;
        _openings.Add((cue, Task.Factory.StartNew(open, CancellationToken.None, TaskCreationOptions.DenyChildAttach, _scheduler)));
    }

    /// <summary><c>Music::stop</c>, also of a track that is not open yet.</summary>
    public void StopMusic()
    {
        var cue = Log(new LoggedCue(AudioCueKind.Stop, "", 0, AudioBus.Music, 0));
        cue.Outcome = Mute ? AudioCueOutcome.Muted : AudioCueOutcome.Played;
        DropOpening(AudioCueOutcome.Dropped);
        EndTrack();
    }

    // Mix_VolumeMusic, in the mixer's whole steps.
    private int MusicSteps => _background ? 0 : AudioVolumeCurve.ToLegacyMixerVolume(_musicVolume);

    // AdlibMusic::player returns at once while the mixer's volume is 0, though it takes the option's own for its samples.
    private void HoldTrack()
    {
        if (_track is { Audio.HasOwnVolume: true } track) track.Playback.SetPaused(MusicSteps == 0);
    }

    private void SetMusicGain(bool ownVolume) =>
        Output.SetBusGain(AudioBus.Music, ownVolume && MusicSteps != 0 ? AudioVolumeCurve.ToGain(_musicVolume) : MusicSteps / (double)AudioVolumeCurve.MaximumSetting);

    private static void DecodeOnItsOwnThread(StreamedAudio audio) => new Thread(audio.Run) { IsBackground = true, Name = "Music decoder" }.Start();

    // With its first piece, so that it starts at once and a file that is damaged there counts as one that does not open.
    internal static OpenedTrack Prepare(PcmAudioSource source, bool loop, string track)
    {
        StreamedAudio audio;
        try
        {
            audio = new StreamedAudio(source, loop ? -1 : 0);
        }
        catch
        {
            source.Dispose();
            throw;
        }
        audio.Fill();
        if (audio.Failure is not { } error) return new OpenedTrack(audio, track, FormatOf(source));
        audio.Stop();
        // A lack of memory is no damage: the library would never try the file again.
        if (error is OutOfMemoryException) ExceptionDispatchInfo.Throw(error);
        throw new InvalidDataException(error.Message, error);
    }

    private static RuntimeMusicFormat? FormatOf(PcmAudioSource source) => source switch
    {
        WavePcmSource => RuntimeMusicFormat.Wave,
        VorbisSource => RuntimeMusicFormat.Ogg,
        Mp3Source => RuntimeMusicFormat.Mp3,
        FlacSource => RuntimeMusicFormat.Flac,
        OplSource => RuntimeMusicFormat.Adlib,
        // An entry of GM.CAT is MIDI to Mix_GetMusicType too.
        MidiSource => RuntimeMusicFormat.Midi,
        _ => null,
    };

    private void UpdateMusic()
    {
        for (var index = 0; index < _openings.Count;)
        {
            var (cue, load) = _openings[index];
            if (!load.IsCompleted)
            {
                index++;
                continue;
            }
            _openings.RemoveAt(index);
            if (cue == _opening)
            {
                _opening = null;
                cue.Outcome = Begin(cue, load);
                if (cue is { Chosen: true, Track: { } chosen }) CurrentTrack = chosen;
                // A name that has no track after all was never asked for, nor was one that made room for a track which cannot be opened.
                if (cue.Outcome is AudioCueOutcome.NotDecodable or AudioCueOutcome.Missing && (cue.Named || cue.ReplacesNamed)) _playingMusic = _openedMusic;
                else if (cue.Named) (_openedMusic, CurrentTrack) = (cue.Set, cue.Track!);
                // The name before is over with its music, though the one after it was never heard.
                else if (cue.ReplacesNamed) _openedMusic = _playingMusic;
            }
            else
            {
                CloseUnheard(load);
            }
        }
        if (_track is { } track && !track.Playback.IsPlaying) EndTrack();
        _ending.RemoveAll(static audio => audio.IsClosed);
    }

    private AudioCueOutcome Begin(LoggedCue cue, Task<OpenedTrack?> load)
    {
        if (load.Exception is { } error)
        {
            Tell(cue.Set, "cannot be played", error.InnerException!);
            return AudioCueOutcome.NotDecodable;
        }
        // The library has told of the files of a name's tracks.
        if (load.Result is not { } opened) return cue.Named || cue.Chosen ? AudioCueOutcome.NotDecodable : AudioCueOutcome.Missing;
        var audio = opened.Audio;
        if (cue.Named || cue.Chosen) cue.Track = opened.Track;
        // Also for one without samples: what it takes the place of is over (Music::play).
        EndTrack();
        if (audio is { Ended: true, DecodedFrames: 0 })
        {
            Close(audio);
            return AudioCueOutcome.Silent;
        }
        SetMusicGain(audio.HasOwnVolume);
        var playback = Output.PlayStream(audio, AudioBus.Music, OriginalSpeed);
        if (!playback.Started)
        {
            Close(audio);
            return AudioCueOutcome.Dropped;
        }
        _track = (opened.Track.Length == 0 ? cue.Set : opened.Track, audio, playback, opened.Format);
        HoldTrack();
        _decode(audio);
        return AudioCueOutcome.Played;
    }

    private void Tell(string name, string what, Exception error) =>
        _diagnostics.Report(new DiagnosticEvent(TrackFailedCode, DiagnosticSeverity.Warning, $"Music track {name} {what}: {error.Message}"));

    private void DropOpening(AudioCueOutcome outcome)
    {
        if (_opening is not { } cue) return;
        cue.Outcome = outcome;
        _opening = null;
    }

    private void EndTrack()
    {
        if (_track is not { } track) return;
        _track = null;
        // The voice first: the decoder's end would be an empty buffer to it.
        track.Playback.Halt();
        // Also when the damaged place was not reached yet.
        if (track.Audio.Failure is { } error) Tell(track.Name, "stopped", error);
        _endedEmptyBuffers += track.Audio.EmptyBuffers;
        Close(track.Audio);
    }

    private void Close(StreamedAudio audio)
    {
        audio.Stop();
        _ending.Add(audio);
    }

    private void CloseUnheard(Task<OpenedTrack?> load)
    {
        // Its failure is nobody's any more, but it has to be looked at.
        if (load.Exception is null && load.Result is { } opened) Close(opened.Audio);
    }

    /// <summary>The end of the service: every file is closed when it returns.</summary>
    private void CloseTracks()
    {
        foreach (var (_, load) in _openings)
        {
            ((Task)load).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult();
            CloseUnheard(load);
        }
        _openings.Clear();
        foreach (var audio in _ending) audio.WaitUntilClosed();
        _ending.Clear();
    }

    /// <param name="Audio">The track with its first piece.</param>
    /// <param name="Track">The track of the content; empty for one that the caller opened.</param>
    /// <param name="Format">What the file is; null for a source that is none.</param>
    internal sealed record OpenedTrack(StreamedAudio Audio, string Track, RuntimeMusicFormat? Format);
}
