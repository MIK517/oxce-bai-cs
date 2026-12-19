using System.Globalization;
using System.Security;
using System.Text;
using Microsoft.Extensions.Logging;
using Oxce.Core.Diagnostics;
using Oxce.Engine.Diagnostics;

/// <summary>
/// <c>openxcom.log</c> (<c>Logger.h</c>, <c>CrossPlatform::log</c>): the logging provider of the app (ADR 0009, ADR 0054). Lines written before
/// <see cref="Open"/> wait for it and are then filtered by its level. A file that cannot be written stops nothing: the lines wait for the next one that can.
/// </summary>
/// <param name="echo">The console's error stream, which the reference writes to before the file is named and at the levels of a debug build or <c>verboseLogging</c>; null for none.</param>
/// <param name="now">The clock of the lines, the local time by default.</param>
internal sealed class GameLog(TextWriter? echo = null, Func<DateTime>? now = null) : ILoggerProvider
{
    public const string FileName = "openxcom.log";

    /// <summary>LOG_BUFFER_LIMIT: past it the earliest waiting line is dropped.</summary>
    internal const int BufferLimit = 1 << 10;

    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false);

    private readonly Lock _sync = new();
    private readonly Queue<(LogLevel Level, string Line)> _waiting = new();
    private readonly Func<DateTime> _now = now ?? (static () => DateTime.Now);
    private LogLevel _minimum = LogLevel.Trace;
    private bool _failed;
    private IDiagnosticSink? _diagnostics;

    /// <summary>The file, for the start screen's advice; null until <see cref="Open"/>.</summary>
    public string? Path { get; private set; }

    /// <summary>Where the loaders, the language and the screens report to.</summary>
    public IDiagnosticSink Diagnostics => _diagnostics ??= new LoggingDiagnosticSink(CreateLogger("OXCE"));

    /// <summary>The level of <c>Options::init</c>: everything with <c>verboseLogging</c>, else debug lines in a debug build only. It is read once, at the start.</summary>
    public static LogLevel MinimumLevel(bool verboseLogging) => verboseLogging ? LogLevel.Trace :
#if DEBUG
        LogLevel.Debug;
#else
        LogLevel.Information;
#endif

    /// <summary><c>setLogFileName</c>: the last game's file is deleted; the waiting lines follow with the next one written.</summary>
    public void Open(string path, LogLevel minimum)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        lock (_sync)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception error) when (IsFileError(error))
            {
                // The reference ignores the failure too; the lines are appended if they can be.
            }

            (Path, _minimum) = (path, minimum);
        }
    }

    public void Write(LogLevel level, string message)
    {
        lock (_sync)
        {
            if (!IsEnabled(level)) return;
            var line = Format(level, message);
            if (Path is null || _minimum <= LogLevel.Debug) echo?.Write(line);
            Enqueue(level, line);
            if (Path is null) return;
            while (_waiting.TryPeek(out var waiting))
            {
                if (waiting.Level >= _minimum && Append(Path, waiting.Line) is { } error)
                {
                    // Once for each run of failures, where the reference adds a line at every try.
                    if (!_failed) Enqueue(LogLevel.Error, Format(LogLevel.Error, $"Failed to append to '{Path}': {error}"));
                    _failed = true;
                    return;
                }

                _waiting.Dequeue();
            }

            _failed = false;
        }
    }

    public ILogger CreateLogger(string categoryName) => new Logger(this);

    public void Dispose()
    {
    }

    private bool IsEnabled(LogLevel level) => level != LogLevel.None && level >= _minimum;

    private void Enqueue(LogLevel level, string line)
    {
        if (_waiting.Count > BufferLimit) _waiting.Dequeue();
        _waiting.Enqueue((level, line));
    }

    private string Format(LogLevel level, string message) =>
        $"[{_now().ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture)}]\t[{Name(level)}]\t{message}\n";

    // logToFile: the file is opened for each line, so a player can read or delete it while the game runs.
    private static string? Append(string path, string line)
    {
        try
        {
            File.AppendAllText(path, line, Encoding);
            return null;
        }
        catch (Exception error) when (IsFileError(error))
        {
            return error.Message;
        }
    }

    private static bool IsFileError(Exception error) =>
        error is IOException or UnauthorizedAccessException or NotSupportedException or SecurityException;

    private static string Name(LogLevel level) => level switch
    {
        LogLevel.Critical => "FATAL",
        LogLevel.Error => "ERROR",
        LogLevel.Warning => "WARN",
        LogLevel.Information => "INFO",
        LogLevel.Debug => "DEBUG",
        _ => "VERB",
    };

    private sealed class Logger(GameLog log) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => log.IsEnabled(logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);
            // The adapter's text has no place: a diagnostic of a file names it here.
            if (state is IReadOnlyList<KeyValuePair<string, object?>> fields && Field(fields, "Source") is { } source)
                message += $" ({source}:{Field(fields, "Line")})";
            if (exception is not null) message += "\n" + exception;
            log.Write(logLevel, message);
        }

        private static object? Field(IReadOnlyList<KeyValuePair<string, object?>> fields, string key) =>
            fields.FirstOrDefault(field => field.Key == key).Value;
    }
}
