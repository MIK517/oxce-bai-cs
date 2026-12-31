using System.Text.Json;
using Oxce.Core.Options;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The port's user option catalog against the reference's (ADR 0046): the <c>user-options</c> oracle is every <c>OptionInfo</c> that
/// <c>Options::create</c> registers on desktop Windows, captured by compiling the reference's registration functions verbatim.
/// </summary>
public sealed class UserOptionCatalogTests
{
    private static List<JsonElement> Oracle()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("user-options");
        return oracle.RootElement.EnumerateArray().Select(static row => row.Clone()).ToList();
    }

    [Fact]
    public void TheOracleHoldsEveryRegisteredOptionOnce()
    {
        var rows = Oracle();
        Assert.Equal(382, rows.Count);
        Assert.Equal(rows.Count, rows.Select(static row => row.GetProperty("id").GetString()).Distinct().Count());
        Assert.Equal(300, rows.Count(static row => row.GetProperty("category").GetString()!.Length != 0));
    }

    [Fact]
    public void TheCatalogIsEveryRegisteredOptionInRegistrationOrder()
    {
        var expected = Oracle();
        // The port's own options come after all of the reference's.
        Assert.Equal(UserOptionCatalog.PortOnly, UserOptionCatalog.All.Skip(expected.Count));
        Assert.Equal([UserOptionCatalog.OthersPlayPressId, UserOptionCatalog.SoundFontId, UserOptionCatalog.AmbienceVolumeId, UserOptionCatalog.OriginalSampleSpeedId], UserOptionCatalog.PortOnly.Select(static info => info.Id));
        Assert.All(UserOptionCatalog.All, static info => Assert.Equal((info.Id.StartsWith("port", StringComparison.Ordinal), info.Id.StartsWith("port", StringComparison.Ordinal) && info.Id != UserOptionCatalog.OthersPlayPressId), (info.Owner == UserOptionOwner.Port, info.PlayerOnly)));
        for (var index = 0; index < expected.Count; index++)
        {
            var row = expected[index];
            var info = UserOptionCatalog.All[index];
            Assert.Equal(row.GetProperty("id").GetString(), info.Id);
            Assert.Equal(row.GetProperty("type").GetString(), info.Type switch
            {
                UserOptionType.Boolean => "bool",
                UserOptionType.Number => "int",
                UserOptionType.Text => "string",
                _ => "key",
            });
            Assert.Equal(row.GetProperty("default").GetString(), info.Default);
            Assert.Equal(row.GetProperty("category").GetString(), info.Category);
            Assert.Equal(row.GetProperty("description").GetString(), info.Description);
            Assert.Equal(row.GetProperty("owner").GetString(), info.Owner switch
            {
                UserOptionOwner.OpenXcom => "OXC",
                UserOptionOwner.Extended => "OXCE",
                _ => "OTHER",
            });
        }
    }

    [Fact]
    public void TheFlagIsAnOptionWithoutACategory()
    {
        var flag = Assert.Single(Oracle(), static row => row.GetProperty("id").GetString() == UserOptionCatalog.RecommendedOptionsWereSetId);
        Assert.Equal(string.Empty, flag.GetProperty("category").GetString());
        Assert.Equal("false", flag.GetProperty("default").GetString());
        Assert.True(UserOptionCatalog.TryGet(UserOptionCatalog.RecommendedOptionsWereSetId, out var info));
        Assert.Equal(string.Empty, info.Category);
        Assert.False(UserOptions.Defaults.RecommendedOptionsWereSet);
    }

    [Theory]
    [InlineData("canTransferCraftsWhileAirborne", "false", "STR_GEOSCAPE")]
    [InlineData("oxceEnableOffCentreShooting", "false", "STR_BATTLESCAPE")]
    [InlineData("battleAutoEnd", "false", "STR_BATTLESCAPE")]
    [InlineData("oxceAutomaticPromotions", "true", "STR_BATTLESCAPE")]
    [InlineData("strafe", "false", "STR_BATTLESCAPE")]
    public void TheOptionsThePortReadsAreCatalogedWithTheirDefaults(string id, string expectedDefault, string category)
    {
        Assert.True(UserOptionCatalog.TryGet(id, out var info));
        Assert.Equal(expectedDefault, info.Default);
        Assert.Equal(category, info.Category);
        Assert.Equal(expectedDefault, UserOptions.Defaults.Get(id));
    }

    [Theory]
    [InlineData("soldierDiaries", UserOptionType.Boolean, "true")]
    [InlineData("debug", UserOptionType.Boolean, "false")]
    [InlineData("language", UserOptionType.Text, "")]
    public void TheOptionsWithoutACategoryAreHeldToo(string id, UserOptionType type, string expectedDefault)
    {
        Assert.True(UserOptionCatalog.TryGet(id, out var info));
        Assert.Equal(string.Empty, info.Category);
        Assert.Equal(type, info.Type);
        Assert.Equal(expectedDefault, info.Default);
    }
}
