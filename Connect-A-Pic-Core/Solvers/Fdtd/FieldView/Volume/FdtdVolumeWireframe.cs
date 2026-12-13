namespace CAP_Core.Solvers.Fdtd.FieldView.Volume;

/// <summary>A point in µm.</summary>
/// <param name="X">x in µm.</param>
/// <param name="Y">y in µm.</param>
/// <param name="Z">z in µm.</param>
public readonly record struct FdtdPoint3(double X, double Y, double Z);

/// <summary>
/// Line segments drawn over the 3D field view: the volume's bounding box and the waveguide
/// outline extruded through the core (its bottom and top edge, plus the vertical edges of
/// outlines with few corners, where they help reading the depth).
/// </summary>
public static class FdtdVolumeWireframe
{
    /// <summary>Outlines with at most this many corners also get their vertical edges.</summary>
    public const int MaxCornersWithVerticals = 16;

    /// <summary>The 12 edges of the volume's bounding box.</summary>
    public static IReadOnlyList<(FdtdPoint3 A, FdtdPoint3 B)> Box(FdtdFieldVolume volume)
    {
        ArgumentNullException.ThrowIfNull(volume);
        var xs = new[] { volume.MinX, volume.MaxX };
        var ys = new[] { volume.MinY, volume.MaxY };
        var zs = new[] { volume.MinZ, volume.MaxZ };
        var edges = new List<(FdtdPoint3, FdtdPoint3)>(12);
        foreach (var y in ys)
            foreach (var z in zs)
                edges.Add((new(xs[0], y, z), new(xs[1], y, z)));
        foreach (var x in xs)
            foreach (var z in zs)
                edges.Add((new(x, ys[0], z), new(x, ys[1], z)));
        foreach (var x in xs)
            foreach (var y in ys)
                edges.Add((new(x, y, zs[0]), new(x, y, zs[1])));
        return edges;
    }

    /// <summary>The waveguide outline at the bottom and top of the core.</summary>
    public static IReadOnlyList<(FdtdPoint3 A, FdtdPoint3 B)> Outline(FdtdFieldVolume volume, IReadOnlyList<FdtdPolygon> polygons)
    {
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(polygons);
        var edges = new List<(FdtdPoint3, FdtdPoint3)>();
        foreach (var points in polygons.Select(p => p.Points).Where(p => p.Count >= 2))
        {
            for (int i = 0; i < points.Count; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Count];
                edges.Add((new(a.X, a.Y, volume.CoreMinZ), new(b.X, b.Y, volume.CoreMinZ)));
                edges.Add((new(a.X, a.Y, volume.CoreMaxZ), new(b.X, b.Y, volume.CoreMaxZ)));
                if (points.Count <= MaxCornersWithVerticals)
                    edges.Add((new(a.X, a.Y, volume.CoreMinZ), new(a.X, a.Y, volume.CoreMaxZ)));
            }
        }
        return edges;
    }
}
