using Oxce.Core.Text;
using Oxce.Engine.Menus;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The orders of the lists of saves and the natural order of names (Phase 8 branch 2 S6).</summary>
public sealed class SaveListTests
{
    private static readonly SaveEntry[] Saves =
    [
        Save("_quick_.asav", "Quick", 30, reserved: true), Save("_autogeo_.asav", "Auto", 50, reserved: true),
        Save("a.sav", "game 10", 40), Save("b.sav", "Game 9", 60), Save("c.sav", "alpha", 20), Save("d.sav", "zeta", 60),
    ];

    [Theory]
    [InlineData(SaveOrder.NameAscending, "Auto Quick alpha Game9 game10 zeta")]
    [InlineData(SaveOrder.NameDescending, "Quick Auto zeta game10 Game9 alpha")]
    [InlineData(SaveOrder.DateAscending, "Quick Auto alpha game10 Game9 zeta")]
    [InlineData(SaveOrder.DateDescending, "Auto Quick Game9 zeta game10 alpha")]
    [InlineData((SaveOrder)7, "Quick Auto game10 Game9 alpha zeta")]
    public void TheAutomaticSavesComeFirstInEachOrder(SaveOrder order, string names) =>
        Assert.Equal(names, string.Join(' ', SaveList.Sort(Saves, order).Select(static save => save.DisplayName.Replace(" ", "", StringComparison.Ordinal))));

    [Fact]
    public void TheOptionsValuesAreTheReferences() =>
        Assert.Equal([0, 1, 2, 3], new[] { SaveOrder.NameAscending, SaveOrder.NameDescending, SaveOrder.DateAscending, SaveOrder.DateDescending }.Select(static order => (int)order));

    [Fact]
    public void TheNewestSaveIsTheFirstOfTheLatestInTheList()
    {
        Assert.Equal("b.sav", SaveList.Newest(Saves)!.FileName);
        Assert.Equal("d.sav", SaveList.Newest(SaveList.Sort(Saves, SaveOrder.NameDescending))!.FileName);
        Assert.Null(SaveList.Newest([]));
        // ListLoadState's search starts at 0.
        Assert.Null(SaveList.Newest([Save("a.sav", "a", 0)]));
    }

    [Theory]
    [InlineData("save 2", "Save 10")]
    [InlineData("a2", "a10")]
    [InlineData("a01", "a1")]
    [InlineData("a01", "a2")]
    [InlineData("1a", "a")]
    [InlineData("B", "c")]
    [InlineData("a1b2", "a1b10")]
    [InlineData("99999999999999999998", "99999999999999999999")]
    [InlineData("e", "é")]
    [InlineData("é", "f")]
    [InlineData("Е", "я")]
    [InlineData("", "a")]
    // Windows' order: punctuation, digits, letters; hyphens and apostrophes only between names otherwise the same.
    [InlineData("a!", "a_")]
    [InlineData("a_", "a~")]
    [InlineData("a~", "a+")]
    [InlineData("save (2)", "save_1")]
    [InlineData("a+", "a1")]
    [InlineData("~", "0")]
    [InlineData("a b", "ab")]
    [InlineData("coop", "co-op")]
    [InlineData("co-op", "coos")]
    [InlineData("its", "it's")]
    [InlineData("a", "-a")]
    [InlineData("_a", "-a")]
    [InlineData("1-5", "12")]
    [InlineData("é_b", "e_c")]
    [InlineData("a01b2", "a1b2")]
    [InlineData("a01", "A1")]
    // The font's symbols are punctuation too.
    [InlineData("§ Base", "1st")]
    [InlineData("«Alpha»", "2 Bravo")]
    [InlineData("£100", "100")]
    [InlineData("µ", "a")]
    public void NamesAreInTheNaturalOrder(string first, string second)
    {
        Assert.True(NaturalOrder.Instance.Compare(first, second) < 0);
        Assert.True(NaturalOrder.Instance.Compare(second, first) > 0);
        Assert.Equal(0, NaturalOrder.Instance.Compare(first, first));
    }

    [Fact]
    public void ThePunctuationIsInTheOrderOfWindows()
    {
        const string Order = " !\"#$%&()*,./:;?@[\\]^_`{|}~¡¦¨¯´¸¿¢£¤¥+<=>±«»§©¬®°µ¶·0a";
        Assert.Equal(Order, string.Concat(Order.Reverse().Select(static c => $"x{c}y").Order(NaturalOrder.Instance).Select(static name => name[1])));
    }

    private static SaveEntry Save(string file, string name, long timestamp, bool reserved = false) => new(file, name, reserved, timestamp, "", "", "", []);
}
