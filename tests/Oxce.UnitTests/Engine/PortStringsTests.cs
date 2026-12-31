using System.Text.RegularExpressions;
using Oxce.Core.Options;
using Oxce.Engine;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The port's own strings (Phase 8 branch 1 S7): keys a language may define, the port's English otherwise.</summary>
public sealed partial class PortStringsTests
{
    [Fact]
    public void APortKeyIsTheLanguagesStringThenThePortsEnglishThenTheKey()
    {
        Dictionary<string, string> language = new(StringComparer.Ordinal) { ["PORT_UNNAMED_UNIT"] = "Unite {0}" };
        string Localize(string key) => language.GetValueOrDefault(key, key);

        Assert.Equal("Unite 4", PortStrings.Get(Localize, "PORT_UNNAMED_UNIT", 4));
        Assert.Equal("cutscene 4", PortStrings.Get(Localize, "PORT_FOLLOW_UP_CUTSCENE", 4));
        Assert.Equal("PORT_UNKNOWN", PortStrings.Get(Localize, "PORT_UNKNOWN"));
        Assert.Equal("Fuel 3/12  Damage 6  Shield 90/4", PortStrings.Get(Localize, "PORT_CRAFT_SERVICE", 3, 12, 6, 90, 4));
    }

    [Fact]
    public void EveryPortKeyTheEngineUsesHasEnglish()
    {
        var engine = Path.Combine(RepositoryRoot(), "src", "Oxce.Engine");
        var used = Directory.EnumerateFiles(engine, "*.cs", SearchOption.AllDirectories)
            .Where(static file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && Path.GetFileName(file) != "PortStrings.cs")
            .SelectMany(static file => PortKey().Matches(File.ReadAllText(file)).Select(static match => match.Groups[1].Value))
            // The options that only the port has, by the texts that the options' pages show.
            .Concat(UserOptionCatalog.PortOnly.Where(static info => info.Description.Length != 0).SelectMany(static info => new[] { info.Description, info.Description + "_DESC" }))
            .ToHashSet(StringComparer.Ordinal);

        Assert.Empty(used.Where(static key => !PortStrings.English.ContainsKey(key)).Order(StringComparer.Ordinal));
        Assert.Empty(PortStrings.English.Keys.Where(key => !used.Contains(key)).Order(StringComparer.Ordinal));
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Oxce.slnx"))) return directory.FullName;
        throw new InvalidOperationException("The repository root (Oxce.slnx) was not found.");
    }

    [GeneratedRegex("\"(PORT_[A-Z0-9_]+)\"")]
    private static partial Regex PortKey();
}
