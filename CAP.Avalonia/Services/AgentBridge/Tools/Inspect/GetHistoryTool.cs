using System.Text.Json;
using CAP.Avalonia.Commands.History;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Inspect;

/// <summary>Read-only bounded undo/redo descriptions and recent editing events.</summary>
public sealed class GetHistoryTool(AgentDesignSession session) : IAgentBridgeTool
{
    /// <inheritdoc/>
    public string Name => "get_history";
    /// <inheritdoc/>
    public string Description => "Read shared undo/redo entries (next first) and recent editing events " +
        "(oldest first), with UTC timestamps, affected IDs, edit scope and depths. " +
        "Legacy metadata is explicitly unknown; derived routing changes are not included. " +
        $"Retains {EditingHistory.Limit} events; up to {EditingHistory.FieldLimit} complete GUIDs per field " +
        $"and {EditingHistory.TextLimit} characters per description. " +
        "In-memory only; new/open clears history. Truncation and eviction counts are returned.";
    /// <inheritdoc/>
    public object InputSchema => new
    {
        type = "object",
        properties = new
        {
            limit = new { type = "integer", minimum = 1, maximum = EditingHistory.Limit,
                @default = EditingHistory.DefaultLimit, description = "Maximum entries per undo, redo and event list." },
        },
        additionalProperties = false,
    };

    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments)
    {
        var limit = EditingHistory.DefaultLimit;
        if (arguments.TryGetProperty("limit", out var value)
            && (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out limit)
                || limit is < 1 or > EditingHistory.Limit))
            return Task.FromResult(AgentToolResult.Error($"limit must be an integer from 1 to {EditingHistory.Limit}."));
        return Task.FromResult(AgentToolResult.Json(session.Commands.ReadHistory(limit)));
    }
}
