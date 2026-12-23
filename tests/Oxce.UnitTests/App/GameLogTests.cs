using Microsoft.Extensions.Logging;
using Oxce.Core.Diagnostics;
using Xunit;

namespace Oxce.UnitTests.App;

/// <summary><c>openxcom.log</c> (<c>Logger.h</c>, <c>CrossPlatform::log</c>, <c>setLogFileName</c>; Phase 8 branch 2 S2).</summary>
public sealed class GameLogTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("oxce-log-").FullName;
    private readonly StringWriter _echo = new();

    private string LogPath => Path.Combine(_folder, GameLog.FileName);

    public void Dispose()
    {
        _echo.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private GameLog NewLog() => new(_echo, static () => new DateTime(2026, 2, 3, 14, 5, 6));

    private static string Line(string level, string message) => $"[2026-02-03_14-05-06]\t[{level}]\t{message}\n";

    [Fact]
    public void TheLinesBeforeTheFileWaitForItAndAreFilteredByItsLevel()
    {
        File.WriteAllText(LogPath, "the last game's");
        using var log = NewLog();
        log.Write(LogLevel.Debug, "early debug");
        log.Write(LogLevel.Warning, "early warning");
        // Without a file the reference's level lets everything through, to the console too.
        Assert.Equal(Line("DEBUG", "early debug") + Line("WARN", "early warning"), _echo.ToString());
        Assert.Null(log.Path);

        log.Open(LogPath, LogLevel.Information);
        Assert.False(File.Exists(LogPath));
        log.Write(LogLevel.Debug, "late debug");
        log.Write(LogLevel.Information, "Zażółć");
        Assert.Equal(Line("WARN", "early warning") + Line("INFO", "Zażółć"), File.ReadAllText(LogPath));
        Assert.NotEqual(0xEF, File.ReadAllBytes(LogPath)[0]);
        Assert.DoesNotContain("Zażółć", _echo.ToString(), StringComparison.Ordinal);
        Assert.Equal(LogPath, log.Path);
    }

    [Fact]
    public void EveryLevelHasTheReferencesNameAndAVerboseLogIsEchoed()
    {
        using var log = NewLog();
        log.Open(LogPath, GameLog.MinimumLevel(verboseLogging: true));
        foreach (var level in Enum.GetValues<LogLevel>()) log.Write(level, "x");
        Assert.Equal(["VERB", "DEBUG", "INFO", "WARN", "ERROR", "FATAL"], File.ReadAllLines(LogPath).Select(static line => line.Split('\t')[1].Trim('[', ']')));
        Assert.Equal(File.ReadAllText(LogPath), _echo.ToString());
    }

    [Fact]
    public void WithoutVerboseLoggingOnlyADebugBuildWritesDebugLines()
    {
#if DEBUG
        Assert.Equal(LogLevel.Debug, GameLog.MinimumLevel(verboseLogging: false));
#else
        Assert.Equal(LogLevel.Information, GameLog.MinimumLevel(verboseLogging: false));
#endif
    }

    [Fact]
    public void AFileThatCannotBeWrittenStopsNothingAndItsLinesFollowOnceItCan()
    {
        Directory.CreateDirectory(LogPath);
        using var log = NewLog();
        log.Open(LogPath, LogLevel.Information);
        log.Write(LogLevel.Information, "one");
        log.Write(LogLevel.Information, "two");
        Directory.Delete(LogPath);
        log.Write(LogLevel.Information, "three");

        var lines = File.ReadAllLines(LogPath);
        Assert.Equal(4, lines.Length);
        Assert.EndsWith("one", lines[0], StringComparison.Ordinal);
        // The failure is told once, however many lines it held back.
        Assert.Contains($"[ERROR]\tFailed to append to '{LogPath}'", lines[1], StringComparison.Ordinal);
        Assert.EndsWith("two", lines[2], StringComparison.Ordinal);
        Assert.EndsWith("three", lines[3], StringComparison.Ordinal);
    }

    [Fact]
    public void TheLogIsReadDuringALineAndALineIsWrittenDuringTheRead()
    {
        using var log = NewLog();
        log.Open(LogPath, LogLevel.Information);
        log.Write(LogLevel.Information, "one");
        // What File.AppendAllText opens for a line.
        using (new FileStream(LogPath, FileMode.Append, FileAccess.Write, FileShare.Read))
            Assert.EndsWith("one", Assert.Single(GameLogReader.ReadAllLines(LogPath)), StringComparison.Ordinal);
        using (GameLogReader.Open(LogPath))
            log.Write(LogLevel.Information, "two");
        Assert.Equal(Line("INFO", "one") + Line("INFO", "two"), File.ReadAllText(LogPath));
    }

    [Fact]
    public void PastTheLimitTheEarliestWaitingLineIsDropped()
    {
        using var log = new GameLog();
        for (var index = 0; index <= GameLog.BufferLimit; index++) log.Write(LogLevel.Information, $"line {index}");
        log.Open(LogPath, LogLevel.Information);
        log.Write(LogLevel.Information, "last");
        var lines = File.ReadAllLines(LogPath);
        // The reference drops one only when more than the limit wait already.
        Assert.Equal(GameLog.BufferLimit + 1, lines.Length);
        Assert.EndsWith("\tline 1", lines[0], StringComparison.Ordinal);
        Assert.EndsWith("\tlast", lines[^1], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(LogLevel.Debug, true)]
    [InlineData(LogLevel.Information, false)]
    public void AnOpenLogIsEchoedFromTheDebugLevelOn(LogLevel minimum, bool echoed)
    {
        using var log = NewLog();
        log.Open(LogPath, minimum);
        log.Write(LogLevel.Information, "x");
        Assert.Equal(echoed ? Line("INFO", "x") : "", _echo.ToString());
    }

    [Fact]
    public void AnExceptionFollowsItsMessage()
    {
        using var log = NewLog();
        log.Open(LogPath, LogLevel.Information);
        var error = new InvalidOperationException("broken");
        log.CreateLogger("x").Log(LogLevel.Error, default, "failed", error, static (state, _) => state);
        Assert.Equal(Line("ERROR", "failed\n" + error), File.ReadAllText(LogPath));
    }

    [Fact]
    public void ADiagnosticHasItsCodeAndThePlaceItSpeaksOf()
    {
        using var log = NewLog();
        log.Open(LogPath, LogLevel.Information);
        log.Diagnostics.Report(new DiagnosticEvent("X-1", DiagnosticSeverity.Trace, "not at this level"));
        log.Diagnostics.Report(new DiagnosticEvent("X-2", DiagnosticSeverity.Warning, "no place"));
        log.Diagnostics.Report(new DiagnosticEvent("X-3", DiagnosticSeverity.Critical, "bad rule",
            new SourceSpan("rules/a.rul", new SourcePosition(7, 1, 0), new SourcePosition(7, 2, 1))));
        Assert.Equal(Line("WARN", "X-2: no place") + Line("FATAL", "X-3: bad rule (rules/a.rul:7)"), File.ReadAllText(LogPath));
    }
}
