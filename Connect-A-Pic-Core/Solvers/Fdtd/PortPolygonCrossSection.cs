namespace CAP_Core.Solvers.Fdtd;

/// <summary>Measures the connected core cross-section containing a pin.</summary>
public static class PortPolygonCrossSection
{
    // Interval connectivity needs only arithmetic roundoff, not an allowance for physical gaps.
    private const double RoundoffUm = 1e-9;

    /// <summary>Returns the connected polygon width perpendicular to the pin direction, in µm.</summary>
    public static double? Measure(double x, double y, double angle, IReadOnlyList<FdtdPolygon> polygons)
    {
        var radians = angle * Math.PI / 180;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        var intervals = new List<(double Start, double End)>();
        foreach (var polygon in polygons)
        {
            var tolerance = GdsCoordinateTolerance.Position([polygon]);
            var points = polygon.Points.Select(p =>
                (X: Snap((p.X - x) * cos + (p.Y - y) * sin, tolerance),
                 Y: -(p.X - x) * sin + (p.Y - y) * cos)).ToArray();
            AddIntervals(points, intervals);
        }
        return ConnectedWidth(intervals);
    }

    private static double Snap(double value, double tolerance) => Math.Abs(value) <= tolerance ? 0 : value;

    private static void AddIntervals((double X, double Y)[] points,
        List<(double Start, double End)> intervals)
    {
        if (points.Length < 3 || points.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y))) return;
        var crossings = new List<double>();
        for (var i = 0; i < points.Length; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            if (a.X == 0 && b.X == 0)
                intervals.Add((Math.Min(a.Y, b.Y), Math.Max(a.Y, b.Y)));
            if ((a.X > 0) != (b.X > 0))
                crossings.Add(a.Y + (b.Y - a.Y) * (-a.X / (b.X - a.X)));
        }
        crossings.Sort();
        for (var i = 0; i + 1 < crossings.Count; i += 2)
            intervals.Add((crossings[i], crossings[i + 1]));
    }

    private static double? ConnectedWidth(List<(double Start, double End)> intervals)
    {
        var ordered = intervals.Where(p => p.End - p.Start > RoundoffUm).OrderBy(p => p.Start).ToList();
        if (ordered.Count == 0) return null;
        var current = ordered[0];
        foreach (var next in ordered.Skip(1))
        {
            if (next.Start <= current.End + RoundoffUm)
                current.End = Math.Max(current.End, next.End);
            else
            {
                if (ContainsPin(current)) return current.End - current.Start;
                current = next;
            }
        }
        return ContainsPin(current) ? current.End - current.Start : null;
    }

    private static bool ContainsPin((double Start, double End) interval) =>
        interval.Start <= RoundoffUm && interval.End >= -RoundoffUm;
}
