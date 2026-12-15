using System.Text.Json;
using CAP_Core;
using CAP.Avalonia.Services.AgentBridge.Tools.Inspect;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Edit;

/// <summary>
/// <c>redo</c>: re-applies the most recently undone step of the shared history — exactly what the
/// user's Ctrl+Y would redo.
/// </summary>
public sealed class RedoTool : IAgentBridgeTool
{
    private readonly AgentDesignSession _session;
    private readonly HistoryStepToolRunner _runner;

    /// <summary>Creates the tool.</summary>
    /// <param name="session">The open design and its shared history.</param>
    /// <param name="console">Error console that records failed steps; optional in tests.</param>
    public RedoTool(AgentDesignSession session, ErrorConsoleService? console = null)
    {
        _session = session;
        _runner = new HistoryStepToolRunner(session, console);
    }

    /// <inheritdoc/>
    public string Name => "redo";

    /// <inheritdoc/>
    public string Description =>
        "Redo the step the last undo reverted (Ctrl+Y). " +
        "Waits for re-routing and returns the blocked connections afterwards.";

    /// <inheritdoc/>
    public object InputSchema => new { type = "object", properties = new { } };

    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments) => ExecuteCoreAsync(arguments, null);

    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments, AgentToolContext context) => ExecuteCoreAsync(arguments, context);

    private Task<AgentToolResult> ExecuteCoreAsync(JsonElement arguments, AgentToolContext? context)
    {
        var commands = _session.Commands;
        var description = commands.RedoDescription;
        return _runner.RunAsync(context, "redo", commands.Redo, () => commands.CanRedo, routed => AgentToolResult.Json(new
        {
            Redone = description,
            RemainingRedoSteps = commands.RedoCount,
            RoutingComplete = routed,
            Routing = ConnectionSnapshot.Report(_session),
        }));
    }
}
