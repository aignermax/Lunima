using System.Globalization;
using System.Text.Json;
using CAP.Avalonia.Services.Localization;
using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;

namespace CAP.Avalonia.ViewModels.Analysis.FabCheck;

/// <summary>Plain per-output margins; missing classes remain distinct from infinite margins.</summary>
public sealed record FabCheckMarginRow(string Output, int Depth, string Zero, string One, string Threshold, string Cause)
{
    internal static FabCheckMarginRow From(PassiveLogicOutput output) => new(
        output.Pin.GateId + "." + output.Pin.PinName, output.Depth.Value,
        Margin(output.Zero), Margin(output.One), output.ThresholdMilliwatts.Value.ToString("G6", CultureInfo.CurrentCulture),
        CauseText(output.DominantCause));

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
        : level.WorstMarginDb.Value.ToString("G6", CultureInfo.CurrentCulture);
}

internal static class FabCheckPresentation
{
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
