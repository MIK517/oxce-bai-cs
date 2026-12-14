using System.Text.RegularExpressions;
using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Contracts;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The port's own strings (Phase 8 branch 1 S7): keys a language may define, the port's English otherwise.</summary>
public sealed partial class PortStringsTests
{
    [Fact]
    public void APortKeyIsTheLanguagesStringThenThePortsEnglishThenTheKey()
    {
        Dictionary<string, string> language = new(StringComparer.Ordinal) { ["PORT_REPLAY_DIES"] = "L'unite {0} meurt" };
        string Localize(string key) => language.GetValueOrDefault(key, key);

        Assert.Equal("L'unite 4 meurt", PortStrings.Get(Localize, "PORT_REPLAY_DIES", 4));
        Assert.Equal("Unit 4 burns", PortStrings.Get(Localize, "PORT_REPLAY_BURNS", 4));
        Assert.Equal("PORT_UNKNOWN", PortStrings.Get(Localize, "PORT_UNKNOWN"));
        Assert.Equal("Walk ends: Done after 3 steps (12 TU, 6 En)", PortStrings.Get(Localize, "PORT_REPLAY_WALK_ENDS", "Done", 3, 12, 6));
    }

    [Fact]
    public void TheReplayLinesAreLookedUpInTheBattlesLanguage()
    {
        Dictionary<string, string> language = new(StringComparer.Ordinal)
        {
            ["PORT_REPLAY_DIES"] = "L'unite {0} meurt",
            ["PORT_IMPACT_WALL"] = "mur",
        };
        var frames = BattleReplay.From([new UnitDied(4, 2), new UnitIgnited(4, 2)], key => language.GetValueOrDefault(key, key));

        Assert.Equal(["L'unite 4 meurt", "Unit 4 burns"], frames.Select(static frame => frame.Text));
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
