namespace CAP_Core.Solvers.Fdtd;

/// <summary>Bounds displacement from rounding polygon vertices to the export grid.</summary>
internal static class GdsCoordinateTolerance
{
    internal static double Position(IReadOnlyList<FdtdPolygon> polygons)
    {
        // Each coordinate moves by at most half a grid cell; rotation preserves the diagonal bound.
        var resolution = polygons.Select(p => p.CoordinateResolutionUm)
            .Where(r => double.IsFinite(r) && r >= 0).DefaultIfEmpty(0).Max();
        return resolution / Math.Sqrt(2) + 1e-9;
    }
}
