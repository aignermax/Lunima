using System.Text.Json;
using CAP_Core;
using CAP.Avalonia.Services.AgentBridge.Tools.Inspect;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Edit;

/// <summary>
/// <c>undo</c>: undoes the most recent step of the shared undo history — exactly what the
/// user's Ctrl+Z would undo, whether the step came from the agent or the user.
/// </summary>
public sealed class UndoTool : IAgentBridgeTool
{
    private readonly AgentDesignSession _session;
    private readonly HistoryStepToolRunner _runner;

    /// <summary>Creates the tool.</summary>
    /// <param name="session">The open design and its shared history.</param>
    /// <param name="console">Error console that records failed steps; optional in tests.</param>
    public UndoTool(AgentDesignSession session, ErrorConsoleService? console = null)
    {
        _session = session;
        _runner = new HistoryStepToolRunner(session, console);
    }

    /// <inheritdoc/>
    public string Name => "undo";

    /// <inheritdoc/>
    public string Description =>
        "Undo the most recent edit in Lunima's undo history (the same step Ctrl+Z would undo — it may be " +
        "a user edit). Waits for re-routing and returns the blocked connections afterwards.";

    /// <inheritdoc/>
    public object InputSchema => new { type = "object", properties = new { } };

    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments) => ExecuteCoreAsync(arguments, null);

    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments, AgentToolContext context) => ExecuteCoreAsync(arguments, context);

    private Task<AgentToolResult> ExecuteCoreAsync(JsonElement arguments, AgentToolContext? context)
    {
        var commands = _session.Commands;
        var description = commands.UndoDescription;
        return _runner.RunAsync(context, "undo", commands.Undo, () => commands.CanUndo, routed => AgentToolResult.Json(new
        {
            Undone = description,
            RemainingUndoSteps = commands.UndoCount,
            RoutingComplete = routed,
            Routing = ConnectionSnapshot.Report(_session),
        }));
    }
}
