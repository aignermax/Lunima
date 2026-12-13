using System.Globalization;
using System.Numerics;
using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Analysis;

internal static class CascadeCheckFormatter
{
    private const int MaximumResponseCharacters = 512_000;

    internal static AgentToolResult Format(PassiveLogicReport report)
    {
        var result = AgentToolResult.Json(new
        {
            report.Source, report.Limitation,
            limits = "Feed-forward logic, passive linear models, no registers or nonlinear models. Optical feedback uses the core exact solver.",
            defaults = new { wavelength_nm = 1550, input_power_mw = 1, low_power_mw = 0, bias_power_mw = 1, reference_power_mw = 1, phase_radians = 0 },
            maximum_combinations = CascadeCheckArguments.MaximumCombinations,
            report.WavelengthNm, report.EvaluatedCombinations,
            possible_combinations = new { value = report.PossibleCombinations.Value.ToString(CultureInfo.InvariantCulture), report.PossibleCombinations.Source, report.PossibleCombinations.Assumption },
            report.Exhaustive, sampling = report.Exhaustive ? "none" : "explicit core vectors", report.ReferencePowerMilliwatts,
            primary_inputs = report.PrimarySignals.OrderBy(p => p.Key.GateId).ThenBy(p => p.Key.PinName).Select(p => new
            {
                pin = p.Key, signal = p.Value, zero = Field(report.Launches[p.Key].Zero), one = Field(report.Launches[p.Key].One)
            }),
            biases = report.Biases.OrderBy(p => p.Key.GateId).ThenBy(p => p.Key.PinName).Select(p => new { pin = p.Key, field = Field(p.Value) }),
            report.WeakestOutput, weakest_margin_db = Number(report.WeakestMarginDb), report.FirstFailureDepth,
            outputs = report.Outputs.Select(o => new
            {
                o.Pin, o.Depth, o.NormalizedThreshold, o.ThresholdMilliwatts,
                zero = Level(o.Zero), one = Level(o.One), o.DominantCause
            })
        });
        return result.Content[0].Text!.Length <= MaximumResponseCharacters ? result :
            AgentToolResult.Error("cascade_check report exceeds 512000 characters; reduce the design. No partial verdict published.");
    }

    private static object Field(ReportValue<Complex> field) => new
    {
        real = field.Value.Real, imaginary = field.Value.Imaginary,
        power_milliwatts = field.Value.Magnitude * field.Value.Magnitude, field.Source, field.Assumption
    };

    private static object? Level(PassiveLogicLevel? level) => level == null ? null : new
    {
        level.Count, level.MinimumMilliwatts, level.MaximumMilliwatts, worst_margin_db = Number(level.WorstMarginDb)
    };

    private static object Number(ReportValue<double> number) => new
    {
        value = double.IsFinite(number.Value) ? (double?)number.Value : null,
        state = double.IsPositiveInfinity(number.Value) ? "positive_infinity" :
            double.IsNegativeInfinity(number.Value) ? "negative_infinity" : double.IsNaN(number.Value) ? "undefined" : "finite",
        number.Source, number.Assumption
    };
}
