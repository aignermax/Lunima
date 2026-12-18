using System.Text.Json;
using CAP.Avalonia.ViewModels.Analysis.LinkAnalysis;
using CAP_Core.Analysis.LinkAnalysis;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Analysis;

/// <summary>Headless optical interconnect link analysis — the same report the Link tab shows.</summary>
public sealed class LinkAnalysisTool(AgentDesignSession session, SimulationService simulation) : IAgentBridgeTool
{
    private static readonly string[] NumberArguments =
    {
        "bit_rate_hz", "target_ber", "required_margin_db", "laser_wall_plug_efficiency",
        "modulator_energy_per_bit_j", "receiver_power_w", "extinction_ratio_db",
    };

    private static readonly string[] EnergyArguments =
        { "laser_wall_plug_efficiency", "modulator_energy_per_bit_j", "receiver_power_w" };

    private const string CustomSource = "custom";

    private readonly LinkAnalysisRunner _runner = new(simulation);

    /// <inheritdoc/>
    public string Name => "link_analysis";

    /// <inheritdoc/>
    public string Description => "Optical interconnect link verdict per receiver: launch, link loss, received power, " +
        "detector sensitivity and margin, Q and BER on the shot/thermal/dark/RIN noise budget, the received and launch " +
        "power required for target_ber, energy per bit (laser launch / wall-plug efficiency + modulator drive + receiver " +
        "power, per bit) with each contribution, laser datasheets (power, RIN, linewidth) and itemized simple-path losses. " +
        "Received power is the coherent CW simulation taken as the mark level; the space level is mark / extinction ratio " +
        "(default 6 dB), no ISI; extinction_penalty_db is its cost against an ideal zero space level. Thermal noise is the " +
        "50 ohm Johnson floor (optimistic against a real TIA). Energy is per receiver and charges one assumed modulator " +
        "driver. Defaults are labelled generic; BER is floored at 1e-300.";

    /// <inheritdoc/>
    public object InputSchema => new
    {
        type = "object",
        properties = new
        {
            bit_rate_hz = new { type = "number", exclusiveMinimum = 0, description = "Line rate in bit/s. Default 25e9." },
            target_ber = new { type = "number", exclusiveMinimum = 0, maximum = 0.5, description = "Target BER. Default 1e-12." },
            required_margin_db = new { type = "number", description = "Required headroom in dB. Default 3." },
            laser_wall_plug_efficiency = new { type = "number", exclusiveMinimum = 0, maximum = 1,
                description = "Laser optical/electrical power ratio. Default 0.1 (generic)." },
            modulator_energy_per_bit_j = new { type = "number", minimum = 0,
                description = "Modulator drive energy per bit in J. Default 1e-12 (generic)." },
            receiver_power_w = new { type = "number", minimum = 0,
                description = "Receiver chain electrical power in W. Default 0.02 (generic)." },
            extinction_ratio_db = new { type = "number", exclusiveMinimum = 0,
                description = "Modulator extinction ratio in dB; the space level is mark / ER. Default 6 (generic)." },
        }
    };

    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments) => ExecuteCoreAsync(arguments, null);

    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments, AgentToolContext context)
        => ExecuteCoreAsync(arguments, context);

    private async Task<AgentToolResult> ExecuteCoreAsync(JsonElement arguments, AgentToolContext? context)
    {
        foreach (var name in NumberArguments)
            if (arguments.ValueKind == JsonValueKind.Object && arguments.TryGetProperty(name, out var value)
                && value.ValueKind != JsonValueKind.Number)
                return AgentToolResult.Error($"{name} must be a number.");
        var assumptions = Assumptions(arguments);
        try { assumptions.Validate(); }
        catch (ArgumentException error) { return AgentToolResult.Error(error.Message); }
        var outcome = await _runner.RunAsync(session.Canvas, assumptions, null, context,
            context?.CancellationToken ?? default);
        context?.ThrowIfStopped();
        return outcome.Report == null
            ? AgentToolResult.Error(outcome.Error ?? "Link analysis produced no report.")
            : AgentToolResult.Json(outcome.Report);
    }

    private static bool Has(JsonElement arguments, string name) =>
        arguments.ValueKind == JsonValueKind.Object && arguments.TryGetProperty(name, out _);

    private static LinkAssumptions Assumptions(JsonElement arguments)
    {
        var defaults = new LinkAssumptions();
        return new LinkAssumptions(
            ToolArguments.GetDouble(arguments, "bit_rate_hz") ?? defaults.BitRateHz,
            ToolArguments.GetDouble(arguments, "target_ber") ?? defaults.TargetBer,
            ToolArguments.GetDouble(arguments, "required_margin_db") ?? defaults.RequiredMarginDb,
            ToolArguments.GetDouble(arguments, "laser_wall_plug_efficiency") ?? defaults.LaserWallPlugEfficiency,
            ToolArguments.GetDouble(arguments, "modulator_energy_per_bit_j") ?? defaults.ModulatorDriveEnergyPerBitJoules,
            ToolArguments.GetDouble(arguments, "receiver_power_w") ?? defaults.ReceiverPowerWatts,
            EnergyArguments.Any(name => arguments.ValueKind == JsonValueKind.Object && arguments.TryGetProperty(name, out _))
                ? CustomSource : LinkAssumptions.GenericSource,
            ToolArguments.GetDouble(arguments, "extinction_ratio_db") ?? defaults.ExtinctionRatioDb,
            Has(arguments, "extinction_ratio_db") ? CustomSource : LinkAssumptions.GenericSource);
    }
}
