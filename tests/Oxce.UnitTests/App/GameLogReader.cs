namespace Oxce.UnitTests.App;

/// <summary>
/// Reads <c>openxcom.log</c> while the game can write to it. <see cref="GameLog"/> opens the file for each line, from the thread of the load too, and
/// <see cref="File.ReadAllLines(string)"/> lets no writer have it open: the read fails during a line, and a line fails during the read.
/// </summary>
internal static class GameLogReader
{
    public static string[] ReadAllLines(string path)
    {
        using var reader = new StreamReader(Open(path));
        var lines = new List<string>();
        while (reader.ReadLine() is { } line) lines.Add(line);
        return [.. lines];
    }

    public static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
}
