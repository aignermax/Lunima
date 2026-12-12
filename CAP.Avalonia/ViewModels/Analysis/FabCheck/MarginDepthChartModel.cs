using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;

namespace CAP.Avalonia.ViewModels.Analysis.FabCheck;

/// <summary>One gate output in the margin-over-depth chart.</summary>
/// <param name="Output">Gate output as <c>gate.pin</c>.</param>
/// <param name="Depth">Logic depth (gates in series) of the output.</param>
/// <param name="MarginDb">Worst margin of the weaker logic level; may be infinite.</param>
/// <param name="PlotMarginDb"><paramref name="MarginDb"/> clamped into the chart's value range.</param>
/// <param name="Failed">True when an evaluated combination misreads this output.</param>
/// <param name="SpreadIndex">Position inside its cluster: outputs of one depth whose margins nearly coincide.</param>
/// <param name="SpreadCount">Number of outputs in that cluster.</param>
public sealed record MarginDepthPoint(string Output, int Depth, double MarginDb, double PlotMarginDb,
    bool Failed, int SpreadIndex, int SpreadCount);

/// <summary>The lowest plotted margin at one depth: the trend line of the chart.</summary>
/// <param name="Depth">Logic depth.</param>
/// <param name="PlotMarginDb">Lowest clamped margin of all outputs at that depth.</param>
public readonly record struct DepthMargin(int Depth, double PlotMarginDb);

/// <summary>
/// Chart-ready view of a cascade report: each gate output's worst margin over its logic depth,
/// a value range that always contains the 0 dB pass/fail line, and evenly stepped ticks.
/// </summary>
public sealed class MarginDepthChartModel
{
    /// <summary>The range always reaches at least this far above and below 0 dB.</summary>
    internal const double MinimumHalfRangeDb = 3;

    private const int TargetTickIntervals = 4;

    /// <summary>Margins closer than this fraction of the value range share one horizontally spread cluster.</summary>
    private const double ClusterFraction = 0.04;

    /// <summary>Extremes closer than this fraction of a step to the axis end get one more step of room.</summary>
    private const double EdgeClearance = 0.15;
    private static readonly double[] NiceStepFactors = [1, 2, 5, 10];

    private MarginDepthChartModel(IReadOnlyList<MarginDepthPoint> points, double minimum, double maximum,
        double step, int? firstFailureDepth, string weakestOutput)
    {
        Points = points;
        MinimumDb = minimum;
        MaximumDb = maximum;
        TickStepDb = step;
        FirstFailureDepth = firstFailureDepth;
        WeakestOutput = weakestOutput;
        MaxDepth = points.Count == 0 ? 1 : points.Max(p => p.Depth);
        WorstPerDepth = points.GroupBy(p => p.Depth).OrderBy(g => g.Key)
            .Select(g => new DepthMargin(g.Key, g.Min(p => p.PlotMarginDb))).ToArray();
    }

    /// <summary>One point per gate output with an evaluated margin.</summary>
    public IReadOnlyList<MarginDepthPoint> Points { get; }

    /// <summary>Lowest plotted margin per depth, ordered by depth.</summary>
    public IReadOnlyList<DepthMargin> WorstPerDepth { get; }

    /// <summary>Bottom of the value axis in dB: a tick below every finite margin and below −3 dB.</summary>
    public double MinimumDb { get; }

    /// <summary>Top of the value axis in dB: a tick above every finite margin and above +3 dB.</summary>
    public double MaximumDb { get; }

    /// <summary>Distance between value ticks in dB.</summary>
    public double TickStepDb { get; }

    /// <summary>Deepest output; the depth axis runs from 1 to this value.</summary>
    public int MaxDepth { get; }

    /// <summary>The first depth at which an output fails; null when every output passes.</summary>
    public int? FirstFailureDepth { get; }

    /// <summary>The report's weakest output, labelled in the chart.</summary>
    public string WeakestOutput { get; }

    /// <summary>Value ticks from <see cref="MinimumDb"/> to <see cref="MaximumDb"/>.</summary>
    public IReadOnlyList<double> Ticks
    {
        get
        {
            var count = (int)Math.Round((MaximumDb - MinimumDb) / TickStepDb);
            return Enumerable.Range(0, count + 1).Select(i => MinimumDb + i * TickStepDb).ToArray();
        }
    }

    /// <summary>Builds the chart from the report's per-output worst margins.</summary>
    public static MarginDepthChartModel From(PassiveLogicReport report)
    {
        var raw = report.Outputs
            .Select(o => (Output: FabCheckPresentation.Label(o.Pin), Depth: o.Depth.Value,
                Margin: CriticalLevel.Of(o).MarginDb, Failed: o.Samples.Any(s => s.Failed)))
            .Where(p => !double.IsNaN(p.Margin)).ToArray();
        var finite = raw.Select(p => p.Margin).Where(double.IsFinite).ToArray();
        var low = Math.Min(finite.DefaultIfEmpty(0).Min(), -MinimumHalfRangeDb);
        var high = Math.Max(finite.DefaultIfEmpty(0).Max(), MinimumHalfRangeDb);
        var step = NiceStep((high - low) / TargetTickIntervals);
        var minimum = Math.Floor(low / step) * step;
        var maximum = Math.Ceiling(high / step) * step;
        if (low - minimum < step * EdgeClearance) minimum -= step;
        if (maximum - high < step * EdgeClearance) maximum += step;
        var tolerance = (maximum - minimum) * ClusterFraction;
        var points = raw.GroupBy(p => p.Depth).SelectMany(group => Spread(group
            .Select(p => new MarginDepthPoint(p.Output, p.Depth, p.Margin, Math.Clamp(p.Margin, minimum, maximum), p.Failed, 0, 1))
            .OrderByDescending(p => p.PlotMarginDb).ThenBy(p => p.Output, StringComparer.Ordinal).ToArray(), tolerance))
            .OrderBy(p => p.Depth).ThenByDescending(p => p.PlotMarginDb).ThenBy(p => p.SpreadIndex).ToArray();
        return new(points, minimum, maximum, step, report.FirstFailureDepth?.Value,
            FabCheckPresentation.Label(report.WeakestOutput));
    }

    /// <summary>Numbers the outputs of each cluster of nearly equal margins so the cluster centres on its column.</summary>
    private static IEnumerable<MarginDepthPoint> Spread(MarginDepthPoint[] column, double tolerance)
    {
        var start = 0;
        for (var end = 1; end <= column.Length; end++)
        {
            if (end < column.Length && column[start].PlotMarginDb - column[end].PlotMarginDb <= tolerance) continue;
            for (var i = start; i < end; i++) yield return column[i] with { SpreadIndex = i - start, SpreadCount = end - start };
            start = end;
        }
    }

    /// <summary>The smallest 1/2/5 × 10ⁿ step not below <paramref name="rawStep"/>.</summary>
    internal static double NiceStep(double rawStep)
    {
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(rawStep)));
        return NiceStepFactors.Select(f => f * magnitude).First(step => step >= rawStep * (1 - 1e-9));
    }
}
