using CAP_Core.Solvers.Fdtd.FieldView.Volume;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FieldView.Volume;

/// <summary>
/// Pixels for the 3D field view, in the same colour ramps as the 2D heat map: slices,
/// shaded 3D renderings and the upscaled slice image (with outline) for the PNG export.
/// </summary>
public static class FdtdVolumeImages
{
    /// <summary>Long side of an exported slice in pixels.</summary>
    public const int ExportLongSide = 800;

    private const int BytesPerPixel = 4;
    private static readonly (byte R, byte G, byte B) Background = (8, 8, 16);
    private static readonly (byte R, byte G, byte B) OutlineColour = (230, 230, 240);

    /// <summary>Colourises a slice (row 0 at its bottom edge) with the |E|² or the signed ramp.</summary>
    public static FdtdFieldImage Colourise(FdtdVolumeSlice slice, bool signed) => signed
        ? FdtdFieldColorMap.Signed(slice.Values, slice.Width, slice.Height)
        : FdtdFieldColorMap.Intensity(slice.Values, slice.Width, slice.Height);

    /// <summary>Colourises a 3D rendering: magnitude on the fire ramp times the lighting factor.</summary>
    public static FdtdFieldImage Colourise(FdtdVolumeRendering rendering)
    {
        var stops = FdtdFieldColorMap.Stops(signed: false).ToArray();
        var bgra = new byte[rendering.Width * rendering.Height * BytesPerPixel];
        for (int p = 0; p < rendering.Values.Length; p++)
        {
            var v = rendering.Values[p];
            var (r, g, b) = float.IsNaN(v) ? Background : Shade(FdtdFieldColorMap.Sample(stops, v), rendering.Shade[p]);
            Put(bgra, p, r, g, b);
        }
        return new FdtdFieldImage(rendering.Width, rendering.Height, bgra);
    }

    /// <summary>
    /// Upscales a slice image (nearest neighbour) so its long side is <see cref="ExportLongSide"/>
    /// and draws the waveguide cross-section on it, for the PNG export.
    /// </summary>
    public static FdtdFieldImage ForExport(FdtdFieldImage image, FdtdVolumeSlice slice)
    {
        var scale = Math.Max(1, ExportLongSide / Math.Max(image.Width, image.Height));
        var (width, height) = (image.Width * scale, image.Height * scale);
        var bgra = new byte[width * height * BytesPerPixel];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                Array.Copy(image.Bgra, ((y / scale) * image.Width + x / scale) * BytesPerPixel,
                    bgra, (y * width + x) * BytesPerPixel, BytesPerPixel);
        foreach (var polygon in slice.Outline)
            for (int i = 0; i < polygon.Points.Count; i++)
            {
                var a = polygon.Points[i];
                var b = polygon.Points[(i + 1) % polygon.Points.Count];
                DrawLine(bgra, width, height, ToPixel(slice, a.X, a.Y, width, height), ToPixel(slice, b.X, b.Y, width, height));
            }
        return new FdtdFieldImage(width, height, bgra);
    }

    private static (double X, double Y) ToPixel(FdtdVolumeSlice slice, double u, double v, int width, int height) =>
        ((u - slice.MinU) / (slice.MaxU - slice.MinU) * width, (slice.MaxV - v) / (slice.MaxV - slice.MinV) * height);

    private static void DrawLine(byte[] bgra, int width, int height, (double X, double Y) a, (double X, double Y) b)
    {
        var steps = (int)Math.Ceiling(Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y))) + 1;
        for (int s = 0; s <= steps; s++)
        {
            var x = (int)Math.Round(a.X + (b.X - a.X) * s / steps);
            var y = (int)Math.Round(a.Y + (b.Y - a.Y) * s / steps);
            if (x >= 0 && y >= 0 && x < width && y < height)
                Put(bgra, y * width + x, OutlineColour.R, OutlineColour.G, OutlineColour.B);
        }
    }

    private static (byte R, byte G, byte B) Shade((byte R, byte G, byte B) c, float light) =>
        ((byte)(c.R * light), (byte)(c.G * light), (byte)(c.B * light));

    private static void Put(byte[] bgra, int pixel, byte r, byte g, byte b)
    {
        var i = pixel * BytesPerPixel;
        bgra[i] = b;
        bgra[i + 1] = g;
        bgra[i + 2] = r;
        bgra[i + 3] = 255;
    }
}
