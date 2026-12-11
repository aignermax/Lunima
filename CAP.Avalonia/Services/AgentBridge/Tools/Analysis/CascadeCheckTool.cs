using System.Text.Json;
using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Analysis;

/// <summary>Captures the open design for a bounded, detached stage-2 experiment.</summary>
public sealed class CascadeCheckTool(AgentDesignSession session) : IAgentBridgeTool
{
    /// <inheritdoc/>
    public string Name => "cascade_check";
    /// <inheritdoc/>
    public string Description => "Stage-2 passive, feed-forward logic verdict: failure depth, weakest output, " +
        "per-gate margins, coverage and sourced assumptions. No registers, nonlinear models or level restoration. " +
        "Defaults: 1550 nm, independent coherent 0/1 mW launches, 1 mW biases and threshold reference. " +
        "Exhaustive only, at most 64 combinations; no silent sampling. Not measured receiver sensitivity.";
    /// <inheritdoc/>
    public object InputSchema => CascadeCheckArguments.Schema;
    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments) => ExecuteCoreAsync(arguments, null);
    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments, AgentToolContext context) => ExecuteCoreAsync(arguments, context);

    private async Task<AgentToolResult> ExecuteCoreAsync(JsonElement arguments, AgentToolContext? context)
    {
        try
        {
            var options = CascadeCheckArguments.Parse(arguments);
            var canvas = session.Canvas;
            CAP_Core.Documents.DocumentOperation captured = null!;
            void CaptureOperation() => captured = canvas.Document.CaptureOperation(context?.CancellationToken ?? default);
            if (context == null) CaptureOperation(); else context.Commit(CaptureOperation);
            await using var operation = captured;
            var snapshot = PassiveLogicReportSnapshot.Capture(canvas.Components.Select(vm => vm.Component).ToArray(),
                canvas.ConnectionManager.Connections.ToArray(), options.WavelengthNm, operation.CancellationToken);
            var launches = options.Launches(snapshot);
            var biases = snapshot.BiasInputs.ToDictionary(pin => pin, _ => options.Bias);
            var vectors = snapshot.AllCombinations(CascadeCheckArguments.MaximumCombinations);
            var report = await snapshot.EvaluateAsync(vectors, launches, biases, options.Reference, operation.CancellationToken);
            context?.ThrowIfStopped();
            if (!operation.IsCurrent) return AgentToolResult.Error("The design changed during cascade_check; run again.");
            return CascadeCheckFormatter.Format(report);
        }
        catch (OperationCanceledException) { return AgentToolResult.Error("cascade_check cancelled; no verdict published."); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or InvalidOperationException)
        {
            return AgentToolResult.Error($"cascade_check: {ex.Message}");
        }
    }
}
