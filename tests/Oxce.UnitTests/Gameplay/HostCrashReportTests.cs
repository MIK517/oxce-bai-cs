using Oxce.Gameplay.Sessions;
using Xunit;

namespace Oxce.UnitTests.Gameplay;

/// <summary>Audit UI7: an exception that escaped the host's frame loop is written to a crash report in the user folder.</summary>
public sealed class HostCrashReportTests
{
    [Fact]
    public void TheReportNamesTheTimeAndHoldsTheWholeException()
    {
        var folder = Path.Combine(Path.GetTempPath(), "oxce-crash-" + Guid.NewGuid().ToString("N"));
        try
        {
            Exception error;
            try { throw new InvalidOperationException("broken frame"); }
            catch (InvalidOperationException thrown) { error = thrown; }
            var path = HostCrashReport.Write(folder, error, new DateTimeOffset(2026, 12, 13, 10, 20, 30, TimeSpan.FromHours(2)));

            Assert.Equal(Path.Combine(folder, "crash-20261213-082030.log"), path);
            var text = File.ReadAllText(path!);
            Assert.Contains("Time (UTC): 2026-12-13T08:20:30", text, StringComparison.Ordinal);
            Assert.Contains("No save was written on this exit.", text, StringComparison.Ordinal);
            Assert.Contains("System.InvalidOperationException: broken frame", text, StringComparison.Ordinal);
            Assert.Contains(nameof(TheReportNamesTheTimeAndHoldsTheWholeException), text, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void AReportThatCannotBeWrittenIsNullNotASecondFailure()
    {
        // A file where the folder should be: the folder cannot be created.
        var blocker = Path.GetTempFileName();
        try
        {
            Assert.Null(HostCrashReport.Write(blocker, new InvalidOperationException("x"), DateTimeOffset.UnixEpoch));
        }
        finally { File.Delete(blocker); }
    }
}
