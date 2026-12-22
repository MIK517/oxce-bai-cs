using System.Text;
using Microsoft.Extensions.Logging;
using Oxce.Engine.Menus;
using Oxce.Core.Random;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Savegames.Oxce;
using Oxce.UnitTests.Gameplay;
using Xunit;

namespace Oxce.UnitTests.App;

/// <summary>The save files of a master in a temporary folder (Phase 8 branch 2 S6).</summary>
public sealed class SaveCatalogueTests : IDisposable
{
    private const string Strings = """
        en-US:
          STR_QUICK_SAVE_SLOT: Quick
          STR_AUTO_SAVE_GEOSCAPE_SLOT: Auto geo
          STR_AUTO_SAVE_GEOSCAPE_SLOT_WITH_NUMBER: "Auto geo {0}"
          STR_AUTO_SAVE_BATTLESCAPE_SLOT: Auto battle
          STR_AUTO_SAVE_BATTLESCAPE_SLOT_WITH_NUMBER: "Auto battle {0}"
          STR_BATTLESCAPE: Battle
          STR_GEOSCAPE: Globe
          STR_TERROR: Terror Site
          STR_TURN: "Turn {0}"
          STR_IRONMAN: Ironman
          STR_DATE_FIRST: "{0}st"
          STR_DATE_SECOND: "{0}nd"
          STR_DATE_THIRD: "{0}rd"
          STR_DATE_FOURTH: "{0}th"
          STR_JAN: Jan
          STR_FEB: Feb
          STR_DEC: Dec
        """;

    private static readonly DateTime Written = new(2026, 1, 31, 22, 45, 10, 700, DateTimeKind.Utc);

    private readonly string _root = Directory.CreateTempSubdirectory("oxce-saves-").FullName;
    private readonly GameLog _log = new();
    private readonly RuntimeLanguage _language = RuntimeLanguage.Load("en-US", 0, "en-US",
        static path => path == "Language/en-US.yml" ? [Encoding.UTF8.GetBytes(Strings)] : [], static _ => true,
        new Dictionary<string, IReadOnlyDictionary<string, string>>());

    private string Folder => Path.Combine(_root, "user", "xcom1");

    private string LogPath => Path.Combine(_root, "openxcom.log");

    public SaveCatalogueTests()
    {
        Directory.CreateDirectory(Folder);
        _log.Open(LogPath, LogLevel.Debug);
    }

    public void Dispose()
    {
        _log.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void AnInstantSaveIsNamedByTheLocalTime() => Assert.Equal("Instasave_2026-02-01_00-45-10.sav", Open().InstantFile());

    [Fact]
    public void APathOfTheCommandLineHasANameOnlyInTheSavesFolder()
    {
        var catalogue = Open();
        Assert.Equal("a.sav", catalogue.NameInFolder("a.sav"));
        Assert.Equal("a.sav", catalogue.NameInFolder("./a.sav"));
        Assert.Equal("a.sav", catalogue.NameInFolder(Path.Combine(Folder, "a.sav")));
        Assert.Null(catalogue.NameInFolder("../a.sav"));
        Assert.Null(catalogue.NameInFolder("sub/a.sav"));
        Assert.Null(catalogue.NameInFolder(Path.Combine(_root, "a.sav")));
    }

    [Fact]
    public void TheListHasTheMastersSavesWithTheirTexts()
    {
        Put("b.sav", "name: Second\ntime: {minute: 5, hour: 7, day: 2, month: 2, year: 2001}\nmods: ['xcom1 ver: 1.0', 'extra ver: 2']\nironman: true\n---\n");
        Put("A.SAV", "name: First\ntime: {day: 12}\nmission: STR_TERROR\nturn: 3\nironman: true\n---\n");
        Put("no.name.sav", "mods: [xcom1]\n---\n");
        Put("empty.sav", "name: ''\n---\n");
        Put("_quick_.asav", "name: x\nmods: [xcom1]\n---\n");
        Put("other.sav.bak", "name: x\n---\n");
        Put("other.save", "name: x\n---\n");
        Put("other", "name: x\n---\n");

        var saves = Open().List(automatic: true);
        Assert.Equal(["_quick_.asav", "A.SAV", "b.sav", "empty.sav", "no.name.sav"], saves.Select(static save => save.FileName));
        Assert.Equal(["Quick", "First", "Second", "", "no.name"], saves.Select(static save => save.DisplayName));
        Assert.Equal([true, false, false, false, false], saves.Select(static save => save.Reserved));
        Assert.Equal(
            ["Globe: 1st Jan 1999, 12:00", "Battle: Terror Site, Turn 3 (Ironman)", "Globe: 2nd Feb 2001, 7:05 (Ironman)", "Globe: 1st Jan 1999, 12:00", "Globe: 1st Jan 1999, 12:00"],
            saves.Select(static save => save.Details));
        Assert.Equal(["xcom1", "extra"], saves[2].ModIds);
        // Two hours east of Greenwich.
        Assert.All(saves, static save => Assert.Equal((new DateTimeOffset(Written).ToUnixTimeSeconds(), "2026-02-01", "00:45"), (save.Timestamp, save.Date, save.Time)));
        Assert.Equal(["A.SAV", "b.sav", "empty.sav", "no.name.sav"], Open().List(automatic: false).Select(static save => save.FileName));
    }

    [Fact]
    public void TheQuickSaveIsLookedForInTheMastersFolder()
    {
        var saves = Open();
        Assert.Equal("_quick_.asav", saves.QuickSave);
        Assert.False(saves.Exists(saves.QuickSave));
        Put("_quick_.asav", "name: x\n---\n");
        Assert.True(saves.Exists(saves.QuickSave));
        Assert.False(saves.Exists("a.sav"));
        Assert.False(new SaveCatalogue(null, "a/b", _log, () => _language).Exists(saves.QuickSave));
    }

    [Theory]
    [InlineData("_autogeo_.asav", "time: {day: 12}", "Auto geo")]
    [InlineData("_3_autogeo_.asav", "time: {day: 23, month: 12}", "Auto geo 23rd")]
    [InlineData("_3_autogeo_.asav", "name: x", "Auto geo 1st")]
    [InlineData("_autobattle_.asav", "{turn: 5, mission: STR_TERROR}", "Auto battle")]
    [InlineData("_0_autobattle_.asav", "{turn: 5, mission: STR_TERROR}", "Auto battle 5")]
    [InlineData("_0_autobattle_.asav", "name: x", "Auto battle 0")]
    [InlineData("_0_autobattle_.asav.sav", "name: x", "Auto battle 0")]
    [InlineData("_1_quick_.asav", "name: x", "x")]
    public void AnAutomaticSaveIsCalledByItsFile(string file, string header, string name)
    {
        Put(file, header + "\n---\n");
        var save = Assert.Single(Open().List(automatic: true));
        Assert.Equal((name, name != "x"), (save.DisplayName, save.Reserved));
    }

    [Theory]
    [InlineData(1, "1st")]
    [InlineData(2, "2nd")]
    [InlineData(3, "3rd")]
    [InlineData(4, "4th")]
    [InlineData(11, "11th")]
    [InlineData(13, "13th")]
    [InlineData(21, "21st")]
    [InlineData(22, "22nd")]
    [InlineData(23, "23rd")]
    [InlineData(31, "31st")]
    public void TheDayHasItsOrdinal(int day, string text)
    {
        Put("a.sav", $"time: {{day: {day}}}\n---\n");
        Assert.Equal($"Globe: {text} Jan 1999, 12:00", Assert.Single(Open().List(automatic: false)).Details);
    }

    [Fact]
    public void ASaveThatCannotBeReadIsLoggedAndTheOthersAreListed()
    {
        Put("broken.sav", "name: [1\n---\n");
        Put("type.sav", "turn: x\nmission: A\n---\n");
        Put("mission.sav", "turn: 1\n---\n");
        Put("month.sav", "time: {month: 13}\n---\n");
        Put("zero.sav", "time: {month: 0}\n---\n");
        // The YAML library's own exceptions: an escape past the last character, a key cut from its value by a line break, an empty tag.
        Put("escape.sav", "name: \"\\UB0000041\"\n---\n");
        Put("scalar.sav", "time: {day:\n21}\n---\n");
        Put("tag.sav", "name: !!]ap {\n---\n");
        Put("good.sav", "name: Good\n---\n");
        Put("other.sav", "mods: [xcom2]\n---\n");
        // Another master's save is skipped before its month is looked at.
        Put("otherMonth.sav", "mods: [xcom2]\ntime: {month: 13}\n---\n");
        Directory.CreateDirectory(Path.Combine(Folder, "folder.sav"));

        Assert.Equal(["good.sav"], Open().List(automatic: true).Select(static save => save.FileName));
        var log = Log();
        foreach (var file in new[] { "broken.sav", "type.sav", "mission.sav", "month.sav", "zero.sav", "escape.sav", "scalar.sav", "tag.sav", "folder.sav" })
            Assert.Single(log, line => line.Contains("[ERROR]\t" + file + ": ", StringComparison.Ordinal));
        Assert.Single(log, static line => line.EndsWith("[DEBUG]\tskipping save from inactive master: other.sav", StringComparison.Ordinal));
        Assert.Single(log, static line => line.EndsWith("[DEBUG]\tskipping save from inactive master: otherMonth.sav", StringComparison.Ordinal));
        Assert.DoesNotContain(log, static line => line.Contains("[ERROR]\totherMonth.sav", StringComparison.Ordinal));
    }

    [Fact]
    public void ASaveWithoutModsIsOfTheFirstGame()
    {
        Put("old.sav", "name: Old\n---\n");
        Assert.Single(Open().List(automatic: true));
        Assert.Empty(Open(master: "xcom2").List(automatic: true));
    }

    [Fact]
    public void AMasterWithoutAFolderHasNoSaves()
    {
        Assert.Empty(Open(Path.Combine(_root, "none")).List(automatic: true));
        var none = new SaveCatalogue(null, "a/b", _log, () => _language);
        Assert.Empty(none.List(automatic: true));
        Assert.False(none.Delete("a.sav"));
        Assert.Equal("a.sav", none.TakeFile("a", "b.sav"));
        var campaign = CampaignFoundationTests.Create(CampaignFoundationTests.LoadFixture()).Capture();
        Assert.Contains("a/b", Assert.Throws<IOException>(() => none.Write("a.sav", campaign, null, new OxceSaveWriteOptions())).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ADeletedSaveIsGoneAndAFailureIsToldAndLogged()
    {
        Put("a.sav", "name: A\n---\n");
        Put("b.sav", "name: B\n---\n");
        Assert.True(Open().Delete("a.sav"));
        Assert.Equal(["b.sav"], Files());
        Assert.False(Open().Delete("a.sav"));
        Assert.Contains("a.sav", Assert.Single(Log(), static line => line.Contains("[ERROR]", StringComparison.Ordinal)), StringComparison.Ordinal);
        Directory.CreateDirectory(Path.Combine(Folder, "folder.sav"));
        Assert.False(Open().Delete("folder.sav"));
        Assert.True(Directory.Exists(Path.Combine(Folder, "folder.sav")));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("../b.sav")]
    [InlineData("sub/b.sav")]
    public void ASaveIsNamedByItsFileAlone(string name)
    {
        Put("b.sav", "name: B\n---\n");
        File.WriteAllText(Path.Combine(_root, "user", "b.sav"), "outside");
        Assert.Throws<ArgumentException>(() => Open().Delete(name));
        Assert.Throws<ArgumentException>(() => Open().TakeFile("new", name));
        Assert.True(File.Exists(Path.Combine(_root, "user", "b.sav")));
    }

    [Fact]
    public void ANewSaveTakesANameNoFileHas()
    {
        Assert.Equal("a.sav", Open().TakeFile("a", null));
        Put("a.sav", "one");
        Put("a_.sav", "two");
        Assert.Equal("a__.sav", Open().TakeFile("a", null));
        Put("b_c.sav", "three");
        Assert.Equal("b_c_.sav", Open().TakeFile("b:c", null));
        Assert.Equal(["a.sav", "a_.sav", "b_c.sav"], Files());
    }

    [Fact]
    public void AReplacedSaveIsRenamedWithoutLosingAnother()
    {
        Put("a.sav", "one");
        Put("b.sav", "two");
        Assert.Equal("a.sav", Open().TakeFile("a", "a.sav"));
        Assert.Equal(["a.sav", "b.sav"], Files());
        Assert.Equal("c.sav", Open().TakeFile("c", "a.sav"));
        Assert.Equal(["b.sav", "c.sav"], Files());
        Assert.Equal("b_.sav", Open().TakeFile("b", "c.sav"));
        Assert.Equal(("two", "one"), (Text("b.sav"), Text("b_.sav")));
        // The old file is gone: the save is written all the same.
        Assert.Equal("d.sav", Open().TakeFile("d", "c.sav"));
        Assert.Equal(["b.sav", "b_.sav"], Files());
        Assert.Contains(Log(), static line => line.Contains("[WARN]\tThe save 'c.sav' could not be renamed to 'd.sav'", StringComparison.Ordinal));
    }

    [Fact]
    public void AWrittenSaveIsListedAndLoadedAndReplacesTheOldOneAlone()
    {
        var content = CampaignFoundationTests.LoadFixture();
        var campaign = CampaignFoundationTests.Create(content);
        var saves = Open(master: campaign.Identity.MasterId);
        Put("a.sav", "old");
        saves.Write("a.sav", campaign.Capture(), null, new OxceSaveWriteOptions());
        Assert.Equal(["a.sav"], Files());
        Assert.Equal(campaign.Identity.Name, Assert.Single(saves.List(automatic: false)).DisplayName);
        var loaded = saves.Load("a.sav", content, new SplitMix64RandomSource(0),
            new OxceSaveLoadOptions(campaign.Identity.MasterId, campaign.Identity.ActiveMods.ToHashSet(StringComparer.Ordinal)));
        Assert.Equivalent(campaign.Capture(), loaded.Campaign.Capture(), strict: true);
        // The loaded document's own values are kept.
        File.WriteAllText(Path.Combine(Folder, "a.sav"), "futureHeader: kept\n" + Text("a.sav"));
        loaded = saves.Load("a.sav", content, new SplitMix64RandomSource(0),
            new OxceSaveLoadOptions(campaign.Identity.MasterId, campaign.Identity.ActiveMods.ToHashSet(StringComparer.Ordinal)));
        saves.Write("b.sav", loaded.Campaign.Capture(), loaded.Source, new OxceSaveWriteOptions());
        Assert.Contains("futureHeader: kept", Text("b.sav"), StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedWriteRenameOrDeleteLeavesTheOldSave()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows holds an open file against a move.");
        var campaign = CampaignFoundationTests.Create(CampaignFoundationTests.LoadFixture()).Capture();
        Put("a.sav", "old");
        using (File.Open(Path.Combine(Folder, "a.sav"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Contains("'a.sav.bak'", Assert.Throws<IOException>(() => Open().Write("a.sav", campaign, null, new OxceSaveWriteOptions())).Message, StringComparison.Ordinal);
            Assert.False(Open().Delete("a.sav"));
            Assert.Equal("b.sav", Open().TakeFile("b", "a.sav"));
        }

        Assert.Equal(["a.sav", "a.sav.bak"], Files());
        Assert.Equal("old", Text("a.sav"));
    }

    /// <summary>The name is taken by a folder, which no system replaces: the new save is whole beside it, as the reference's .bak.</summary>
    [Fact]
    public void ASaveThatCannotTakeItsNameIsKeptAndCanBeLoaded()
    {
        var content = CampaignFoundationTests.LoadFixture();
        var campaign = CampaignFoundationTests.Create(content);
        var saves = Open(master: campaign.Identity.MasterId);
        Directory.CreateDirectory(Path.Combine(Folder, "a.sav"));
        Put("a.sav.bak", "an older one");
        Assert.Contains("'a.sav.bak'", Assert.Throws<IOException>(() => saves.Write("a.sav", campaign.Capture(), null, new OxceSaveWriteOptions())).Message, StringComparison.Ordinal);
        Assert.Equal(["a.sav.bak"], Files());
        var loaded = saves.Load("a.sav.bak", content, new SplitMix64RandomSource(0),
            new OxceSaveLoadOptions(campaign.Identity.MasterId, campaign.Identity.ActiveMods.ToHashSet(StringComparer.Ordinal)));
        Assert.Equivalent(campaign.Capture(), loaded.Campaign.Capture(), strict: true);

        // Not even that name is free: the finished file stays under its own.
        Directory.CreateDirectory(Path.Combine(Folder, "b.sav"));
        Directory.CreateDirectory(Path.Combine(Folder, "b.sav.bak"));
        var error = Assert.Throws<IOException>(() => saves.Write("b.sav", campaign.Capture(), null, new OxceSaveWriteOptions()));
        Assert.Contains($"'{Assert.Single(Files(), static file => file.EndsWith(".tmp", StringComparison.Ordinal))}'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheOldSaveIsNotGivenUpBeforeTheNewOneHasItsName()
    {
        Put("a.sav", "old");
        Assert.Throws<FileNotFoundException>(() => OxceSaveAdapter.TakeName(Path.Combine(Folder, "missing.tmp"), Path.Combine(Folder, "a.sav")));
        Assert.Equal("old", Text("a.sav"));
    }

    private SaveCatalogue Open(string? folder = null, string master = "xcom1") => new(folder ?? Folder, master, _log, () => _language, new East());

    private void Put(string file, string text)
    {
        var path = Path.Combine(Folder, file);
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, Written);
    }

    private string Text(string file) => File.ReadAllText(Path.Combine(Folder, file));

    private string[] Files() => [.. Directory.GetFiles(Folder).Select(static path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    private string[] Log() => File.ReadAllLines(LogPath);

    private sealed class East : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Written;

        public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone("East", TimeSpan.FromHours(2), "East", "East");
    }
}
