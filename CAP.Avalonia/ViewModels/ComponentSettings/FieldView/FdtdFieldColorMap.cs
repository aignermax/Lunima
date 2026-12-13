namespace CAP.Avalonia.ViewModels.ComponentSettings.FieldView;

/// <summary>A colourised field map ready to blit: BGRA8888, premultiplied, row 0 at the top.</summary>
/// <param name="Width">Pixel columns.</param>
/// <param name="Height">Pixel rows.</param>
/// <param name="Bgra">Pixel bytes, 4 per pixel.</param>
public sealed record FdtdFieldImage(int Width, int Height, byte[] Bgra);

/// <summary>
/// Turns field maps into pixels. |E|² (0…1) uses a dark-to-bright "fire" ramp so the
/// guided light glows on the dark dialog; signed snapshots (−1…1) use a diverging
/// blue–black–orange ramp so wave crests and troughs read as moving light. Field maps
/// store row 0 at the bottom (y up); images put it at the top, so rows are flipped here.
/// </summary>
public static class FdtdFieldColorMap
{
    private const int Opaque = 255;

    private static readonly (double T, byte R, byte G, byte B)[] FireStops =
    {
        (0.00, 8, 8, 16),
        (0.25, 72, 18, 96),
        (0.50, 190, 48, 60),
        (0.75, 250, 150, 30),
        (1.00, 255, 250, 210),
    };

    private static readonly (double T, byte R, byte G, byte B)[] DivergingStops =
    {
        (0.00, 90, 170, 255),
        (0.40, 20, 50, 110),
        (0.50, 8, 8, 16),
        (0.60, 120, 50, 10),
        (1.00, 255, 200, 90),
    };

    /// <summary>Stops (position 0…1, RGB) of the ramp, so a colour scale shows exactly the map's colours.</summary>
    public static IReadOnlyList<(double T, byte R, byte G, byte B)> Stops(bool signed) =>
        signed ? DivergingStops : FireStops;

    /// <summary>Colourises a |E|² map normalised to 0…1.</summary>
    public static FdtdFieldImage Intensity(float[] map, int width, int height) =>
        Render(map, width, height, v => Sample(FireStops, v));

    /// <summary>Colourises a signed field snapshot normalised to −1…1.</summary>
    public static FdtdFieldImage Signed(float[] map, int width, int height) =>
        Render(map, width, height, v => Sample(DivergingStops, (v + 1) / 2));

    private static FdtdFieldImage Render(float[] map, int width, int height, Func<double, (byte R, byte G, byte B)> color)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (map.Length != width * height)
            throw new ArgumentException($"Map has {map.Length} pixels, expected {width}×{height}.", nameof(map));

        var bgra = new byte[map.Length * 4];
        for (int row = 0; row < height; row++)
        {
            var source = (height - 1 - row) * width;
            var target = row * width * 4;
            for (int col = 0; col < width; col++)
            {
                var (r, g, b) = color(map[source + col]);
                var i = target + col * 4;
                bgra[i] = b;
                bgra[i + 1] = g;
                bgra[i + 2] = r;
                bgra[i + 3] = Opaque;
            }
        }
        return new FdtdFieldImage(width, height, bgra);
    }

    /// <summary>Linear interpolation between colour stops; NaN and out-of-range values clamp.</summary>
    internal static (byte R, byte G, byte B) Sample((double T, byte R, byte G, byte B)[] stops, double t)
    {
        t = double.IsNaN(t) ? 0 : Math.Clamp(t, 0, 1);
        for (int i = 1; i < stops.Length; i++)
        {
            if (t > stops[i].T)
                continue;
            var a = stops[i - 1];
            var b = stops[i];
            var f = (t - a.T) / (b.T - a.T);
            return (Lerp(a.R, b.R, f), Lerp(a.G, b.G, f), Lerp(a.B, b.B, f));
        }
        var last = stops[^1];
        return (last.R, last.G, last.B);
    }

    private static byte Lerp(byte a, byte b, double f) => (byte)Math.Round(a + (b - a) * f);
}
