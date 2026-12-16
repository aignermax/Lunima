namespace CAP_Core.Export.NativeGds.Gdsii;

/// <summary>
/// Splits a polygon with more vertices than one GDS XY record holds into vertical slabs,
/// recursively halving at the median vertex X until every piece fits. Works in database
/// units; a cut vertex is computed from the edge's endpoints in a fixed order, so the two
/// sides of a cut share it exactly and the pieces tile the original area without gaps.
/// A concave polygon can yield a piece with a zero-width bridge along the cut line; it is
/// still a valid GDS boundary and covers the same area.
/// </summary>
public static class GdsPolygonFracturer
{
    /// <summary>Deepest recursion before a piece is given up (2^24 pieces is far beyond any real polygon).</summary>
    public const int MaxDepth = 24;

    /// <summary>
    /// Fractures <paramref name="ring"/> (open ring, database units) into pieces of at most
    /// <paramref name="maxVertices"/> vertices each (closing vertex excluded).
    /// </summary>
    /// <returns>The pieces, and false when a piece could not be reduced and was dropped.</returns>
    public static (IReadOnlyList<IReadOnlyList<(long X, long Y)>> Pieces, bool Complete) Fracture(
        IReadOnlyList<(long X, long Y)> ring, int maxVertices)
    {
        ArgumentNullException.ThrowIfNull(ring);
        if (maxVertices < 4)
            throw new ArgumentOutOfRangeException(nameof(maxVertices), "A slab needs at least four vertices.");
        var pieces = new List<IReadOnlyList<(long X, long Y)>>();
        var complete = Split(ring, maxVertices, 0, pieces);
        return (pieces, complete);
    }

    private static bool Split(IReadOnlyList<(long X, long Y)> ring, int maxVertices, int depth, List<IReadOnlyList<(long X, long Y)>> pieces)
    {
        if (ring.Count < 3 || DoubleArea(ring) == 0)
            return true;
        if (ring.Count <= maxVertices)
        {
            pieces.Add(ring);
            return true;
        }
        if (depth >= MaxDepth)
            return false;
        var vertical = ring.Max(p => p.X) - ring.Min(p => p.X) >= ring.Max(p => p.Y) - ring.Min(p => p.Y);
        var cut = Median(ring.Select(p => vertical ? p.X : p.Y));
        var low = Clip(ring, cut, vertical, keepLow: true);
        var high = Clip(ring, cut, vertical, keepLow: false);
        if (low.Count >= ring.Count && high.Count >= ring.Count)
            return false;
        var lowComplete = Split(low, maxVertices, depth + 1, pieces);
        var highComplete = Split(high, maxVertices, depth + 1, pieces);
        return lowComplete && highComplete;
    }

    /// <summary>Sutherland–Hodgman clip against the half-plane coordinate ≤ cut (or ≥ cut).</summary>
    private static List<(long X, long Y)> Clip(IReadOnlyList<(long X, long Y)> ring, long cut, bool vertical, bool keepLow)
    {
        var output = new List<(long X, long Y)>(ring.Count / 2 + 4);
        for (var i = 0; i < ring.Count; i++)
        {
            var current = ring[i];
            var next = ring[(i + 1) % ring.Count];
            var currentInside = Inside(current, cut, vertical, keepLow);
            var nextInside = Inside(next, cut, vertical, keepLow);
            if (currentInside)
                Append(output, current);
            if (currentInside != nextInside)
                Append(output, Intersect(current, next, cut, vertical));
        }
        if (output.Count > 1 && output[0] == output[^1])
            output.RemoveAt(output.Count - 1);
        return output;
    }

    private static bool Inside((long X, long Y) p, long cut, bool vertical, bool keepLow)
    {
        var c = vertical ? p.X : p.Y;
        return keepLow ? c <= cut : c >= cut;
    }

    /// <summary>Cut point of an edge, from its endpoints in a fixed order so both sides agree.</summary>
    private static (long X, long Y) Intersect((long X, long Y) a, (long X, long Y) b, long cut, bool vertical)
    {
        if ((vertical ? a.X : a.Y) > (vertical ? b.X : b.Y))
            (a, b) = (b, a);
        double a0 = vertical ? a.X : a.Y, b0 = vertical ? b.X : b.Y;
        double a1 = vertical ? a.Y : a.X, b1 = vertical ? b.Y : b.X;
        var t = (cut - a0) / (b0 - a0);
        var other = (long)Math.Round(a1 + t * (b1 - a1), MidpointRounding.AwayFromZero);
        return vertical ? (cut, other) : (other, cut);
    }

    private static void Append(List<(long X, long Y)> output, (long X, long Y) point)
    {
        if (output.Count == 0 || output[^1] != point)
            output.Add(point);
    }

    private static long Median(IEnumerable<long> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        return sorted[sorted.Count / 2];
    }

    /// <summary>Twice the signed area (shoelace) of an open ring.</summary>
    public static long DoubleArea(IReadOnlyList<(long X, long Y)> ring)
    {
        long sum = 0;
        for (var i = 0; i < ring.Count; i++)
        {
            var (x0, y0) = ring[i];
            var (x1, y1) = ring[(i + 1) % ring.Count];
            sum += x0 * y1 - x1 * y0;
        }
        return sum;
    }
}
