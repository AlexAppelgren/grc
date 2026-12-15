using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;

namespace ComplianceWatch.Platform.Http;

/// <summary>
/// One JSON line per log entry, in the fields Cloud Logging reads from a container's stdout:
/// <c>severity</c> and <c>message</c>, plus the entry's named values and what the scopes around
/// it say about where it was written: the request, the scheduled job or the outbox event. An
/// exception is written as its type and its stack frames (<c>stack_trace</c>), never its
/// message: a message can hold content, a database error quotes the row, and content never
/// reaches the logs.
/// </summary>
public sealed class CloudLogFormatter() : ConsoleFormatter(Name)
{
    public new const string Name = "cloud";

    /// <summary>The scope values that are written. Any other scope value is left out: the framework's own scopes carry paths.</summary>
    private static readonly string[] Scoped = ["requestId", "job", "outboxEventId"];

    public override void Write<TState>(in LogEntry<TState> logEntry, IExternalScopeProvider? scopeProvider, TextWriter textWriter)
    {
        var message = logEntry.Formatter(logEntry.State, logEntry.Exception);
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("severity", Severity(logEntry.LogLevel));
            json.WriteString("message", message);
            json.WriteString("category", logEntry.Category);
            if (logEntry.EventId.Id != 0) json.WriteNumber("eventId", logEntry.EventId.Id);
            if (logEntry.Exception is { } error)
            {
                json.WriteString("error", error.GetType().Name);
                json.WriteString("stack_trace", Frames(error));
            }
            // A name is written once: the entry's own value wins over a scope's.
            var names = new HashSet<string>(StringComparer.Ordinal) { "severity", "message", "category", "eventId", "error", "stack_trace", "{OriginalFormat}" };
            if (logEntry.State is IReadOnlyList<KeyValuePair<string, object?>> values)
                foreach (var (key, value) in values)
                    if (names.Add(key)) json.WriteString(key, Convert.ToString(value, CultureInfo.InvariantCulture));
            scopeProvider?.ForEachScope((scope, writer) =>
            {
                if (scope is not IEnumerable<KeyValuePair<string, object?>> pairs) return;
                foreach (var (key, value) in pairs)
                    if (Scoped.Contains(key) && names.Add(key)) writer.WriteString(key, Convert.ToString(value, CultureInfo.InvariantCulture));
            }, json);
            json.WriteEndObject();
        }
        textWriter.WriteLine(Encoding.UTF8.GetString(buffer.ToArray()));
    }

    /// <summary>The type and the frames of an exception and of each one inside it, outermost first, without any message.</summary>
    private static string Frames(Exception error)
    {
        var text = new StringBuilder();
        for (var at = error; at is not null; at = at.InnerException)
            text.Append(at.GetType().FullName).Append('\n').Append(at.StackTrace).Append('\n');
        return text.ToString();
    }

    /// <summary>Cloud Logging's LogSeverity names.</summary>
    public static string Severity(LogLevel level) => level switch
    {
        LogLevel.Trace or LogLevel.Debug => "DEBUG",
        LogLevel.Information => "INFO",
        LogLevel.Warning => "WARNING",
        LogLevel.Error => "ERROR",
        LogLevel.Critical => "CRITICAL",
        _ => "DEFAULT",
    };
}

/// <summary>
/// A value from a request, made safe to put in a log line: without line breaks, so it cannot
/// start a line of its own where logs are read as text (the local console; Cloud Logging gets
/// JSON, which escapes them anyway).
/// </summary>
public static class LogSafe
{
    public static string OneLine(string? value) =>
        value is null ? "" : value.Replace("\r", "", StringComparison.Ordinal).Replace("\n", "", StringComparison.Ordinal);
}
