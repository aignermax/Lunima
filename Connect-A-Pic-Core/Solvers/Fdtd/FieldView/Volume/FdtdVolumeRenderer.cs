namespace CAP_Core.Solvers.Fdtd.FieldView.Volume;

/// <summary>How the 3D view draws the field.</summary>
public enum FdtdVolumeRenderMode
{
    /// <summary>Maximum-intensity projection: every ray shows the strongest field along it.</summary>
    Volume,

    /// <summary>Shaded surface where the field magnitude crosses the iso level.</summary>
    IsoSurface,
}

/// <summary>
/// A rendered 3D view before colouring: per pixel the field magnitude (0…1, NaN where the ray
/// hits nothing) and a lighting factor (0…1). Kept apart so the view colours it with the same
/// ramp as the slices.
/// </summary>
/// <param name="Width">Pixel columns.</param>
/// <param name="Height">Pixel rows (row 0 at the top).</param>
/// <param name="Values">Field magnitude per pixel, NaN for background.</param>
/// <param name="Shade">Lighting factor per pixel.</param>
/// <param name="Camera">Camera the view was rendered with, so overlays use the same projection.</param>
public sealed record FdtdVolumeRendering(int Width, int Height, float[] Values, float[] Shade, FdtdVolumeCamera Camera);

/// <summary>
/// Software renderer of a field volume: each voxel is projected and splatted as a square of
/// its projected size. No GPU or 3D library is needed, and a downsampled volume (at most
/// 64 voxels per side) renders in milliseconds on a worker thread.
/// </summary>
public static class FdtdVolumeRenderer
{
    /// <summary>Voxels below this display value are skipped in the volume mode (pure background).</summary>
    public const float VolumeFloor = 0.02f;

    /// <summary>Display value an iso-surface is coloured with: one bright tone, only the lighting varies.</summary>
    public const float IsoSurfaceTone = 0.85f;

    private const float AmbientLight = 0.3f;
    private const float DiffuseLight = 0.7f;

    /// <summary>Renders <paramref name="component"/> of <paramref name="volume"/> into a view of the given size.</summary>
    public static FdtdVolumeRendering Render(FdtdFieldVolume volume, string component, FdtdVolumeRenderMode mode,
        float isoLevel, bool logScale, FdtdVolumeCamera camera, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(volume);
        var magnitude = Magnitudes(volume.Components[component], !FdtdFieldVolume.IsIntensity(component), logScale);
        var values = new float[width * height];
        Array.Fill(values, float.NaN);
        var shade = new float[width * height];
        var depth = new double[width * height];
        Array.Fill(depth, double.NegativeInfinity);
        var projector = new FdtdVolumeProjector(volume, camera, width, height);
        var half = VoxelHalfSize(volume, projector);

        for (int k = 0; k < volume.Nz; k++)
            for (int j = 0; j < volume.Ny; j++)
                for (int i = 0; i < volume.Nx; i++)
                {
                    var v = magnitude[volume.Index(i, j, k)];
                    if (mode == FdtdVolumeRenderMode.Volume ? v < VolumeFloor : !IsSurface(volume, magnitude, i, j, k, isoLevel))
                        continue;
                    var (px, py, pz) = projector.Project(volume.Coordinate(FdtdVolumeAxis.X, i),
                        volume.Coordinate(FdtdVolumeAxis.Y, j), volume.Coordinate(FdtdVolumeAxis.Z, k));
                    var isVolume = mode == FdtdVolumeRenderMode.Volume;
                    var light = isVolume ? 1f : Lambert(volume, magnitude, projector, i, j, k);
                    Splat(values, shade, depth, width, height, px, py, pz, half, isVolume ? v : IsoSurfaceTone, light, mode);
                }
        return new FdtdVolumeRendering(width, height, values, shade, camera);
    }

    /// <summary>|value| on the display scale (linear or dB).</summary>
    private static float[] Magnitudes(float[] data, bool signed, bool logScale) =>
        data.Select(v => Math.Abs(FdtdVolumeSlicer.Display(v, signed, logScale))).ToArray();

    /// <summary>A voxel at or above the level with a neighbour below it (or on the volume boundary).</summary>
    internal static bool IsSurface(FdtdFieldVolume volume, float[] magnitude, int i, int j, int k, float level)
    {
        if (magnitude[volume.Index(i, j, k)] < level)
            return false;
        return Below(volume, magnitude, i - 1, j, k, level) || Below(volume, magnitude, i + 1, j, k, level)
            || Below(volume, magnitude, i, j - 1, k, level) || Below(volume, magnitude, i, j + 1, k, level)
            || Below(volume, magnitude, i, j, k - 1, level) || Below(volume, magnitude, i, j, k + 1, level);
    }

    private static bool Below(FdtdFieldVolume volume, float[] magnitude, int i, int j, int k, float level) =>
        i < 0 || j < 0 || k < 0 || i >= volume.Nx || j >= volume.Ny || k >= volume.Nz
        || magnitude[volume.Index(i, j, k)] < level;

    /// <summary>Diffuse lighting from the viewer, with the surface normal from the field gradient.</summary>
    private static float Lambert(FdtdFieldVolume volume, float[] magnitude, FdtdVolumeProjector projector, int i, int j, int k)
    {
        float At(int a, int b, int c) => magnitude[volume.Index(
            Math.Clamp(a, 0, volume.Nx - 1), Math.Clamp(b, 0, volume.Ny - 1), Math.Clamp(c, 0, volume.Nz - 1))];
        var gx = (At(i - 1, j, k) - At(i + 1, j, k)) / ((volume.MaxX - volume.MinX) / volume.Nx);
        var gy = (At(i, j - 1, k) - At(i, j + 1, k)) / ((volume.MaxY - volume.MinY) / volume.Ny);
        var gz = (At(i, j, k - 1) - At(i, j, k + 1)) / ((volume.MaxZ - volume.MinZ) / volume.Nz);
        var (_, _, towardViewer) = projector.Rotate(gx, gy, gz);
        var length = Math.Sqrt(gx * gx + gy * gy + gz * gz);
        var facing = length > 0 ? Math.Abs(towardViewer) / length : 1;
        return (float)(AmbientLight + DiffuseLight * facing);
    }

    /// <summary>Half the projected size of the largest voxel edge, in pixels (at least half a pixel).</summary>
    private static double VoxelHalfSize(FdtdFieldVolume volume, FdtdVolumeProjector projector)
    {
        var edge = Math.Max((volume.MaxX - volume.MinX) / volume.Nx,
            Math.Max((volume.MaxY - volume.MinY) / volume.Ny, (volume.MaxZ - volume.MinZ) / volume.Nz));
        return Math.Max(0.5, edge * projector.Scale / 2);
    }

    private static void Splat(float[] values, float[] shade, double[] depth, int width, int height,
        double px, double py, double pz, double half, float v, float light, FdtdVolumeRenderMode mode)
    {
        var x0 = Math.Max(0, (int)Math.Floor(px - half));
        var x1 = Math.Min(width - 1, (int)Math.Ceiling(px + half));
        var y0 = Math.Max(0, (int)Math.Floor(py - half));
        var y1 = Math.Min(height - 1, (int)Math.Ceiling(py + half));
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var p = y * width + x;
                var wins = mode == FdtdVolumeRenderMode.Volume ? !(values[p] >= v) : pz > depth[p];
                if (!wins)
                    continue;
                values[p] = v;
                shade[p] = light;
                depth[p] = pz;
            }
    }
}
