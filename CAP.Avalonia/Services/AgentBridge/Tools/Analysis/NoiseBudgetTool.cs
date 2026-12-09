using System.Text.Json;
using CAP_Core.Analysis.EyeDiagram;
using CAP_Core.LightCalculation.AbsolutePower;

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
        "RIN follows each laser's simulated received field; separate lasers have independent intensity noise. " +
        "Each output reports effective rin_db_per_hz (null for zero RIN) and its component_instance_id. " +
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
        var receivers = NoiseBudgetReceivers.Capture(session.Canvas);
        var result = await simulation.RunAsync(session.Canvas, context?.CancellationToken ?? default, context,
            includeSourceNoise: true);
        if (!result.Success || result.AbsoluteFieldsSqrtMw == null)
            return AgentToolResult.Error(result.ErrorMessage ?? "Absolute received power is unavailable.");
        var outputs = receivers.Select(output =>
        {
            var watts = output.PinIds.Sum(id => AbsoluteFieldScaling.PowerAt(result.AbsoluteFieldsSqrtMw, id).Watts);
            var rin = output.EffectiveRinDbPerHz(result, watts);
            var detector = output.Detector;
            var model = new NoiseModel { Detector = detector, BandwidthHz = 0.75 * rate, RinDbPerHz = rin };
            return new { Component = output.ComponentId, output.ComponentInstanceId, Detector = detector,
                RinDbPerHz = double.IsFinite(rin) ? (double?)rin : null,
                Budget = ReceiverNoiseBudget.Calculate(watts, model) };
        }).ToArray();
        return AgentToolResult.Json(new { Assumption = "ideal_ook_zero_space", BitRateHz = rate,
            BandwidthHz = 0.75 * rate, TemperatureKelvin = 300, LoadResistanceOhm = 50,
            RinAssumption = "independent_lasers_common_intensity_across_each_lasers_spectrum", Outputs = outputs });
    }
}
