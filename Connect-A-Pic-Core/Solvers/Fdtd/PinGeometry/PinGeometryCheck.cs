namespace CAP_Core.Solvers.Fdtd.PinGeometry;

/// <summary>Checks polygon end faces in the pin's local coordinate frame.</summary>
public static class PinGeometryCheck
{
    // Same roundoff floor as PortPolygonCrossSection; this is not a fabrication tolerance.
    private const double RoundoffUm = 1e-9;

    /// <summary>Checks position, outward orientation and declared core width.</summary>
    public static IReadOnlyList<PinGeometryDiagnostic> Check(
        IEnumerable<FdtdPort> pins, IReadOnlyList<FdtdPolygon> polygons) =>
        pins.SelectMany(pin => CheckPin(pin, polygons)).ToArray();

    private static IEnumerable<PinGeometryDiagnostic> CheckPin(FdtdPort pin, IReadOnlyList<FdtdPolygon> polygons)
    {
        if (!double.IsFinite(pin.X) || !double.IsFinite(pin.Y) || !double.IsFinite(pin.Orientation))
        {
            yield return new(pin.Name, "NoEnd", true);
            yield break;
        }
        var tolerance = GdsCoordinateTolerance.Position(polygons);
        var local = Transform(pin, polygons);
        var distance = NearestFace(local);
        var (behind, ahead) = Sides(local, tolerance);
        if (distance == null || distance > tolerance || behind == ahead)
            yield return new(pin.Name, distance > tolerance ? "Away" : "NoEnd", true, distance);
        else if (ahead)
            yield return new(pin.Name, "Inward", true);

        var measured = PortPolygonCrossSection.Measure(pin.X, pin.Y, pin.Orientation, polygons);
        if (pin.Width > 0 && double.IsFinite(pin.Width) && measured is > 0 &&
            Math.Abs(pin.Width - measured.Value) > 2 * tolerance)
            yield return new(pin.Name, "Width", false, DeclaredWidthUm: pin.Width, MeasuredWidthUm: measured);
    }

    private static FdtdPoint[][] Transform(FdtdPort pin, IReadOnlyList<FdtdPolygon> polygons)
    {
        var radians = pin.Orientation * Math.PI / 180;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        return polygons.Where(p => p.Points.Count >= 3 &&
                p.Points.All(v => double.IsFinite(v.X) && double.IsFinite(v.Y)))
            .Select(p => p.Points.Select(v => new FdtdPoint(
                (v.X - pin.X) * cos + (v.Y - pin.Y) * sin,
                Snap(-(v.X - pin.X) * sin + (v.Y - pin.Y) * cos))).ToArray()).ToArray();
    }

    private static double Snap(double value) => Math.Abs(value) <= RoundoffUm ? 0 : value;

    private static double? NearestFace(FdtdPoint[][] polygons)
    {
        double? nearest = null;
        foreach (var polygon in polygons)
        for (var i = 0; i < polygon.Length; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Length];
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            if (Math.Abs(dy) <= RoundoffUm) continue;
            var fraction = Math.Clamp(-(a.X * dx + a.Y * dy) / (dx * dx + dy * dy), 0, 1);
            var x = a.X + fraction * dx;
            var y = a.Y + fraction * dy;
            var distance = Math.Sqrt(x * x + y * y);
            nearest = nearest == null ? distance : Math.Min(nearest.Value, distance);
        }
        return nearest;
    }

    private static (bool Behind, bool Ahead) Sides(FdtdPoint[][] polygons, double tolerance)
    {
        // Check both transverse limits so a shared polygon seam is core, but an outside corner is not.
        var above = SidesAt(polygons, false, tolerance);
        var below = SidesAt(polygons, true, tolerance);
        return (above.Behind && below.Behind, above.Ahead && below.Ahead);
    }

    private static (bool Behind, bool Ahead) SidesAt(FdtdPoint[][] polygons, bool includeBoundary, double tolerance)
    {
        bool behind = false, ahead = false;
        foreach (var polygon in polygons)
        {
            var crossings = new List<double>();
            for (var i = 0; i < polygon.Length; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % polygon.Length];
                if ((includeBoundary ? a.Y >= 0 : a.Y > 0) != (includeBoundary ? b.Y >= 0 : b.Y > 0))
                    crossings.Add(a.X + (b.X - a.X) * (-a.Y / (b.Y - a.Y)));
            }
            crossings.Sort();
            for (var i = 0; i + 1 < crossings.Count; i += 2)
            {
                behind |= crossings[i] < -tolerance && crossings[i + 1] >= -tolerance;
                ahead |= crossings[i] <= tolerance && crossings[i + 1] > tolerance;
            }
        }
        return (behind, ahead);
    }
}
