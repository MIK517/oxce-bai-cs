using Oxce.Core.Diagnostics;
using Oxce.Formats.Audio;

namespace Oxce.Engine.Audio;

/// <summary>The music (<c>Music.cpp</c>): one track at a time, opened beside the loop and decoded ahead of the device by a thread of its own.</summary>
public sealed partial class AudioService
{
    public const string TrackFailedCode = "OXCE-UI-0005";

    private readonly Action<StreamedAudio> _decode;
    // All that are not looked at yet; only the one of _opening is still wanted.
    private readonly List<(LoggedCue Cue, Task<StreamedAudio?> Load)> _openings = [];
    // Those whose files may still be open.
    private readonly List<StreamedAudio> _ending = [];
    private LoggedCue? _opening;
    private bool _openingPaused;
    private (string Name, StreamedAudio Audio, IAudioPlayback Playback)? _track;
    private long _endedEmptyBuffers;

    /// <summary>Whether a track plays, also one that is paused or unheard.</summary>
    public bool IsMusicPlaying => _track is { } track && track.Playback.IsPlaying;

    /// <summary>How many of the device's buffers were not filled with music, since its decoder was late.</summary>
    public long EmptyMusicBuffers => _endedEmptyBuffers + (_track?.Audio.EmptyBuffers ?? 0);

    /// <summary>The tracks that are over and whose files may still be open.</summary>
    public int EndingTracks => _ending.Count;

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
        DropOpening(AudioCueOutcome.Dropped);
        (_opening, _openingPaused) = (cue, false);
        _openings.Add((cue, Task.Factory.StartNew(() => OpenTrack(open, loop), CancellationToken.None, TaskCreationOptions.DenyChildAttach, _scheduler)));
    }

    /// <summary><c>Music::stop</c>, also of a track that is not open yet.</summary>
    public void StopMusic()
    {
        var cue = Log(new LoggedCue(AudioCueKind.Stop, "", 0, AudioBus.Music, 0));
        cue.Outcome = Mute ? AudioCueOutcome.Muted : AudioCueOutcome.Played;
        DropOpening(AudioCueOutcome.Dropped);
        EndTrack();
    }

    /// <summary><c>Music::pause</c>, which the reference never calls: the track stands still, and so does one that is being opened. One that is asked for later is not paused.</summary>
    public void PauseMusic() => HoldMusic(true);

    /// <summary><c>Music::resume</c>.</summary>
    public void ResumeMusic() => HoldMusic(false);

    private void HoldMusic(bool paused)
    {
        _openingPaused = paused;
        _track?.Playback.SetPaused(paused);
    }

    private static void DecodeOnItsOwnThread(StreamedAudio audio) => new Thread(audio.Run) { IsBackground = true, Name = "Music decoder" }.Start();

    // With its first piece, so that it starts at once and a file that is damaged there counts as one that does not open.
    private static StreamedAudio? OpenTrack(Func<PcmAudioSource?> open, bool loop)
    {
        if (open() is not { } source) return null;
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
        if (audio.Failure is not { } error) return audio;
        audio.Stop();
        throw new InvalidDataException(error.Message, error);
    }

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
                cue.Outcome = Begin(cue.Set, load);
            }
            else
            {
                CloseUnheard(load);
            }
        }
        if (_track is { } track && !track.Playback.IsPlaying) EndTrack();
        _ending.RemoveAll(static audio => audio.IsClosed);
    }

    private AudioCueOutcome Begin(string name, Task<StreamedAudio?> load)
    {
        if (load.Exception is { } error)
        {
            Tell(name, "cannot be played", error.InnerException!);
            return AudioCueOutcome.NotDecodable;
        }
        if (load.Result is not { } audio) return AudioCueOutcome.Missing;
        if (audio is { Ended: true, DecodedFrames: 0 })
        {
            Close(audio);
            return AudioCueOutcome.Silent;
        }
        EndTrack();
        var playback = Output.PlayStream(audio, AudioBus.Music);
        if (!playback.Started)
        {
            Close(audio);
            return AudioCueOutcome.Dropped;
        }
        if (_openingPaused) playback.SetPaused(true);
        _track = (name, audio, playback);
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

    private void CloseUnheard(Task<StreamedAudio?> load)
    {
        // Its failure is nobody's any more, but it has to be looked at.
        if (load.Exception is null && load.Result is { } audio) Close(audio);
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
}
