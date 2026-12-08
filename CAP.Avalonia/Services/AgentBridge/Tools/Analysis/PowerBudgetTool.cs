using System.Text.Json;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Analysis.PowerBudget;
using CAP_Core.Components.Core;
using CAP_Core.Grid;
using CAP_Core.LightCalculation.Photodetection;
using CAP_Core.LightCalculation.Snapshots;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Analysis;

/// <summary>Read-only, headless path budgets for the loaded design.</summary>
public sealed class PowerBudgetTool : IAgentBridgeTool
{
    private readonly AgentDesignSession _session;
    private readonly SimulationService _simulation;

    /// <summary>Creates the tool using the same laser configuration as simulation.</summary>
    public PowerBudgetTool(AgentDesignSession session, SimulationService simulation) =>
        (_session, _simulation) = (session, simulation);

    /// <inheritdoc/>
    public string Name => "power_budget";
    /// <inheritdoc/>
    public string Description => "Report source-to-receiver simple-path power budgets in dBm/dB, including chiplet links, " +
        "itemized losses, model sources, detector sensitivity, margin, pass/fail and weakest path. " +
        "Single optical-port sinks are receivers. Excludes interference and repeated round trips; use simulate for combined power.";
    /// <inheritdoc/>
    public object InputSchema => new
    {
        type = "object",
        properties = new
        {
            required_margin_db = new { type = "number", description = "Required receiver headroom in dB. Default 3." },
            minimum_transmission = new { type = "number", exclusiveMinimum = 0, maximum = 1,
                description = "Minimum relative path power transmission. Default 1e-8 (-80 dB)." }
        }
    };

    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments) => ExecuteCoreAsync(arguments, null);
    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments, AgentToolContext context) => ExecuteCoreAsync(arguments, context);

    private async Task<AgentToolResult> ExecuteCoreAsync(JsonElement arguments, AgentToolContext? context)
    {
        var margin = ToolArguments.GetDouble(arguments, "required_margin_db") ?? PowerBudgetAnalyzer.DefaultRequiredMarginDb;
        var floor = ToolArguments.GetDouble(arguments, "minimum_transmission") ?? PowerBudgetAnalyzer.DefaultMinimumTransmission;
        foreach (var name in new[] { "required_margin_db", "minimum_transmission" })
            if (arguments.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Number)
                return AgentToolResult.Error($"{name} must be a number.");
        if (!double.IsFinite(margin) || !double.IsFinite(floor) || floor <= 0 || floor > 1)
            return AgentToolResult.Error("required_margin_db must be finite; minimum_transmission must be greater than 0 and at most 1.");
        var canvas = _session.Canvas;
        CAP_Core.Documents.DocumentOperation captured = null!;
        void CaptureOperation() => captured = canvas.Document.CaptureOperation(context?.CancellationToken ?? default);
        if (context == null) CaptureOperation(); else context.Commit(CaptureOperation);
        await using var operation = captured;
        if (canvas.Components.Count == 0) return AgentToolResult.Error("No components placed.");
        var ports = new PhysicalExternalPortManager();
        var sourceConfigs = _simulation.ConfigureLightSources(canvas, ports);
        if (sourceConfigs.Any(source => source.HasSpectralLinewidth))
            return AgentToolResult.Error("power_budget requires monochromatic sources; set laser linewidth to zero or use simulate for spectral power.");
        var sources = ports.GetUsedExternalInputs().Select(input => new SimulationSourceInput(
            input.AttachedComponentPinId, input.Input.LaserType.WaveLengthInNm,
            input.Input.InFlowField, input.Input.LaserOutputPowerMw)).OrderBy(source => source.FlowId).ThenBy(source => source.WavelengthNm).ToArray();
        if (sources.Length == 0) return AgentToolResult.Error("No enabled light sources found.");
        var components = canvas.Components.Select(vm => vm.Component).ToArray();
        var pdks = ComponentPdkSourceSnapshot.Capture(canvas.Components, components.OfType<ComponentGroup>(), _session.Templates).Resolve();
        var detectors = pdks.Keys.Where(component => component is not ComponentGroup && !SimulationService.IsLightSource(component))
            .Select(component => (Component: component, Pins: component.PhysicalPins.Where(pin => pin.MatterType == MatterType.Light).ToArray()))
            .Where(item => item.Pins.Length == 1)
            .Select(item => new PowerBudgetDetector(item.Pins[0].LogicalPin.IDInFlow, item.Component.Name,
                ResolveDetector(pdks[item.Component]))).ToArray();
        var input = PowerBudgetCapture.Capture(components, canvas.ConnectionManager.Connections, sources, detectors);
        var report = await AnalyzeAsync(input, margin, floor, operation.CancellationToken);
        context?.ThrowIfStopped();
        if (!operation.IsCurrent) return AgentToolResult.Error("The design changed during power-budget analysis; run again.");
        return AgentToolResult.Json(report);
    }

    private PhotodetectorDescription ResolveDetector(string? pdkName) =>
        PhotodetectorResolver.Resolve(_session.Main?.LeftPanel.GetLoadedPdkDrafts()
            .FirstOrDefault(pdk => string.Equals(pdk.Name, pdkName, StringComparison.OrdinalIgnoreCase))?.Process?.Photodetector);

    private static Task<PowerBudgetReport> AnalyzeAsync(PowerBudgetInput input, double margin, double floor, CancellationToken token) =>
        Task.Run(() => PowerBudgetAnalyzer.Analyze(input, margin, floor, token), token);
}
