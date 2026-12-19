using System.Text;
using Oxce.Formats.Yaml;
using Oxce.Savegames.Oxce;
using Xunit;

namespace Oxce.UnitTests.Savegames;

/// <summary>A save's header alone: getYamlSaveHeader and the reads of SavedGame::getSaveInfo (Phase 8 branch 2 S6).</summary>
public sealed class OxceSaveHeaderTests
{
    [Fact]
    public void TheHeaderIsReadAndTheCampaignIsNot()
    {
        var header = Read("name: One\ntime: {second: 5, minute: 7, hour: 3, weekday: 2, day: 21, month: 12, year: 2040}\nmods:\n  - 'a ver: 1.0 ver: x'\n  - b\nironman: true\n---\n[ broken: {");
        Assert.Equal(("One", true, null, null), (header.Name, header.Ironman, header.Turn, header.Mission));
        Assert.Equal(new OxceSaveHeaderTime(21, 12, 2040, 3, 7), header.Time);
        Assert.Equal(["a", "b"], header.Mods.Select(OxceSaveHeader.ModId));
    }

    [Fact]
    public void ABattlesHeaderHasItsTurnAndMission()
    {
        var header = Read("mission: STR_TERROR\nturn: 4\n---\n");
        Assert.Equal((4, "STR_TERROR", null, false), (header.Turn, header.Mission, header.Name, header.Ironman));
        Assert.Equal(new OxceSaveHeaderTime(1, 1, 1999, 12, 0), header.Time);
        // Without a turn the mission is not looked at.
        Assert.Null(Read("mission: STR_TERROR\n---\n").Mission);
    }

    [Theory]
    [InlineData("\uFEFFname: One\r\n---\r\nrest: 1")]
    [InlineData("---\nname: One\n---\nrest: 1")]
    [InlineData("name: One\ntime: later\nname: Two\n---\n")]
    public void TheShapesOfAHeader(string text)
    {
        var header = Read(text);
        Assert.Equal("One", header.Name);
        Assert.Equal(new OxceSaveHeaderTime(), header.Time);
    }

    [Theory]
    [InlineData("")]
    [InlineData("name: One\nmods: [a]\n")]
    [InlineData("just text\n---\n")]
    [InlineData("- a\n---\n")]
    public void AFileWithoutAHeaderHasTheDefaults(string text)
    {
        var header = Read(text);
        Assert.Equal((null, false, null, 0), (header.Name, header.Ironman, header.Turn, header.Mods.Count));
        Assert.Equal(new OxceSaveHeaderTime(), header.Time);
        Assert.True(header.IsOf("xcom1"));
        Assert.False(header.IsOf("xcom2"));
    }

    [Theory]
    [InlineData("name: [1]\n---\n")]
    [InlineData("turn: x\nmission: A\n---\n")]
    [InlineData("time: {day: x}\n---\n")]
    [InlineData("ironman: maybe\n---\n")]
    [InlineData("mods: [[a]]\n---\n")]
    [InlineData("name: 'One\n---\n")]
    public void AValueOfTheWrongTypeIsAnError(string text) => Assert.Throws<YamlFormatException>(() => Read(text));

    [Fact]
    public void ATurnWithoutAMissionIsAnError() => Assert.Throws<InvalidDataException>(() => Read("turn: 1\n---\n"));

    [Theory]
    [InlineData(4090)]
    [InlineData(4091)]
    [InlineData(4092)]
    [InlineData(4093)]
    [InlineData(4094)]
    [InlineData(4095)]
    [InlineData(4096)]
    [InlineData(4097)]
    public void TheEndOfTheHeaderIsFoundAcrossReads(int length)
    {
        var name = new string('n', length - "name: ".Length);
        Assert.Equal(name, Read($"name: {name}\n---\nrest").Name);
        // One byte at a time, as a slow file could give them.
        Assert.Equal(name, OxceSaveHeader.Read(new Trickle(Encoding.UTF8.GetBytes($"name: {name}\n---\nrest")), "save").Name);
    }

    [Fact]
    public void AHeaderWithoutAnEndIsReadUpToTheLimitOnly()
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes("name: " + new string('n', 3 * OxceSaveHeader.MaximumBytes)));
        Assert.Throws<InvalidDataException>(() => OxceSaveHeader.Read(input, "save"));
        Assert.Equal(OxceSaveHeader.MaximumBytes, input.Position);
    }

    [Fact]
    public void AMasterIsFoundByItsWholeId()
    {
        var header = Read("mods: ['40k ver: 039', xcom1-extra]\n---\n");
        Assert.True(header.IsOf("40k"));
        Assert.False(header.IsOf("xcom1"));
        Assert.False(header.IsOf("40K"));
    }

    private static OxceSaveHeader Read(string text)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(text));
        return OxceSaveHeader.Read(input, "save");
    }

    private sealed class Trickle(byte[] bytes) : MemoryStream(bytes)
    {
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 1));
    }
}
