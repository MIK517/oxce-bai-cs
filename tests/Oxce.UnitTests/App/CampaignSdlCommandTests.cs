using Oxce.Core.Compatibility;
using Oxce.Core.Options;
using Oxce.Mods.Bootstrap;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.App;

/// <summary>The log of the developer commands (ADR 0054; Phase 8 branch 2 S2).</summary>
public sealed class CampaignSdlCommandTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("oxce-command-").FullName;

    private string Data => Path.Combine(_root, "data");

    private string User => Path.Combine(_root, "user");

    private string LogText => File.ReadAllText(Path.Combine(User, GameLog.FileName));

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnUnreadableOptionAndAFailedLoadReachTheLogOfBothCommands(bool smoke)
    {
        Directory.CreateDirectory(User);
        Directory.CreateDirectory(Path.Combine(Data, "standard"));
        File.WriteAllText(Path.Combine(User, "options.cfg"), "options:\n  displayWidth: wide\n");
        var error = Assert.Throws<InvalidDataException>(() => smoke
            ? CampaignSdlCommand.RunSmoke(Data, "missing", "-", InputValidationMode.Strict, User)
            : CampaignSdlCommand.Run(Data, "missing", "-", "-", InputValidationMode.Strict, userFolderArgument: User));
        Assert.Contains("the value of 'displayWidth' cannot be read", Assert.Single(Lines("WARN")), StringComparison.Ordinal);
        Assert.Contains(error.Message.ReplaceLineEndings("\n"), LogText.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Single(Lines("ERROR"));
    }

    [Fact]
    public void TheLoadGivesTheGameItsFilesAndItsWarningsToTheLog()
    {
        Write("metadata.yml", "id: fixture\nisMaster: true\nversion: 1.0\n"u8);
        Directory.CreateDirectory(Path.Combine(Data, "user", "mods"));
        Write("Ruleset/a.rul", "constants: {}\n"u8);
        Write("openxcom.png", "icon"u8);
        Write("TERRAIN/FIELD.PCK", "terrain"u8);
        // 0xE9 alone is no UTF-8: the file is read in the legacy encoding, with a warning.
        Write("Language/en-US.yml", [.. "en-US:\n  STR_BASES: \"Bas"u8, 0xE9, .. "s\"\n"u8]);
        var folder = AppUserFolder.Resolve(User)!;
        using var log = new GameLog();
        GameStart.OpenLog(log, folder, Data, UserOptions.Defaults);
        var request = InstallationLoadRequest.ForMasterAndAddOn(Data, "fixture", "-", GameVersion.Engine, InputValidationMode.Compatibility);
        // Without the game's images the command ends as the game's start does, not in a battle.
        const string missing = "FileRecord::at(GEODATA/INTERWIN.DAT): requested file not found.";
        Assert.Equal(missing, Assert.Throws<InvalidDataException>(() => CampaignSdlCommand.LoadContent(request, folder, log)).Message);
        Assert.EndsWith(missing, Assert.Single(Lines("ERROR")), StringComparison.Ordinal);
        TestFixtures.WriteGameImages(Path.Combine(Data, "standard", "fixture"));
        var content = CampaignSdlCommand.LoadContent(request, folder, log);
        Assert.Equal(("fixture", "fixture"), (content.MasterId, Assert.Single(content.ActiveMods)));
        // The battle's terrain, the next turn screen's version and the window's icon.
        Assert.Equal("terrain"u8.ToArray(), content.BattleFiles!.Read("TERRAIN/FIELD.PCK")!.Value.ToArray());
        Assert.Equal("1.0", content.VersionDisplay);
        Assert.Equal("icon"u8.ToArray(), content.Icon.ToArray());
        var window = CampaignSdlCommand.WindowOptions(content);
        Assert.Equal((GameVersion.Title, content.Icon), (window.Title, window.Icon));
        Assert.Contains(Lines("WARN"), static line => line.Contains("en-US.yml", StringComparison.Ordinal));
    }

    [Fact]
    public void ACrashReachesTheLogAndTheReport()
    {
        var folder = AppUserFolder.Resolve(User)!;
        using var log = new GameLog();
        GameStart.OpenLog(log, folder, Data, UserOptions.Defaults);
        Assert.Equal(3, CampaignSdlCommand.ReportCrash(log, folder, new InvalidOperationException("broken")));
        Assert.Contains("InvalidOperationException: broken", Assert.Single(Lines("FATAL")), StringComparison.Ordinal);
        Assert.Single(Directory.GetFiles(User, "crash-*.log"));
    }

    [Fact]
    public void TheCaptionLeavesOutTheCommit()
    {
        Assert.Equal("OXCE .NET 0.8.0-dev", GameVersion.TitleOf("0.8.0-dev+bb985d07"));
        Assert.Equal("OXCE .NET 0.8.0", GameVersion.TitleOf("0.8.0"));
        Assert.DoesNotContain('+', GameVersion.Title);
    }

    private string[] Lines(string level) => LogText.Split('\n').Where(line => line.Contains($"\t[{level}]\t", StringComparison.Ordinal)).ToArray();

    private void Write(string path, ReadOnlySpan<byte> data)
    {
        var full = Path.Combine(Data, "standard", "fixture", path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, data);
    }
}
