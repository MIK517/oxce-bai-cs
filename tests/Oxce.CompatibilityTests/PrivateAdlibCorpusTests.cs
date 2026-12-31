using Oxce.Core.Compatibility;
using Oxce.Formats.Binary;
using Oxce.Formats.Containers;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The AdLib tracks of the original UFO through the port's player and chips, as the reference's own leave them (<c>tools/capture-adlib-player-reference.ps1 -CatPath</c>): four minutes of ticks, with some samples behind each and
/// all of both chips' state every 50 ticks, and how often the track was started. Some entries have the same track.
/// </summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateAdlibCorpusTests
{
    [Theory]
    [InlineData("ADLIB.CAT", "A9FFA4DD370C4345 1, A9FFA4DD370C4345 1, 8DE88ABB36C8E787 1, DEED9DB42802236A 1, DEED9DB42802236A 1, A9FFA4DD370C4345 1, 3A76B39EA36F43F2 1, 3A76B39EA36F43F2 1, 0558B7BF59E92F78 1, " +
        "12E3807B1720DED0 1, 9502D7F051C28932 3, 269A8A331EFBE112 4, 3ECB447CBE323A3D 3, 12E3807B1720DED0 1, 12E3807B1720DED0 1, 12E3807B1720DED0 1, 12E3807B1720DED0 1, F53C040238E81248 1, C8A514B497488937 1, " +
        "646C22CD213F7E72 16, 4AE19398E7152CB3 15, 959D8A839F1B5F48 5")]
    [InlineData("AINTRO.CAT", "F4DEE683AFC6322D 16, 3F56B2583BA3CF58 15, 959D8A839F1B5F48 5")]
    public void TheOriginalTracksAreAsTheReferencePlaysThem(string file, string expected)
    {
        var path = Path.Combine(TestFixtures.RequirePrivateInstallation(), "UFO", "SOUND", file);
        var archive = CatArchive.Parse(BinaryDataReader.FromFile(path), validationMode: InputValidationMode.Compatibility);
        var actual = new string[archive.Entries.Count];
        Parallel.For(0, actual.Length, index =>
        {
            var (hashes, starts) = OplStateHash.Play(archive[index].Data, 1, 17_000, 50, 17_000);
            actual[index] = $"{hashes[0]} {starts}";
        });
        Assert.Equal(expected.Split(", "), actual);
    }
}
