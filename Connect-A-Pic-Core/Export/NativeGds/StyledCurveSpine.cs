using CAP_Core.Components.Connections;
using CAP_Core.Export.InterconnectRouting;
using CAP_Core.Export.NativeGds.Gdsii;

namespace CAP_Core.Export.NativeGds;

/// <summary>
/// The centre lines of the styled point-to-point curves the Nazca export draws, so the native
/// writer draws the same shape:
/// <list type="bullet">
/// <item>sinebend: x = t·d, y = o·(t − sin(2πt)/2π), zero curvature at both ends;</item>
/// <item>cobra: the generic bend of F. Ladouceur and P. Labeye, "A New General Approach to Optical
/// Waveguide Path Design", J. Lightwave Technol. 13(3), 1995 — a quintic in the scaled parameter
/// whose length is chosen to maximise the smallest radius along the curve (Brent's bounded
/// minimisation over [chord/4, 3·chord] of max|κ|·ln L, as Nazca does).</item>
/// </list>
/// Points come with their unit normals (left of travel), in Nazca space.
/// </summary>
public static class StyledCurveSpine
{
    private const int CurvatureSamples = 100;
    private const int LengthEstimateSamples = 200;
    private const double SamplingSafety = 2.0;

    /// <summary>One centre-line sample: position and unit normal (left of travel), Nazca space.</summary>
    public readonly record struct SpinePoint(double X, double Y, double NormalX, double NormalY);

    /// <summary>Samples <paramref name="curve"/> so that no chord deviates more than <paramref name="tolerance"/> µm.</summary>
    public static IReadOnlyList<SpinePoint> Sample(StyledConnectionPrimitive curve, double tolerance)
    {
        Func<double, (double X, double Y, double Dx, double Dy)> local = curve.Type == WaveguideType.Cobra
            ? GenericBend(curve.LocalDx, curve.LocalDy, curve.LocalDaDegrees)
            : SineBend(curve.LocalDx, curve.LocalDy);
        var count = SampleCount(local, tolerance);
        var angle = curve.StartAngleDegrees * Math.PI / 180.0;
        var (cos, sin) = (Math.Cos(angle), Math.Sin(angle));
        var points = new List<SpinePoint>(count + 1);
        for (var i = 0; i <= count; i++)
        {
            var (x, y, dx, dy) = local((double)i / count);
            var norm = Math.Sqrt(dx * dx + dy * dy);
            var (nx, ny) = norm > 0 ? (-dy / norm, dx / norm) : (0.0, 1.0);
            points.Add(new SpinePoint(
                curve.StartX + x * cos - y * sin, curve.StartY + x * sin + y * cos,
                nx * cos - ny * sin, nx * sin + ny * cos));
        }
        return points;
    }

    /// <summary>
    /// The outline rings of a waveguide of <paramref name="width"/> along <paramref name="spine"/>,
    /// split so no ring exceeds <paramref name="maxPointsPerRing"/> vertices.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<GdsLayoutPoint>> Rings(
        IReadOnlyList<SpinePoint> spine, double width, int maxPointsPerRing = 8000)
    {
        var rings = new List<IReadOnlyList<GdsLayoutPoint>>();
        var chunk = Math.Max(2, maxPointsPerRing / 2);
        for (var start = 0; start < spine.Count - 1; start += chunk - 1)
        {
            var part = spine.Skip(start).Take(chunk).ToList();
            var half = width / 2;
            var ring = part.Select(p => new GdsLayoutPoint(p.X + p.NormalX * half, p.Y + p.NormalY * half))
                .Concat(part.AsEnumerable().Reverse().Select(p => new GdsLayoutPoint(p.X - p.NormalX * half, p.Y - p.NormalY * half)))
                .ToList();
            rings.Add(ring);
        }
        return rings;
    }

    /// <summary>The sinebend from the origin (heading +x) to (<paramref name="distance"/>, <paramref name="offset"/>).</summary>
    public static Func<double, (double X, double Y, double Dx, double Dy)> SineBend(double distance, double offset) => t =>
        (t * distance,
         t > 0 ? offset * t - offset / (2 * Math.PI) * Math.Sin(2 * Math.PI * t) : 0,
         distance,
         offset * (1 - Math.Cos(2 * Math.PI * t)));

    /// <summary>The generic bend from the origin (heading +x, no curvature) to (x, y) arriving at <paramref name="angleDegrees"/>.</summary>
    public static Func<double, (double X, double Y, double Dx, double Dy)> GenericBend(double x, double y, double angleDegrees)
    {
        var (a, b, length) = GenericBendCoefficients(x, y, angleDegrees);
        return t =>
        {
            var s = t * length;
            double px = 0, py = 0, dx = 0, dy = 0;
            for (var i = 0; i < 6; i++)
            {
                px += a[i] * Math.Pow(s, i);
                py += b[i] * Math.Pow(s, i);
                if (i > 0)
                {
                    dx += i * a[i] * Math.Pow(s, i - 1);
                    dy += i * b[i] * Math.Pow(s, i - 1);
                }
            }
            return (px, py, dx, dy);
        };
    }

    /// <summary>Polynomial coefficients (x, y) and the scaled length of the generic bend, as Nazca solves them.</summary>
    public static (double[] A, double[] B, double Length) GenericBendCoefficients(double xOut, double yOut, double angleDegrees)
    {
        const double thetaIn = 90.0;
        var thetaOut = -(angleDegrees - 90.0);
        var known = (
            X: new[] { 0, Math.Sin(Radians(thetaIn)), 0, xOut, Math.Sin(Radians(thetaOut)), 0 },
            Z: new[] { 0, Math.Cos(Radians(thetaIn)), 0, yOut, Math.Cos(Radians(thetaOut)), 0 });
        var chord = Math.Sqrt(yOut * yOut + xOut * xOut);
        double Objective(double l)
        {
            var (ca, cb) = Coefficients(known.X, known.Z, l);
            var max = Enumerable.Range(0, CurvatureSamples)
                .Select(i => Curvature(ca, cb, l / (CurvatureSamples - 1) * i)).MaxBy(Math.Abs);
            return Math.Abs(max) * Math.Log(l);
        }
        var length = BoundedMinimizer.Minimize(Objective, chord / 4, chord * 3);
        var (aOut, bOut) = Coefficients(known.X, known.Z, length);
        return (aOut, bOut, length);
    }

    private static double Radians(double degrees) => degrees * Math.PI / 180.0;

    private static (double[] A, double[] B) Coefficients(double[] x, double[] z, double l)
    {
        double[][] m =
        {
            new[] { 1.0, 0, 0, 0, 0, 0 },
            new[] { 0, 1.0, 0, 0, 0, 0 },
            new[] { 0, 0, 0.5, 0, 0, 0 },
            new[] { -10 / Math.Pow(l, 3), -6 / Math.Pow(l, 2), -3.0 / 2 / l, 10 / Math.Pow(l, 3), -4 / Math.Pow(l, 2), 1.0 / 2 / l },
            new[] { 15 / Math.Pow(l, 4), 8 / Math.Pow(l, 3), 3.0 / 2 / Math.Pow(l, 2), -15 / Math.Pow(l, 4), 7 / Math.Pow(l, 3), -1 / Math.Pow(l, 2) },
            new[] { -6 / Math.Pow(l, 5), -3 / Math.Pow(l, 4), -1.0 / 2 / Math.Pow(l, 3), 6 / Math.Pow(l, 5), -3 / Math.Pow(l, 4), 1.0 / 2 / Math.Pow(l, 3) },
        };
        var a = new double[6];
        var b = new double[6];
        for (var i = 0; i < 6; i++)
        {
            for (var t = 0; t < 6; t++)
            {
                a[i] += m[i][t] * x[t];
                b[i] += m[i][t] * z[t];
            }
        }
        return (a, b);
    }

    private static double Curvature(double[] a, double[] b, double s)
    {
        double dx = 0, dy = 0, ddx = 0, ddy = 0;
        for (var i = 1; i < 6; i++)
        {
            dx += i * a[i] * Math.Pow(s, i - 1);
            dy += i * b[i] * Math.Pow(s, i - 1);
            if (i > 1)
            {
                ddx += i * (i - 1) * a[i] * Math.Pow(s, i - 2);
                ddy += i * (i - 1) * b[i] * Math.Pow(s, i - 2);
            }
        }
        return (ddx * dy - ddy * dx) * Math.Pow(dx * dx + dy * dy, -1.5);
    }

    /// <summary>Samples needed so the chord sagitta (≈ κ·Δs²/8) stays below the tolerance everywhere.</summary>
    private static int SampleCount(Func<double, (double X, double Y, double Dx, double Dy)> curve, double tolerance)
    {
        double length = 0, maxCurvature = 0;
        var previous = curve(0);
        for (var i = 1; i <= LengthEstimateSamples; i++)
        {
            var current = curve((double)i / LengthEstimateSamples);
            length += Math.Sqrt(Math.Pow(current.X - previous.X, 2) + Math.Pow(current.Y - previous.Y, 2));
            var turn = Math.Abs(Math.Atan2(
                previous.Dx * current.Dy - previous.Dy * current.Dx, previous.Dx * current.Dx + previous.Dy * current.Dy));
            var step = Math.Sqrt(Math.Pow(current.X - previous.X, 2) + Math.Pow(current.Y - previous.Y, 2));
            if (step > 0)
                maxCurvature = Math.Max(maxCurvature, turn / step);
            previous = current;
        }
        var spacing = maxCurvature > 0 ? Math.Sqrt(8 * tolerance / maxCurvature) / SamplingSafety : length;
        return Math.Clamp((int)Math.Ceiling(length / Math.Max(spacing, 1e-9)), 2, 1_000_000);
    }
}
