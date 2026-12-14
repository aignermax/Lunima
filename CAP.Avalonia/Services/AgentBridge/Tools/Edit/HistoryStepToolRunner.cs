using CAP.Avalonia.Commands;
using CAP_Core;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Edit;

/// <summary>
/// Runs one undo or redo step of the shared history for the bridge tools, then the routing the
/// step needs. A step that throws, and a routing pass that fails after the step was applied,
/// both come back as tool errors and are logged, so the history stays usable for the next call.
/// </summary>
internal sealed class HistoryStepToolRunner(AgentDesignSession session, ErrorConsoleService? console)
{
    /// <summary>Applies the step, routes, and builds the success report from the routing outcome.</summary>
    /// <param name="context">The bridge call context, or null outside a bridge call.</param>
    /// <param name="verb">"undo" or "redo", used in error messages.</param>
    /// <param name="step">Performs the history step; false when there was nothing to do.</param>
    /// <param name="canStep">Whether the history currently allows the step.</param>
    /// <param name="report">Builds the success result; receives whether routing completed.</param>
    internal async Task<AgentToolResult> RunAsync(AgentToolContext? context, string verb,
        Func<bool> step, Func<bool> canStep, Func<bool, AgentToolResult> report)
    {
        var applied = false;
        try
        {
            await using var edit = new AgentDocumentOperation(session.Canvas, context);
            var routing = session.Canvas.Routing;
            var restoredBefore = routing.RestoredGeometryVersion;
            if (!await routing.ExecuteHistoryChangeAsync(() => edit.Commit(step),
                    () => { edit.EnsureCurrent(); return canStep(); }))
                return AgentToolResult.Error($"Nothing to {verb}.");
            applied = true;

            var routed = routing.RestoredGeometryVersion != restoredBefore || await edit.RouteAsync();
            await edit.CompleteDerivedWorkAsync();
            edit.Commit(session.Canvas.InvalidateSimulation);
            return report(routed);
        }
        catch (HistoryStepFailedException failure)
        {
            return Fail(failure.Message, failure.InnerException);
        }
        catch (Exception failure) when (applied && failure is not OperationCanceledException)
        {
            return Fail($"The {verb} was applied, but routing afterwards failed: {failure.Message} " +
                "The undo history is still usable; check the design or run reroute_connections.", failure);
        }
    }

    private AgentToolResult Fail(string message, Exception? cause)
    {
        console?.LogError(cause == null ? message : $"{message} Cause: {cause.GetType().Name}", cause);
        return AgentToolResult.Error(message);
    }
}
