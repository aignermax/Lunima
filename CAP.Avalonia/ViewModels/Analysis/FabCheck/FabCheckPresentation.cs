using System.Globalization;
using System.Text.Json;
using CAP.Avalonia.Services.Localization;
using CAP_Core.Analysis.LogicAnalysis;
using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;

namespace CAP.Avalonia.ViewModels.Analysis.FabCheck;

/// <summary>Plain per-output margins; missing classes remain distinct from infinite margins.</summary>
/// <param name="Output">Gate output as <c>gate.pin</c>.</param>
/// <param name="Depth">Gates on the longest path from a primary input to this output.</param>
/// <param name="Zero">Worst logical-0 margin in dB, exact.</param>
/// <param name="One">Worst logical-1 margin in dB, exact.</param>
/// <param name="Threshold">The output's 0/1 decision threshold in mW.</param>
/// <param name="Cause">Localized dominant failure cause.</param>
/// <param name="GateId">Report gate identifier (group path) used to find the gate on the canvas.</param>
/// <param name="Failed">True when any evaluated combination misreads this output.</param>
/// <param name="ZeroFailed">True when a logical 0 is read as 1.</param>
/// <param name="OneFailed">True when a logical 1 is read as 0.</param>
public sealed record FabCheckMarginRow(string Output, int Depth, string Zero, string One, string Threshold, string Cause,
    string GateId, bool Failed, bool ZeroFailed, bool OneFailed)
{
    internal static FabCheckMarginRow From(PassiveLogicOutput output) => new(
        FabCheckPresentation.Label(output.Pin), output.Depth.Value,
        Margin(output.Zero), Margin(output.One), output.ThresholdMilliwatts.Value.ToString("G6", CultureInfo.CurrentCulture),
        CauseText(output.DominantCause), output.Pin.GateId,
        output.Samples.Any(s => s.Failed),
        output.Samples.Any(s => s.Failed && !s.ExpectedOne),
        output.Samples.Any(s => s.Failed && s.ExpectedOne));

    private static string CauseText(string cause)
    {
        var key = cause switch
        {
            "none" => "None", "unknown/mixed" => "Mixed", "splitter fan-out" => "Splitter",
            "zero-level creep" => "Creep", "chiplet link loss" => "Chiplet", "waveguide loss" => "Waveguide",
            _ => null
        };
        return key == null ? cause : LocalizationService.Instance.Translate("FabCheck.Evidence." + key);
    }

    private static string Margin(PassiveLogicLevel? level) => level == null
        ? LocalizationService.Instance.Translate("FabCheck.Missing")
        : double.IsPositiveInfinity(level.WorstMarginDb.Value) ? "+∞"
        : double.IsNegativeInfinity(level.WorstMarginDb.Value) ? "−∞"
        : level.WorstMarginDb.Value.ToString(MarginFormat, CultureInfo.CurrentCulture);

    // One decimal is the resolution the verdict text uses; the exported JSON keeps full precision.
    private const string MarginFormat = "+0.0;\u22120.0;0.0";
}

/// <summary>The weaker of an output's two logic levels: its margin and whether it is the logical 1.</summary>
/// <param name="MarginDb">Worst margin of the weaker level; NaN when neither level was evaluated.</param>
/// <param name="IsOne">True when the logical 1 is the weaker level.</param>
public readonly record struct CriticalLevel(double MarginDb, bool IsOne)
{
    /// <summary>Picks the lower worst-case margin; a missing class never wins over an evaluated one.</summary>
    public static CriticalLevel Of(PassiveLogicOutput output)
    {
        var zero = output.Zero?.WorstMarginDb.Value;
        var one = output.One?.WorstMarginDb.Value;
        if (zero is not { } zeroMargin) return new(one ?? double.NaN, true);
        if (one is not { } oneMargin) return new(zeroMargin, false);
        return oneMargin < zeroMargin ? new(oneMargin, true) : new(zeroMargin, false);
    }
}

internal static class FabCheckPresentation
{
    internal static string Label(LogicPinRef pin) => pin.GateId + "." + pin.PinName;

    internal static string Assumptions(string json)
    {
        using var document = JsonDocument.Parse(json);
        var assumptions = new HashSet<string>();
        void Visit(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                if (element.TryGetProperty("assumption", out var assumption))
                    assumptions.Add($"[{element.GetProperty("source").GetString()}] {assumption.GetString()}");
                foreach (var property in element.EnumerateObject()) Visit(property.Value);
            }
            else if (element.ValueKind == JsonValueKind.Array)
                foreach (var item in element.EnumerateArray()) Visit(item);
        }
        Visit(document.RootElement);
        return string.Join(Environment.NewLine, assumptions.OrderBy(a => a, StringComparer.Ordinal));
    }
}
