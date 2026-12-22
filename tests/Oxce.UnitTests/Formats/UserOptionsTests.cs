using Oxce.Core.Options;
using Oxce.Formats.Yaml;
using Xunit;

namespace Oxce.UnitTests.Formats;

public sealed class UserOptionsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "oxce-user-options-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void DefaultsHoldEveryCatalogOptionAtItsDefault()
    {
        foreach (var info in UserOptionCatalog.All)
            Assert.Equal(info.Default, UserOptions.Defaults.Get(info.Id));
        Assert.False(UserOptions.Defaults.GetBool("canTransferCraftsWhileAirborne"));
        Assert.Equal(5, UserOptions.Defaults.GetInt("autosaveFrequency"));
        Assert.Equal(13, UserOptions.Defaults.GetKey("keyOk"));
        Assert.Empty(UserOptions.Defaults.Unrecognized);
    }

    [Fact]
    public void WithReadsTheTextAsTheOptionsTypeAndKeepsItCanonical()
    {
        var options = UserOptions.Defaults.With("canTransferCraftsWhileAirborne", "True").With("autosaveFrequency", "+7").With("keyOk", "27");
        Assert.True(options.GetBool("canTransferCraftsWhileAirborne"));
        Assert.Equal("true", options.Get("canTransferCraftsWhileAirborne"));
        Assert.Equal(7, options.GetInt("autosaveFrequency"));
        Assert.Equal(27, options.GetKey("keyOk"));
        Assert.False(UserOptions.Defaults.GetBool("canTransferCraftsWhileAirborne"));
        Assert.Throws<ArgumentException>(() => UserOptions.Defaults.With("canTransferCraftsWhileAirborne", "maybe"));
        Assert.Equal(1215752191, UserOptions.Defaults.With("autosaveFrequency", "99999999999").GetInt("autosaveFrequency"));
        Assert.Throws<ArgumentException>(() => UserOptions.Defaults.With("noSuchOption", "1"));
        Assert.Throws<KeyNotFoundException>(() => UserOptions.Defaults.Get("noSuchOption"));
        Assert.Throws<InvalidOperationException>(() => UserOptions.Defaults.GetInt("canTransferCraftsWhileAirborne"));
    }

    [Theory]
    [InlineData(UserOptionType.Boolean, "true", "true")]
    [InlineData(UserOptionType.Boolean, "True", "true")]
    [InlineData(UserOptionType.Boolean, "TRUE", "true")]
    [InlineData(UserOptionType.Boolean, "+false", "false")]
    [InlineData(UserOptionType.Boolean, "FALSE", "false")]
    [InlineData(UserOptionType.Boolean, "2", "true")]
    [InlineData(UserOptionType.Boolean, "-1", "true")]
    [InlineData(UserOptionType.Boolean, "0x10", "true")]
    [InlineData(UserOptionType.Boolean, "0x0", "false")]
    [InlineData(UserOptionType.Number, "0x20", "32")]
    [InlineData(UserOptionType.Number, "0X1f", "31")]
    [InlineData(UserOptionType.Number, "0o17", "15")]
    [InlineData(UserOptionType.Number, "0b101", "5")]
    [InlineData(UserOptionType.Number, "-0x10", "-16")]
    [InlineData(UserOptionType.Number, "+-5", "-5")]
    [InlineData(UserOptionType.Number, "007", "7")]
    [InlineData(UserOptionType.Number, "-0", "0")]
    [InlineData(UserOptionType.KeyBinding, "4294967297", "1")]
    [InlineData(UserOptionType.KeyBinding, "2147483648", "-2147483648")]
    [InlineData(UserOptionType.Text, "", "")]
    [InlineData(UserOptionType.Text, "+x", "+x")]
    public void AScalarIsReadAsTheReferencesYamlReadsIt(UserOptionType type, string text, string expected)
    {
        Assert.True(UserOptionCatalog.TryNormalize(type, text, out var canonical));
        Assert.Equal(expected, canonical);
    }

    [Theory]
    [InlineData(UserOptionType.Boolean, "tRuE")]
    [InlineData(UserOptionType.Boolean, "yes")]
    [InlineData(UserOptionType.Boolean, "")]
    [InlineData(UserOptionType.Boolean, "++1")]
    [InlineData(UserOptionType.Number, "")]
    [InlineData(UserOptionType.Number, "-")]
    [InlineData(UserOptionType.Number, "+")]
    [InlineData(UserOptionType.Number, "0x")]
    [InlineData(UserOptionType.Number, "0b2")]
    [InlineData(UserOptionType.Number, "0o8")]
    [InlineData(UserOptionType.Number, "--5")]
    [InlineData(UserOptionType.Number, "1.5")]
    [InlineData(UserOptionType.Number, " 5")]
    [InlineData(UserOptionType.KeyBinding, "soon")]
    [InlineData(UserOptionType.KeyBinding, "12a")]
    public void ATextThatIsNoValueOfTheTypeIsRefused(UserOptionType type, string text) =>
        Assert.False(UserOptionCatalog.TryNormalize(type, text, out _));

    [Fact]
    public void AKnownKeyCannotBeKeptAsUnrecognized()
    {
        Assert.Throws<ArgumentException>(() => UserOptions.Defaults.WithUnrecognized(new Dictionary<string, string> { ["strafe"] = "true" }));
        Assert.Throws<ArgumentException>(() => UserOptions.Defaults.WithUnrecognized(new Dictionary<string, string> { [UserOptionCatalog.RecommendedOptionsWereSetId] = "true" }));
        Assert.Throws<ArgumentException>(() => UserOptions.Defaults.WithUnrecognized(new Dictionary<string, string> { ["soldierDiaries"] = "false" }));
    }

    [Fact]
    public void TheFileRoundTripsEveryOptionTheFlagAndTheUnrecognizedEntries()
    {
        var options = UserOptions.Defaults
            .With("canTransferCraftsWhileAirborne", "true")
            .With("autosaveFrequency", "12")
            .With("keyGeoLeft", "97")
            .WithRecommendedOptionsWereSet(true)
            .WithUnrecognized(new Dictionary<string, string> { ["forkOption"] = "some text: here", ["aFlag"] = "true" });
        var text = UserOptionsFile.Emit(options);
        var loaded = UserOptionsFile.Parse(text);
        foreach (var info in UserOptionCatalog.All)
            Assert.Equal(options.Get(info.Id), loaded.Get(info.Id));
        Assert.True(loaded.RecommendedOptionsWereSet);
        Assert.Equal(options.Unrecognized.OrderBy(static pair => pair.Key), loaded.Unrecognized.OrderBy(static pair => pair.Key));
        Assert.Equal(text, UserOptionsFile.Emit(loaded));
    }

    [Fact]
    public void TheFileWritesEveryCatalogOptionSortedByKeyThenTheUnrecognizedEntries()
    {
        var text = UserOptionsFile.Emit(UserOptions.Defaults.WithUnrecognized(new Dictionary<string, string> { ["aaaFork"] = "1", ["zzzFork"] = "2" }));
        var keys = text.Split('\n').Where(static line => line.StartsWith("  ", StringComparison.Ordinal))
            .Select(static line => line.Trim().Split(':')[0]).ToList();
        Assert.Equal(UserOptionCatalog.All.Count + 2, keys.Count);
        Assert.Equal(["aaaFork", "zzzFork"], keys.Skip(keys.Count - 2));
        var known = keys.Take(keys.Count - 2).ToList();
        Assert.Equal(known.Order(StringComparer.Ordinal), known);
        Assert.Contains(UserOptionCatalog.RecommendedOptionsWereSetId, known);
        Assert.Contains("soldierDiaries", known);
        Assert.Contains("language", known);
    }

    [Fact]
    public void AnEntryThatIsNoValueOfItsTypeStopsTheLoadThere()
    {
        var order = UserOptionCatalog.All.Select(static info => info.Id).ToList();
        Assert.True(order.IndexOf("autosave") < order.IndexOf("autosaveFrequency"));
        Assert.True(order.IndexOf("autosaveFrequency") < order.IndexOf("strafe"));
        var options = UserOptionsFile.Parse("options:\n  autosave: false\n  autosaveFrequency: soon\n  strafe: true\n  forkOption: x\nmods: []\n");
        Assert.False(options.GetBool("autosave"));
        Assert.Equal(5, options.GetInt("autosaveFrequency"));
        Assert.False(options.GetBool("strafe"));
        Assert.Equal("x", options.Unrecognized["forkOption"]);
    }

    [Theory]
    [InlineData("autosaveFrequency: [1, 2]")]
    [InlineData("autosaveFrequency: {a: 1}")]
    [InlineData("autosaveFrequency:")]
    [InlineData("autosaveFrequency: ~")]
    [InlineData("autosaveFrequency: 1.5")]
    public void ANodeThatCannotBeReadAsAnIntStopsTheLoad(string entry)
    {
        var options = UserOptionsFile.Parse($"options:\n  {entry}\n  strafe: true\n");
        Assert.Equal(5, options.GetInt("autosaveFrequency"));
        Assert.False(options.GetBool("strafe"));
    }

    [Fact]
    public void AnEmptyStringIsAValueAndAnEarlierEntryKeepsItsValue()
    {
        var options = UserOptionsFile.Parse("options:\n  language: \n  password:\n  autosave: false\n  keyOk: 0x1b\n");
        Assert.Equal(string.Empty, options.GetString("language"));
        Assert.False(options.GetBool("autosave"));
        Assert.Equal(27, options.GetKey("keyOk"));
    }

    [Fact]
    public void AnUncategorizedOptionIsReadAndAnInvalidOneStopsTheLoad()
    {
        var order = UserOptionCatalog.All.Select(static info => info.Id).ToList();
        Assert.True(order.IndexOf("displayWidth") < order.IndexOf("traceAI"));
        Assert.True(order.IndexOf("traceAI") < order.IndexOf("soldierDiaries"));
        var read = UserOptionsFile.Parse("options:\n  soldierDiaries: false\n  oxceRecommendedOptionsWereSet: 1\n  strafe: true\n  displayWidth: 800\n");
        Assert.False(read.GetBool("soldierDiaries"));
        Assert.True(read.RecommendedOptionsWereSet);
        Assert.True(read.GetBool("strafe"));
        Assert.Equal(800, read.GetInt("displayWidth"));
        var stopped = UserOptionsFile.Parse("options:\n  soldierDiaries: false\n  traceAI: nope\n  strafe: true\n  displayWidth: 800\n");
        Assert.Equal(800, stopped.GetInt("displayWidth"));
        Assert.True(stopped.GetBool("soldierDiaries"));
        Assert.False(stopped.GetBool("strafe"));
    }

    [Fact]
    public void ADuplicateUnrecognizedKeyKeepsTheFirstAndANonScalarOneIsKeptEmpty()
    {
        var options = UserOptionsFile.Parse("options:\n  forkOption: first\n  forkOption: second\n  forkList: [1, 2]\n");
        Assert.Equal("first", options.Unrecognized["forkOption"]);
        Assert.Equal(string.Empty, options.Unrecognized["forkList"]);
        Assert.Equal(options.Unrecognized.OrderBy(static pair => pair.Key), UserOptionsFile.Parse(UserOptionsFile.Emit(options)).Unrecognized.OrderBy(static pair => pair.Key));
    }

    [Theory]
    [InlineData(303)]
    [InlineData(304)]
    [InlineData(305)]
    [InlineData(306)]
    [InlineData(307)]
    [InlineData(308)]
    public void AKeyBoundToAModifierKeyBecomesUnknown(int code) =>
        Assert.Equal(0, UserOptionsFile.Parse($"options:\n  keyOk: {code}\n  keyCancel: 302\n").GetKey("keyOk"));

    [Fact]
    public void AnOldFileAndTextThatIsNotYamlGiveTheDefaults()
    {
        Assert.Equal("false", UserOptionsFile.Parse("options:\n  NewBattleMission: x\n  strafe: true\n").Get("strafe"));
        Assert.Equal("false", UserOptionsFile.Parse("options: [unclosed\n  strafe: true").Get("strafe"));
        Assert.Equal("false", UserOptionsFile.Parse("").Get("strafe"));
        Assert.Equal("false", UserOptionsFile.Parse("- a\n- b\n").Get("strafe"));
    }

    [Fact]
    public void TheFileStoreReplacesAnOldOrUnreadableFileAndDoesNotKeepItsEntries()
    {
        var path = Path.Combine(_folder, "options.cfg");
        Directory.CreateDirectory(_folder);
        File.WriteAllText(path, "options:\n  NewBattleMission: x\n  strafe: true\n");
        var store = new FileUserOptionsStore(path);
        var loaded = store.Load();
        Assert.False(loaded.GetBool("strafe"));
        Assert.Empty(loaded.Unrecognized);
        store.Save(loaded.With("battleAutoEnd", "true"));
        Assert.DoesNotContain("NewBattleMission", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.True(store.Load().GetBool("battleAutoEnd"));

        File.WriteAllText(path, "options: [unclosed\n  strafe: true");
        Assert.False(store.Load().GetBool("strafe"));
        store.Save(UserOptions.Defaults.With("strafe", "true"));
        Assert.True(store.Load().GetBool("strafe"));
    }

    [Fact]
    public void TheFileStoreCreatesItsFolderSavesAndLoadsAndReplaces()
    {
        var path = Path.Combine(_folder, "user", "options.cfg");
        var store = new FileUserOptionsStore(path);
        Assert.Same(UserOptions.Defaults, store.Load());
        store.Save(UserOptions.Defaults.With("strafe", "true"));
        Assert.True(store.Load().GetBool("strafe"));
        store.Save(UserOptions.Defaults.With("battleAutoEnd", "true").WithRecommendedOptionsWereSet(true));
        var loaded = new FileUserOptionsStore(path).Load();
        Assert.False(loaded.GetBool("strafe"));
        Assert.True(loaded.GetBool("battleAutoEnd"));
        Assert.True(loaded.RecommendedOptionsWereSet);
        Assert.Equal([path], Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    [Fact]
    public void TheModListIsWrittenBeforeTheOptionsAndReadBackInItsOrder()
    {
        UserModEntry[] mods = [new("xcom1", true), new("40k", false), new("true", true), new("a: b #c", true), new("", false), new("~", true), new("M\u00d6D", false)];
        var text = UserOptionsFile.Emit(UserOptions.Defaults.With("strafe", "true"), mods: mods);
        Assert.StartsWith("mods:", text, StringComparison.Ordinal);
        var content = UserOptionsFile.Read(text);
        Assert.Equal(mods, content.Mods);
        Assert.True(content.Options.GetBool("strafe"));
    }

    /// <summary><c>Options::load</c> (<c>Options.cpp:1317-1351</c>); null is a file without a list, where the installed games decide.</summary>
    [Theory]
    [InlineData("mods:\n  - active: true\n    id: xcom1\n  - id: addon\n", "xcom1,-addon")]
    [InlineData("mods:\n  - active: 1\n    id: xcom1\noptions:\n  strafe: true\n", "xcom1")]
    [InlineData("options:\n  strafe: true\n", null)]
    // reader["mods"].children() of a map are its values.
    [InlineData("mods:\n  first:\n    id: xcom1\n    active: true\n  second:\n    id: addon\n", "xcom1,-addon")]
    [InlineData("mods: []\n", null)]
    [InlineData("mods: text\n", null)]
    // An old file, text that is not YAML and an option that stops the load come before the list is read.
    [InlineData("mods:\n  - id: a\noptions:\n  NewBattleMission: x\n", null)]
    [InlineData("mods:\n  - id: a\noptions: [unclosed\n", null)]
    [InlineData("mods:\n  - id: a\noptions:\n  strafe: perhaps\n", null)]
    // An entry that cannot be read ends the list; the list was emptied by then, so the games do not decide.
    [InlineData("mods:\n  - id: a\n  - active: true\n  - id: b\n", "-a")]
    [InlineData("mods:\n  - id: a\n  - id: b\n    active: perhaps\n", "-a")]
    [InlineData("mods:\n  - id: [a]\n", "")]
    [InlineData("mods:\n  - text\n", "")]
    public void TheModListIsReadAsTheReferenceReadsIt(string text, string? expected)
    {
        var mods = UserOptionsFile.Read(text).Mods;
        Assert.Equal(expected, mods is null ? null : string.Join(',', mods.Select(static mod => (mod.Active ? "" : "-") + mod.Id)));
    }

    [Theory]
    [InlineData("options:\n  strafe: true\nmods:\n  - id: a\n    active: true\n", null)]
    [InlineData("", null)]
    // Options::load ignores an old file without a word.
    [InlineData("options:\n  NewBattleMission: 1\n", null)]
    [InlineData("options: [", "")]
    [InlineData("options:\n  displayWidth: wide\n", "displayWidth")]
    [InlineData("mods:\n  - id: a\n  - active: true\n", "entry 2 ")]
    [InlineData("options:\n  strafe: true\nmods:\n  - active: true\n", "entry 1 ")]
    public void WhatStopsTheLoadIsTold(string text, string? problem)
    {
        var content = UserOptionsFile.Read(text);
        if (problem is null) Assert.Null(content.Problem);
        else Assert.Contains(problem, content.Problem!, StringComparison.Ordinal);
    }

    [Fact]
    public void SavingTheOptionsAloneKeepsTheModList()
    {
        IUserOptionsStore[] stores = [new FileUserOptionsStore(Path.Combine(_folder, "options.cfg")), new InMemoryUserOptionsStore()];
        foreach (var store in stores)
        {
            Assert.Null(store.LoadMods());
            store.Save(UserOptions.Defaults, [new("xcom1", true), new("addon", false)]);
            store.Save(UserOptions.Defaults.With("strafe", "true"));
            Assert.Equal([new("xcom1", true), new("addon", false)], store.LoadMods());
            Assert.True(store.Load().GetBool("strafe"));
        }
    }

    [Fact]
    public void TheInMemoryStoreHoldsTheLastSavedOptionsAndCountsSaves()
    {
        var store = new InMemoryUserOptionsStore();
        Assert.Same(UserOptions.Defaults, store.Load());
        var changed = UserOptions.Defaults.With("strafe", "true");
        store.Save(changed);
        store.Save(changed.WithRecommendedOptionsWereSet(true));
        Assert.Equal(2, store.SaveCount);
        Assert.True(store.Load().RecommendedOptionsWereSet);
    }

    [Fact]
    public void ThePhysicalUserFolderFileSystemCreatesAFolderAndLeavesNoProbeAndRefusesAFileInTheWay()
    {
        var files = new PhysicalUserFolderFileSystem();
        var nested = Path.Combine(_folder, "a", "b");
        var blocker0 = Path.Combine(_folder, "absent");
        Assert.True(files.TryEnsureWritableFolder(nested));
        Assert.Empty(Directory.GetFileSystemEntries(nested));
        Assert.False(files.FileExists(Path.Combine(nested, "options.cfg")));
        File.WriteAllText(Path.Combine(nested, "options.cfg"), "options: {}");
        Assert.True(files.FileExists(Path.Combine(nested, "options.cfg")));
        Assert.True(files.FolderExists(nested));
        Assert.False(files.FolderExists(blocker0));
        Assert.True(files.CanReadWriteFile(Path.Combine(nested, "options.cfg")));
        File.SetAttributes(Path.Combine(nested, "options.cfg"), FileAttributes.ReadOnly);
        Assert.False(files.CanReadWriteFile(Path.Combine(nested, "options.cfg")));
        File.SetAttributes(Path.Combine(nested, "options.cfg"), FileAttributes.Normal);
        var blocker = Path.Combine(_folder, "blocker");
        File.WriteAllText(blocker, "x");
        Assert.False(files.TryEnsureWritableFolder(blocker));
        Assert.False(files.TryEnsureWritableFolder(Path.Combine(blocker, "child")));
    }
}
