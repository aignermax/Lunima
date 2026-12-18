using CAP_Core.Export.NativeGds.Gdsii;
using CAP_Core.Routing;

namespace CAP_Core.Export.NativeGds;

/// <summary>
/// Turns routed path segments (app space: µm, Y down) into GDS polygons (Nazca space: µm,
/// Y up — the plain Y negation of <see cref="NazcaCoordinateMapper.ToNazca"/>).
/// <para>
/// Arc tolerance: bends are approximated by vertices placed exactly on the inner and outer
/// arcs; the angular step is chosen so the chord sagitta on the outer edge,
/// r·(1 − cos(Δφ/2)), stays at or below <see cref="DefaultArcToleranceMicrometers"/>. The
/// writer then snaps every vertex to the 1 nm database grid, adding at most 0.5 nm per axis.
/// A bend that would need more vertices than one GDS boundary can hold is split into
/// consecutive sub-arc polygons that share their end edges exactly.
/// </para>
/// </summary>
public static class WaveguidePolygonizer
{
    /// <summary>Default maximum chord deviation of a polygonized arc from the true arc: 1 nm.</summary>
    public const double DefaultArcToleranceMicrometers = 0.001;

    /// <summary>Largest number of angular steps per polygon (2 × (steps + 1) vertices stay below the GDS limit).</summary>
    public const int MaxStepsPerPolygon = 2000;

    /// <summary>Segments shorter than this produce no polygon (a zero-length straight has no area).</summary>
    public const double MinimumLengthMicrometers = 1e-6;

    /// <summary>Polygons for one segment of the given width.</summary>
    /// <param name="segment">A straight or bend segment in app coordinates.</param>
    /// <param name="widthMicrometers">Full waveguide/trace width in µm.</param>
    /// <param name="arcToleranceMicrometers">Maximum chord sagitta for bends, in µm.</param>
    public static IReadOnlyList<IReadOnlyList<GdsLayoutPoint>> Polygonize(
        PathSegment segment, double widthMicrometers, double arcToleranceMicrometers = DefaultArcToleranceMicrometers)
    {
        ArgumentNullException.ThrowIfNull(segment);
        if (widthMicrometers <= 0)
            throw new ArgumentOutOfRangeException(nameof(widthMicrometers), "Width must be positive.");
        return segment switch
        {
            BendSegment bend => PolygonizeBend(bend, widthMicrometers, arcToleranceMicrometers),
            _ => Straight(segment.StartPoint, segment.EndPoint, widthMicrometers),
        };
    }

    /// <summary>A rectangle of the given width along the straight from <paramref name="start"/> to <paramref name="end"/> (app coordinates).</summary>
    public static IReadOnlyList<IReadOnlyList<GdsLayoutPoint>> Straight(
        (double X, double Y) start, (double X, double Y) end, double widthMicrometers)
    {
        var (sx, sy) = (start.X, -start.Y);
        var (ex, ey) = (end.X, -end.Y);
        var dx = ex - sx;
        var dy = ey - sy;
        var length = Math.Sqrt(dx * dx + dy * dy);
        if (length < MinimumLengthMicrometers)
            return Array.Empty<IReadOnlyList<GdsLayoutPoint>>();
        var half = widthMicrometers / 2;
        var nx = -dy / length * half;
        var ny = dx / length * half;
        return new[]
        {
            (IReadOnlyList<GdsLayoutPoint>)new[]
            {
                new GdsLayoutPoint(sx + nx, sy + ny),
                new GdsLayoutPoint(ex + nx, ey + ny),
                new GdsLayoutPoint(ex - nx, ey - ny),
                new GdsLayoutPoint(sx - nx, sy - ny),
            },
        };
    }

    /// <summary>Number of angular steps a bend needs for the tolerance (at least one).</summary>
    /// <param name="outerRadiusMicrometers">Radius of the outer edge in µm.</param>
    /// <param name="sweepRadians">Absolute sweep angle in radians.</param>
    /// <param name="toleranceMicrometers">Maximum chord sagitta in µm.</param>
    public static int StepsFor(double outerRadiusMicrometers, double sweepRadians, double toleranceMicrometers)
    {
        if (outerRadiusMicrometers <= toleranceMicrometers || toleranceMicrometers <= 0)
            return Math.Max(1, (int)Math.Ceiling(Math.Abs(sweepRadians) / (Math.PI / 8)));
        var maxStep = 2 * Math.Acos(1 - toleranceMicrometers / outerRadiusMicrometers);
        return Math.Max(1, (int)Math.Ceiling(Math.Abs(sweepRadians) / maxStep));
    }

    private static IReadOnlyList<IReadOnlyList<GdsLayoutPoint>> PolygonizeBend(
        BendSegment bend, double width, double tolerance)
    {
        var sweep = bend.SweepAngleDegrees * Math.PI / 180.0;
        if (Math.Abs(sweep) * bend.RadiusMicrometers < MinimumLengthMicrometers)
            return Array.Empty<IReadOnlyList<GdsLayoutPoint>>();

        // Position angle of the start point seen from the centre (BendSegment's own convention).
        var startPhi = bend.StartAngleDegrees * Math.PI / 180.0 - Math.PI / 2 * Math.Sign(sweep);
        var outer = bend.RadiusMicrometers + width / 2;
        var inner = Math.Max(0, bend.RadiusMicrometers - width / 2);
        var steps = StepsFor(outer, sweep, tolerance);

        var polygons = new List<IReadOnlyList<GdsLayoutPoint>>();
        for (var first = 0; first < steps; first += MaxStepsPerPolygon)
        {
            var last = Math.Min(steps, first + MaxStepsPerPolygon);
            polygons.Add(Annulus(bend.Center, inner, outer, startPhi, sweep / steps, first, last));
        }
        return polygons;
    }

    /// <summary>One annular-sector polygon between step indices <paramref name="first"/> and <paramref name="last"/>.</summary>
    private static IReadOnlyList<GdsLayoutPoint> Annulus(
        (double X, double Y) center, double inner, double outer, double startPhi, double step, int first, int last)
    {
        var ring = new List<GdsLayoutPoint>((last - first + 1) * 2);
        for (var i = first; i <= last; i++)
            ring.Add(OnCircle(center, outer, startPhi + i * step));
        for (var i = last; i >= first; i--)
            ring.Add(OnCircle(center, inner, startPhi + i * step));
        return ring;
    }

    /// <summary>A point on the circle in app space, converted to Nazca space by Y negation.</summary>
    private static GdsLayoutPoint OnCircle((double X, double Y) center, double radius, double phi) =>
        new(center.X + radius * Math.Cos(phi), -(center.Y + radius * Math.Sin(phi)));
}
