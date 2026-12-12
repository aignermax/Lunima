using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.FieldView;

namespace UnitTests.Solvers.Fdtd.FieldView;

/// <summary>
/// Deterministic stand-in for a Meep field of a 90° bend: light enters at (0, 0) heading +x,
/// turns around the centre (0, R) and leaves at (R, R) heading +y. |E|² is a Gaussian
/// around the arc; the snapshots are a wave packet travelling along it.
/// </summary>
internal static class SyntheticFieldFactory
{
    public const double Radius = 2.0;
    public const double WaveguideWidth = 0.5;
    public const double MinX = -2.0;
    public const double MinY = -2.0;
    public const double MaxX = 4.0;
    public const double MaxY = 4.0;

    public static FdtdFieldData Bend(int size = 64, int wavelengths = 3, int frames = 12,
        double outputModePower = 0.80, double outputFlux = 0.99)
    {
        var wl = Enumerable.Range(0, wavelengths).Select(i => 1.5 + 0.1 * i / Math.Max(1, wavelengths - 1)).ToList();
        return new FdtdFieldData
        {
            Width = size,
            Height = size,
            MinX = MinX, MinY = MinY, MaxX = MaxX, MaxY = MaxY,
            ExcitedPort = "o1",
            SnapshotComponent = "Ez",
            Wavelengths = wl,
            Intensity = wl.Select(_ => Map(size, (_, distance) => (float)Math.Exp(-distance * distance / 0.05))).ToList(),
            Frames = Enumerable.Range(0, frames).Select(f => Map(size, (s, distance) =>
                (float)(Math.Exp(-distance * distance / 0.05) * Math.Cos(8 * s - f) *
                        Math.Exp(-Math.Pow(s - f * 0.5, 2))))).ToList(),
            FrameTimes = Enumerable.Range(0, frames).Select(f => 20.0 + 1.75 * f).ToList(),
            Outline = new[] { ArcOutline() },
            PortPower = new FdtdFieldPortPower("o1", "o2", 1.55, 1.0, outputFlux, 1.0, outputModePower),
            SourceLabel = "Meep 2D",
        };
    }

    /// <summary>Pixel (column, row) closest to a point, row 0 at the bottom.</summary>
    public static int PixelIndex(FdtdFieldData field, double x, double y) =>
        FdtdFieldViewTransform.PixelIndexAt(field, x, y);

    private static float[] Map(int size, Func<double, double, float> valueAt)
    {
        var map = new float[size * size];
        var pitch = (MaxX - MinX) / size;
        for (int row = 0; row < size; row++)
        for (int col = 0; col < size; col++)
        {
            var x = MinX + (col + 0.5) * pitch;
            var y = MinY + (row + 0.5) * pitch;
            var (arcLength, distance) = ToBendCoordinates(x, y);
            map[row * size + col] = valueAt(arcLength, distance);
        }
        return map;
    }

    /// <summary>Path length along the waveguide and distance from its centre line.</summary>
    internal static (double ArcLength, double Distance) ToBendCoordinates(double x, double y)
    {
        if (x < 0)
            return (x, Math.Abs(y));
        if (y > Radius)
            return (Math.PI / 2 * Radius + (y - Radius), Math.Abs(x - Radius));
        var dx = x;
        var dy = y - Radius;
        var angle = Math.Atan2(dx, -dy);
        return (angle * Radius, Math.Abs(Math.Sqrt(dx * dx + dy * dy) - Radius));
    }

    private static FdtdPolygon ArcOutline()
    {
        const int samples = 24;
        var outer = Enumerable.Range(0, samples + 1).Select(i => ArcPoint(i, samples, Radius + WaveguideWidth / 2));
        var inner = Enumerable.Range(0, samples + 1).Reverse().Select(i => ArcPoint(i, samples, Radius - WaveguideWidth / 2));
        return new FdtdPolygon { Layer = 1, Points = outer.Concat(inner).ToList() };
    }

    private static FdtdPoint ArcPoint(int i, int samples, double r)
    {
        var t = Math.PI / 2 * i / samples;
        return new FdtdPoint(r * Math.Sin(t), Radius - r * Math.Cos(t));
    }
}
