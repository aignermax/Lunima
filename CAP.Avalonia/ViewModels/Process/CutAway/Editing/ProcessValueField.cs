using System;

namespace CAP.Avalonia.ViewModels.Process.CutAway.Editing;

/// <summary>A process value the cut-away editor can change by dragging or typing.</summary>
public enum ProcessValueField
{
    /// <summary>Core thickness of the process, nm.</summary>
    CoreThicknessNm,
    /// <summary>1-sigma core thickness deviation, nm.</summary>
    ThicknessToleranceNm,
    /// <summary>1-sigma core width deviation, nm.</summary>
    WidthToleranceNm,
    /// <summary>Minimum edge-to-edge gap between waveguides, µm.</summary>
    MinSpacingUm,
    /// <summary>Design width of a cross-section, µm.</summary>
    WidthUm,
    /// <summary>Fab minimum width of a cross-section, µm.</summary>
    MinWidthUm,
    /// <summary>Tightest allowed bend radius of a cross-section, µm.</summary>
    MinRadiusUm,
    /// <summary>Foundry-recommended bend radius of a cross-section, µm.</summary>
    RecommendedRadiusUm,
    /// <summary>Growth of a companion band beyond each core edge, µm.</summary>
    BandOffsetUm,
}

/// <summary>Which value of which row: <paramref name="Target"/> is the row, or null for a process-wide value.</summary>
/// <param name="Field">The value.</param>
/// <param name="Target">The cross-section or band row; null for process-wide values.</param>
public sealed record ProcessValueRef(ProcessValueField Field, object? Target);

/// <summary>How a value is limited, stepped and shown.</summary>
/// <param name="Min">Smallest value a user can set.</param>
/// <param name="Max">Largest value a user can set.</param>
/// <param name="Step">Snap step while dragging.</param>
/// <param name="FineStep">Snap step while dragging with Shift held.</param>
/// <param name="Unit">Unit label.</param>
/// <param name="Format">Display format.</param>
/// <param name="IsOptional">True when the value may be left undeclared.</param>
public sealed record ProcessValueSpec(
    double Min, double Max, double Step, double FineStep, string Unit, string Format, bool IsOptional)
{
    /// <summary>Rounds <paramref name="value"/> to the drag step, avoiding binary noise like 0.30000000000000004.</summary>
    public double Snap(double value, bool fine)
    {
        var step = fine ? FineStep : Step;
        var decimals = Math.Max(0, (int)Math.Ceiling(-Math.Log10(step)));
        return Math.Round(Math.Round(value / step) * step, decimals);
    }

    /// <summary>
    /// The value after a handle moved <paramref name="pixels"/> from <paramref name="start"/>: one step
    /// per pixel, one fine step with Shift. The cut-away is not to scale, so a fixed rate is more
    /// predictable than following the compressed drawing.
    /// </summary>
    public double AfterDrag(double start, double pixels, bool fine) => start + pixels * (fine ? FineStep : Step);
}

/// <summary>The limits of every <see cref="ProcessValueField"/>.</summary>
public static class ProcessValueSpecs
{
    private const string Nanometres = "nm";
    private const string Micrometres = "µm";
    private const double MaxThicknessNm = 10_000;
    private const double MaxToleranceNm = 1_000;
    private const double MaxLengthUm = 1_000;
    private const double MaxRadiusUm = 100_000;
    private const double SmallestLengthUm = 0.01;

    /// <summary>Returns the spec of <paramref name="field"/>.</summary>
    public static ProcessValueSpec Of(ProcessValueField field) => field switch
    {
        ProcessValueField.CoreThicknessNm => new(1, MaxThicknessNm, 10, 1, Nanometres, "0.#", true),
        ProcessValueField.ThicknessToleranceNm => new(0, MaxToleranceNm, 1, 0.1, Nanometres, "0.#", true),
        ProcessValueField.WidthToleranceNm => new(0, MaxToleranceNm, 1, 0.1, Nanometres, "0.#", true),
        ProcessValueField.MinSpacingUm => new(SmallestLengthUm, MaxLengthUm, 0.05, 0.01, Micrometres, "0.00#", true),
        ProcessValueField.WidthUm => new(SmallestLengthUm, MaxLengthUm, 0.05, 0.01, Micrometres, "0.00#", false),
        ProcessValueField.MinWidthUm => new(SmallestLengthUm, MaxLengthUm, 0.05, 0.01, Micrometres, "0.00#", true),
        ProcessValueField.MinRadiusUm => new(0, MaxRadiusUm, 1, 0.1, Micrometres, "0.#", false),
        ProcessValueField.RecommendedRadiusUm => new(0, MaxRadiusUm, 1, 0.1, Micrometres, "0.#", false),
        ProcessValueField.BandOffsetUm => new(0, MaxLengthUm, 0.5, 0.1, Micrometres, "0.0#", true),
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
    };
}
