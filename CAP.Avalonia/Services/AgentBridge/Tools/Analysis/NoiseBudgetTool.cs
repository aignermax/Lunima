using System.Text.Json;
using CAP.Avalonia.ViewModels.Analysis;
using CAP_Core.Analysis.EyeDiagram;
using CAP_Core.LightCalculation.AbsolutePower;
using CAP_Core.LightCalculation.Photodetection;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Analysis;

/// <summary>Absolute received-power noise budget for each output receiver.</summary>
public sealed class NoiseBudgetTool(AgentDesignSession session, SimulationService simulation) : IAgentBridgeTool
{
    /// <inheritdoc/>
    public string Name => "noise_budget";

    /// <inheritdoc/>
    public string Description => "Estimate ideal OOK SNR (linear mark current squared / noise variance), Q and BER " +
        "at every output receiver using absolute power as the mark and zero as the space. " +
        "Reports separate RMS shot, thermal, dark-current and laser RIN noise in amperes at both levels. " +
        "No ISI/extinction penalty; use eye analysis for waveform metrics. Bandwidth is 0.75 times bit_rate_hz; " +
        "temperature 300 K and load 50 ohm. Generic detectors are explicitly identified.";

    /// <inheritdoc/>
    public object InputSchema => new
    {
        type = "object",
        properties = new { bit_rate_hz = new { type = "number", exclusiveMinimum = 0 } },
        required = new[] { "bit_rate_hz" }
    };

    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments) => ExecuteCoreAsync(arguments, null);

    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments, AgentToolContext context)
        => ExecuteCoreAsync(arguments, context);

    private async Task<AgentToolResult> ExecuteCoreAsync(JsonElement arguments, AgentToolContext? context)
    {
        if (!arguments.TryGetProperty("bit_rate_hz", out var value) || value.ValueKind != JsonValueKind.Number
            || !value.TryGetDouble(out var rate)
            || !double.IsFinite(rate) || rate <= 0)
            return AgentToolResult.Error("bit_rate_hz must be a finite positive number.");
        var result = await simulation.RunAsync(session.Canvas, context?.CancellationToken ?? default, context);
        if (!result.Success || result.AbsoluteFieldsSqrtMw == null)
            return AgentToolResult.Error(result.ErrorMessage ?? "Absolute received power is unavailable.");
        var rin = TransientCircuitFactory.ResolveRinDbPerHz(session.Canvas);
        var outputs = SimulationReport.OutputComponents(session.Canvas).Select(output =>
        {
            var watts = output.Component.PhysicalPins
                .Where(p => p.LogicalPin?.MatterType == CAP_Core.Components.Core.MatterType.Light)
                .Sum(p => AbsoluteFieldScaling.PowerAt(result.AbsoluteFieldsSqrtMw, p.LogicalPin.IDInFlow).Watts);
            var detector = output.Component.Photodetector ?? PhotodetectorResolver.Generic;
            var model = new NoiseModel { Detector = detector, BandwidthHz = 0.75 * rate, RinDbPerHz = rin };
            return new { Component = output.Component.Identifier, Detector = detector,
                Budget = ReceiverNoiseBudget.Calculate(watts, model) };
        }).ToArray();
        return AgentToolResult.Json(new { Assumption = "ideal_ook_zero_space", BitRateHz = rate,
            BandwidthHz = 0.75 * rate, TemperatureKelvin = 300, LoadResistanceOhm = 50,
            RinDbPerHz = rin, Outputs = outputs });
    }
}
