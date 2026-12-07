using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>The acceptance artifacts are shared by the processes of a split run, so <see cref="BattleAcceptanceTurns.Merge"/> holds each file's read-change-write.</summary>
public sealed class BattleAcceptanceArtifactMergeTests
{
    [Fact]
    public void ConcurrentMergesOfOneFileLoseNoEntry()
    {
        var directory = Directory.CreateTempSubdirectory("oxce-merge-");
        try
        {
            var path = Path.Combine(directory.FullName, "artifact.json");
            Parallel.For(0, 48, new ParallelOptions { MaxDegreeOfParallelism = 16 }, index =>
                BattleAcceptanceTurns.Merge(path, static () => new List<int>(), items => [.. items, index]));
            var held = System.Text.Json.JsonSerializer.Deserialize<List<int>>(File.ReadAllText(path))!;
            Assert.Equal(Enumerable.Range(0, 48), held.Order());
        }
        finally { directory.Delete(true); }
    }
}
