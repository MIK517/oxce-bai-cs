using Oxce.Core.Diagnostics;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Resources;

namespace Oxce.Engine.Audio;

/// <summary>
/// The client's audio service (ADR 0057): the screens name sounds, it finds, decodes and plays them on the buses of <c>Game::initAudio</c>'s channels and logs each cue with what became of it. A sound that is not decoded yet is
/// loaded beside the loop and starts at the first <see cref="Update"/> after it is ready. All members belong to the thread of the application's loop.
/// </summary>
public sealed partial class AudioService : IDisposable
{
    public const string DeviceLostCode = "OXCE-UI-0003";
    public const string LoadFailedCode = "OXCE-UI-0004";

    /// <summary>How many cues the log keeps.</summary>
    public const int DefaultLoggedCues = 1024;

    /// <summary>The set of the interface's and the geoscape's sounds.</summary>
    public const string GeoscapeSet = "GEO.CAT";

    // Mix_HaltChannel(-1): every channel but the music, which is none.
    private static readonly AudioBus[] SoundBuses = [AudioBus.Effects, AudioBus.UserInterface, AudioBus.Ambient, AudioBus.UnitResponse];

    private readonly Func<IAudioDevice?> _open;
    private readonly IDiagnosticSink _diagnostics;
    private readonly Func<int, int> _random;
    private readonly int _loggedCues;
    private readonly TaskScheduler _scheduler;
    private readonly Queue<LoggedCue> _log = new();
    private readonly List<WaitingCue> _waiting = [];
    private readonly Dictionary<(string Set, int Index), Task<SoundLookup>> _loads = [];
    // Also those of content that is gone.
    private readonly List<Task> _running = [];
    private IAudioDevice? _device;
    private SoundLibrary? _library;
    private MusicLibrary? _music;
    private RuntimeInterfaceSounds _sounds = RuntimeInterfaceSounds.Default;
    // SDL_mixer's channels start at the maximum.
    private int _soundVolume = AudioVolumeCurve.MaximumSetting;
    private int _musicVolume = AudioVolumeCurve.MaximumSetting;
    private int _interfaceVolume = AudioVolumeCurve.MaximumSetting;
    private int _ambiencePercent = 100;
    private bool _background;
    // Whether the ambience was asked to be repeated since it was last stopped.
    private bool _loopsAmbience;
    private bool _disposed;

    /// <param name="open">Opens the device with the options of the moment, at once and at each <see cref="Reopen"/>; null when there is none, which it has logged.</param>
    /// <param name="diagnostics">Told of a device that is lost.</param>
    /// <param name="random">A number from 0 to below its argument, for the choices that are the client's own (<c>RNG::seedless</c>).</param>
    /// <param name="loggedCues">How many cues the log keeps.</param>
    /// <param name="loads">Runs the loads of the sounds and the openings of the tracks beside the loop; null for the thread pool, which the loop's thread is none of.</param>
    /// <param name="decode">Has <see cref="StreamedAudio.Run"/> called beside the loop for a track that starts; null for a thread of its own.</param>
    public AudioService(Func<IAudioDevice?> open, IDiagnosticSink? diagnostics = null, Func<int, int>? random = null, int loggedCues = DefaultLoggedCues, TaskScheduler? loads = null, Action<StreamedAudio>? decode = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(loggedCues, 1);
        _open = open ?? throw new ArgumentNullException(nameof(open));
        _diagnostics = diagnostics ?? NullDiagnosticSink.Instance;
        _random = random ?? Random.Shared.Next;
        _loggedCues = loggedCues;
        _scheduler = loads ?? TaskScheduler.Default;
        _decode = decode ?? DecodeOnItsOwnThread;
        OpenDevice();
    }

    /// <summary><c>Options::mute</c>: no device could be opened, or it was lost. It stays so for the process.</summary>
    public bool Mute { get; private set; }

    /// <summary><c>Options::StereoSound</c>: whether a sound's angle counts.</summary>
    public bool Stereo { get; set; } = true;

    /// <summary>
    /// The port's own <c>portOriginalSampleSpeed</c>: whether the files of sounds and tracks are heard as fast as in the reference. It counts for what starts from now on.
    /// </summary>
    public bool OriginalSpeed { get; set; }

    /// <summary><c>Options::currentSound</c>: the edition whose sound files were found.</summary>
    public RuntimeSoundFormat SoundFormat => _library?.Sets.Format ?? RuntimeSoundFormat.Automatic;

    /// <summary>How many cues were logged since the service was made, also those that the log has dropped.</summary>
    public long CuesLogged { get; private set; }

    /// <summary>The last cues, the oldest first.</summary>
    public IReadOnlyList<AudioCue> Cues => [.. _log.Select(static cue => cue.ToCue())];

    /// <summary>
    /// <c>SavedBattleGame::getAmbientVolume</c> of the open battle, by which the sound volume is multiplied for the ambience; null without a battle, when it is halved. It counts at once.
    /// </summary>
    public double? AmbientVolume
    {
        get;
        set
        {
            field = value;
            ApplyVolumes();
        }
    }

    /// <summary>The sounds of <see cref="GeoscapeSet"/> that the rules of the loaded content name.</summary>
    public RuntimeInterfaceSounds Named => _sounds;

    /// <summary>Whether a sound is still being read, also one of content that is gone.</summary>
    public bool IsLoading => _running.Exists(static load => !load.IsCompleted);

    /// <summary>What the callback of the device that is open now has cost; null without one.</summary>
    public AudioCallbackCost? CallbackCost => _device?.CallbackCost;

    private IAudioOutput Output => _device?.Output ?? NullAudioOutput.Instance;

    /// <summary>The sounds and the music of the loaded content; null when it was loaded without any, as there is no device.</summary>
    public void SetContent(SoundLibrary? library, RuntimeInterfaceSounds sounds, MusicLibrary? music = null)
    {
        DropContent();
        _library = library;
        _sounds = sounds ?? throw new ArgumentNullException(nameof(sounds));
        _music = music;
    }

    /// <summary>The content is gone, and with it the cues that wait for a sound. What plays goes on until <see cref="StopSounds"/> and <see cref="StopMusic"/>.</summary>
    public void DropContent()
    {
        foreach (var waiting in _waiting) waiting.Cue.Outcome = AudioCueOutcome.Dropped;
        _waiting.Clear();
        _loads.Clear();
        DropOpening(AudioCueOutcome.Dropped);
        // Mod's own, and the next content is another one.
        (_playingMusic, _openedMusic, CurrentTrack) = ("", "", "");
        _music = null;
        _library = null;
        _sounds = RuntimeInterfaceSounds.Default;
        AmbientVolume = null;
    }

    /// <summary><c>StartState::init</c> at a restart: the device is opened again with the options as they are now, but a game that is mute stays so.</summary>
    public void Reopen()
    {
        if (Mute) return;
        DropOpening(AudioCueOutcome.Dropped);
        EndTrack();
        _device?.Dispose();
        OpenDevice();
    }

    /// <summary><c>Game::setVolume</c>, each from 0 to 128: a greater one is the maximum, and a negative one changes nothing.</summary>
    /// <param name="sound">The sounds'.</param>
    /// <param name="music">The music's.</param>
    /// <param name="userInterface">The interface's.</param>
    /// <param name="ambiencePercent">The port's own: how much of its volume in the reference an ambience has, from 0 to 100.</param>
    public void SetVolumes(int sound, int music, int userInterface, int ambiencePercent = 100)
    {
        _ambiencePercent = Math.Clamp(ambiencePercent, 0, 100);
        if (sound >= 0) _soundVolume = Math.Min(sound, AudioVolumeCurve.MaximumSetting);
        if (music >= 0) _musicVolume = Math.Min(music, AudioVolumeCurve.MaximumSetting);
        if (userInterface >= 0) _interfaceVolume = Math.Min(userInterface, AudioVolumeCurve.MaximumSetting);
        ApplyVolumes();
    }

    /// <summary><c>backgroundMute</c>: nothing is heard while the window is minimised or without the focus.</summary>
    public void SetBackground(bool background)
    {
        _background = background;
        ApplyVolumes();
    }

    /// <summary><c>Sound::play</c>: on a free effect voice, else not at all.</summary>
    /// <param name="set">The sound set.</param>
    /// <param name="index">The sound's index in it.</param>
    /// <param name="angle">The direction in degrees: 90 right, 270 left.</param>
    /// <param name="wanted">Whether who asked is still there, for a sound that has to be loaded first.</param>
    public void Play(string set, int index, int angle = 0, Func<bool>? wanted = null) => Start(AudioCueKind.Sound, set, index, AudioBus.Effects, angle, wanted);

    /// <summary>One of several sounds, on a free effect voice; none for an empty list or an entry that is none. The choice is the client's own, where the reference takes one from the game's stream.</summary>
    public void PlayOneOf(string set, IReadOnlyList<int> indices, Func<bool>? wanted = null)
    {
        ArgumentNullException.ThrowIfNull(indices);
        if (indices.Count != 0 && OneOf(indices) is var index && index != RuntimeInterfaceSounds.None) Play(set, index, 0, wanted);
    }

    /// <summary><c>play(Mix_GroupAvailable(0))</c>: on one of the interface's two voices, else on a free effect voice.</summary>
    public void PlayInterface(string set, int index, Func<bool>? wanted = null) => Start(AudioCueKind.Sound, set, index, AudioBus.UserInterface, 0, wanted);

    /// <summary><c>TextButton::soundPress</c>. It is heard also when the button has closed its screen before the sound was ready.</summary>
    public void PlayButtonPress() => PlayInterface(_sounds.ButtonPress, null);

    /// <summary>One of <c>Window::soundPopup</c>.</summary>
    public void PlayWindowPopup(Func<bool>? wanted = null)
    {
        if (_sounds.WindowPopup.Count != 0) PlayInterface(OneOf(_sounds.WindowPopup), wanted);
    }

    /// <summary>The audio page's sample of the sound volume (<c>Mod::UFO_FIRE</c>).</summary>
    public void PlaySoundSample(Func<bool>? wanted = null) => Play(GeoscapeSet, _sounds.UfoFire, 0, wanted);

    /// <summary>A unit's response, <c>play(4)</c>, unless another is heard.</summary>
    public void PlayResponse(string set, int index, Func<bool>? wanted = null) => Start(AudioCueKind.Sound, set, index, AudioBus.UnitResponse, 0, wanted);

    /// <summary>A random ambience, <c>play(3)</c>: it takes the place of what plays there, the loop too.</summary>
    public void PlayAmbience(string set, int index, Func<bool>? wanted = null) => Start(AudioCueKind.Sound, set, index, AudioBus.Ambient, 0, wanted);

    /// <summary><c>Sound::loop</c>: the ambience repeated, unless its channel is in use.</summary>
    public void LoopAmbience(string set, int index, Func<bool>? wanted = null)
    {
        _loopsAmbience = true;
        Start(AudioCueKind.Loop, set, index, AudioBus.Ambient, 0, wanted);
    }

    /// <summary><c>Sound::stopLoop</c>.</summary>
    public void StopAmbience()
    {
        _loopsAmbience = false;
        Stop(AudioBus.Ambient);
    }

    /// <summary>
    /// The battle is left: its end, a load over it and its abandoning stop the ambience of a battle that has a repeated one (<c>getAmbientSound() != Mod::NO_SOUND</c>); a random one is heard to its end. A battle that goes on
    /// all the same asks for its ambience again.
    /// </summary>
    public void LeaveBattle()
    {
        if (_loopsAmbience) StopAmbience();
        AmbientVolume = null;
    }

    /// <summary><c>Sound::stop</c>: every sound, not the music.</summary>
    public void StopSounds()
    {
        _loopsAmbience = false;
        Stop(null);
    }

    /// <summary>Once in each pass of the loop: the cues whose sounds are ready start in the order they were asked for, and a device that has stopped working is given up.</summary>
    public void Update()
    {
        if (_device is { HasFailed: true })
        {
            _diagnostics.Report(new DiagnosticEvent(DeviceLostCode, DiagnosticSeverity.Warning, "The sound device stopped working, audio disabled."));
            _device.Dispose();
            _device = null;
            Mute = true;
            foreach (var waiting in _waiting) waiting.Cue.Outcome = AudioCueOutcome.Muted;
            _waiting.Clear();
            DropOpening(AudioCueOutcome.Muted);
            EndTrack();
        }
        UpdateMusic();
        // An entry that is left alone here would hold its samples outside the cache's bound.
        if (_waiting.Count == 0 && _running.Count == 0 && _loads.Count == 0) return;
        for (var index = 0; index < _waiting.Count;)
        {
            var (cue, wanted, load) = _waiting[index];
            var gone = wanted?.Invoke() == false;
            if (!gone && !load.IsCompleted)
            {
                index++;
                continue;
            }
            _waiting.RemoveAt(index);
            if (gone) cue.Outcome = AudioCueOutcome.Dropped;
            else Begin(cue, Result(cue, load));
        }
        foreach (var (key, load) in _loads)
        {
            // One that became ready since the loop above keeps its entry, so that no later cue starts before those that wait for it.
            if (load.IsCompleted && !_waiting.Exists(waiting => waiting.Load == load)) _loads.Remove(key);
        }
        _running.RemoveAll(static load => load.IsCompleted);
    }

    /// <summary>Closes the device and waits for the sounds that are being read and for the tracks' files to be closed.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DropContent();
        EndTrack();
        _device?.Dispose();
        _device = null;
        Mute = true;
        foreach (var load in _running) load.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult();
        _running.Clear();
        CloseTracks();
    }

    private void OpenDevice()
    {
        _device = _open();
        Mute = _device is null;
        ApplyVolumes();
    }

    private void ApplyVolumes()
    {
        // Whole steps of the mixer, as Mix_Volume takes them.
        var sound = _background ? 0 : AudioVolumeCurve.ToLegacyMixerVolume(_soundVolume);
        var ambience = AmbientVolume is { } factor ? (int)Math.Clamp(sound * factor, -1, AudioVolumeCurve.MaximumSetting) : sound / 2;
        Set(AudioBus.Effects, sound);
        Set(AudioBus.UnitResponse, sound);
        // Mix_Volume(-1) has set every channel before, and a negative volume only asks for the channel's.
        // The port's own factor is no step of the mixer, so that a low volume has more than a few.
        Output.SetBusGain(AudioBus.Ambient, (ambience < 0 ? sound : ambience) * _ambiencePercent / (100.0 * AudioVolumeCurve.MaximumSetting));
        Set(AudioBus.UserInterface, _background ? 0 : AudioVolumeCurve.ToLegacyMixerVolume(_interfaceVolume));
        SetMusicGain(_track is { Audio.HasOwnVolume: true });
        if (_track is { Audio.HasOwnVolume: true }) HoldTrack();

        void Set(AudioBus bus, int volume) => Output.SetBusGain(bus, volume / (double)AudioVolumeCurve.MaximumSetting);
    }

    private int OneOf(IReadOnlyList<int> indices) => indices[_random(indices.Count)];

    private void PlayInterface(int index, Func<bool>? wanted)
    {
        // Mod::NO_SOUND, whose sound no set has.
        if (index != RuntimeInterfaceSounds.None) PlayInterface(GeoscapeSet, index, wanted);
    }

    private void Start(AudioCueKind kind, string set, int index, AudioBus bus, int angle, Func<bool>? wanted)
    {
        ArgumentNullException.ThrowIfNull(set);
        var cue = Log(new LoggedCue(kind, set, index, bus, angle));
        if (Mute || _library is not { } library)
        {
            cue.Outcome = AudioCueOutcome.Muted;
            return;
        }
        // The callers' Mix_Playing(3) and Mix_Playing(4), which a sound still being loaded counts for too.
        if ((kind == AudioCueKind.Loop || bus == AudioBus.UnitResponse) && (Output.IsBusPlaying(bus) || _waiting.Exists(waiting => waiting.Cue.Bus == bus)))
        {
            cue.Outcome = AudioCueOutcome.Dropped;
            return;
        }
        if (bus == AudioBus.Ambient) DropWaiting(bus);
        // One that is still in the table has cues before this one that wait for it, though it may be ready by now.
        if (!_loads.TryGetValue((set, index), out var load))
        {
            if (library.TryGetLoaded(set, index, out var sound))
            {
                Begin(cue, sound);
                return;
            }
            load = Task.Factory.StartNew(() => library.Load(set, index), CancellationToken.None, TaskCreationOptions.DenyChildAttach, _scheduler);
            _loads.Add((set, index), load);
            _running.Add(load);
        }
        _waiting.Add(new WaitingCue(cue, wanted, load));
    }

    private SoundLookup Result(LoggedCue cue, Task<SoundLookup> load)
    {
        if (load.Exception is not { } error) return load.Result;
        // What the library does not expect of a file: the game goes on without the sound.
        _diagnostics.Report(new DiagnosticEvent(LoadFailedCode, DiagnosticSeverity.Warning, $"Sound {cue.Index} in {cue.Set} cannot be loaded: {error.InnerException!.Message}"));
        return new SoundLookup(SoundStatus.NotDecodable);
    }

    private void Begin(LoggedCue cue, SoundLookup sound)
    {
        cue.Outcome = sound.Status switch
        {
            SoundStatus.Missing => AudioCueOutcome.Missing,
            SoundStatus.NotDecodable => AudioCueOutcome.NotDecodable,
            SoundStatus.Ready when sound.Audio is { FrameCount: > 0 } audio => Send(audio),
            _ => AudioCueOutcome.Silent,
        };

        AudioCueOutcome Send(Formats.Audio.PcmAudioData audio)
        {
            var options = new AudioPlaybackOptions(cue.Bus!.Value, cue.Kind == AudioCueKind.Loop ? -1 : 0, Pan: Stereo ? PanOf(cue.Angle) : 0, OriginalSpeed: OriginalSpeed);
            return Output.Play(PcmAudioClip.Over(audio.Samples, audio.SampleRate, audio.Channels), options).Started ? AudioCueOutcome.Played : AudioCueOutcome.Dropped;
        }
    }

    /// <summary>
    /// The pan of <c>Mix_SetPosition</c>'s angle (SDL_mixer 1.2, <c>set_amplitudes</c> for two channels): a sound at a side is taken from the other side's channel in steps of 255, wholly at 89 to 90 degrees; one behind counts as one before.
    /// </summary>
    internal static float PanOf(int angle)
    {
        angle = (angle % 360 + 360) % 360;
        return angle switch
        {
            < 90 => Step(angle) / 255f,
            < 180 => (255 - Step(angle - 90)) / 255f,
            < 270 => -Step(angle - 180) / 255f,
            _ => -(255 - Step(angle - 270)) / 255f,
        };

        static int Step(int degrees) => (int)(255.0 * (degrees / 89.0));
    }

    private void Stop(AudioBus? bus)
    {
        var cue = Log(new LoggedCue(AudioCueKind.Stop, "", 0, bus, 0));
        cue.Outcome = Mute ? AudioCueOutcome.Muted : AudioCueOutcome.Played;
        DropWaiting(bus);
        if (bus is { } one) Output.StopBus(one);
        else foreach (var each in SoundBuses) Output.StopBus(each);
    }

    // The reference would have played them, and the stop or the next one ended them.
    private void DropWaiting(AudioBus? bus) => _waiting.RemoveAll(waiting =>
    {
        if (bus is not null && waiting.Cue.Bus != bus) return false;
        waiting.Cue.Outcome = AudioCueOutcome.Dropped;
        return true;
    });

    private LoggedCue Log(LoggedCue cue)
    {
        if (_log.Count == _loggedCues) _log.Dequeue();
        _log.Enqueue(cue);
        CuesLogged++;
        return cue;
    }

    private sealed class LoggedCue(AudioCueKind kind, string set, int index, AudioBus? bus, int angle)
    {
        public AudioCueKind Kind => kind;
        public string Set => set;
        public int Index => index;
        public AudioBus? Bus => bus;
        public int Angle => angle;
        public AudioCueOutcome Outcome { get; set; }
        // Whether it is a name's, for which a track is drawn.
        public bool Named { get; init; }
        // Whether it is a track of the content that the player chose.
        public bool Chosen { get; init; }
        // Whether it took the place of a name that was still being opened, so that this name has not been played.
        public bool ReplacesNamed { get; set; }
        public string? Track { get; set; }

        public AudioCue ToCue() => new(kind, set, index, bus, angle, Outcome, Track);
    }

    private readonly record struct WaitingCue(LoggedCue Cue, Func<bool>? Wanted, Task<SoundLookup> Load);
}
