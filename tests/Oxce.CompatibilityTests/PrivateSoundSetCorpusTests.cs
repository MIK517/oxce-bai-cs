using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Formats.Audio;
using Oxce.Mods.Bootstrap;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Resources;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>Every sound of every set of the private installation's games and mods, through the content that the game loads (Phase 8 branch 5 S1).</summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateSoundSetCorpusTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("xcom1", "-", 0, RuntimeSoundFormat.Version14, "GEO.CAT 14, BATTLE.CAT 55, BATTLE2.CAT 0, SAMPLE3.CAT 32, INTRO.CAT 25", "Ready 126")]
    [InlineData("xcom1", "-", 2, RuntimeSoundFormat.Version10, "GEO.CAT 14, BATTLE.CAT 55, BATTLE2.CAT 0, SAMPLE3.CAT 32, INTRO.CAT 25", "Ready 124, Silent 2")]
    [InlineData("xcom2", "-", 0, RuntimeSoundFormat.Automatic, "GEO.CAT 16, BATTLE.CAT 68, BATTLE2.CAT 68, SAMPLE3.CAT 0, INTRO.CAT 0", "Ready 152")]
    [InlineData("40k", "-", 0, RuntimeSoundFormat.Version14, "GEO.CAT 81, BATTLE.CAT 1261, BATTLE2.CAT 0, SAMPLE3.CAT 32, INTRO.CAT 25", "Ready 408, OggVorbis 991")]
    [InlineData("40k", "40k_ROSIGMA_edits", 0, RuntimeSoundFormat.Version14, "GEO.CAT 82, BATTLE.CAT 3297, BATTLE2.CAT 0, SAMPLE3.CAT 32, INTRO.CAT 25", "Ready 1781, OggVorbis 1655")]
    public void EverySoundOfEverySetDecodesOrIsOfAFormatWithoutADecoder(string master, string addOn, int preferred, RuntimeSoundFormat format, string sets, string outcomes)
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        var cache = Directory.CreateTempSubdirectory("oxce-sound-corpus-").FullName;
        try
        {
            // What the game has at its first start, and what it has at every later one.
            foreach (var status in new[] { CompiledContentCacheStatus.Miss, CompiledContentCacheStatus.Hit })
            {
                var loaded = InstallationContentLoader.Load(InstallationLoadRequest.ForMasterAndAddOn(installation, master, addOn, TestFixtures.Engine),
                    new() { Cache = new() { DirectoryPath = cache } }, cancellationToken: TestContext.Current.CancellationToken);
                Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
                Assert.Equal(status, loaded.CacheStatus);
                Check(loaded.Content!.Presentation, $"{master} {addOn} {status}", preferred, format, sets, outcomes);
            }
        }
        finally
        {
            Directory.Delete(cache, recursive: true);
        }
    }

    private void Check(RuntimePresentationContent presentation, string name, int preferred, RuntimeSoundFormat format, string sets, string outcomes)
    {
        var diagnostics = new DiagnosticCollector();
        var options = UserOptions.Defaults.With("preferredSound", preferred.ToString(System.Globalization.CultureInfo.InvariantCulture));
        // A cache without a bound, so that its size is what all the sounds take.
        var library = new SoundLibrary(presentation.LoadSoundSets(options, diagnostics), diagnostics, new SoundLibraryOptions { MaximumBytes = long.MaxValue / 2 });
        Assert.Empty(diagnostics.Snapshot());

        long largest = 0;
        var streamed = 0;
        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var set in library.Sets.Names)
        {
            foreach (var index in library.Sets.IndexesOf(set))
            {
                var sound = library.Load(set, index);
                largest = Math.Max(largest, (sound.Audio?.Samples.Length ?? 0) * 2L);
                // What cannot be decoded goes by its file's format, so a damaged WAV file would show as a wave.
                var outcome = sound.Status == SoundStatus.NotDecodable ? Format(library.Sets.Find(set, index)!).ToString() : sound.Status.ToString();
                found[outcome] = found.GetValueOrDefault(outcome) + 1;
                if (sound.Audio is { } audio && library.Sets.Find(set, index) is { CatEntry: null } source)
                {
                    AssertStreamed(audio, source, $"{set} {index}");
                    streamed++;
                }
            }
        }
        output.WriteLine($"{name}: {library.Telemetry}, the largest {largest}, {streamed} read in pieces");
        Assert.Equal(format, library.Sets.Format);
        Assert.Equal(sets.Split(", ").Order(StringComparer.Ordinal), library.Sets.Names.Select(set => $"{set} {library.Sets.IndexesOf(set).Count}").Order(StringComparer.Ordinal));
        Assert.Equal(outcomes.Split(", ").Order(StringComparer.Ordinal), found.Select(static pair => $"{pair.Key} {pair.Value}").Order(StringComparer.Ordinal));

        // The rules' own names for sounds of GEO.CAT are all there.
        var named = presentation.InterfaceSounds;
        int[] sounds = [named.ButtonPress, .. named.WindowPopup, named.UfoFire, named.UfoHit, named.UfoCrash, named.UfoExplode, named.InterceptorHit, named.InterceptorExplode,
            .. presentation.Interfaces.Values.Select(static rule => rule.Sound).Where(static sound => sound != RuntimeInterfaceSounds.None)];
        Assert.All(sounds, sound => Assert.NotNull(library.Sets.Find("GEO.CAT", sound)));
    }

    /// <summary>The file read in pieces has the samples of the one that is decoded whole.</summary>
    private static void AssertStreamed(PcmAudioData audio, RuntimeSoundSource source, string name)
    {
        using var stream = SoundFileCodec.OpenStream(source.File.OpenRead);
        Assert.Equal((audio.SampleRate, audio.Channels), (stream.SampleRate, stream.Channels));
        var piece = new short[4_096 * stream.Channels];
        var rest = audio.Samples.Span;
        int read;
        do
        {
            read = stream.Read(piece);
            Assert.True(read <= rest.Length && rest[..read].SequenceEqual(piece.AsSpan(0, read)), name);
            rest = rest[read..];
        }
        while (read == piece.Length);
        Assert.True(rest.IsEmpty, name);
    }

    private static SoundFileFormat Format(RuntimeSoundSource source)
    {
        if (source.CatEntry is not null) return SoundFileFormat.Unknown;
        using var stream = source.File.OpenRead();
        var start = new byte[16];
        return SoundFileCodec.Identify(start.AsSpan(0, stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false)));
    }
}
