namespace CAP_Core.Export.NativeGds.Gdsii;

/// <summary>
/// Makes a layout writable before <see cref="GdsLibraryWriter"/> sees it, so one bad element
/// never aborts a whole export: elements on a layer outside 0..32767 or with non-finite
/// coordinates are dropped, boundaries that collapse below three distinct vertices (or to
/// zero area) on the 1 nm grid are dropped, boundaries above the XY vertex limit are
/// fractured into slabs (<see cref="GdsPolygonFracturer"/>), and long paths are split into
/// chained pieces. Every change is reported as one warning per cell and kind.
/// </summary>
public static class GdsLayoutSanitizer
{
    /// <summary>Vertex budget of one boundary, closing vertex included.</summary>
    private const int MaxRingVertices = GdsLibraryWriter.MaxXyPoints - 1;

    /// <summary>Sanitizes every cell of <paramref name="library"/> in place.</summary>
    /// <param name="library">The layout to fix.</param>
    /// <param name="warnings">Receives one line per cell and kind of change.</param>
    public static void Sanitize(GdsLayoutLibrary library, ICollection<string> warnings)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(warnings);
        foreach (var cell in library.Cells)
        {
            var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var kept = new List<GdsLayoutElement>(cell.Elements.Count);
            foreach (var element in cell.Elements)
                kept.AddRange(SanitizeElement(element, counts));
            cell.Elements.Clear();
            cell.Elements.AddRange(kept);
            foreach (var (what, count) in counts)
                warnings.Add($"Cell '{cell.Name}': {count} {what}.");
        }
    }

    private static IEnumerable<GdsLayoutElement> SanitizeElement(GdsLayoutElement element, IDictionary<string, int> counts)
    {
        (GdsLayerSpec Layer, IReadOnlyList<GdsLayoutPoint> Points)? geometry = element switch
        {
            GdsBoundaryElement b => (b.Layer, b.Points),
            GdsPathElement p => (p.Layer, p.Points),
            GdsTextElement t => (t.Layer, new[] { t.Position }),
            _ => null,
        };
        if (geometry is not var (spec, points))
            return new[] { element };
        if (!GdsLibraryWriter.IsValidLayer(spec))
            return Drop(counts, $"element(s) on layer {spec.Layer}/{spec.DataType} outside 0..{GdsLibraryWriter.MaxLayerNumber} skipped");
        if (points.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y)))
            return Drop(counts, "element(s) with non-finite coordinates skipped");
        return element switch
        {
            GdsBoundaryElement b => Boundary(b, counts),
            GdsPathElement p => Path(p, counts),
            _ => new[] { element },
        };
    }

    private static IEnumerable<GdsLayoutElement> Boundary(GdsBoundaryElement boundary, IDictionary<string, int> counts)
    {
        var snapped = GdsLibraryWriter.SnapRing(boundary.Points);
        var ring = new List<(long X, long Y)>(snapped.Count / 2);
        for (var i = 0; i + 1 < snapped.Count - 2; i += 2)
            ring.Add((snapped[i], snapped[i + 1]));
        var layerName = $"{boundary.Layer.Layer}/{boundary.Layer.DataType}";
        if (ring.Count < 3 || GdsPolygonFracturer.DoubleArea(ring) == 0)
            return Drop(counts, $"degenerate polygon(s) on {layerName} (fewer than three distinct vertices or no area on the 1 nm grid) skipped");
        if (ring.Count <= MaxRingVertices)
            return new[] { boundary };
        var (pieces, complete) = GdsPolygonFracturer.Fracture(ring, MaxRingVertices);
        Count(counts, complete
            ? $"polygon(s) on {layerName} above {GdsLibraryWriter.MaxXyPoints} vertices fractured into slabs"
            : $"polygon(s) on {layerName} above {GdsLibraryWriter.MaxXyPoints} vertices could only be fractured partly (parts skipped)");
        return pieces.Select(piece => (GdsLayoutElement)new GdsBoundaryElement(boundary.Layer, piece.Select(ToMicrometers).ToList()));
    }

    private static IEnumerable<GdsLayoutElement> Path(GdsPathElement path, IDictionary<string, int> counts)
    {
        var distinct = new List<GdsLayoutPoint>(path.Points.Count);
        foreach (var point in path.Points)
        {
            if (distinct.Count == 0 || !SameGridPoint(distinct[^1], point))
                distinct.Add(point);
        }
        var layerName = $"{path.Layer.Layer}/{path.Layer.DataType}";
        if (distinct.Count < 2 || !double.IsFinite(path.WidthMicrometers))
            return Drop(counts, $"degenerate path(s) on {layerName} skipped");
        if (distinct.Count <= GdsLibraryWriter.MaxXyPoints)
            return new[] { distinct.Count == path.Points.Count ? path : path with { Points = distinct } };
        Count(counts, $"path(s) on {layerName} above {GdsLibraryWriter.MaxXyPoints} vertices split into chained pieces");
        var pieces = new List<GdsLayoutElement>();
        for (var start = 0; start < distinct.Count - 1; start += GdsLibraryWriter.MaxXyPoints - 1)
        {
            var length = Math.Min(GdsLibraryWriter.MaxXyPoints, distinct.Count - start);
            pieces.Add(path with { Points = distinct.GetRange(start, length) });
        }
        return pieces;
    }

    private static bool SameGridPoint(GdsLayoutPoint a, GdsLayoutPoint b) =>
        GdsLibraryWriter.ToDatabaseUnits(a.X) == GdsLibraryWriter.ToDatabaseUnits(b.X)
        && GdsLibraryWriter.ToDatabaseUnits(a.Y) == GdsLibraryWriter.ToDatabaseUnits(b.Y);

    private static GdsLayoutPoint ToMicrometers((long X, long Y) p) =>
        new(p.X / GdsLayoutLibrary.DatabaseUnitsPerMicrometer, p.Y / GdsLayoutLibrary.DatabaseUnitsPerMicrometer);

    private static GdsLayoutElement[] Drop(IDictionary<string, int> counts, string what)
    {
        Count(counts, what);
        return Array.Empty<GdsLayoutElement>();
    }

    private static void Count(IDictionary<string, int> counts, string what) =>
        counts[what] = counts.TryGetValue(what, out var n) ? n + 1 : 1;
}
