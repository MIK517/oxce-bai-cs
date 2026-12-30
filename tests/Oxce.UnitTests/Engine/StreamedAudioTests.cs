using System.Diagnostics;
using Oxce.Engine.Audio;
using Oxce.Formats.Audio;
using Oxce.TestSupport;
using Xunit;
using static Oxce.UnitTests.Engine.MadeAudioSource;

namespace Oxce.UnitTests.Engine;

/// <summary>A track in the mixer, decoded ahead (ADR 0057). But for the tests of <see cref="StreamedAudio.Run"/> the test decodes itself, so nothing here depends on time.</summary>
[Collection(AllocationMeasurement.Name)]
public sealed class StreamedAudioTests
{
    private const int Piece = StreamedAudio.PieceFrames;

    [Theory]
    [InlineData(8_000, 8_000, 1, 10_000, 0)]
    // Its last frame is the last of a buffer, and it is over then.
    [InlineData(8_000, 8_000, 1, 666, 0)]
    // Whole pieces, whose end is only seen by the next one.
    [InlineData(8_000, 8_000, 2, 2 * Piece, 1)]
    [InlineData(22_050, 44_100, 2, 9_001, 2)]
    [InlineData(48_000, 44_100, 2, 9_001, 2)]
    [InlineData(44_100, 48_000, 6, 5_000, 1)]
    // Steps over several loops at once.
    [InlineData(384_000, 8_000, 1, 7, 4_000)]
    [InlineData(11_025, 44_100, 1, 1, 9_000)]
    public void ATrackSoundsAsTheClipOfItsSamplesDoesAlsoOverItsLoops(int sourceRate, int outputRate, int channels, int frames, int loops)
    {
        var samples = Ramp(frames * channels);
        using var clips = new ManagedAudioMixer(outputRate);
        using var tracks = new ManagedAudioMixer(outputRate);
        clips.SetBusGain(AudioBus.Music, 0.5);
        tracks.SetBusGain(AudioBus.Music, 0.5);
        using var clip = clips.Play(new PcmAudioClip(samples, sourceRate, channels), new AudioPlaybackOptions(AudioBus.Music, loops));
        var audio = new StreamedAudio(new MadeAudioSource(samples, sourceRate, channels), loops);
        using var track = tracks.PlayStream(audio, AudioBus.Music);
        var (expected, actual) = (new short[2 * 333], new short[2 * 333]);
        var buffers = 0;
        do
        {
            FillAll(audio);
            clips.Mix(expected);
            tracks.Mix(actual);
            Assert.Equal(expected, actual);
            Assert.Equal(clip.IsPlaying, track.IsPlaying);
            buffers++;
        }
        while (clip.IsPlaying);
        Assert.InRange(buffers, 1, 1_000);
        Assert.Equal(0, audio.EmptyBuffers);
        Assert.False(tracks.IsBusPlaying(AudioBus.Music));
        Assert.Equal(((long)frames * (loops + 1), null), (audio.DecodedFrames, audio.Failure));
    }

    [Fact]
    public void AnEndlessTrackRepeatsWithoutAGap()
    {
        var source = new MadeAudioSource(Ramp(3));
        var audio = new StreamedAudio(source, loopCount: -1);
        using var mixer = new ManagedAudioMixer(8_000);
        using var track = mixer.PlayStream(audio, AudioBus.Music);
        var heard = new List<short>();
        for (var round = 0; round < 10; round++)
        {
            FillAll(audio);
            heard.AddRange(Mix(mixer, 5_000));
        }
        Assert.Equal(Enumerable.Range(0, 50_000).Select(static index => (short)(index % 3 + 1)), heard);
        Assert.Equal((true, 0L, false), (track.IsPlaying, audio.EmptyBuffers, audio.Ended));
        // It is shorter than a piece, so it is read once.
        Assert.Equal(0, source.Rewinds);
    }

    [Fact]
    public void WhereTheDecoderIsLateThereIsSilenceThatIsCountedAndNothingIsLost()
    {
        var audio = new StreamedAudio(new MadeAudioSource(Ramp(Piece + 10)));
        using var mixer = new ManagedAudioMixer(8_000);
        using var track = mixer.PlayStream(audio, AudioBus.Music);
        // The wait for the first piece is not the decoder's being late.
        Assert.All(Mix(mixer, 100), static sample => Assert.Equal(0, sample));
        Assert.Equal((true, 0L), (track.IsPlaying, audio.EmptyBuffers));

        Assert.True(audio.Fill());
        Assert.Equal([.. Ramp(Piece), 0, 0, 0], Mix(mixer, Piece + 3));
        Assert.Equal((true, 1L), (track.IsPlaying, audio.EmptyBuffers));
        Mix(mixer, 50);
        Assert.Equal(2, audio.EmptyBuffers);

        Assert.False(audio.Fill());
        Assert.Equal([.. Ramp(Piece + 10)[Piece..], 0, 0], Mix(mixer, 12));
        // The end is none.
        Assert.Equal((false, 2L), (track.IsPlaying, audio.EmptyBuffers));
    }

    [Fact]
    public void OnlyWhatTheBufferHoldsIsDecodedAhead()
    {
        var source = new MadeAudioSource(Ramp(100_000));
        // 1.1 s are 8,800 frames, so three pieces.
        var audio = new StreamedAudio(source, bufferMilliseconds: 1_100);
        Assert.Equal(3 * Piece, audio.BufferFrames);
        Assert.Equal((true, true, true, false), (audio.Fill(), audio.Fill(), audio.Fill(), audio.Fill()));
        Assert.Equal(3, source.Reads);
        using var mixer = new ManagedAudioMixer(8_000);
        using var track = mixer.PlayStream(audio, AudioBus.Music);
        Mix(mixer, Piece - 1);
        Assert.False(audio.Fill());
        Mix(mixer, 1);
        Assert.Equal((true, false, 4), (audio.Fill(), audio.Fill(), source.Reads));
        Assert.Equal(Ramp(4 * Piece)[Piece..], Mix(mixer, 3 * Piece));
    }

    [Fact]
    public void ATrackHasLimitsAndTheBufferItsLeast()
    {
        Assert.Equal(2 * Piece, new StreamedAudio(new MadeAudioSource([1]), bufferMilliseconds: 1).BufferFrames);
        // 16,000 frames at the default of two seconds.
        Assert.Equal(4 * Piece, new StreamedAudio(new MadeAudioSource([1])).BufferFrames);
        foreach (var (rate, channels) in new[] { (0, 1), (PcmAudioSource.MaximumSampleRate + 1, 1), (8_000, 0), (8_000, PcmAudioSource.MaximumChannels + 1) })
            Assert.Throws<ArgumentOutOfRangeException>(() => new StreamedAudio(new MadeAudioSource([1], rate, channels)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StreamedAudio(new MadeAudioSource([1]), loopCount: -2));
    }

    [Fact]
    public void ATrackWithoutSamplesEndsAlsoWhenItIsEndless()
    {
        var source = new MadeAudioSource([]);
        var audio = new StreamedAudio(source, loopCount: -1);
        Assert.False(audio.Fill());
        Assert.Equal((true, 0L, 0, null), (audio.Ended, audio.DecodedFrames, source.Rewinds, audio.Failure));
        using var mixer = new ManagedAudioMixer(8_000);
        using var track = mixer.PlayStream(audio, AudioBus.Music);
        Mix(mixer, 1);
        Assert.False(track.IsPlaying);

        // One that has samples only the first time neither.
        var once = new StreamedAudio(new MadeAudioSource(Ramp(Piece + 3)) { OnlyOnce = true }, loopCount: -1);
        Assert.Equal((true, false), (once.Fill(), once.Fill()));
        Assert.Equal((true, Piece + 3L), (once.Ended, once.DecodedFrames));
    }

    [Fact]
    public void AnEndThatIsSeenAfterTheLastFrameIsNoEmptyBuffer()
    {
        var audio = new StreamedAudio(new MadeAudioSource(Ramp(Piece)));
        using var mixer = new ManagedAudioMixer(8_000);
        using var track = mixer.PlayStream(audio, AudioBus.Music);
        Assert.True(audio.Fill());
        Mix(mixer, Piece);
        Assert.True(track.IsPlaying);
        Assert.False(audio.Fill());
        Mix(mixer, 1);
        Assert.Equal((false, 0L), (track.IsPlaying, audio.EmptyBuffers));
    }

    [Fact]
    public void WhatWasDecodedBeforeADamagedPlaceIsHeard()
    {
        var source = new MadeAudioSource(Ramp(3 * Piece)) { FailAt = Piece + 5, FailOnce = true };
        var audio = new StreamedAudio(source, loopCount: -1);
        using var mixer = new ManagedAudioMixer(8_000);
        using var track = mixer.PlayStream(audio, AudioBus.Music);
        Assert.Equal((true, false, false), (audio.Fill(), audio.Fill(), audio.Fill()));
        // What would come after the damage is not wanted.
        Assert.Equal((2, (long)Piece), (source.Reads, audio.DecodedFrames));
        Assert.Equal(("damaged", true, true), (audio.Failure!.Message, audio.Ended, track.IsPlaying));
        Assert.Equal([.. Ramp(Piece), 0], Mix(mixer, Piece + 1));
        Assert.Equal((false, 0L), (track.IsPlaying, audio.EmptyBuffers));
    }

    [Fact]
    public void ASourceThatCannotStartAgainOrGivesHalfAFrameEndsTheTrack()
    {
        var audio = new StreamedAudio(new MadeAudioSource(Ramp(Piece + 7)) { FailRewind = true }, loopCount: 1);
        Assert.Equal((true, false), (audio.Fill(), audio.Fill()));
        // The first time was read before it.
        Assert.Equal((Piece + 7L, "gone"), (audio.DecodedFrames, audio.Failure!.Message));
        // Half a frame, fewer than none and more than there is room for.
        foreach (var source in new[] { new MadeAudioSource(Ramp(7), channels: 2), new MadeAudioSource(Ramp(7)) { Claims = -1 }, new MadeAudioSource(Ramp(7)) { Claims = Piece + 1 } })
        {
            var wrong = new StreamedAudio(source);
            Assert.False(wrong.Fill());
            Assert.IsType<InvalidDataException>(wrong.Failure);
            Assert.Equal(0, wrong.DecodedFrames);
        }
    }

    [Fact]
    public void APausedTrackStandsStillAndAnUnheardOneGoesOn()
    {
        var audio = new StreamedAudio(new MadeAudioSource(Ramp(100)));
        audio.Fill();
        using var mixer = new ManagedAudioMixer(8_000);
        using var track = mixer.PlayStream(audio, AudioBus.Music);
        Assert.Equal([1, 2], Mix(mixer, 2));
        track.SetPaused(true);
        Assert.Equal([0, 0, 0], Mix(mixer, 3));
        Assert.Equal((true, true, 0L), (track.IsPlaying, mixer.IsBusPlaying(AudioBus.Music), audio.EmptyBuffers));
        track.SetPaused(false);
        Assert.Equal([3, 4], Mix(mixer, 2));
        mixer.SetBusGain(AudioBus.Music, 0);
        Assert.Equal([0, 0], Mix(mixer, 2));
        mixer.SetBusGain(AudioBus.Music, 1);
        Assert.Equal([7], Mix(mixer, 1));

        // The next one takes the channel and is not paused.
        track.SetPaused(true);
        var next = new StreamedAudio(new MadeAudioSource([50, 51]));
        next.Fill();
        using var second = mixer.PlayStream(next, AudioBus.Music);
        Assert.Equal((false, true), (track.IsPlaying, second.IsPlaying));
        Assert.Equal([50], Mix(mixer, 1));
        second.Halt();
        Assert.Equal((false, 0), (second.IsPlaying, Mix(mixer, 1)[0]));
    }

    [Fact]
    public void ATrackThatFindsNoVoiceIsNotStartedAndNoOutputPlaysNone()
    {
        using var mixer = new ManagedAudioMixer(8_000, maximumEffectVoices: 0);
        using var full = mixer.PlayStream(new StreamedAudio(new MadeAudioSource([1])), AudioBus.Effects);
        full.SetPaused(true);
        Assert.Equal((false, false), (full.Started, full.IsPlaying));
        using var none = NullAudioOutput.Instance.PlayStream(new StreamedAudio(new MadeAudioSource([1])), AudioBus.Music);
        none.SetPaused(true);
        none.SetPaused(false);
        Assert.Equal((false, false), (none.Started, none.IsPlaying));
    }

    [Fact]
    public void TheDevicesCallbackAllocatesNothing()
    {
        var audio = new StreamedAudio(new MadeAudioSource(Ramp(2 * (Piece + 10)), 44_100, 2));
        using var mixer = new ManagedAudioMixer(48_000);
        using var track = mixer.PlayStream(audio, AudioBus.Music);
        audio.Fill();
        var buffer = new short[2 * 512];
        mixer.Mix(buffer);
        // Through the first piece into an empty buffer, then over the end.
        for (var part = 1; part >= 0; part--)
        {
            var before = AllocationMeasurement.Start();
            for (var round = 0; round < 10; round++) mixer.Mix(buffer);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.Equal((part == 1, true), (track.IsPlaying, audio.EmptyBuffers > 0));
            audio.Fill();
        }
    }

    [Fact]
    public void TheDevicesCallbackAllocatesNothingWithEveryVoiceInUseAndAsTheyEnd()
    {
        using var mixer = new ManagedAudioMixer(48_000);
        var clip = PcmAudioClip.Over(MadeAudioSource.Ramp(2 * 2_000), 11_025, 1);
        AudioBus[] buses = [.. Enumerable.Repeat(AudioBus.Effects, ManagedAudioMixer.DefaultMaximumEffectVoices), .. Enumerable.Repeat(AudioBus.UserInterface, ManagedAudioMixer.InterfaceVoices), AudioBus.Ambient, AudioBus.UnitResponse];
        var voices = Array.ConvertAll(buses, bus => mixer.Play(clip, new AudioPlaybackOptions(bus, LoopCount: bus == AudioBus.Ambient ? -1 : 0)));
        Assert.Equal((15, 15), (voices.Length, voices.Count(static voice => voice.IsPlaying)));
        var buffer = new short[2 * 512];
        mixer.Mix(buffer);
        var before = AllocationMeasurement.Start();
        // Over the end of all but the one that repeats.
        for (var round = 0; round < 60; round++) mixer.Mix(buffer);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(1, voices.Count(static voice => voice.IsPlaying));
    }

    [Fact]
    public void TheDecodersThreadFollowsTheReaderAndClosesTheSourceAtTheEnd()
    {
        var source = new MadeAudioSource(Ramp(20_000), 384_000);
        var audio = new StreamedAudio(source, bufferMilliseconds: 1);
        var decoder = new Thread(audio.Run) { IsBackground = true };
        using var mixer = new ManagedAudioMixer(384_000);
        using var track = mixer.PlayStream(audio, AudioBus.Music);
        decoder.Start();
        var heard = new List<short>();
        var since = Stopwatch.StartNew();
        while (track.IsPlaying)
        {
            WithinLimit.Check(since, "The track did not end.");
            // However late the decoder is, only silence is added, and no sample of the track is silent.
            heard.AddRange(Mix(mixer, 100).Where(static sample => sample != 0));
            Thread.Yield();
        }
        Assert.Equal(Ramp(20_000), heard);
        WithinLimit.Join(decoder, "The decoder's thread did not end.");
        Assert.Equal((true, 1, decoder.ManagedThreadId), (audio.IsClosed, source.Closed, source.ClosedBy));
        audio.Stop();
        WithinLimit.Run(audio.WaitUntilClosed, "The wait for a closed track did not end.");
        Assert.Equal(1, source.Closed);
    }

    [Fact]
    public void AStopEndsTheDecodersThreadBeforeTheSourceIsClosed()
    {
        using var reading = new ManualResetEventSlim();
        using var goOn = new ManualResetEventSlim();
        var source = new MadeAudioSource(Ramp(10));
        source.Reading = () =>
        {
            reading.Set();
            WithinLimit.Wait(goOn, "The test did not go on.");
        };
        var audio = new StreamedAudio(source, loopCount: -1);
        var decoder = new Thread(audio.Run) { IsBackground = true };
        decoder.Start();
        WithinLimit.Wait(reading, "The decoder's thread did not read.");
        // It neither waits for the piece in hand nor takes the source from under it.
        audio.Stop();
        Assert.Equal((false, 0), (audio.IsClosed, source.Closed));
        WithinLimit.RunBefore(audio.WaitUntilClosed, goOn.Set, "The source was not closed.");
        Assert.Equal((true, 1, decoder.ManagedThreadId, null), (audio.IsClosed, source.Closed, source.ClosedBy, audio.Failure));
        Assert.False(audio.Fill());
    }

    [Fact]
    public void ATrackThatIsStoppedBeforeItsThreadBeginsIsClosedAtOnce()
    {
        var source = new MadeAudioSource(Ramp(10));
        var audio = new StreamedAudio(source, loopCount: -1);
        audio.Stop();
        Assert.Equal((true, 1), (audio.IsClosed, source.Closed));
        Assert.False(audio.Fill());
        WithinLimit.Run(audio.Run, "The decoding of a stopped track did not end.");
        WithinLimit.Run(audio.WaitUntilClosed, "The wait for a closed track did not end.");
        Assert.Equal((0, 1), (source.Reads, source.Closed));
    }

    [Fact]
    public void AStopInTheMiddleOfAPieceDoesNotStartTheTrackAgain()
    {
        var source = new MadeAudioSource(Ramp(Piece + 1));
        var audio = new StreamedAudio(source, loopCount: -1);
        // The second piece reaches the end of the track.
        source.Reading = () =>
        {
            if (source.Reads == 2) audio.Stop();
        };
        WithinLimit.Run(audio.Run, "The decoding did not end.");
        Assert.Equal((2, 0, 1), (source.Reads, source.Rewinds, source.Closed));
    }

    [Fact]
    public void ASourceThatCannotBeClosedDoesNotThrowFromTheDecodersThreadNorFromAStop()
    {
        var source = new MadeAudioSource(Ramp(10)) { FailClose = true };
        var audio = new StreamedAudio(source);
        WithinLimit.Run(audio.Run, "The decoding did not end.");
        Assert.Equal((true, 1, "not closed"), (audio.IsClosed, source.Closed, audio.Failure?.Message));
        var stopped = new StreamedAudio(new MadeAudioSource(Ramp(10)) { FailClose = true });
        stopped.Stop();
        Assert.True(stopped.IsClosed);
    }

    [Fact]
    public void ATrackIsDecodedByOneThreadOnly()
    {
        var source = new MadeAudioSource(Ramp(10));
        var audio = new StreamedAudio(source);
        source.Reading = () =>
        {
            if (source.Reads == 1) audio.Run();
        };
        WithinLimit.Run(audio.Run, "The decoding did not end.");
        Assert.Equal((1, 1, 10L, null), (source.Reads, source.Closed, audio.DecodedFrames, audio.Failure));
    }

    /// <summary>Decodes until the buffer is full or the track over, which is no more than the buffer's pieces.</summary>
    private static void FillAll(StreamedAudio audio)
    {
        for (var pieces = 0; audio.Fill(); pieces++) Assert.True(pieces < audio.BufferFrames / Piece, "More is decoded than there is room for.");
    }

    /// <summary>The left side of the next frames.</summary>
    private static short[] Mix(ManagedAudioMixer mixer, int frames)
    {
        var buffer = new short[2 * frames];
        mixer.Mix(buffer);
        return [.. Enumerable.Range(0, frames).Select(index => buffer[2 * index])];
    }
}
