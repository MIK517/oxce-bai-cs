using Oxce.Formats.Yaml;

namespace Oxce.Savegames.Oxce;

/// <summary>
/// A save's first document as <c>SavedGame::getSaveInfo</c> reads it for the list of saves: the values as written, with the
/// reference's defaults. The campaign behind it is not read.
/// </summary>
/// <param name="Name">The campaign's name; null when the document has none.</param>
/// <param name="Time">The campaign's time; its values are not checked.</param>
/// <param name="Mods">The mods' names, with their versions.</param>
/// <param name="Ironman">Whether the campaign has one save only.</param>
public sealed record OxceSaveHeader(string? Name, OxceSaveHeaderTime Time, IReadOnlyList<string> Mods, bool Ironman)
{
    /// <summary>The most of a file that is read in search of the header's end.</summary>
    public const int MaximumBytes = 1024 * 1024;

    private const int ChunkSize = 4096;

    /// <summary>The battle's turn; null for a save of the geoscape.</summary>
    public int? Turn { get; init; }

    /// <summary>The battle's mission; null without a turn.</summary>
    public string? Mission { get; init; }

    /// <summary>Reads the header of the file. As in the reference, a file without a second document has an empty header.</summary>
    /// <exception cref="InvalidDataException">No end of the header within <see cref="MaximumBytes"/>, or a turn without a mission.</exception>
    /// <exception cref="YamlFormatException">The header is no YAML, or a value has the wrong type.</exception>
    public static OxceSaveHeader ReadFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, ChunkSize);
        return Read(input, Path.GetFileName(path));
    }

    public static OxceSaveHeader Read(Stream input, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(input);
        using var header = new MemoryStream(ReadBytes(input), writable: false);
        var documents = YamlCompatibilityReader.Parse(header, sourceName, new YamlReadOptions { MaxBytes = MaximumBytes }).Documents;
        if (documents.Count != 1 || documents[0].Root is not YamlMappingNode map) return new OxceSaveHeader(null, new OxceSaveHeaderTime(), [], false);
        var battle = map.TryGet("turn", out var turn);
        return new OxceSaveHeader(
            map.TryGet("name", out var name) ? YamlValueReader.ReadString(name!) : null,
            map.TryGet("time", out var time) && time is YamlMappingNode timeMap ? ReadTime(timeMap) : new OxceSaveHeaderTime(),
            map.TryGet("mods", out var mods) ? YamlValueReader.ReadSequence(mods!, YamlValueReader.ReadString) : [],
            map.ReadBoolean("ironman", false))
        {
            Turn = battle ? YamlValueReader.ReadInt32(turn!) : null,
            Mission = !battle ? null
                : map.TryGet("mission", out var mission) ? YamlValueReader.ReadString(mission!)
                : throw new InvalidDataException("The save's header has a turn and no mission."),
        };
    }

    /// <summary><c>SavedGame::sanitizeModName</c>: a mod's ID without the version a save writes after it.</summary>
    public static string ModId(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        var version = label.IndexOf(" ver: ", StringComparison.Ordinal);
        return version < 0 ? label : label[..version];
    }

    /// <summary><c>_isCurrentGameType</c>: whether the save names the master; one without mods is of the first game.</summary>
    public bool IsOf(string masterId) =>
        Mods.Count == 0 ? masterId == "xcom1" : Mods.Any(label => ModId(label) == masterId);

    // CrossPlatform::getYamlSaveHeaderRaw and YamlRootNodeReader's cut: up to the line break before the second document's "---".
    private static byte[] ReadBytes(Stream input)
    {
        var bytes = new byte[ChunkSize];
        var length = 0;
        while (true)
        {
            if (length == bytes.Length)
            {
                if (length == MaximumBytes) throw new InvalidDataException($"The save's header does not end within {MaximumBytes} bytes.");
                Array.Resize(ref bytes, Math.Min(MaximumBytes, bytes.Length * 2));
            }

            var read = input.Read(bytes, length, bytes.Length - length);
            if (read == 0) return [];
            // The mark may begin in the chunk before.
            var from = Math.Max(0, length - 3);
            length += read;
            var end = bytes.AsSpan(from, length - from).IndexOf("\n---"u8);
            if (end >= 0) return bytes[..(from + end + 1)];
        }
    }

    private static OxceSaveHeaderTime ReadTime(YamlMappingNode map) => new(
        map.ReadInt32("day", 1), map.ReadInt32("month", 1), map.ReadInt32("year", 1999), map.ReadInt32("hour", 12), map.ReadInt32("minute", 0));
}

/// <summary>What the list of saves shows of a campaign's time, with the first moment of a new game as the default.</summary>
public sealed record OxceSaveHeaderTime(int Day = 1, int Month = 1, int Year = 1999, int Hour = 12, int Minute = 0);
