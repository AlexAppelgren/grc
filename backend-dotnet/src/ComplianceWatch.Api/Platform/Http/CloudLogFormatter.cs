using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;

namespace ComplianceWatch.Platform.Http;

/// <summary>
/// One JSON line per log entry, in the fields Cloud Logging reads from a container's stdout:
/// <c>severity</c> and <c>message</c>, plus the entry's named values. An exception is written as
/// its type only: its message can hold content, which never reaches the logs.
/// </summary>
public sealed class CloudLogFormatter() : ConsoleFormatter(Name)
{
    public new const string Name = "cloud";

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
            if (logEntry.Exception is not null) json.WriteString("error", logEntry.Exception.GetType().Name);
            if (logEntry.State is IReadOnlyList<KeyValuePair<string, object?>> values)
                foreach (var (key, value) in values)
                    if (key != "{OriginalFormat}" && key is not ("severity" or "message" or "category" or "eventId" or "error"))
                        json.WriteString(key, Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture));
            json.WriteEndObject();
        }
        textWriter.WriteLine(System.Text.Encoding.UTF8.GetString(buffer.ToArray()));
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
