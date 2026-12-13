using System.Globalization;
using System.Text;

namespace Oxce.Gameplay.Sessions;

/// <summary>
/// The host's last resort (audit UI7): an exception that escaped the frame loop is written to a crash report in the user
/// folder, and the exit then writes no save, since the campaign may hold a half-applied step.
/// </summary>
public static class HostCrashReport
{
    /// <summary>
    /// Writes <paramref name="error"/> to <c>crash-yyyyMMdd-HHmmss.log</c> in <paramref name="folder"/> and returns its path,
    /// or null when the report itself cannot be written (the caller still prints the error).
    /// </summary>
    public static string? Write(string folder, Exception error, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(error);
        var path = Path.Combine(folder, "crash-" + now.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".log");
        var text = new StringBuilder()
            .Append("Time (UTC): ").AppendLine(now.UtcDateTime.ToString("O", CultureInfo.InvariantCulture))
            .Append("Runtime: ").AppendLine(Environment.Version.ToString())
            .AppendLine("No save was written on this exit.")
            .AppendLine()
            .AppendLine(error.ToString())
            .ToString();
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(path, text);
            return path;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
