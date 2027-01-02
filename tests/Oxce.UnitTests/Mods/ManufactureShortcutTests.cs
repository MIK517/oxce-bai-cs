using Oxce.Core.Diagnostics;
using Oxce.FixtureSupport;
using Oxce.Mods;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Mods;

/// <summary><c>Mod::afterLoad</c>'s manufacture rules of shortcuts (<c>Mod.cpp:2419-2443</c>) and <c>RuleManufacture::breakDown</c>; ADR 0058.</summary>
public sealed class ManufactureShortcutTests
{
    private const string Rules = """
        items: [{type: GUN}, {type: FRAME}, {type: METAL}, {type: CHIP}, {type: JUNK}, {type: SPARE}, {type: ALT_FRAME}, {type: ALT_GUN}, {type: BIG}, {type: ODD}, {type: HUGE}, {type: START}]
        crafts: [{type: HULL}, {type: PLANE}]
        research: [{name: RES_GUN}, {name: RES_FRAME}, {name: RES_CHIP}]
        events: [{name: EVENT_A}]
        manufacture:
          - {name: GUN, category: WEAPONS, time: 10, cost: 100, space: 5, points: 3, refund: true, listOrder: 7000, requires: [RES_GUN], requiresBaseFunc: [SHOP],
             requiredItems: {FRAME: 2, CHIP: 1, HULL: 1, SPARE: 4}, producedItems: {JUNK: 2}, randomProducedItems: [[3, {JUNK: 1}]], events: {EVENT_A: 2}, transferTimes: [5]}
          - {name: FRAME, time: 7, cost: 20, space: 9, points: 50, requires: [RES_FRAME, RES_GUN], requiresBaseFunc: [FOUNDRY, SHOP], requiredItems: {METAL: 3, CHIP: 2, PLANE: 1}}
          - {name: CHIP, time: 1, cost: 1, space: 2, requires: [RES_CHIP], requiresBaseFunc: [LAB], requiredItems: {METAL: 1}}

        """;

    private static ContentSnapshot Load(string shortcuts, string rules = Rules)
    {
        using var fixture = new TemporaryModFixture(rules + "manufactureShortcut:\n" + shortcuts);
        return ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root));
    }

    private static RuntimeManufactureRule Made(string shortcuts, string id, string rules = Rules)
    {
        var snapshot = Load(shortcuts, rules);
        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked), string.Join("; ", snapshot.Diagnostics.Select(static item => item.Message)));
        return snapshot.Content.RuntimeRules.Manufacture.GetRequiredValue(id);
    }

    private static void AssertRefused(string shortcuts, string id, string property, string message, string rules = Rules)
    {
        var snapshot = Load(shortcuts, rules);
        Assert.False(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked));
        Assert.Equal($"Rule '{id}' property '{property}' is invalid: {message}",
            Assert.Single(snapshot.Diagnostics, static item => item.Severity >= DiagnosticSeverity.Error).Message);
        Assert.False(snapshot.Content.RuntimeRules.Manufacture.TryGet(id, out _));
    }

    private static Dictionary<string, int> Needs(RuntimeManufactureRule rule) => rule.RequiredMaterials.ToDictionary(static material => material.Id, static material => material.Quantity);

    [Fact]
    public void AShortcutIsACopyOfItsRuleWithTheProductsTakenApart()
    {
        var snapshot = Load("  - {name: ALT, startFrom: GUN, breakDownItems: [CHIP, FRAME]}\n");
        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked));
        var rules = snapshot.Content.RuntimeRules.Manufacture;
        Assert.Equal(["GUN", "FRAME", "CHIP", "ALT"], rules.Rules.Select(static rule => rule.Id));
        var (source, made) = (rules.GetRequiredValue("GUN"), rules.GetRequiredValue("ALT"));
        // One chip, then two frames, whose four chips take a second pass.
        Assert.Equal((9, 10 + 1 + 2 * 7 + 4, 100 + 1 + 2 * 20 + 4), (made.Space, made.Time, made.Cost));
        // The craft of the rule stays. That of the frame is not among its items, and is lost.
        Assert.Equal(new() { ["HULL"] = 1, ["SPARE"] = 4, ["METAL"] = 1 + 2 * 3 + 4 }, Needs(made));
        Assert.NotNull(made.RequiredMaterials.Single(static material => material.Id == "HULL").Craft);
        // By default the functions are those of all projects, and the research that of the source.
        Assert.Equal(["FOUNDRY", "LAB", "SHOP"], made.RequiredBaseFunctions.Order(StringComparer.Ordinal));
        Assert.Equal(["RES_GUN"], made.Requirements);
        Assert.Equal((source.Category, source.Points, source.Refund, source.ListOrder, 7000), (made.Category, made.Points, made.Refund, made.ListOrder, made.ListOrder));
        Assert.Equal(source.ProducedMaterials, made.ProducedMaterials);
        Assert.Equal("JUNK", Assert.Single(made.ProducedMaterials).Id);
        Assert.Equal((3, 2ul, 5), (Assert.Single(made.RandomProducedItems).Weight, made.Events["EVENT_A"], Assert.Single(made.TransferTimes)));
        // The source is as it was.
        Assert.Equal((5, 10, 100), (source.Space, source.Time, source.Cost));
        Assert.Equal(new() { ["FRAME"] = 2, ["CHIP"] = 1, ["HULL"] = 1, ["SPARE"] = 4 }, Needs(source));
        Assert.Equal(["SHOP"], source.RequiredBaseFunctions);
    }

    [Fact]
    public void TheFlagsSayWhoseResearchAndFunctionsAreNeeded()
    {
        var made = Made("  - {name: ALT, startFrom: GUN, breakDownItems: [FRAME, CHIP], breakDownRequires: true, breakDownRequiresBaseFunc: false}\n", "ALT");
        Assert.Equal(["RES_CHIP", "RES_FRAME", "RES_GUN"], made.Requirements.Order(StringComparer.Ordinal));
        Assert.Equal(["SHOP"], made.RequiredBaseFunctions);
        // Nothing of a project whose product is not needed.
        made = Made("  - {name: ALT, startFrom: CHIP, breakDownItems: [FRAME], breakDownRequires: true}\n", "ALT");
        Assert.Equal((2, 1, 1, "RES_CHIP", "LAB"), (made.Space, made.Time, made.Cost, Assert.Single(made.Requirements), Assert.Single(made.RequiredBaseFunctions)));
    }

    [Fact]
    public void AnItemThatIsNotNeededInAPositiveNumberIsLeftOut()
    {
        var rules = Rules + "  - {name: ODD, time: 1, requiredItems: {SPARE: 0, JUNK: -2, METAL: 1, HULL: 0}}\n";
        Assert.Equal(new() { ["METAL"] = 1, ["HULL"] = 0 }, Needs(Made("  - {name: ALT, startFrom: ODD}\n", "ALT", rules)));
        // A negative number is not broken down either, and a positive one that is needed beside it counts against it.
        rules = Rules + "  - {name: ODD, time: 1, requiredItems: {FRAME: -1, METAL: -1, CHIP: 3}}\n";
        var made = Made("  - {name: ALT, startFrom: ODD, breakDownItems: [FRAME, CHIP]}\n", "ALT", rules);
        Assert.Equal(new() { ["METAL"] = 2 }, Needs(made));
        Assert.Equal(1 + 3, made.Time);
    }

    [Fact]
    public void AShortcutMayNameOneWhoseNameSortsBefore()
    {
        // ALT_FRAME is an item too, whose project is the shortcut. The order in the file does not count.
        var rules = Rules + "  - {name: BIG, time: 100, requiredItems: {ALT_FRAME: 2}}\n";
        const string shortcuts = """
              - {name: C_BIG, startFrom: B_BIG, breakDownItems: [CHIP], breakDownRequires: true}
              - {name: B_BIG, startFrom: BIG, breakDownItems: [ALT_FRAME], breakDownRequires: true}
              - {name: ALT_FRAME, startFrom: FRAME, breakDownItems: [CHIP]}

            """;
        var snapshot = Load(shortcuts, rules);
        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked));
        Assert.Equal(["ALT_FRAME", "B_BIG", "C_BIG"], snapshot.Content.RuntimeRules.Manufacture.Rules.Skip(4).Select(static rule => rule.Id));
        // A rule without products makes the item of its name, and so does a copy of it under another name.
        Assert.Equal("FRAME", Assert.Single(snapshot.Content.RuntimeRules.Manufacture.GetRequiredValue("ALT_FRAME").ProducedMaterials).Id);
        var made = snapshot.Content.RuntimeRules.Manufacture.GetRequiredValue("C_BIG");
        Assert.Equal((9, 100 + 2 * 9), (made.Space, made.Time));
        Assert.Equal(new() { ["METAL"] = 10 }, Needs(made));
        // The project taken apart has the research that its own shortcut left it.
        Assert.Equal(["RES_FRAME", "RES_GUN"], made.Requirements.Order(StringComparer.Ordinal));
        // By the bytes of UTF-8, in which U+FFEE comes before U+1F600, other than in UTF-16.
        Assert.Equal(10, Made("  - {name: \"\U0001F600\", startFrom: \"\uFFEE\"}\n  - {name: \"\uFFEE\", startFrom: GUN}\n", "\U0001F600").Time);
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("STR_NULL")]
    public void AnEmptyEntryNamesNothing(string empty)
    {
        // Mod::getRule gives no rule and no error, and breakDown passes over an item that nothing needs.
        var made = Made($"  - {{name: ALT, startFrom: GUN, breakDownItems: [{empty}, FRAME, {empty}]}}\n", "ALT");
        Assert.Equal((9, 10 + 2 * 7), (made.Space, made.Time));
        // No rule to copy is an error.
        AssertRefused($"  - {{name: A, startFrom: {empty}}}\n", "A", "startFrom", "Referenced rule does not exist.");
    }

    [Fact]
    public void ANameThatSortsLaterIsNotFound()
    {
        AssertRefused("  - {name: A, startFrom: B}\n  - {name: B, startFrom: GUN}\n", "A", "startFrom", "Referenced rule does not exist.");
        AssertRefused("  - {name: A, startFrom: A}\n", "A", "startFrom", "Referenced rule does not exist.");
        AssertRefused("  - {name: A, startFrom: GUN, breakDownItems: [ALT_GUN]}\n  - {name: ALT_GUN, startFrom: GUN}\n", "A", "breakDownItems", "Referenced rule does not exist.");
        // Each entry is an item and a project, needed or not.
        AssertRefused("  - {name: A, startFrom: GUN, breakDownItems: [METAL]}\n", "A", "breakDownItems", "Referenced rule does not exist.");
        AssertRefused("  - {name: A, startFrom: GUN, breakDownItems: [NO_ITEM]}\n", "A", "breakDownItems", "Referenced rule does not exist.", Rules + "  - {name: NO_ITEM, time: 1, producedItems: !remove [NO_ITEM]}\n");
    }

    [Fact]
    public void AShortcutTakesNoNameOfARule() =>
        Assert.Contains(Load("  - {name: GUN, startFrom: FRAME}\n").Diagnostics, static item =>
            item.Message == "Rule 'GUN' property 'name' is invalid: Shortcut name conflicts with a manufacture rule.");

    [Fact]
    public void TheNumbersWrapInThirtyTwoBits()
    {
        var rules = Rules + """
              - {name: HUGE, time: 1, cost: 7, requiredItems: {ALT_GUN: 65536}}
              - {name: ALT_GUN, time: 65537, cost: 65536, requiredItems: {METAL: 65537, JUNK: 32768}}

            """;
        var made = Made("  - {name: ALT, startFrom: HUGE, breakDownItems: [ALT_GUN]}\n", "ALT", rules);
        Assert.Equal((65537, 7), (made.Time, made.Cost));
        // The junk's number is negative.
        Assert.Equal(new() { ["METAL"] = 65536 }, Needs(made));
    }

    [Fact]
    public void ATimeOfZeroOrLessIsALoadError()
    {
        const string reason = "Manufacturing time must be greater than zero, also once its products are broken down.";
        foreach (var (time, wraps) in new[] { (32768, "a negative time"), (65536, "zero") })
        {
            var rules = Rules + $"  - {{name: HUGE, time: {(wraps == "zero" ? 65536 : 1)}, requiredItems: {{ALT_GUN: 65536}}}}\n  - {{name: ALT_GUN, time: {(wraps == "zero" ? 65535 : time)}}}\n";
            AssertRefused("  - {name: ALT, startFrom: HUGE, breakDownItems: [ALT_GUN]}\n", "ALT", "time", reason, rules);
        }
    }

    [Theory]
    // Two projects that need each other's product, in one and in several passes, and one that needs its own.
    [InlineData("{ALT_GUN: 1}", "{JUNK: 1}", "{ALT_GUN: 1}")]
    [InlineData("{JUNK: 1, ALT_GUN: 1}", "{JUNK: 1}", "{ALT_GUN: 1}")]
    [InlineData("{JUNK: 3}", "{METAL: 1}", "{JUNK: 1}")]
    // The metal grows with every pass, so that no state is seen twice within the limit.
    [InlineData("{JUNK: 1}", "{METAL: 1}", "{JUNK: 1, METAL: 1}")]
    public void ABreakdownWithoutAnEndIsALoadError(string needs, string altGun, string junk)
    {
        var rules = Rules + $"  - {{name: START, time: 1, requiredItems: {needs}}}\n  - {{name: ALT_GUN, time: 1, requiredItems: {altGun}}}\n  - {{name: JUNK, time: 1, requiredItems: {junk}}}\n";
        foreach (var order in new[] { "ALT_GUN, JUNK", "JUNK, ALT_GUN" })
            AssertRefused($"  - {{name: ALT, startFrom: START, breakDownItems: [{order}]}}\n", "ALT", "breakDownItems", "The breakdown has no end, as its projects need each other's products.", rules);
    }

    [Fact]
    public void ALongBreakdownThatEndsIsNoError()
    {
        // The junk doubles until its number is negative: 2 ^ 31 - 1 pieces of a time of 2, less the 2 ^ 32 that wrap.
        var rules = Rules + "  - {name: START, time: 5, requiredItems: {JUNK: 1, METAL: 1}}\n  - {name: JUNK, time: 2, requiredItems: {JUNK: 2}}\n";
        var made = Made("  - {name: ALT, startFrom: START, breakDownItems: [JUNK]}\n", "ALT", rules);
        Assert.Equal(5 - 2, made.Time);
        Assert.Equal(new() { ["METAL"] = 1 }, Needs(made));
    }

    [Fact]
    public void AShortcutThatNamesItselfHasTheNumbersSoFar()
    {
        // `_manufacture[typeNew]` is set before breakDown, whose projectRule is then `this`: each pass multiplies by 1 + its number.
        var rules = Rules + "  - {name: START, time: 5, cost: 6, requiredItems: {ALT_GUN: 2, METAL: 1}}\n";
        var made = Made("  - {name: ALT_GUN, startFrom: START, breakDownItems: [ALT_GUN]}\n", "ALT_GUN", rules);
        var (time, cost, metal) = (5, 6, 1);
        for (var count = 2; count > 0; count = unchecked(count * 2))
            (time, cost, metal) = unchecked((time + count * time, cost + count * cost, metal + count));
        Assert.Equal(2_002_131_571, time);
        Assert.Equal((time, cost), (made.Time, made.Cost));
        Assert.Equal(new() { ["METAL"] = metal }, Needs(made));
        AssertRefused("  - {name: ALT_GUN, startFrom: START, breakDownItems: [ALT_GUN]}\n", "ALT_GUN", "breakDownItems",
            "The breakdown has no end, as its projects need each other's products.", Rules + "  - {name: START, time: 5, requiredItems: {ALT_GUN: 1}}\n");
    }
}
