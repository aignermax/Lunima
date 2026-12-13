namespace CAP_Core.Solvers.Fdtd.FieldView;

/// <summary>
/// Keeps a stored field under the agreed size budget (≤ 2 MB per component). When
/// the encoded field is too large it first thins the animation (every other frame, down to
/// <see cref="MinFrames"/>), then halves a 3D volume's grid (no axis below
/// <see cref="Volume.FdtdFieldVolumeResampler.MinSide"/> voxels) and then halves the map
/// resolution, until it fits.
/// The heat map per wavelength is never dropped: it is what the S-matrix is checked against.
/// </summary>
public static class FdtdFieldBudget
{
    /// <summary>Maximum encoded size of one component's field.</summary>
    public const int MaxEncodedBytes = 2 * 1024 * 1024;

    /// <summary>Animation frames kept before the grid is coarsened instead.</summary>
    public const int MinFrames = 8;

    /// <summary>Smallest grid side the budget will coarsen to; below it the field is unreadable.</summary>
    public const int MinGridSide = 16;

    private const int MaxReductionSteps = 16;

    /// <summary>
    /// Returns the encoded field within <paramref name="maxBytes"/>, reduced as needed,
    /// together with the field the bytes represent.
    /// </summary>
    /// <exception cref="InvalidOperationException">When even the coarsest reduction does not fit.</exception>
    public static (FdtdFieldData Field, byte[] Bytes) Fit(FdtdFieldData field, int maxBytes = MaxEncodedBytes)
    {
        ArgumentNullException.ThrowIfNull(field);
        var current = field;
        for (int step = 0; step <= MaxReductionSteps; step++)
        {
            var bytes = FdtdFieldCodec.Encode(current);
            if (bytes.Length <= maxBytes)
                return (current, bytes);

            var reduced = Reduce(current);
            if (reduced == null)
                break;
            current = reduced;
        }
        throw new InvalidOperationException(
            $"The FDTD field does not fit the {maxBytes / 1024} KB storage budget even at the coarsest resolution.");
    }

    /// <summary>One reduction step, or null when nothing more can be reduced.</summary>
    private static FdtdFieldData? Reduce(FdtdFieldData field)
    {
        if (field.Frames.Count > MinFrames)
            return FdtdFieldResampler.ThinFrames(field);
        if (field.Volume is { } volume && Volume.FdtdFieldVolumeResampler.CanHalve(volume))
            return field with { Volume = Volume.FdtdFieldVolumeResampler.Halve(volume) };
        if (Math.Min(field.Width, field.Height) / 2 >= MinGridSide)
            return FdtdFieldResampler.Downsample(field, 2);
        return null;
    }
}
