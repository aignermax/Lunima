namespace CAP_Core.Solvers.Fdtd.FieldView.Volume;

/// <summary>
/// One axis slice of a field volume, ready to colourise: values in display units on a
/// u–v pixel grid (row 0 at <see cref="MinV"/>), plus the waveguide cross-section in the
/// same plane so the slice can be drawn under its outline.
/// </summary>
/// <param name="Width">Pixel columns (along u).</param>
/// <param name="Height">Pixel rows (along v).</param>
/// <param name="Values">Display values: 0…1 for intensities, −1…1 for signed components.</param>
/// <param name="MinU">Left edge in µm.</param>
/// <param name="MaxU">Right edge in µm.</param>
/// <param name="MinV">Bottom edge in µm.</param>
/// <param name="MaxV">Top edge in µm.</param>
/// <param name="Position">Coordinate of the slice along its axis in µm.</param>
/// <param name="Outline">Waveguide cross-section in u–v µm.</param>
public sealed record FdtdVolumeSlice(
    int Width, int Height, float[] Values, double MinU, double MaxU, double MinV, double MaxV,
    double Position, IReadOnlyList<FdtdPolygon> Outline);

/// <summary>
/// Cuts slices out of a <see cref="FdtdFieldVolume"/>. The colour scale is fixed per volume
/// (every component is normalised by its maximum over the whole volume), so slices compare
/// directly; the log scale maps <see cref="LogFloorDb"/>…0 dB onto the same range.
/// </summary>
public static class FdtdVolumeSlicer
{
    /// <summary>Weakest level the log scale shows, relative to the volume maximum.</summary>
    public const double LogFloorDb = -40.0;

    private const double DecibelsPerDecade = 10.0;

    /// <summary>Plane axes (u, v) of a slice across <paramref name="axis"/>.</summary>
    public static (FdtdVolumeAxis U, FdtdVolumeAxis V) PlaneAxes(FdtdVolumeAxis axis) => axis switch
    {
        FdtdVolumeAxis.X => (FdtdVolumeAxis.Y, FdtdVolumeAxis.Z),
        FdtdVolumeAxis.Y => (FdtdVolumeAxis.X, FdtdVolumeAxis.Z),
        _ => (FdtdVolumeAxis.X, FdtdVolumeAxis.Y),
    };

    /// <summary>
    /// Slice <paramref name="index"/> (clamped) across <paramref name="axis"/> of
    /// <paramref name="component"/>, with the waveguide cross-section of <paramref name="outline"/>.
    /// </summary>
    public static FdtdVolumeSlice Slice(FdtdFieldVolume volume, string component, FdtdVolumeAxis axis,
        int index, bool logScale, IReadOnlyList<FdtdPolygon> outline)
    {
        ArgumentNullException.ThrowIfNull(volume);
        var data = volume.Components[component];
        var (u, v) = PlaneAxes(axis);
        var (minU, maxU, width) = volume.Extent(u);
        var (minV, maxV, height) = volume.Extent(v);
        index = Math.Clamp(index, 0, volume.Extent(axis).Count - 1);
        var signed = !FdtdFieldVolume.IsIntensity(component);

        var values = new float[width * height];
        for (int row = 0; row < height; row++)
            for (int col = 0; col < width; col++)
                values[row * width + col] = Display(data[VoxelIndex(volume, axis, index, col, row)], signed, logScale);

        var position = volume.Coordinate(axis, index);
        return new FdtdVolumeSlice(width, height, values, minU, maxU, minV, maxV, position,
            FdtdVolumeSliceOutline.For(volume, axis, position, outline));
    }

    /// <summary>
    /// Maps a normalised value to the display scale (linear, or dB above the floor). Field
    /// amplitudes (signed components) count 20 dB per decade, intensities 10, so both scales
    /// read as power relative to the volume maximum.
    /// </summary>
    public static float Display(float value, bool signed, bool logScale)
    {
        if (!logScale)
            return value;
        var magnitude = Math.Abs(value);
        var perDecade = signed ? 2 * DecibelsPerDecade : DecibelsPerDecade;
        var db = magnitude > 0 ? perDecade * Math.Log10(magnitude) : LogFloorDb;
        var scaled = (float)Math.Clamp(1 - db / LogFloorDb, 0, 1);
        return signed && value < 0 ? -scaled : scaled;
    }

    private static int VoxelIndex(FdtdFieldVolume volume, FdtdVolumeAxis axis, int index, int col, int row) => axis switch
    {
        FdtdVolumeAxis.X => volume.Index(index, col, row),
        FdtdVolumeAxis.Y => volume.Index(col, index, row),
        _ => volume.Index(col, row, index),
    };
}
