namespace CAP_Core.Solvers.Fdtd.FieldView.Volume;

/// <summary>
/// Waveguide cross-section in a slice plane: the top-view polygons in a z slice through the
/// core, and the rectangles where a vertical slice cuts the extruded core.
/// </summary>
public static class FdtdVolumeSliceOutline
{
    /// <summary>Outline of <paramref name="polygons"/> in the slice across <paramref name="axis"/> at <paramref name="position"/>.</summary>
    public static IReadOnlyList<FdtdPolygon> For(
        FdtdFieldVolume volume, FdtdVolumeAxis axis, double position, IReadOnlyList<FdtdPolygon> polygons)
    {
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(polygons);
        if (axis == FdtdVolumeAxis.Z)
            return position >= volume.CoreMinZ && position <= volume.CoreMaxZ ? polygons : Array.Empty<FdtdPolygon>();

        var alongX = axis == FdtdVolumeAxis.Y;
        return polygons
            .SelectMany(p => Crossings(p, position, alongX))
            .Select(span => Rectangle(span.From, span.To, volume.CoreMinZ, volume.CoreMaxZ))
            .ToList();
    }

    /// <summary>
    /// Intervals of the polygon on the line y = <paramref name="position"/> (when
    /// <paramref name="alongX"/>) or x = <paramref name="position"/>, by even–odd crossings.
    /// </summary>
    internal static IEnumerable<(double From, double To)> Crossings(FdtdPolygon polygon, double position, bool alongX)
    {
        var points = polygon.Points;
        var hits = new List<double>();
        for (int n = 0; n < points.Count; n++)
        {
            var a = points[n];
            var b = points[(n + 1) % points.Count];
            var (ca, cb, ta, tb) = alongX ? (a.Y, b.Y, a.X, b.X) : (a.X, b.X, a.Y, b.Y);
            if ((ca > position) == (cb > position))
                continue;
            hits.Add(ta + (position - ca) * (tb - ta) / (cb - ca));
        }
        hits.Sort();
        for (int n = 0; n + 1 < hits.Count; n += 2)
            yield return (hits[n], hits[n + 1]);
    }

    private static FdtdPolygon Rectangle(double u0, double u1, double v0, double v1) => new()
    {
        Points = new[] { new FdtdPoint(u0, v0), new FdtdPoint(u1, v0), new FdtdPoint(u1, v1), new FdtdPoint(u0, v1) },
    };
}
