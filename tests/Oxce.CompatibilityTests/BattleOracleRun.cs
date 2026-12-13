using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S19k: how a run takes the reference battle oracle. Its per-oracle theories (each loads a private oracle and plays its save in the port) carry the trait
/// <c>Category=BattleOracle</c>, so a routine run leaves them out with <c>--filter-not-trait "Category=BattleOracle"</c> and a plain <c>dotnet test</c> runs them all. The environment variable
/// <c>OXCE_ORACLE</c> is a regular expression matched against the save's name as the capture script's <c>-Only</c> matches it (<see cref="NameOf"/>: <c>vanilla-ufo-ufo-cydonia-sav</c>, or
/// <c>vanilla-ufo-generation-ufo-cydonia-sav</c> for a generation entry, before the script adds <c>battle-oracle-</c>, <c>battle-debrief-</c> and the outcome's kind), and keeps only the rows of the
/// saves it matches: <c>ufo-cydonia</c> runs Cydonia's first turn, its two outcomes, its generation and its next stage. A run with the variable set names its selection in its summary
/// (<c>BattleOracleTests.ARunWithASelectionNamesItAsASkippedTest</c>, which has no trait). A failure names at most <see cref="ShownPaths"/> differing paths (<c>OXCE_ORACLE_PATHS</c>, 0 for all; a
/// value that is not a whole number of zero or more means the default, 20) and each value at most <see cref="ShownValueLength"/> characters.
/// </summary>
internal static class BattleOracleRun
{
    internal const string Trait = "Category";

    internal const string Category = "BattleOracle";

    internal const string SelectionVariable = "OXCE_ORACLE";

    internal const string PathsVariable = "OXCE_ORACLE_PATHS";

    internal const int ShownValueLength = 80;

    /// <summary>The run's selection: <c>OXCE_ORACLE</c>, null or empty for every oracle.</summary>
    internal static string? Pattern => Environment.GetEnvironmentVariable(SelectionVariable);

    /// <summary>The save's name as the capture script derives it from the path under the corpus (the family, then the file name; a generation entry's family ends <c>-generation</c>).</summary>
    internal static string NameOf(string family, string save) => Regex.Replace(family + "-" + save, "[^A-Za-z0-9]+", "-").Trim('-').ToLowerInvariant();

    /// <summary>Whether the selection takes the save of this name: every one without a pattern, else those the expression matches.</summary>
    internal static bool Selects(string name, string? pattern) =>
        string.IsNullOrEmpty(pattern) || Regex.IsMatch(name, pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>How many differing paths a failure names: 20, or <c>OXCE_ORACLE_PATHS</c> (0 for all).</summary>
    internal static int ShownPaths => int.TryParse(Environment.GetEnvironmentVariable(PathsVariable), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) && count >= 0 ? count : 20;

    /// <summary>The count of the lines, then the first <paramref name="shown"/> of them (all for 0), one to a line, and how many were left out.</summary>
    internal static string Short(IReadOnlyCollection<string> lines, int shown)
    {
        var taken = shown == 0 ? lines : lines.Take(shown).ToArray();
        var text = lines.Count.ToString(CultureInfo.InvariantCulture) + ":\n" + string.Join("\n", taken);
        return taken.Count < lines.Count ? text + $"\n... and {lines.Count - taken.Count} more ({PathsVariable}=0 names all)" : text;
    }

    internal static string Short(IReadOnlyCollection<string> lines) => Short(lines, ShownPaths);

    /// <summary>A value of a failure's example, cut to <see cref="ShownValueLength"/> characters (a tile blob or a long list would fill the output).</summary>
    internal static string Cut(string value) => value.Length <= ShownValueLength ? value : value[..ShownValueLength] + $"... ({value.Length} chars)";

    /// <summary>The classes whose theories compare a private oracle with the port.</summary>
    internal static readonly Type[] Classes = [typeof(BattleOracleTests), typeof(BattleOracleSaveTests), typeof(BattleDebriefOracleTests), typeof(BattleGenerationOracleTests)];

    /// <summary>The selecting row providers of the oracle theories, and how many rows each keeps for a pattern.</summary>
    internal static readonly (Type Class, string Provider, Func<string?, int> Count)[] Providers =
    [
        (typeof(BattleOracleTests), nameof(BattleOracleTests.Saves), static pattern => BattleOracleTests.SavesSelectedBy(pattern).Length),
        (typeof(BattleDebriefOracleTests), nameof(BattleDebriefOracleTests.Outcomes), static pattern => BattleDebriefOracleTests.OutcomesSelectedBy(pattern).Length),
        (typeof(BattleGenerationOracleTests), nameof(BattleGenerationOracleTests.Saves), static pattern => BattleGenerationOracleTests.GenerationsSelectedBy(pattern).Length),
        (typeof(BattleGenerationOracleTests), nameof(BattleGenerationOracleTests.Finals), static pattern => BattleGenerationOracleTests.FinalsSelectedBy(pattern).Length),
    ];

    /// <summary>The test methods of <see cref="Classes"/>, with their trait value (if they carry <see cref="Trait"/>) and the provider their rows come from (if one of <see cref="Providers"/>).</summary>
    internal static IEnumerable<(MethodInfo Method, string? Category, int Provider)> Methods() =>
        from type in Classes
        from method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
        where method.GetCustomAttributes<FactAttribute>().Any()
        let category = method.GetCustomAttributes<TraitAttribute>().FirstOrDefault(static trait => trait.Name == Trait)?.Value
        let data = method.GetCustomAttribute<MemberDataAttribute>()
        let provider = data is null ? -1 : Array.FindIndex(Providers, entry => entry.Class == (data.MemberType ?? type) && entry.Provider == data.MemberName)
        select (method, category, provider);

    /// <summary>How many oracle rows the pattern keeps: each oracle theory's provider's count.</summary>
    internal static int Rows(string? pattern) => Methods().Where(static method => method.Provider >= 0).Sum(method => Providers[method.Provider].Count(pattern));
}
