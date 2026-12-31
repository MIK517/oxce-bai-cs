namespace Oxce.Engine.Audio;

public sealed class ManagedAudioMixer : IAudioOutput, IAudioSampleSource
{
    public const int DefaultMaximumEffectVoices = 11;

    /// <summary>The channels of the group 0 of <c>Game::initAudio</c>.</summary>
    public const int InterfaceVoices = 2;

    private readonly object _sync = new();
    private readonly List<Voice> _voices = [];
    private readonly double[] _busGains = Enumerable.Repeat(1d, Enum.GetValues<AudioBus>().Length).ToArray();
    private readonly int _maximumEffectVoices;
    private bool _paused;
    private bool _disposed;

    public ManagedAudioMixer(
        int sampleRate,
        int maximumEffectVoices = DefaultMaximumEffectVoices)
    {
        if (sampleRate is < 1 or > 384_000)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(maximumEffectVoices);
        SampleRate = sampleRate;
        _maximumEffectVoices = maximumEffectVoices;
    }

    public int SampleRate { get; }

    public int Channels => 2;

    public bool IsAvailable
    {
        get
        {
            lock (_sync)
            {
                return !_disposed;
            }
        }
    }

    public void SetBusGain(AudioBus bus, double gain)
    {
        ValidateBus(bus);
        if (!double.IsFinite(gain) || gain is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(gain));
        }

        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _busGains[(int)bus] = gain;
        }
    }

    public bool IsBusPlaying(AudioBus bus)
    {
        ValidateBus(bus);
        lock (_sync)
        {
            return !_disposed && _voices.Any(voice => voice.Playing && voice.Options.Bus == bus);
        }
    }

    public void StopBus(AudioBus bus)
    {
        ValidateBus(bus);
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            HaltBus(bus);
            RemoveStoppedVoices();
        }
    }

    public IAudioPlayback Play(PcmAudioClip clip, AudioPlaybackOptions options)
    {
        ArgumentNullException.ThrowIfNull(clip);
        options.Validate();
        return Start(clip, null, options);
    }

    public IAudioPlayback PlayStream(StreamedAudio audio, AudioBus bus, bool originalSpeed = false)
    {
        ArgumentNullException.ThrowIfNull(audio);
        ValidateBus(bus);
        return Start(null, audio, new AudioPlaybackOptions(bus, Gain: audio.Scale, OriginalSpeed: originalSpeed && !audio.IsSynthesized));
    }

    public void Mix(Span<short> destination)
    {
        if (destination.Length % Channels != 0)
        {
            throw new ArgumentException("Mixer destination must contain whole stereo frames.", nameof(destination));
        }

        destination.Clear();
        lock (_sync)
        {
            if (_disposed || _paused)
            {
                return;
            }

            foreach (var voice in _voices)
            {
                voice.RanEmpty = false;
            }

            var frameCount = destination.Length / Channels;
            for (var frame = 0; frame < frameCount; frame++)
            {
                long mixedLeft = 0;
                long mixedRight = 0;
                for (var voiceIndex = 0; voiceIndex < _voices.Count; voiceIndex++)
                {
                    var voice = _voices[voiceIndex];
                    if (!voice.Playing || voice.Paused || !TryReadFrame(voice, out var sourceLeft, out var sourceRight))
                    {
                        continue;
                    }

                    var gain = _busGains[(int)voice.Options.Bus] * voice.Options.Gain;
                    var leftGain = gain * (voice.Options.Pan > 0 ? 1 - voice.Options.Pan : 1);
                    var rightGain = gain * (voice.Options.Pan < 0 ? 1 + voice.Options.Pan : 1);
                    // Limited before the others are added, as only a track that is louder than its samples needs.
                    mixedLeft += Math.Clamp((int)(sourceLeft * leftGain), short.MinValue, short.MaxValue);
                    mixedRight += Math.Clamp((int)(sourceRight * rightGain), short.MinValue, short.MaxValue);

                    Advance(voice);
                }

                destination[frame * Channels] = (short)Math.Clamp(mixedLeft, short.MinValue, short.MaxValue);
                destination[frame * Channels + 1] = (short)Math.Clamp(mixedRight, short.MinValue, short.MaxValue);
            }

            RemoveStoppedVoices();
        }
    }

    public void PauseAll()
    {
        lock (_sync)
        {
            if (!_disposed)
            {
                _paused = true;
            }
        }
    }

    public void ResumeAll()
    {
        lock (_sync)
        {
            if (!_disposed)
            {
                _paused = false;
            }
        }
    }

    public void StopAll()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            foreach (var voice in _voices)
            {
                voice.Playing = false;
            }

            _voices.Clear();
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            foreach (var voice in _voices)
            {
                voice.Playing = false;
            }

            _voices.Clear();
            _disposed = true;
        }
    }

    private ManagedAudioPlayback Start(PcmAudioClip? clip, StreamedAudio? stream, AudioPlaybackOptions options)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!PrepareBusForVoice(ref options))
            {
                return new ManagedAudioPlayback(this, Voice.Stopped);
            }

            var rate = clip?.SampleRate ?? stream!.SampleRate;
            var voice = new Voice(clip, stream, options, options.OriginalSpeed ? OriginalSampleSpeed.RateOf(rate, SampleRate) : rate);
            _voices.Add(voice);
            return new ManagedAudioPlayback(this, voice);
        }
    }

    private bool PrepareBusForVoice(ref AudioPlaybackOptions options)
    {
        switch (options.Bus)
        {
            case AudioBus.Effects:
                return CountPlaying(AudioBus.Effects) < _maximumEffectVoices;
            case AudioBus.UserInterface:
                if (CountPlaying(AudioBus.UserInterface) < InterfaceVoices)
                {
                    return true;
                }

                // Mix_GroupAvailable answers -1 for a full group, which Mix_PlayChannel takes for any free channel: an effect's, with its volume.
                options = options with { Bus = AudioBus.Effects };
                return CountPlaying(AudioBus.Effects) < _maximumEffectVoices;
            case AudioBus.Ambient:
            case AudioBus.UnitResponse:
            case AudioBus.Music:
                HaltBus(options.Bus);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(options));
        }

        RemoveStoppedVoices();
        return true;
    }

    private int CountPlaying(AudioBus bus)
    {
        var count = 0;
        foreach (var voice in _voices)
        {
            if (voice.Playing && voice.Options.Bus == bus)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>The frame at the voice's position; false when its track is not decoded that far, or when it is over.</summary>
    private bool TryReadFrame(Voice voice, out int left, out int right)
    {
        if (voice.Stream is not { } stream)
        {
            var clip = voice.Clip!;
            ReadFrame(clip.Samples.Span.Slice((int)(voice.SourcePhase / SampleRate) * clip.Channels, clip.Channels), out left, out right);
            return true;
        }

        (left, right) = (0, 0);
        if (!StreamReaches(voice, stream))
        {
            // The position stays, so nothing of the track is lost.
            if (voice.Playing && !voice.RanEmpty)
            {
                voice.RanEmpty = true;
                stream.CountEmptyBuffer();
            }

            return false;
        }

        ReadFrame(stream.Frame((int)(voice.SourcePhase / SampleRate)), out left, out right);
        return true;
    }

    /// <summary>The same steps through the source's frames for a clip and for a track.</summary>
    private void Advance(Voice voice)
    {
        if (voice.Stream is not { } stream)
        {
            voice.SourcePhase += voice.SourceRate;
            NormalizePosition(voice, voice.Clip!);
            return;
        }

        voice.SourcePhase += voice.SourceRate;
        var passed = (int)Math.Min(voice.SourcePhase / SampleRate, stream.AvailableFrames);
        if (passed != 0)
        {
            stream.Release(passed);
            voice.SourcePhase -= (long)passed * SampleRate;
        }

        StreamReaches(voice, stream);
    }

    /// <summary>Whether the track is decoded up to the voice's position. A voice behind the track's end is over.</summary>
    private bool StreamReaches(Voice voice, StreamedAudio stream)
    {
        // The end before the frames: those that came with it are seen then.
        var ended = stream.Ended;
        if (voice.SourcePhase / SampleRate < stream.AvailableFrames)
        {
            return true;
        }

        if (ended)
        {
            voice.Playing = false;
        }

        return false;
    }

    private void NormalizePosition(Voice voice, PcmAudioClip clip)
    {
        var cycleLength = checked((long)clip.FrameCount * SampleRate);
        if (voice.SourcePhase < cycleLength)
        {
            return;
        }

        var crossings = voice.SourcePhase / cycleLength;
        if (voice.RemainingLoops >= 0)
        {
            if (crossings > voice.RemainingLoops)
            {
                voice.Playing = false;
                return;
            }

            voice.RemainingLoops -= checked((int)crossings);
        }

        voice.SourcePhase %= cycleLength;
    }

    private static void ReadFrame(ReadOnlySpan<short> frame, out int left, out int right)
    {
        var channels = frame.Length;
        if (channels == 1)
        {
            left = frame[0];
            right = left;
        }
        else if (channels == 2)
        {
            left = frame[0];
            right = frame[1];
        }
        else
        {
            var sum = 0;
            for (var channel = 0; channel < channels; channel++)
            {
                sum += frame[channel];
            }

            left = sum / channels;
            right = left;
        }
    }

    private void HaltBus(AudioBus bus)
    {
        foreach (var voice in _voices)
        {
            if (voice.Options.Bus == bus)
            {
                voice.Playing = false;
            }
        }
    }

    private bool IsVoicePlaying(Voice voice)
    {
        lock (_sync)
        {
            return !_disposed && voice.Playing;
        }
    }

    private void PauseVoice(Voice voice, bool paused)
    {
        lock (_sync)
        {
            voice.Paused = paused;
        }
    }

    private void HaltVoice(Voice voice)
    {
        lock (_sync)
        {
            voice.Playing = false;
            RemoveStoppedVoices();
        }
    }

    private void RemoveStoppedVoices()
    {
        for (var index = _voices.Count - 1; index >= 0; index--)
        {
            if (!_voices[index].Playing)
            {
                _voices.RemoveAt(index);
            }
        }
    }

    private static void ValidateBus(AudioBus bus)
    {
        if (!Enum.IsDefined(bus))
        {
            throw new ArgumentOutOfRangeException(nameof(bus));
        }
    }

    private sealed class Voice
    {
        internal static Voice Stopped { get; } = new();

        private Voice()
        {
            Playing = false;
        }

        /// <summary>One of a clip or of a track.</summary>
        internal Voice(PcmAudioClip? clip, StreamedAudio? stream, AudioPlaybackOptions options, int sourceRate)
        {
            SourceRate = sourceRate;
            Clip = clip;
            Stream = stream;
            Options = options;
            RemainingLoops = options.LoopCount;
            Playing = true;
        }

        internal PcmAudioClip? Clip { get; }

        internal StreamedAudio? Stream { get; }

        internal AudioPlaybackOptions Options { get; }

        /// <summary>How many frames of the source are heard in a second.</summary>
        internal int SourceRate { get; }

        /// <summary>The position in the clip, or from the track's next frame on, in frames times the output's rate.</summary>
        internal long SourcePhase { get; set; }

        internal int RemainingLoops { get; set; }

        internal bool Playing { get; set; }

        internal bool Paused { get; set; }

        /// <summary>Whether the track was late already in this buffer of the device.</summary>
        internal bool RanEmpty { get; set; }
    }

    private sealed class ManagedAudioPlayback : IAudioPlayback
    {
        private readonly ManagedAudioMixer _owner;
        private readonly Voice _voice;
        private bool _disposed;

        internal ManagedAudioPlayback(ManagedAudioMixer owner, Voice voice)
        {
            _owner = owner;
            _voice = voice;
        }

        public bool Started => _voice != Voice.Stopped;

        public bool IsPlaying => !_disposed && _owner.IsVoicePlaying(_voice);

        public void SetPaused(bool paused)
        {
            // The stopped voice is every output's.
            if (!_disposed && Started)
            {
                _owner.PauseVoice(_voice, paused);
            }
        }

        public void Halt()
        {
            if (!_disposed)
            {
                _owner.HaltVoice(_voice);
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _owner.HaltVoice(_voice);
            _disposed = true;
        }
    }
}
