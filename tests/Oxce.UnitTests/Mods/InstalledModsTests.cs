using System.Diagnostics;
using System.IO.Compression;
using Oxce.Core.Compatibility;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Formats.Yaml;
using Oxce.Mods;
using Oxce.Mods.Bootstrap;
using Oxce.Mods.Discovery;
using Oxce.Mods.Loading;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Mods;

/// <summary>The game's start over a data folder and a user folder (<c>Options::updateMods</c>, <c>refreshMods</c>, <c>scanModDir</c>, <c>mapExtResources</c>).</summary>
public sealed class InstalledModsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"oxce-installed-mods-{Guid.NewGuid():N}");
    private readonly DiagnosticCollector _diagnostics = new();
    private readonly List<string> _links = [];

    public InstalledModsTests()
    {
        Directory.CreateDirectory(User);
        Mod("data/standard/xcom1", "id: xcom1\nisMaster: true\nversion: 1.0\nloadResources: [UFO]\n");
        Mod("data/standard/xcom2", "id: xcom2\nisMaster: true\nversion: 1.0\nloadResources: [TFTD]\n");
    }

    private string Data => Path.Combine(_root, "data");

    private string User => Path.Combine(_root, "user");

    private string Working => Path.Combine(_root, "working");

    private FileUserOptionsStore Store => new(Path.Combine(User, "options.cfg"));

    public void Dispose()
    {
        // A recursive delete fails at a junction to a folder that is gone; outside Windows a link is a file to unlink, whose folder may be gone.
        _links.ForEach(OperatingSystem.IsWindows() ? Directory.Delete : File.Delete);
        Directory.Delete(_root, recursive: true);
    }

    [Theory]
    // searchDataFolder asks 9 entries of a game in the data folder, _gameIsInstalled 8 in the user folder; a ZIP counts in both.
    [InlineData("data/UFO:9", "xcom1")]
    [InlineData("data/UFO:8", "")]
    [InlineData("user/UFO:8", "xcom1")]
    [InlineData("user/UFO:7", "")]
    [InlineData("data/TFTD:9", "xcom2")]
    [InlineData("data/TFTD:8", "")]
    [InlineData("data/UFO:9 data/TFTD:9", "xcom1,-xcom2")]
    [InlineData("data/UFO.zip", "xcom1")]
    [InlineData("user/TFTD.zip", "xcom2")]
    // Both searches give up with the bare name, which is read against the working directory.
    [InlineData("working/UFO:8", "xcom1")]
    [InlineData("working/UFO:7", "")]
    [InlineData("working/TFTD.zip", "xcom2")]
    public void TheFirstStartsListNamesTheInstalledGames(string installed, string expected)
    {
        foreach (var item in installed.Split(' '))
        {
            if (item.EndsWith(".zip", StringComparison.Ordinal)) Zip(item, ("a", "1"), ("b", "2"));
            else Game(item.Split(':')[0], int.Parse(item.Split(':')[1], System.Globalization.CultureInfo.InvariantCulture));
        }

        Assert.Equal(expected, string.Join(',', GameFolders.DefaultMods(Data, User, Working).Select(static mod => (mod.Enabled ? "" : "-") + mod.Id)));
    }

    [Fact]
    public void AFirstStartSavesTheListAndThePlanCreatesTheMastersFolders()
    {
        Game("data/UFO", 9);
        Game("data/TFTD", 9);
        var mods = Refresh();

        Assert.Equal("xcom1", mods.Activation.ActiveMasterId);
        Assert.Equal(["xcom1"], mods.ActiveMods);
        Assert.Equal([new UserModEntry("xcom1", true), new UserModEntry("xcom2", false)], Store.LoadMods());
        // userSplitMasters comes after the checks: the folders are there once the plan is.
        Assert.False(Directory.Exists(Path.Combine(User, "xcom1")));
        Assert.True(Plan(mods).IsSuccess);
        Assert.True(Directory.Exists(Path.Combine(User, "xcom1")));
        Assert.True(Directory.Exists(Path.Combine(User, "xcom2")));
    }

    [Fact]
    public void TheActiveModsAreLoggedWithTheirVersionsOnceTheChecksPass()
    {
        Game("data/UFO", 9);
        Mod("user/mods/addon", "id: addon\nmaster: xcom1\nversion: 2.5 beta\n");
        Mod("user/mods/off", "id: off\nmaster: xcom1\n");
        Store.Save(UserOptions.Defaults, [new("xcom1", true), new("addon", true), new("off", false)]);
        string[] Lines() => Plan(Refresh()).Diagnostics.Where(static item => item.Code == ModDiagnosticCodes.ActiveMods).Select(static item => item.Message).ToArray();
        Assert.Equal(["Active mods:", "- xcom1 v1.0", "- addon v2.5 beta"], Lines());

        // An add-on for a newer engine stops the start before them.
        Mod("user/mods/addon", "id: addon\nmaster: xcom1\nrequiredExtendedVersion: 99.0\n");
        Assert.Empty(Lines());
    }

    [Fact]
    public void ARefreshKeepsTheOptionsAndTheSavedList()
    {
        Game("data/UFO", 9);
        Game("data/TFTD", 9);
        Mod("user/mods/addon", "id: addon\nmaster: xcom2\n");
        Mod("user/mods/other", "id: other\nmaster: xcom1\n");
        Store.Save(UserOptions.Defaults.With("strafe", "true"), [new("gone", true), new("xcom1", false), new("xcom2", true), new("other", true), new("addon", true)]);

        var mods = Refresh();

        // "other" stays switched on in the list, though its master is not the active one (getActiveMods).
        Assert.Equal(["xcom2", "addon"], mods.ActiveMods);
        Assert.Equal([new("xcom1", false), new("xcom2", true), new("other", true), new("addon", true)], Store.LoadMods());
        Assert.True(Store.Load().GetBool("strafe"));
        Assert.Equal("xcom1", Refresh("xcom1").Activation.ActiveMasterId);
    }

    [Fact]
    public void AMasterWithoutItsGameIsLeftOutAndNoneAtAllStopsTheStart()
    {
        Game("data/TFTD", 9);
        Assert.Equal(["xcom2"], Refresh().Catalog.Mods.Keys);

        Directory.Delete(Path.Combine(Data, "TFTD"), recursive: true);
        var saved = File.ReadAllText(Path.Combine(User, "options.cfg"));
        var error = Assert.Throws<InvalidDataException>(() => Refresh());
        Assert.Equal("No X-COM installations found", error.Message);
        Assert.Equal(saved, File.ReadAllText(Path.Combine(User, "options.cfg")));
    }

    [Fact]
    public void AnIncompleteGameFolderInTheDataFolderIsNotMapped()
    {
        Game("data/UFO", 8);
        Game("user/TFTD", 2);
        Assert.Equal(["xcom2"], Refresh().Catalog.Mods.Keys);
    }

    [Fact]
    public void TheUserFoldersGameFilesComeBeforeTheDataFolders()
    {
        Game("data/UFO", 9);
        Game("user/UFO", 2);
        File.WriteAllText(Path.Combine(User, "UFO", "file0"), "user");
        Zip("data/UFO.zip", ("UFO/zipped", "data"), ("UFO/more", "data"));

        var files = Plan(Refresh()).Plan!.VirtualFiles;

        Assert.Equal("user", Read(files.GetRequired("file0")));
        // The folder and the ZIP are looked for apart, so the data folder's ZIP is mapped below the user's folder.
        Assert.Equal("data", Read(files.GetRequired("zipped")));
        Assert.Throws<FileNotFoundException>(() => files.GetRequired("file8"));
    }

    [Fact]
    public void BrokenModsAreLeftOutAndTheGameStarts()
    {
        Game("data/UFO", 9);
        Zip("user/mods/a.zip", ("good/", ""), ("good/metadata.yml", "id: good\n"), ("good/a.rul", "a: 1\n"));
        Write("user/mods/broken.zip", "no archive");
        Mod("user/mods/duplicate", "id: good\n");
        Mod("user/mods/list", "- a\n");
        Mod("user/mods/orphan", "id: orphan\nmaster: nowhere\n");
        Write("user/mods/alone/metadata.yml", "id: [malformed\n");
        Write("user/mods/nothing/readme.txt", "x");

        var mods = Refresh();

        Assert.Equal(["good", "xcom1"], mods.Catalog.Mods.Keys.Order(StringComparer.Ordinal));
        Assert.True(Plan(mods).IsSuccess);
        Assert.False(_diagnostics.HasSeverityAtLeast(DiagnosticSeverity.Error));
        var codes = _diagnostics.Snapshot().Select(static item => item.Code).ToHashSet(StringComparer.Ordinal);
        Assert.Superset(new HashSet<string>(
            [ModDiagnosticCodes.InvalidArchive, ModDiagnosticCodes.DuplicateId, ModDiagnosticCodes.InvalidMetadata, ModDiagnosticCodes.MissingMaster, ModDiagnosticCodes.MissingMetadata],
            StringComparer.Ordinal), codes);
    }

    [Theory]
    [InlineData("id: [unterminated\n")]
    [InlineData("id: bad\nisMaster: perhaps\n")]
    public void MetadataThatCannotBeReadStopsTheStart(string metadata)
    {
        Game("data/UFO", 9);
        Mod("user/mods/bad", metadata);
        Assert.Contains("'bad'", Assert.Throws<InvalidDataException>(() => Refresh()).Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(User, "options.cfg")));
    }

    [Fact]
    public void TheModsZipIsReadBeforeTheFolderAndStandardHoldsOnlyTheGamesOwnMods()
    {
        Game("data/UFO", 9);
        Zip("user/mods.zip", ("same/", ""), ("same/metadata.yml", "id: same\n"), ("same/a.rul", "a: 1\n"));
        Mod("user/mods/same", "id: same\n");
        Mod("data/standard/mine", "id: mine\n");
        Zip("data/standard/packed.zip", ("metadata.yml", "id: packed\n"), ("a.rul", "a: 1\n"));
        Mod("user/mods/copy", "id: xcom1\nisMaster: true\nversion: 9\n");

        var mods = Refresh().Catalog.Mods;

        Assert.Equal(["same", "xcom1"], mods.Keys.Order(StringComparer.Ordinal));
        Assert.Contains("mods.zip", mods["same"].Metadata.Path, StringComparison.Ordinal);
        Assert.Equal("1.0", mods["xcom1"].Metadata.Version.Text);
        Assert.Equal(2, _diagnostics.Snapshot().Count(static item => item.Code == ModDiagnosticCodes.InvalidStandardMod));
    }

    [Fact]
    public void AMasterDroppedForItsFilesIsNotReplacedByALaterCopy()
    {
        Game("data/TFTD", 9);
        Mod("user/mods/copy", "id: xcom1\nisMaster: true\n");
        Assert.Equal(["xcom2"], Refresh().Catalog.Mods.Keys);
    }

    [Fact]
    public void AnAddOnForAnotherEngineStopsTheStartAfterTheListIsSaved()
    {
        Game("data/UFO", 9);
        Mod("user/mods/new", "id: new\nrequiredExtendedVersion: 99.0\n");
        Store.Save(UserOptions.Defaults, [new("xcom1", true), new("new", true)]);

        var result = Plan(Refresh());

        Assert.Equal(InstallationLoadFailureKind.Planning, result.Failure!.Kind);
        Assert.Equal("Incompatible mods are active. Please upgrade OpenXcom.", result.Failure.Message);
        Assert.Contains("'new'", result.DescribeFailure(), StringComparison.Ordinal);
        Assert.Equal([new("xcom1", true), new("new", true)], Store.LoadMods());
        Assert.False(Directory.Exists(Path.Combine(User, "xcom1")));
    }

    [Fact]
    public void TheWorkingFolderIsTheLastPlaceForTheGamesFiles()
    {
        Game("data/UFO", 8);
        Game("working/UFO", 2);
        File.WriteAllText(Path.Combine(Working, "UFO", "file0"), "working");
        Zip("working/TFTD.zip", ("a", "1"), ("b", "2"));

        var mods = Refresh();

        // mapExtResources takes a folder of any size there, unlike _gameIsInstalled.
        Assert.Equal(["xcom1", "xcom2"], mods.Catalog.Mods.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("working", FirstFile(mods));

        Write("data/UFO/file8", "data");
        Assert.Equal("data", FirstFile(Refresh()));

        static string FirstFile(InstalledMods mods)
        {
            Assert.True(mods.Catalog.Mods["xcom1"].Layers[0].TryGet("file0", out var entry));
            return Read(entry!);
        }
    }

    [Fact]
    public void AZipOfOneModIsLoadedWhateverItsFileName()
    {
        Game("data/UFO", 9);
        Zip("user/mods/addon.zip", ("metadata.yml", "id: addon\n"), ("a.rul", "a: 1\n"));
        Zip("user/mods/renamed.oxc", ("metadata.yml", "id: renamed\n"), ("a.rul", "a: 1\n"));
        Zip("user/mods/lonely.zip", ("metadata.yml", "id: [malformed\n"));
        Write("user/mods/readme.txt", "no archive");
        Store.Save(UserOptions.Defaults, [new("xcom1", true), new("renamed", true), new("addon", true)]);

        Assert.Equal(["xcom1", "renamed", "addon"], Refresh().ActiveMods);
        Assert.Equal(["readme.txt"], LeftOut(ModDiagnosticCodes.InvalidArchive));
        Assert.Equal(["metadata.yml"], LeftOut(ModDiagnosticCodes.InvalidMetadata));
    }

    [Fact]
    public void EntriesMinizCannotReadAreLeftOutOfAZip()
    {
        Game("data/UFO", 9);
        Zip("user/mods/lz.zip", ("metadata.yml", "id: lz\n"), ("a.rul", "a: 1\n"), ("b.png", "b"));
        Zip("user/mods/enc.zip", ("metadata.yml", "id: enc\n"), ("a.rul", "a: [broken\n"), ("b.png", "b"));
        Zip("user/mods/d64.zip", ("metadata.yml", "id: d64\n"), ("a.rul", "a: 1\n"));
        // LZMA (14), the encryption flag, Deflate64 (9): .NET throws on the first and the last, miniz reads none of them.
        PatchCentralRecord("user/mods/lz.zip", "metadata.yml", method: 14);
        PatchCentralRecord("user/mods/enc.zip", "a.rul", flags: 1);
        PatchCentralRecord("user/mods/d64.zip", "a.rul", method: 9);
        // Two files before their names collide in case, as mapZip counts them: mapped with the later metadata.yml.
        Zip("user/mods/dup.zip", ("metadata.yml", "id: first\n"), ("METADATA.YML", "id: dup\n"));
        var mods = Refresh();
        Assert.Equal(["dup", "enc", "xcom1"], mods.Catalog.Mods.Keys.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(_diagnostics.Snapshot(), static item => item.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void MalformedMetadataInAZipStopsTheStart()
    {
        Game("data/UFO", 9);
        Zip("user/mods/bad.zip", ("metadata.yml", "id: [unterminated\n"), ("a.rul", "a: 1\n"));
        Assert.Contains("'bad.zip'", Assert.Throws<InvalidDataException>(() => Refresh()).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("id: ''\n")]
    [InlineData("id: ' '\n")]
    [InlineData("id: first\n---\nid: second\n")]
    public void AModWithoutAnIdOrWithSeveralDocumentsIsLeftOut(string metadata)
    {
        Game("data/UFO", 9);
        Mod("user/mods/folder", metadata);
        Zip("user/mods/packed.zip", ("metadata.yml", metadata), ("a.rul", "a: 1\n"));
        var mods = Refresh();
        Assert.Equal(["xcom1"], mods.Catalog.Mods.Keys);
        Assert.True(Plan(mods).IsSuccess);
        Assert.Equal(2, LeftOut(ModDiagnosticCodes.InvalidMetadata).Length);
    }

    [Fact]
    public void LinkedFoldersAreFollowed()
    {
        Game("data/UFO", 9);
        Mod("elsewhere/addon", "id: addon\n");
        Write("elsewhere/sounds/a.ogg", "linked");
        Directory.CreateDirectory(Path.Combine(User, "mods"));
        Link("user/mods/addon", "elsewhere/addon");
        Link("elsewhere/addon/sounds", "elsewhere/sounds");
        Link("elsewhere/addon/self", "elsewhere/addon");
        Directory.CreateDirectory(Path.Combine(_root, "gone"));
        Link("elsewhere/addon/lost", "gone");
        Link("user/mods/broken", "gone");
        Directory.Delete(Path.Combine(_root, "gone"));
        Store.Save(UserOptions.Defaults, [new("xcom1", true), new("addon", true)]);

        var mods = Refresh();

        Assert.Equal(["xcom1", "addon"], mods.ActiveMods);
        Assert.Equal("linked", Read(Plan(mods).Plan!.VirtualFiles.GetRequired("sounds/a.ogg")));
        // Windows lists a junction to a folder that is gone as a folder without metadata.yml; elsewhere stat fails, so getFolderContents lists it
        // as a file, which scanModZip cannot open ("Ignoring zip").
        Assert.Equal(["broken"], LeftOut(OperatingSystem.IsWindows() ? ModDiagnosticCodes.MissingMetadata : ModDiagnosticCodes.InvalidArchive));
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(6, true)]
    public void CommonInTheDataFolderIsMappedFromSixEntriesAndStandardZipIsRead(int entries, bool mapped)
    {
        Game("data/common", entries);
        Game("data/UFO", 9);
        Zip("data/standard.zip", ("xcom1/", ""), ("xcom1/metadata.yml", "id: xcom1\nisMaster: true\nversion: 7.0\n"), ("xcom1/a.rul", "a: 1\n"));
        var mods = Refresh();
        Assert.Equal("7.0", mods.Catalog.Mods["xcom1"].Metadata.Version.Text);
        Assert.Equal(mapped ? ["common:directory"] : [], Plan(mods).Plan!.CommonLayers.Select(static layer => layer.Provenance.LayerId));
    }

    [Fact]
    public void ANameWithALeadingDotCountsTowardsAGameFolderOnlyOnWindows()
    {
        Game("data/common", 5);
        Write("data/common/.hidden", "data");
        Game("data/UFO", 9);
        Zip("data/standard.zip", ("xcom1/", ""), ("xcom1/metadata.yml", "id: xcom1\nisMaster: true\nversion: 7.0\n"), ("xcom1/a.rul", "a: 1\n"));
        Assert.Equal(OperatingSystem.IsWindows(), Plan(Refresh()).Plan!.CommonLayers.Count != 0);
    }

    [Fact]
    public void AUserFolderThatCannotBeWrittenIsToldAndTheGameStarts()
    {
        Game("data/UFO", 9);
        Write("user/mods", "a file in the folder's place");
        Directory.CreateDirectory(Path.Combine(User, "options.cfg"));
        InstalledMods.CreateModsFolder(User, _diagnostics);
        Assert.Equal(["xcom1"], Refresh().ActiveMods);
        var warnings = _diagnostics.Snapshot().Where(static item => item.Code == ModDiagnosticCodes.UserFolderNotWritten).ToArray();
        Assert.Equal(2, warnings.Length);
        Assert.All(warnings, static item => Assert.Equal(DiagnosticSeverity.Warning, item.Severity));
    }

    [Fact]
    public void AnAddOnBelowAMasterIsCheckedWhenItIsSwitchedOn()
    {
        Mod("user/mods/m", "id: m\nisMaster: true\nmaster: lib\n");
        Mod("user/mods/lib", "id: lib\nmaster: '*'\nrequiredExtendedVersion: 99.0\n");
        Store.Save(UserOptions.Defaults, [new("m", true), new("lib", true)]);
        Assert.Equal("Incompatible mods are active. Please upgrade OpenXcom.", Plan(Refresh()).Failure?.Message);

        // Only loaded below the master, it is not one of getActiveMods and is not checked.
        Store.Save(UserOptions.Defaults, [new("m", true), new("lib", false)]);
        Assert.Equal(["lib", "m"], Plan(Refresh()).Plan!.Groups.Select(static group => group.Mod.Metadata.Id));
    }

    [Fact]
    public void AMastersIdNamesNoFolderOutsideTheUserFolder()
    {
        Game("data/UFO", 9);
        Mod("user/mods/evil", "id: ../outside\nisMaster: true\n");
        Assert.True(InstallationPlanBuilder.Create(Refresh().CreateLoadRequest(TestFixtures.Engine), _diagnostics, cancellationToken: TestContext.Current.CancellationToken).IsSuccess);
        Assert.False(Directory.Exists(Path.Combine(_root, "outside")));
        Assert.Contains(_diagnostics.Snapshot(), static item => item.Code == ModDiagnosticCodes.UserFolderNotWritten && item.Message.Contains("'../outside'", StringComparison.Ordinal));
        Assert.True(Directory.Exists(Path.Combine(User, "xcom1")));
    }

    [Fact]
    public void ARequestLoadsTheContentAndCachesItInTheUserFolder()
    {
        TestFixtures.CopyDirectory(TestFixtures.PublicModsPath("strategic-logistics"), Path.Combine(User, "mods"));
        var loaded = InstallationContentLoader.Load(Refresh().CreateLoadRequest(TestFixtures.Engine), cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
        Assert.Equal("1.0", loaded.MasterVersionDisplay);
        Assert.True(Directory.Exists(Path.Combine(User, "cache", "compiled-content")));
        Assert.False(Directory.Exists(Path.Combine(Data, "user")));
    }

    [Theory]
    [InlineData(InputValidationMode.Strict, false)]
    [InlineData(InputValidationMode.Compatibility, true)]
    public void ADeveloperCommandScansTheInstallationsOwnModsAndIsStrictByDefault(InputValidationMode mode, bool starts)
    {
        Game("data/UFO", 2);
        Mod("data/user/mods/addon", "id: addon\n");
        Write("data/user/mods/broken.zip", "no archive");
        var result = InstallationPlanBuilder.Create(
            InstallationLoadRequest.ForMasterAndAddOn(Data, "xcom1", "addon", TestFixtures.Engine, mode), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(starts, result.IsSuccess);
        if (starts) Assert.Equal(["xcom1", "addon"], result.Plan!.Groups.Select(static group => group.Mod.Metadata.Id));
        else Assert.Equal(InstallationLoadFailureKind.Discovery, result.Failure!.Kind);
    }

    private InstalledMods Refresh(string? master = null) =>
        InstalledMods.Refresh(Data, User, Store, master, _diagnostics, Working, TestContext.Current.CancellationToken);

    private static InstallationPlanResult Plan(InstalledMods mods) =>
        InstallationPlanBuilder.Create(mods.CreateLoadRequest(TestFixtures.Engine), cancellationToken: TestContext.Current.CancellationToken);

    private string[] LeftOut(string code) => _diagnostics.Snapshot()
        .Where(item => item.Code == code && item.Severity == DiagnosticSeverity.Warning)
        .Select(static item => Path.GetFileName(item.Source!.Value.SourceName))
        .ToArray();

    // Windows asks a right for a symbolic link and none for a junction.
    private void Link(string path, string target)
    {
        var (link, folder) = (Path.GetFullPath(Path.Combine(_root, path)), Path.GetFullPath(Path.Combine(_root, target)));
        _links.Insert(0, link);
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, folder);
            return;
        }

        using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{folder}\"") { CreateNoWindow = true, RedirectStandardOutput = true })!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    private static string Read(Oxce.Mods.Files.VirtualFileEntry entry)
    {
        using var reader = new StreamReader(entry.OpenRead());
        return reader.ReadToEnd();
    }

    private void Game(string folder, int entries)
    {
        for (var index = 0; index < entries; index++) Write($"{folder}/file{index}", "data");
    }

    private void Mod(string folder, string metadata)
    {
        Write(folder + "/metadata.yml", metadata);
        Write(folder + "/content.rul", "marker: true\n");
    }

    private void Write(string path, string text)
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    // Sets a central directory record's method or general purpose flags, which is what the readers look at.
    private void PatchCentralRecord(string path, string name, ushort? method = null, ushort? flags = null)
    {
        var full = Path.Combine(_root, path);
        var bytes = File.ReadAllBytes(full);
        var key = System.Text.Encoding.ASCII.GetBytes(name);
        for (var at = 0; at + 46 <= bytes.Length; ++at)
        {
            if (BitConverter.ToUInt32(bytes, at) != 0x02014b50 || BitConverter.ToUInt16(bytes, at + 28) != key.Length || !bytes.AsSpan(at + 46, key.Length).SequenceEqual(key)) continue;
            if (method is { } m) BitConverter.TryWriteBytes(bytes.AsSpan(at + 10), m);
            if (flags is { } f) BitConverter.TryWriteBytes(bytes.AsSpan(at + 8), f);
            File.WriteAllBytes(full, bytes);
            return;
        }

        Assert.Fail(name + " has no central record.");
    }

    private void Zip(string path, params (string Name, string Text)[] entries)
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        using var archive = ZipFile.Open(full, ZipArchiveMode.Create);
        foreach (var (name, text) in entries)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(text);
        }
    }
}
