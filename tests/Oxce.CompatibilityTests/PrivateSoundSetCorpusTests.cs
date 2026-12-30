using System.Buffers.Binary;
using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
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
    [InlineData("40k", "-", 0, RuntimeSoundFormat.Version14, "GEO.CAT 81, BATTLE.CAT 1261, BATTLE2.CAT 0, SAMPLE3.CAT 32, INTRO.CAT 25", "Ready 1399")]
    [InlineData("40k", "40k_ROSIGMA_edits", 0, RuntimeSoundFormat.Version14, "GEO.CAT 82, BATTLE.CAT 3297, BATTLE2.CAT 0, SAMPLE3.CAT 32, INTRO.CAT 25", "Ready 3436")]
    public void EverySoundOfEverySetDecodes(string master, string addOn, int preferred, RuntimeSoundFormat format, string sets, string outcomes)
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
                Check(loaded.Content!.Presentation, loaded.Content.RuntimeRules, $"{master} {addOn} {status}", preferred, format, sets, outcomes, status == CompiledContentCacheStatus.Miss);
            }
        }
        finally
        {
            Directory.Delete(cache, recursive: true);
        }
    }

    /// <summary>
    /// The MP3 files of the mods. No rule names Rosigma's 20 as a sound, nor the one of Final Mod Pack, so they are read from the folder; 40k's is the track <c>BRIEFGENERIC</c>.
    /// </summary>
    [Fact]
    public void EveryMp3FileOfTheModsDecodesWholeAndInPieces()
    {
        var root = TestFixtures.RequirePrivateMods();
        var (files, frames, pieces) = (0, 0L, new List<double>());
        TestFixtures.ForEachCorpusFile(TestFixtures.CorpusFiles("*.mp3", root), path =>
        {
            var audio = SoundFileCodec.Decode(File.ReadAllBytes(path));
            using var stream = SoundFileCodec.OpenStream(() => File.OpenRead(path));
            AssertStreamed(audio, stream, path, pieces);
            // Again from the end, and from the middle of the sound, where the decoder holds more of it.
            stream.Rewind();
            AssertStreamed(audio, stream, path);
            stream.Rewind();
            stream.Read(new short[audio.FrameCount / 2 * audio.Channels]);
            stream.Rewind();
            AssertStreamed(audio, stream, path);
            var loudest = 0;
            foreach (var sample in audio.Samples.Span) loudest = Math.Max(loudest, Math.Abs((int)sample));
            output.WriteLine($"{Path.GetFileName(path)}: {audio.SampleRate} Hz, {audio.Channels}, {audio.FrameCount} frames, the loudest {loudest}, {new FileInfo(path).Length} bytes");
            Assert.InRange(loudest, 1_000, 32_768);
            files++;
            frames += audio.FrameCount;
        });
        pieces.Sort();
        output.WriteLine($"{files} files, {frames} frames, {pieces.Count} pieces: the median {pieces[pieces.Count / 2]:F3} ms, the slowest {pieces[^1]:F3} ms");
        Assert.Equal((22, 1_785_024L), (files, frames));
    }

    /// <summary>
    /// All OGG files of the mods, the music and the sounds, read in pieces as a track is. The number of frames is what the reference's libvorbisfile gives for the same files (Phase 8 branch 5 S4b).
    /// </summary>
    [Fact]
    public void EveryOggFileOfTheModsIsStreamedToItsEnd()
    {
        var root = TestFixtures.RequirePrivateMods();
        var (files, frames, opened, pieces) = (0, 0L, new List<double>(), new List<double>());
        TestFixtures.ForEachCorpusFile(TestFixtures.CorpusFiles("*.ogg", root), path =>
        {
            var start = Stopwatch.GetTimestamp();
            using var stream = SoundFileCodec.OpenStream(() => File.OpenRead(path));
            opened.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            var piece = new short[4_096 * stream.Channels];
            var first = new short[piece.Length];
            var (length, read) = (0, 0);
            do
            {
                start = Stopwatch.GetTimestamp();
                read = stream.Read(piece);
                pieces.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                if (length == 0) piece.CopyTo(first, 0);
                length += read / stream.Channels;
            }
            while (read == piece.Length);
            stream.Rewind();
            Array.Clear(piece);
            stream.Read(piece);
            Assert.True(first.AsSpan().SequenceEqual(piece), path);
            files++;
            frames += length;
        });
        pieces.Sort();
        opened.Sort();
        output.WriteLine($"{files} files, {frames} frames; {pieces.Count} pieces: the median {pieces[pieces.Count / 2]:F3} ms, 99.9% {pieces[pieces.Count * 999 / 1000]:F3} ms, the slowest {pieces[^1]:F3} ms; opened: {opened[opened.Count / 2]:F3} ms, the slowest {opened[^1]:F3} ms");
        Assert.Equal((1_947, 917_693_771L), (files, frames));
    }

    /// <summary>Rosigma's four FLAC files, which no rule names. They have 24 bits; the sums are those of the samples that the reference's libFLAC gives, cut to 16 bits, and before the cut these have the MD5 sums that the files tell (Phase 8 branch 5 S5).</summary>
    [Fact]
    public void EveryFlacFileOfTheModsHasTheSamplesOfTheReferencesDecoder()
    {
        var root = TestFixtures.RequirePrivateMods();
        var (sums, frames, pieces) = (new List<string>(), 0L, new List<double>());
        TestFixtures.ForEachCorpusFile(TestFixtures.CorpusFiles("*.flac", root), path =>
        {
            var audio = SoundFileCodec.Decode(File.ReadAllBytes(path));
            var bytes = new byte[audio.Samples.Length * 2];
            for (var index = 0; index < audio.Samples.Length; index++) BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(index * 2), audio.Samples.Span[index]);
            sums.Add($"{Path.GetFileName(path)} {Convert.ToHexString(SHA256.HashData(bytes))}");
            using var stream = SoundFileCodec.OpenStream(() => File.OpenRead(path));
            AssertStreamed(audio, stream, path, pieces);
            stream.Rewind();
            AssertStreamed(audio, stream, path);
            output.WriteLine($"{Path.GetFileName(path)}: {audio.SampleRate} Hz, {audio.Channels}, {audio.FrameCount} frames");
            frames += audio.FrameCount;
        });
        pieces.Sort();
        output.WriteLine($"{pieces.Count} pieces: the median {pieces[pieces.Count / 2]:F3} ms, the slowest {pieces[^1]:F3} ms");
        Assert.Equal(120_960, frames);
        Assert.Equal(
        [
            "ChaosSquatDeath1.flac ECFFC06E568F413A62F711FDF61CD20A309EB72C138EA59FCD7A67D570E9F658",
            "ChaosSquatDeath2.flac F6A366E7859D061614EE1EB328ED923B5A433684F7826FF0ED9272395B3425DB",
            "ChaosSquatDeath3.flac 17C0372C15A91F09C6700ADC5BB1F5708E50301E5BC8CEDFCA4A824424737B0C",
            "ChaosSquatDeath4.flac A95C1181F2F3344B3E021C061171277ABCFA07C6EA462E67533A050F5DA82250",
        ], sums);
    }

    /// <summary>The tracks of the rules, by the lookup of the game: which have a file, and that each file opens with its first piece. The original UFO has AdLib's, and TFTD MIDI files, here with a made sound font.</summary>
    [Theory]
    [InlineData("xcom1", "-", "OplSource 14; silent: ")]
    [InlineData("xcom2", "-", "MidiSource 21; silent: GMDEFEND GMLOSE")]
    [InlineData("40k", "-", "Mp3Source 1, OplSource 3, VorbisSource 41; silent: ")]
    [InlineData("40k", "40k_ROSIGMA_edits", "OplSource 3, VorbisSource 103; silent: ")]
    public void EveryTrackWithAFileOpens(string master, string addOn, string formats)
    {
        var loaded = InstallationContentLoader.Load(InstallationLoadRequest.ForMasterAndAddOn(TestFixtures.RequirePrivateInstallation(), master, addOn, TestFixtures.Engine), cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
        var presentation = loaded.Content!.Presentation;
        var diagnostics = new DiagnosticCollector();
        var tracks = presentation.LoadMusicTracks(UserOptions.Defaults, diagnostics);
        using var font = new MadeSoundFont(diagnostics);
        var library = new MusicLibrary(tracks, diagnostics, font.File);
        var found = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var track in tracks.Names)
        {
            foreach (var source in tracks.SourcesOf(track))
            {
                if (source.CatEntry is not null || source.Format == RuntimeMusicFormat.Midi) continue;
                using var file = SoundFileCodec.OpenStream(source.File.OpenRead);
                Assert.NotEqual(0, file.Read(new short[4_096 * file.Channels]));
            }
            using var opened = library.Open(track, static source => source);
            Assert.NotNull(opened);
            found[opened.GetType().Name] = found.GetValueOrDefault(opened.GetType().Name) + 1;
        }
        var deployments = loaded.Content.RuntimeRules.AlienDeployments.Rules.Select(static rule => rule.Value.Battle).ToArray();
        string[] named = [.. presentation.Interfaces.Values.Select(static rule => rule.Music), .. loaded.Content.RuntimeRules.Events.Rules.Select(static rule => rule.Value.Payload.Music),
            .. deployments.Select(static rule => rule.Briefing.Music), .. deployments.SelectMany(static rule => rule.Reinforcements).Select(static wave => wave.Briefing?.Music ?? ""),
            presentation.Constants.GoodDebriefingMusic, presentation.Constants.BadDebriefingMusic, "GMGEO", "GMINTER", "GMLOSE"];
        var silent = named.Where(static name => name.Length != 0).Distinct().Where(name => library.Draw(name, 0, static _ => 0) is null).Order(StringComparer.Ordinal);
        var text = string.Join(", ", found.Select(static pair => $"{pair.Key} {pair.Value}")) + "; silent: " + string.Join(' ', silent);
        output.WriteLine(text);
        Assert.Empty(diagnostics.Snapshot());
        Assert.Equal(formats, text);
    }

    /// <summary>
    /// Every sound and every music that a rule names, wherever it stands in the compiled content: each property for a sound is found by its name, so that a new one is looked up too. All sounds are there and can be decoded but for the
    /// named ones, which the reference logs and leaves silent; and all music has a track.
    /// </summary>
    [Theory]
    [InlineData("xcom1", "-", "", "")]
    // TFTD's rules have no file for it, as those of the reference.
    [InlineData("xcom2", "-", "", "GMDEFEND")]
    [InlineData("40k", "-", "", "")]
    // Rosigma gives these numbers of 40k's sounds without naming 40k, so they are its own, which it does not have.
    [InlineData("40k", "40k_ROSIGMA_edits", "RuntimeAlienDeploymentRule.AlertSound 3043 3046, RuntimeBattleUnitRule.DeathSounds 3688 3689 3713 3714 3715 3716 3717 3718 3719 3720 3721 3722 3737 3859 3860 3882 3883 3884 3885 3886, RuntimeCraftRule.TakeoffSounds 3056, RuntimeTerrain.Ambience 3890, RuntimeUfoRule.AlertSound 3036", "")]
    public void EverySoundAndMusicOfTheRulesIsThere(string master, string addOn, string missing, string silent)
    {
        var loaded = InstallationContentLoader.Load(InstallationLoadRequest.ForMasterAndAddOn(TestFixtures.RequirePrivateInstallation(), master, addOn, TestFixtures.Engine), cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
        var content = loaded.Content!;
        var named = new NamedSounds();
        named.Look(content.RuntimeRules);
        named.Look(content.Presentation);
        var diagnostics = new DiagnosticCollector();
        // That all of the sets can be decoded is the test above.
        var sets = content.Presentation.LoadSoundSets(UserOptions.Defaults, diagnostics);
        var found = new List<string>();
        foreach (var (place, sounds) in named.Sounds)
        {
            var set = NamedSounds.OfTheGeoscape.Contains(place.Split('.')[0]) ? "GEO.CAT" : "BATTLE.CAT";
            output.WriteLine($"{place}: {sounds.Count} of {set}");
            var gone = sounds.Where(sound => sets.Find(set, sound) is null).ToArray();
            if (gone.Length != 0) found.Add($"{place} {string.Join(' ', gone)}");
        }
        output.WriteLine("Missing: " + string.Join(", ", found));

        using var font = new MadeSoundFont(diagnostics);
        var music = new MusicLibrary(content.Presentation.LoadMusicTracks(UserOptions.Defaults, diagnostics), diagnostics, font.File);
        foreach (var (place, names) in named.Music) output.WriteLine($"{place}: {string.Join(' ', names)}");
        var quiet = named.Music.SelectMany(static place => place.Value).Distinct().Where(name => music.Draw(name, 0, static _ => 0) is null).Order(StringComparer.Ordinal);
        output.WriteLine("Silent: " + string.Join(' ', quiet));
        Assert.Equal((missing, silent), (string.Join(", ", found), string.Join(' ', quiet)));
    }

    [Fact]
    public void AValueForSoundsOrMusicThatTheWalkDoesNotKnowIsNotPassedOver()
    {
        var named = new NamedSounds();
        named.Look(new MadeRule(new List<int> { 3, 4 }, "GMGEO"));
        Assert.Equal(("MadeRule.HitSound 3 4", "MadeRule.WinMusic GMGEO"), ($"{named.Sounds.Single().Key} {string.Join(' ', named.Sounds.Single().Value)}", $"{named.Music.Single().Key} {string.Join(' ', named.Music.Single().Value)}"));
        Assert.StartsWith("MadeRule.HitSound has a ", Assert.Throws<InvalidOperationException>(() => named.Look(new MadeRule(new MadeRule(3, null), null))).Message, StringComparison.Ordinal);
        Assert.StartsWith("MadeRule.HitSound has a ", Assert.Throws<InvalidOperationException>(() => named.Look(new MadeRule(new[] { KeyValuePair.Create("a", 3) }, null))).Message, StringComparison.Ordinal);
        Assert.StartsWith("MadeRule.WinMusic has a ", Assert.Throws<InvalidOperationException>(() => named.Look(new MadeRule(null, 3))).Message, StringComparison.Ordinal);
    }

    private sealed record MadeRule(object? HitSound, object? WinMusic);

    /// <summary>The numbers of the sounds and the names of the music in the compiled rules, by the property that has them.</summary>
    private sealed class NamedSounds
    {
        /// <summary>The rules whose sounds are of <c>GEO.CAT</c>; those of all others are of <c>BATTLE.CAT</c>.</summary>
        public static readonly HashSet<string> OfTheGeoscape =
        [
            nameof(RuntimeInterfaceSounds), nameof(RuntimeInterface), nameof(RuntimeCraftRule), nameof(RuntimeCraftWeaponRule), nameof(RuntimeUfoRule), nameof(RuntimeFacilityRule), nameof(RuntimeAlienDeploymentRule),
        ];

        private readonly HashSet<object> _seen = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<Type, PropertyInfo[]> _properties = [];

        public SortedDictionary<string, SortedSet<int>> Sounds { get; } = new(StringComparer.Ordinal);

        public SortedDictionary<string, SortedSet<string>> Music { get; } = new(StringComparer.Ordinal);

        /// <summary>Goes through the object and all that it holds, with a stack of its own, as rules hold each other.</summary>
        public void Look(object root)
        {
            var waiting = new Stack<object>([root]);
            while (waiting.TryPop(out var next))
            {
                if (!next.GetType().IsValueType && !_seen.Add(next)) continue;
                if (next is IEnumerable many)
                {
                    foreach (var one in many) Wait(one);
                    continue;
                }
                foreach (var property in Properties(next.GetType()))
                {
                    if (property.GetValue(next) is not { } value) continue;
                    var place = $"{property.DeclaringType!.Name}.{property.Name}";
                    // The sounds as the rules write them; those that are played have their mod's range and stand elsewhere, most in RuntimeInterfaceSounds.
                    if (value is Oxce.Mods.Rulesets.Presentation.PresentationConstants) continue;
                    if (value is RuntimeInterfaceSounds sounds)
                    {
                        // All of these are sounds, whatever they are called.
                        foreach (var one in Properties(typeof(RuntimeInterfaceSounds))) Take($"{nameof(RuntimeInterfaceSounds)}.{one.Name}", one.GetValue(sounds));
                    }
                    else if (value is RuntimeUnitResponses responses) Take(place, responses.ByName);
                    else if (property.Name.Contains("Sound", StringComparison.Ordinal) || property.Name == "Responses" || property.Name is "Ambience" or "RandomAmbience") Take(place, value);
                    else if (property.Name.Contains("Music", StringComparison.Ordinal)) TakeNames(place, value);
                    else Wait(value);
                }
            }

            void Wait(object? value)
            {
                if (value is null or string || value.GetType() is { IsPrimitive: true } or { IsEnum: true }) return;
                waiting.Push(value);
            }
        }

        private PropertyInfo[] Properties(Type type)
        {
            if (_properties.TryGetValue(type, out var known)) return known;
            // The content's own types and the pairs of its tables.
            var ours = type.Namespace?.StartsWith("Oxce.", StringComparison.Ordinal) == true || type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>);
            return _properties[type] = ours ? [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static property => property.GetIndexParameters().Length == 0 && !property.PropertyType.IsByRefLike)] : [];
        }

        private void Take(string place, object? value)
        {
            switch (value)
            {
                case int sound:
                    if (!Sounds.TryGetValue(place, out var sounds)) Sounds.Add(place, sounds = []);
                    if (sound != RuntimeInterfaceSounds.None) sounds.Add(sound);
                    break;
                case RuntimeSoundsByGender both:
                    Take(place, both.Male);
                    Take(place, both.Female);
                    break;
                // Whether there are any names none.
                case bool:
                    break;
                case IDictionary table:
                    foreach (var one in table.Values) Take(place, one);
                    break;
                case null:
                    break;
                case IEnumerable many:
                    foreach (var one in many) Take(place, one);
                    break;
                default:
                    throw Unknown(place, value);
            }
        }

        private void TakeNames(string place, object? value)
        {
            if (value is string name)
            {
                if (!Music.TryGetValue(place, out var names)) Music.Add(place, names = new(StringComparer.Ordinal));
                if (name.Length != 0) names.Add(name);
            }
            else if (value is IEnumerable many)
            {
                foreach (var one in many) TakeNames(place, one);
            }
            else if (value is not (null or bool))
            {
                throw Unknown(place, value);
            }
        }

        private static InvalidOperationException Unknown(string place, object value) => new($"{place} has a {value.GetType()}, whose sounds or music the walk does not know.");
    }

    /// <summary>Every entry of the original <c>GM.CAT</c> and every MIDI file of TFTD plays to its end: no message, note or tempo of them is refused, and all are heard.</summary>
    [Theory]
    [InlineData("xcom1", RuntimeMusicFormat.GeneralMidi, "GMDEFEND 32, GMENBASE 32, GMGEO1 485, GMGEO2 531, GMINTER 56, GMINTRO1 15, GMINTRO2 16, GMINTRO3 57, GMLOSE 107, GMMARS 45, GMNEWMAR 33, GMSTORY 107, GMTACTIC 100, GMWIN 42")]
    [InlineData("xcom2", RuntimeMusicFormat.Midi, "GMATTBAS 16, GMBIGMAR 16, GMDEBGOO 14, GMDEBPOR 28, GMDEFBAS 17, GMGEO1 124, GMGEO2 123, GMGEO3 160, GMGEO4 96, GMGEO5 91, GMGEO6 96, GMINTER0 32, GMINTER1 21, GMINTER2 54, GMINTER3 41, GMISPOSH 32, GMNEWINT 131, GMSIG 27, GMTACDRY 183, GMTACWET 146, GMWAITLO 23")]
    public void EveryOriginalMidiTrackPlaysToItsEnd(string master, RuntimeMusicFormat preferred, string seconds)
    {
        var diagnostics = new DiagnosticCollector();
        using var font = new MadeSoundFont(diagnostics);
        Assert.Equal(seconds, PlayToTheEnd(master, preferred, font.File, 1_000, diagnostics));
    }

    /// <summary>The same with the instruments of the system that the test runs on, which are read where they lie: all of General MIDI, and each track is heard.</summary>
    [Theory]
    [InlineData("xcom1", RuntimeMusicFormat.GeneralMidi, 14)]
    [InlineData("xcom2", RuntimeMusicFormat.Midi, 21)]
    public void EveryOriginalMidiTrackPlaysWithTheSystemsInstruments(string master, RuntimeMusicFormat preferred, int tracks)
    {
        var files = SoundFontFile.FindSystemFiles();
        Assert.SkipUnless(files.Count != 0, "The system has no instruments for MIDI music.");
        var diagnostics = new DiagnosticCollector();
        var file = new SoundFontFile(files, diagnostics);
        var font = file.Load();
        Assert.NotNull(font);
        output.WriteLine($"{font.Name}: {font.Presets.Count()} presets");
        Assert.Empty(Enumerable.Range(0, 128).Except(font.Presets.Where(static preset => preset.Bank == 0).Select(static preset => preset.Program)));
        Assert.Contains(font.Presets, static preset => preset is { Bank: 128, Program: 0 });
        Assert.Equal(tracks, PlayToTheEnd(master, preferred, file, 200, diagnostics).Split(", ").Length);
    }

    private string PlayToTheEnd(string master, RuntimeMusicFormat preferred, SoundFontFile font, int loud, DiagnosticCollector diagnostics)
    {
        var loaded = InstallationContentLoader.Load(InstallationLoadRequest.ForMasterAndAddOn(TestFixtures.RequirePrivateInstallation(), master, "-", TestFixtures.Engine), cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
        var tracks = loaded.Content!.Presentation.LoadMusicTracks(UserOptions.Defaults.With("preferredMusic", ((int)preferred).ToString(System.Globalization.CultureInfo.InvariantCulture)), diagnostics);
        var library = new MusicLibrary(tracks, diagnostics, font);
        var lengths = new List<string>();
        foreach (var track in tracks.Names)
        {
            using var source = Assert.IsType<MidiSource>(library.Open(track, static source => source));
            var samples = new short[2 * 44_100];
            var (length, loudest, read) = (0L, 0, samples.Length);
            while (read == samples.Length)
            {
                read = source.Read(samples);
                length += read / 2;
                loudest = Math.Max(loudest, samples.AsSpan(0, read).ToArray().Select(static sample => Math.Abs((int)sample)).DefaultIfEmpty().Max());
            }
            Assert.True(loudest > loud, $"{track}: {loudest}");
            lengths.Add($"{track} {length / 44_100}");
        }
        output.WriteLine(string.Join(", ", lengths));
        Assert.Empty(diagnostics.Snapshot());
        return string.Join(", ", lengths);
    }

    /// <summary>A sound font made for the test, in a folder of its own.</summary>
    internal sealed class MadeSoundFont : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("oxce-font-").FullName;

        public MadeSoundFont(IDiagnosticSink diagnostics)
        {
            var path = Path.Combine(_folder, "made.sf2");
            System.IO.File.WriteAllBytes(path, new SoundFontTestFile().ToArray());
            File = new SoundFontFile([path], diagnostics);
        }

        public SoundFontFile File { get; }

        public void Dispose() => Directory.Delete(_folder, recursive: true);
    }

    private void Check(RuntimePresentationContent presentation, RuntimeRuleCatalog rules, string name, int preferred, RuntimeSoundFormat format, string sets, string outcomes, bool streams)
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
                // The files are the same the second time.
                if (streams && sound.Audio is { } audio && library.Sets.Find(set, index) is { CatEntry: null } source)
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

        // Those of the fights: the port tells of a missing one when it is first played, where the reference does when it loads.
        var weapons = rules.CraftWeapons.Rules.Select(static rule => rule.Value.Sound).ToArray();
        var ufos = rules.Ufos.Rules.Select(static rule => rule.Value.FireSound).ToArray();
        var facilities = rules.Facilities.Rules.Where(static rule => rule.Value.DefenseValue != 0).SelectMany(static rule => new[] { rule.Value.FireSound, rule.Value.HitSound }).ToArray();
        int[] fights = [.. weapons, .. ufos, .. facilities, .. named.DogfightStart];
        output.WriteLine($"{name}: {weapons.Count(Any)} of {weapons.Length} craft weapons, {ufos.Count(Any)} of {ufos.Length} UFOs, {facilities.Length} of defenses, {named.DogfightStart.Count} at the start; missing: " +
            string.Join(' ', fights.Where(Any).Distinct().Where(sound => library.Sets.Find("GEO.CAT", sound) is null).Order()));
        Assert.Contains(weapons, Any);
        Assert.All(fights.Where(Any), sound => Assert.NotNull(library.Sets.Find("GEO.CAT", sound)));
        var crafts = rules.Crafts.Rules.SelectMany(static rule => rule.Value.SelectSounds.Concat(rule.Value.TakeoffSounds)).ToArray();
        var alerts = rules.Ufos.Rules.SelectMany(static rule => new[] { rule.Value.AlertSound, rule.Value.HuntAlertSound, rule.Value.HitSound }).ToArray();
        var sites = rules.AlienDeployments.Rules.Select(static rule => rule.Value.AlertSound).ToArray();
        int[] windows = [.. crafts, .. alerts, .. sites, .. named.BaseSelect];
        output.WriteLine($"{name}: {crafts.Count(Any)} of crafts, {alerts.Count(Any)} of UFOs' windows, {sites.Count(Any)} of sites, {named.BaseSelect.Count} of a base");
        // Rosigma gives numbers of 40k's sounds without naming 40k, so they are its own, which it does not have. The reference logs that and plays nothing (Mod::getSound).
        Assert.Equal(name.Contains("ROSIGMA", StringComparison.Ordinal) ? [3036, 3043, 3046, 3056] : [],
            windows.Where(Any).Distinct().Where(sound => library.Sets.Find("GEO.CAT", sound) is null).Order());
        static bool Any(int sound) => sound != RuntimeInterfaceSounds.None;
    }

    /// <summary>The file read in pieces has the samples of the one that is decoded whole.</summary>
    private static void AssertStreamed(PcmAudioData audio, RuntimeSoundSource source, string name)
    {
        using var stream = SoundFileCodec.OpenStream(source.File.OpenRead);
        AssertStreamed(audio, stream, name);
    }

    private static void AssertStreamed(PcmAudioData audio, PcmAudioSource stream, string name, List<double>? milliseconds = null)
    {
        Assert.Equal((audio.SampleRate, audio.Channels), (stream.SampleRate, stream.Channels));
        var piece = new short[4_096 * stream.Channels];
        var rest = audio.Samples.Span;
        int read;
        do
        {
            var start = Stopwatch.GetTimestamp();
            read = stream.Read(piece);
            milliseconds?.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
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
