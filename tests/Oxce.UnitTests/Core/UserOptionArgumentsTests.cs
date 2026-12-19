using Oxce.Core.Options;
using Xunit;

namespace Oxce.UnitTests.Core;

/// <summary><c>OptionInfo::load</c> of the command line's map (<c>OptionInfo.cpp:131-169</c>; Phase 8 branch 2 S2).</summary>
public sealed class UserOptionArgumentsTests
{
    [Theory]
    [InlineData("strafe", "true", "true")]
    [InlineData("strafe", " \ttrue", "true")]
    [InlineData("strafe", "truely", "true")]
    // std::boolalpha: the two lower-case words only, and a failed read gives false.
    [InlineData("strafe", "True", "false")]
    [InlineData("strafe", "1", "false")]
    [InlineData("strafe", "tru", "false")]
    [InlineData("strafe", "", "false")]
    [InlineData("displayWidth", "800", "800")]
    [InlineData("displayWidth", " +0800px", "800")]
    [InlineData("displayWidth", "-12", "-12")]
    [InlineData("displayWidth", "0x10", "0")]
    [InlineData("displayWidth", "wide", "0")]
    [InlineData("displayWidth", "-", "0")]
    [InlineData("displayWidth", "", "0")]
    [InlineData("displayWidth", "99999999999999999999999", "2147483647")]
    [InlineData("displayWidth", "-99999999999999999999999", "-2147483648")]
    [InlineData("displayWidth", "-2147483648", "-2147483648")]
    [InlineData("keyOk", "27", "27")]
    // SDLK_LSHIFT: only the file's load drops a modifier key.
    [InlineData("keyOk", "304", "304")]
    [InlineData("language", " de ", " de ")]
    public void AValueIsReadAsAStreamReadsIt(string id, string text, string expected)
    {
        var options = UserOptions.Defaults.With("strafe", "true").With("displayWidth", "77");
        Assert.Equal(expected, UserOptionArguments.Apply(options, Map(id, text)).Get(id));
    }

    [Fact]
    public void OnlyTheNamedOptionsChangeAndAnUnknownKeyDoesNothing()
    {
        var options = UserOptions.Defaults.With("strafe", "true");
        var applied = UserOptionArguments.Apply(options, new Dictionary<string, string> { ["displaywidth"] = "800", ["nosuchoption"] = "1" });
        Assert.Equal(["displayWidth"], UserOptionCatalog.All.Where(info => applied.Get(info.Id) != options.Get(info.Id)).Select(static info => info.Id));
        Assert.Empty(applied.Unrecognized);
    }

    [Fact]
    public void TheSessionsStoreHoldsWhatWasSavedAlsoWhenTheFileRefusesIt()
    {
        var saved = new InMemoryUserOptionsStore(UserOptions.Defaults, [new("xcom1", true)]);
        var session = new SessionUserOptionsStore(saved, UserOptions.Defaults.With("strafe", "true"), saved.LoadMods());
        Assert.True(session.Load().GetBool("strafe"));
        Assert.False(saved.Load().GetBool("strafe"));

        session.Save(session.Load());
        Assert.True(saved.Load().GetBool("strafe"));
        session.Save(UserOptions.Defaults, [new("xcom2", true)]);
        Assert.Equal((false, "xcom2"), (saved.Load().GetBool("strafe"), Assert.Single(saved.LoadMods()!).Id));

        var refused = new SessionUserOptionsStore(new RefusingStore(), UserOptions.Defaults, null);
        Assert.Throws<IOException>(() => refused.Save(UserOptions.Defaults.With("strafe", "true"), [new("xcom2", true)]));
        Assert.Equal((true, "xcom2"), (refused.Load().GetBool("strafe"), Assert.Single(refused.LoadMods()!).Id));
        Assert.Throws<IOException>(() => refused.Save(UserOptions.Defaults));
        Assert.False(refused.Load().GetBool("strafe"));
    }

    private static Dictionary<string, string> Map(string id, string text) => new() { [UserOptionArguments.ToLower(id)] = text };

    private sealed class RefusingStore : IUserOptionsStore
    {
        public UserOptions Load() => throw new IOException();

        public IReadOnlyList<UserModEntry>? LoadMods() => throw new IOException();

        public void Save(UserOptions options) => throw new IOException();

        public void Save(UserOptions options, IReadOnlyList<UserModEntry> mods) => throw new IOException();
    }
}
