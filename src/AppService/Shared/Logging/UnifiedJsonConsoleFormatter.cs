using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;

namespace Shared.Logging;

public sealed class UnifiedJsonConsoleFormatter : ConsoleFormatter
{
    public const string FormatterName = "unified-json";

    public UnifiedJsonConsoleFormatter() : base(FormatterName)
    {
    }

    public override void Write<TState>(
        in LogEntry<TState> logEntry,
        IExternalScopeProvider? scopeProvider,
        TextWriter textWriter)
    {
        var scopeValues = new Dictionary<string, object?>(StringComparer.Ordinal);

        scopeProvider?.ForEachScope(
            static (scope, values) =>
            {
                if (scope is IEnumerable<KeyValuePair<string, object?>> properties)
                {
                    foreach (var property in properties)
                    {
                        values[property.Key] = property.Value;
                    }
                }
            },
            scopeValues);

        var serviceName = ReadString(scopeValues, "service")
            ?? Environment.GetEnvironmentVariable("SERVICE_NAME")
            ?? "unknown";

        var message = logEntry.Formatter(logEntry.State, logEntry.Exception) ?? string.Empty;

        var record = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Timestamp"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            ["level"] = logEntry.LogLevel.ToString(),
            ["service"] = serviceName,
            ["message"] = message,
            ["correlation_id"] = ReadString(scopeValues, "correlation_id"),
            ["order_id"] = ReadString(scopeValues, "order_id"),
            ["user_id"] = ReadString(scopeValues, "user_id"),
            ["exception"] = logEntry.Exception?.ToString()
                ?? ReadString(scopeValues, "exception")
        };

        textWriter.WriteLine(JsonSerializer.Serialize(record));
    }

    private static string? ReadString(
        IReadOnlyDictionary<string, object?> values,
        string key)
    {
        if (!values.TryGetValue(key, out var value) || value is null)
        {
            return null;
        }

        return value as string
            ?? Convert.ToString(value, CultureInfo.InvariantCulture);
    }
}