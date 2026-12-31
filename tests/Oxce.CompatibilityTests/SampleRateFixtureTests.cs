using Oxce.Engine.Audio;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The speed of files at the option <c>portOriginalSampleSpeed</c> (ADR 0057) against the reference's own <c>SDL.dll</c> and <c>SDL_mixer.dll</c>: what <c>SDL_BuildAudioCVT</c> makes of a rate, and how many frames
/// <c>Mix_LoadWAV_RW</c> makes of a sound.
/// </summary>
public sealed class SampleRateFixtureTests
{
    [Fact]
    public void AFilesSpeedIsTheOneThatSdlGivesIt()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("sample-rate");
        var frames = oracle.RootElement.GetProperty("frames").GetInt32();
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "rows"))
        {
            var (output, rate, channels) = (row.GetProperty("output").GetInt32(), row.GetProperty("rate").GetInt32(), row.GetProperty("channels").GetInt32());
            var expected = row.GetProperty("soundFrames").GetInt32();
            // The ratio is the bytes', which the second channel of a mono sound doubles.
            Assert.Equal(expected, frames * row.GetProperty("lengthRatio").GetDouble() * channels / 2);
            Assert.Equal((output, rate, output * (double)frames / expected), (output, rate, OriginalSampleSpeed.RateOf(rate, output)));

            using var mixer = new ManagedAudioMixer(output);
            var samples = Enumerable.Repeat((short)1000, frames * channels).ToArray();
            using var playback = mixer.Play(new PcmAudioClip(samples, rate, channels), new AudioPlaybackOptions(AudioBus.Effects, OriginalSpeed: true));
            var mixed = new short[(expected + 100) * 2];
            mixer.Mix(mixed);
            Assert.Equal((output, rate, channels, expected * 2), (output, rate, channels, mixed.Count(static sample => sample == 1000)));
        }
    }
}
