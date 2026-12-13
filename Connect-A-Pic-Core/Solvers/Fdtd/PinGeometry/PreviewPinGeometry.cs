using CAP_Core.Export;

namespace CAP_Core.Solvers.Fdtd.PinGeometry;

/// <summary>Shares the optical layer selection between preview validation and solver requests.</summary>
public static class PreviewPinGeometry
{
    /// <summary>Checks preview pins against the same core polygons used by FDTD.</summary>
    public static IReadOnlyList<PinGeometryDiagnostic> Check(NazcaPreviewResult preview, int layer = 1) =>
        PinGeometryCheck.Check(preview.Pins.Select(p => new FdtdPort
        {
            Name = p.Name, X = p.X, Y = p.Y, Orientation = p.Angle, Width = p.Width ?? 0
        }), BuildPolygons(preview.Polygons, layer));

    /// <summary>Selects the optical layer, falling back to all polygons for nonstandard PDKs.</summary>
    public static IReadOnlyList<FdtdPolygon> BuildPolygons(IReadOnlyList<NazcaPreviewPolygon> polygons, int layer)
    {
        var onLayer = polygons.Where(p => p.Layer == layer).ToList();
        var source = onLayer.Count > 0 ? onLayer : polygons;
        return source.Select(p => new FdtdPolygon
        {
            CoordinateResolutionUm = p.CoordinateResolutionUm,
            Layer = layer, Points = p.Vertices.Select(v => new FdtdPoint(v.X, v.Y)).ToList()
        }).ToList();
    }
}
