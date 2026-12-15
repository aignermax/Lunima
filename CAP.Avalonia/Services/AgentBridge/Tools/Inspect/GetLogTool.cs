using System.Text.Json;
using CAP_Core;
using CAP_Contracts.Logger;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Inspect;

/// <summary>Reads a bounded tail of the existing error console on the catalog's UI thread.</summary>
public sealed class GetLogTool(ErrorConsoleService console) : IAgentBridgeTool
{
    /// <summary>Maximum UTF-8 bytes of the serialized tool result, excluding the JSON-RPC envelope.</summary>
    public const int MaxResponseBytes = 64 * 1024;
    /// <summary>Maximum UTF-16 code units returned per message.</summary>
    public const int MaxMessageCharacters = 4096;

    /// <inheritdoc/>
    public string Name => "get_log";
    /// <inheritdoc/>
    public string Description => "Read the last matching error-console entries, oldest first, with UTC timestamps. " +
        "Filters combine with AND. Only the console's retained 100 entries are available. " +
        "Reports truncation; messages are capped at 4096 characters and the tool result at 64 KiB.";
    /// <inheritdoc/>
    public object InputSchema => new
    {
        type = "object", additionalProperties = false,
        properties = new
        {
            limit = new { type = "integer", minimum = 1, maximum = ErrorConsoleService.MaxEntries,
                @default = ErrorConsoleService.MaxEntries },
            level = new { type = "string", @enum = Enum.GetNames<LogLevel>(), description = "Exact severity (case-insensitive)." },
            since = new { type = "string", format = "date-time", description = "Inclusive ISO 8601 timestamp with Z or explicit offset." },
            text = new { type = "string", description = "Ordinal case-insensitive message substring; not a regular expression." }
        }
    };

    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments)
    {
        try { return Task.FromResult(Read(LogQuery.Parse(arguments))); }
        catch (ArgumentException ex) { return Task.FromResult(AgentToolResult.Error(ex.Message)); }
    }

    private AgentToolResult Read(LogQuery query)
    {
        var matches = console.Entries.Where(entry =>
            (query.Level is null || entry.Level == query.Level) &&
            (query.Since is null || entry.TimeStamp.ToUniversalTime() >= query.Since.Value.UtcDateTime) &&
            (query.Text is null || entry.Message.Contains(query.Text, StringComparison.OrdinalIgnoreCase))).ToList();
        var entries = new List<LogEntry>();
        var result = Describe(entries, matches.Count);
        foreach (var entry in matches.TakeLast(query.Limit).Reverse())
        {
            entries.Insert(0, ToEntry(entry));
            var candidate = Describe(entries, matches.Count);
            if (JsonSerializer.SerializeToUtf8Bytes(candidate).Length > MaxResponseBytes) break;
            result = candidate;
        }
        return result;
    }

    private AgentToolResult Describe(List<LogEntry> entries, int matchedCount) => AgentToolResult.Json(new
    {
        Entries = entries, MatchedCount = matchedCount, ReturnedCount = entries.Count,
        Truncated = entries.Count < matchedCount || entries.Any(e => e.MessageTruncated),
        RetainedCount = console.Entries.Count, RetentionLimit = ErrorConsoleService.MaxEntries,
        MaxResponseBytes, MaxMessageCharacters
    });

    private static LogEntry ToEntry(Log entry)
    {
        var length = Math.Min(entry.Message.Length, MaxMessageCharacters);
        if (length < entry.Message.Length && char.IsHighSurrogate(entry.Message[length - 1])) length--;
        return new(entry.TimeStamp.ToUniversalTime(), entry.Level.ToString(), entry.Message[..length],
            length < entry.Message.Length);
    }

    private sealed record LogEntry(DateTime Timestamp, string Level, string Message, bool MessageTruncated);

    private sealed record LogQuery(int Limit, LogLevel? Level, DateTimeOffset? Since, string? Text)
    {
        public static LogQuery Parse(JsonElement arguments)
        {
            if (arguments.ValueKind != JsonValueKind.Object) throw new ArgumentException("Arguments must be an object.");
            var limit = ErrorConsoleService.MaxEntries;
            LogLevel? level = null;
            DateTimeOffset? since = null;
            string? text = null;
            foreach (var property in arguments.EnumerateObject())
            {
                var value = property.Value;
                switch (property.Name)
                {
                    case "limit":
                        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out limit) ||
                            limit < 1 || limit > ErrorConsoleService.MaxEntries)
                            throw new ArgumentException($"limit must be an integer from 1 to {ErrorConsoleService.MaxEntries}.");
                        break;
                    case "level":
                        var name = ReadString(value, "level");
                        if (!Enum.GetNames<LogLevel>().Contains(name, StringComparer.OrdinalIgnoreCase))
                            throw new ArgumentException("level must be Trace, Debug, Info, Warn, Error or Fatal.");
                        level = Enum.Parse<LogLevel>(name, true);
                        break;
                    case "since":
                        since = ReadTimestamp(value);
                        break;
                    case "text": text = ReadString(value, "text"); break;
                    default: throw new ArgumentException("Unknown get_log argument; use limit, level, since or text.");
                }
            }
            return new(limit, level, since, text);
        }

        private static string ReadString(JsonElement value, string name) => value.ValueKind == JsonValueKind.String
            ? value.GetString()! : throw new ArgumentException($"{name} must be a string.");

        private static DateTimeOffset ReadTimestamp(JsonElement value)
        {
            var text = ReadString(value, "since");
            var hasOffset = text.EndsWith('Z') || (text.Length >= 6 && text[^3] == ':' && text[^6] is '+' or '-');
            if (!hasOffset || !value.TryGetDateTimeOffset(out var timestamp))
                throw new ArgumentException("since must be an ISO 8601 timestamp with Z or an explicit offset.");
            return timestamp;
        }
    }
}
