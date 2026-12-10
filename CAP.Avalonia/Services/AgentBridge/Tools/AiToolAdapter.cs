using System.Text.Json;
using CAP.Avalonia.Services.AiTools;

namespace CAP.Avalonia.Services.AgentBridge.Tools;

/// <summary>
/// Exposes an in-app assistant tool (<see cref="IAiTool"/>, from the shared
/// <see cref="IAiToolRegistry"/>) as an MCP tool, so both agents share one implementation.
/// An assistant tool signals failure by throwing <see cref="AiToolFailureException"/>; that
/// becomes an MCP tool error carrying the reason. Returned text is always a success.
/// </summary>
public sealed class AiToolAdapter : IAgentBridgeTool
{
    private readonly IAiTool _tool;

    /// <summary>Wraps <paramref name="tool"/>.</summary>
    public AiToolAdapter(IAiTool tool) => _tool = tool;

    /// <inheritdoc/>
    public string Name => _tool.Name;

    /// <inheritdoc/>
    public string Description => _tool.Description;

    /// <inheritdoc/>
    public object InputSchema => _tool.InputSchema;

    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments) =>
        RunAsync(() => _tool.ExecuteAsync(arguments));

    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments, AgentToolContext context) =>
        RunAsync(() => _tool.ExecuteAsync(arguments, context, context.CancellationToken));

    private static async Task<AgentToolResult> RunAsync(Func<Task<string>> execute)
    {
        try { return AgentToolResult.Text(await execute()); }
        catch (AiToolFailureException failure) { return AgentToolResult.Error(failure.Message); }
    }
}
