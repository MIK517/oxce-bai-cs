using Oxce.Core.Options;
using Xunit;

namespace Oxce.UnitTests.Core;

public sealed class UserFolderResolverTests
{
    private sealed class FakeFileSystem : IUserFolderFileSystem
    {
        public HashSet<string> Files { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Unwritable { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Folders { get; } = new(StringComparer.Ordinal);
        public HashSet<string> ReadOnlyFiles { get; } = new(StringComparer.Ordinal);
        public List<string> Ensured { get; } = [];

        public bool FileExists(string path) => Files.Contains(path);

        public bool FolderExists(string path) =>
            Folders.Contains(path) || Files.Any(file => file.StartsWith(path + Path.DirectorySeparatorChar, StringComparison.Ordinal));

        public bool CanReadWriteFile(string path) => !ReadOnlyFiles.Contains(path);

        public bool TryEnsureWritableFolder(string path)
        {
            Ensured.Add(path);
            return !Unwritable.Contains(path);
        }
    }

    private static readonly UserFolderEnvironment Windows = UserFolderEnvironment.For(
        UserFolderPlatform.Windows, @"C:\Game", name => name switch
        {
            "LOCALAPPDATA" => @"C:\Users\Ann\AppData\Local",
            "USERPROFILE" => @"C:\Users\Ann",
            _ => null,
        });

    private static readonly string AppRoot = @"C:\Game";
    private static readonly string App = Path.Combine(@"C:\Game", "user");
    private static readonly string Local = Path.Combine(@"C:\Users\Ann\AppData\Local", "oxce-bai-cs");
    private static readonly string Home = Path.Combine(@"C:\Users\Ann", ".oxce-bai-cs");

    private static string Cfg(string folder) => Path.Combine(folder, "options.cfg");

    [Fact]
    public void CandidatesFollowThePriorityListAndNeverTheBareHome()
    {
        Assert.Equal([App, Local, Home], UserFolderResolver.Candidates(Windows));
        Assert.DoesNotContain(AppRoot, UserFolderResolver.Candidates(Windows));
        Assert.DoesNotContain(@"C:\Users\Ann", UserFolderResolver.Candidates(Windows));
    }

    [Fact]
    public void ANewInstallationTakesTheApplicationFolderFirst()
    {
        var choice = UserFolderResolver.Resolve(Windows, new FakeFileSystem());
        Assert.Equal(App, choice.Folder);
        Assert.Equal(UserFolderSource.FirstWritable, choice.Source);
        Assert.Equal(Cfg(App), choice.OptionsFilePath);
    }

    [Fact]
    public void AnUnwritableCandidateIsSkippedInOrder()
    {
        var files = new FakeFileSystem();
        files.Unwritable.Add(App);
        Assert.Equal(Local, UserFolderResolver.Resolve(Windows, files).Folder);
        files.Unwritable.Add(Local);
        var home = UserFolderResolver.Resolve(Windows, files);
        Assert.Equal(Home, home.Folder);
        Assert.NotEqual(@"C:\Users\Ann", home.Folder);
        files.Unwritable.Add(Home);
        Assert.Throws<UserFolderUnavailableException>(() => UserFolderResolver.Resolve(Windows, files));
    }

    [Fact]
    public void AnExistingFolderWinsOverAnEarlierWritableEmptyCandidate()
    {
        var files = new FakeFileSystem();
        files.Files.Add(Cfg(Local));
        var choice = UserFolderResolver.Resolve(Windows, files);
        Assert.Equal(Local, choice.Folder);
        Assert.Equal(UserFolderSource.ExistingFolder, choice.Source);
    }

    [Fact]
    public void AnExistingFolderWithoutOptionsFileWinsOverAnEarlierWritableCandidate()
    {
        var files = new FakeFileSystem();
        files.Folders.Add(Local);
        var choice = UserFolderResolver.Resolve(Windows, files);
        Assert.Equal(Local, choice.Folder);
        Assert.Equal(UserFolderSource.ExistingFolder, choice.Source);
        files.Folders.Clear();
        files.Folders.Add(Home);
        Assert.Equal(Home, UserFolderResolver.Resolve(Windows, files).Folder);
        // the portable folder counts like the others, by its existence; the application folder itself does not count
        files.Folders.Clear();
        files.Folders.Add(App);
        Assert.Equal(UserFolderSource.ExistingFolder, UserFolderResolver.Resolve(Windows, files).Source);
        files.Folders.Clear();
        files.Folders.Add(AppRoot);
        files.Files.Add(Cfg(AppRoot));
        var root = UserFolderResolver.Resolve(Windows, files);
        Assert.Equal(App, root.Folder);
        Assert.Equal(UserFolderSource.FirstWritable, root.Source);
    }

    [Fact]
    public void AReadOnlyOptionsFilePassesItsCandidateOver()
    {
        var files = new FakeFileSystem();
        files.Files.Add(Cfg(App));
        files.ReadOnlyFiles.Add(Cfg(App));
        files.Files.Add(Cfg(Local));
        Assert.Equal(Local, UserFolderResolver.Resolve(Windows, files).Folder);
    }

    [Fact]
    public void TheEarliestExistingFileWinsAndAnUnwritableOneIsSkipped()
    {
        var files = new FakeFileSystem();
        files.Files.Add(Cfg(Local));
        files.Files.Add(Cfg(Home));
        files.Files.Add(Cfg(App));
        files.Unwritable.Add(App);
        Assert.Equal(Local, UserFolderResolver.Resolve(Windows, files).Folder);
        files.Unwritable.Remove(App);
        Assert.Equal(App, UserFolderResolver.Resolve(Windows, files).Folder);
    }

    [Fact]
    public void AnExistingButUnwritableFileFallsBackToTheFirstWritableCandidate()
    {
        var files = new FakeFileSystem();
        files.Files.Add(Cfg(Local));
        files.Unwritable.Add(Local);
        var choice = UserFolderResolver.Resolve(Windows, files);
        Assert.Equal(App, choice.Folder);
        Assert.Equal(UserFolderSource.FirstWritable, choice.Source);
    }

    [Fact]
    public void ALaunchArgumentForcesItsFolderOverAnExistingFile()
    {
        var files = new FakeFileSystem();
        files.Files.Add(Cfg(App));
        var choice = UserFolderResolver.Resolve(Windows, files, @"D:\Elsewhere");
        Assert.Equal(@"D:\Elsewhere", choice.Folder);
        Assert.Equal(UserFolderSource.LaunchArgument, choice.Source);
        Assert.Equal([@"D:\Elsewhere"], files.Ensured);
    }

    [Fact]
    public void AForcedFolderThatCannotBeWrittenIsRefusedNotReplaced()
    {
        var files = new FakeFileSystem();
        files.Unwritable.Add(@"D:\Elsewhere");
        Assert.Throws<UserFolderUnavailableException>(() => UserFolderResolver.Resolve(Windows, files, @"D:\Elsewhere"));
    }

    [Fact]
    public void ABaseTheSystemDoesNotReportGivesNoCandidate()
    {
        var environment = UserFolderEnvironment.For(UserFolderPlatform.Windows, @"C:\Game", _ => null);
        Assert.Equal([App], UserFolderResolver.Candidates(environment));
        var noApp = UserFolderEnvironment.For(UserFolderPlatform.Unix, null, _ => null);
        Assert.Empty(UserFolderResolver.Candidates(noApp));
        Assert.Throws<UserFolderUnavailableException>(() => UserFolderResolver.Resolve(noApp, new FakeFileSystem()));
    }

    [Fact]
    public void TheDataFolderFollowsEachFamily()
    {
        var xdg = UserFolderEnvironment.For(UserFolderPlatform.Unix, "/app", n => n switch { "XDG_DATA_HOME" => "/x/data", "HOME" => "/home/ann", _ => null });
        Assert.Equal([Path.Combine("/app", "user"), Path.Combine("/x/data", "oxce-bai-cs"), Path.Combine("/home/ann", ".oxce-bai-cs")], UserFolderResolver.Candidates(xdg));
        var plain = UserFolderEnvironment.For(UserFolderPlatform.Unix, "/app", n => n == "HOME" ? "/home/ann" : null);
        Assert.Equal(Path.Combine("/app", "user"), UserFolderResolver.Candidates(plain)[0]);
        Assert.Equal(Path.Combine("/home/ann/.local/share", "oxce-bai-cs"), UserFolderResolver.Candidates(plain)[1]);
        var mac = UserFolderEnvironment.For(UserFolderPlatform.MacOS, "/app", n => n == "HOME" ? "/Users/ann" : null);
        Assert.Equal(Path.Combine("/Users/ann/Library/Application Support", "oxce-bai-cs"), UserFolderResolver.Candidates(mac)[1]);
        Assert.Equal(Path.Combine("/Users/ann", ".oxce-bai-cs"), UserFolderResolver.Candidates(mac)[2]);
        Assert.Equal(Path.Combine("/app", "user"), UserFolderResolver.Candidates(mac)[0]);
        // CrossPlatform.cpp:412-423: XDG_DATA_HOME comes before the Apple fallback
        var macXdg = UserFolderEnvironment.For(UserFolderPlatform.MacOS, "/app", n => n switch { "XDG_DATA_HOME" => "/x/data", "HOME" => "/Users/ann", _ => null });
        Assert.Equal(Path.Combine("/x/data", "oxce-bai-cs"), UserFolderResolver.Candidates(macXdg)[1]);
        Assert.Equal(Path.Combine("/app", "user"), UserFolderResolver.Candidates(macXdg)[0]);
    }

    [Fact]
    public void SavesLiveInTheMasterFolderOfTheChosenFolder()
    {
        var choice = new UserFolderChoice(@"C:\Game", UserFolderSource.FirstWritable);
        Assert.Equal(Path.Combine(@"C:\Game", "xcom1"), choice.MasterFolder("xcom1"));
    }

    [Theory]
    [InlineData("40k", true)]
    [InlineData("My mod 1.0", true)]
    [InlineData(".hidden", true)]
    [InlineData("..", false)]
    [InlineData("...", false)]
    [InlineData(". .", false)]
    [InlineData("a/b", false)]
    [InlineData("..\\a", false)]
    [InlineData("C:a", false)]
    [InlineData("a\0b", false)]
    public void OnlyAPlainNameIsAMastersFolder(string id, bool plain)
    {
        Assert.Equal(plain, UserFolderChoice.IsFolderName(id));
        var choice = new UserFolderChoice(@"C:\Game", UserFolderSource.FirstWritable);
        if (plain) Assert.Equal(Path.Combine(@"C:\Game", id), choice.MasterFolder(id));
        else Assert.Throws<InvalidDataException>(() => choice.MasterFolder(id));
    }

    [Fact]
    public void ABareSaveNameGoesToTheMasterFolderAndOtherPathsAreUsedAsGiven()
    {
        var choice = new UserFolderChoice(@"C:\Game", UserFolderSource.FirstWritable);
        Assert.Equal(Path.Combine(@"C:\Game", "xcom1", "a.sav"), choice.SavePath("xcom1", "a.sav"));
        var relative = Path.Combine("sub", "a.sav");
        Assert.Equal(Path.GetFullPath(relative), choice.SavePath("xcom1", relative));
        Assert.Equal(Path.GetFullPath(".."), choice.SavePath("xcom1", ".."));
        Assert.Equal(Path.GetFullPath("."), choice.SavePath("xcom1", "."));
    }
}
