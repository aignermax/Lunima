using System.Text.Json;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Session;

/// <summary>Discovers the app-owned windows available for screenshot capture.</summary>
public sealed class ListWindowsTool(AppWindowSnapshots windows) : IAgentBridgeTool
{
    /// <inheritdoc/>
    public string Name => "list_windows";
    /// <inheritdoc/>
    public string Description => "List open Lunima windows with stable lifetime id, title and kind. Pass an id to screenshot(window=id). Windowless hosts return [].";
    /// <inheritdoc/>
    public object InputSchema => new { type = "object", properties = new { } };
    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments) => Task.FromResult(windows.List());
}
