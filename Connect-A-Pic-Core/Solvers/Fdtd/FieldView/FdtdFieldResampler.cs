namespace CAP_Core.Solvers.Fdtd.FieldView;

/// <summary>
/// Size reductions for a stored field: box-average downsampling of the grid and
/// thinning of the animation frames. The physical extent never changes, so a
/// reduced field still lines up with the component outline.
/// </summary>
public static class FdtdFieldResampler
{
    /// <summary>
    /// Averages <paramref name="factor"/>×<paramref name="factor"/> pixel blocks. Edge
    /// blocks that run past the grid average only the pixels that exist.
    /// </summary>
    public static FdtdFieldData Downsample(FdtdFieldData field, int factor)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (factor < 2)
            throw new ArgumentOutOfRangeException(nameof(factor), "Downsampling needs a factor of at least 2.");

        var width = (field.Width + factor - 1) / factor;
        var height = (field.Height + factor - 1) / factor;
        return Copy(field, width, height,
            field.Intensity.Select(m => Average(m, field.Width, field.Height, factor, width, height)).ToList(),
            field.Frames.Select(m => Average(m, field.Width, field.Height, factor, width, height)).ToList(),
            field.FrameTimes);
    }

    /// <summary>Keeps every other animation frame (first frame always kept).</summary>
    public static FdtdFieldData ThinFrames(FdtdFieldData field)
    {
        ArgumentNullException.ThrowIfNull(field);
        var keep = Enumerable.Range(0, field.Frames.Count).Where(i => i % 2 == 0).ToList();
        return Copy(field, field.Width, field.Height, field.Intensity,
            keep.Select(i => field.Frames[i]).ToList(),
            keep.Select(i => field.FrameTimes[i]).ToList());
    }

    private static float[] Average(float[] map, int srcW, int srcH, int factor, int dstW, int dstH)
    {
        var result = new float[dstW * dstH];
        for (int y = 0; y < dstH; y++)
        for (int x = 0; x < dstW; x++)
            result[y * dstW + x] = BlockMean(map, srcW, srcH, x * factor, y * factor, factor);
        return result;
    }

    private static float BlockMean(float[] map, int srcW, int srcH, int x0, int y0, int factor)
    {
        double sum = 0;
        int count = 0;
        for (int y = y0; y < Math.Min(y0 + factor, srcH); y++)
        for (int x = x0; x < Math.Min(x0 + factor, srcW); x++)
        {
            sum += map[y * srcW + x];
            count++;
        }
        return (float)(sum / count);
    }

    private static FdtdFieldData Copy(FdtdFieldData f, int width, int height,
        IReadOnlyList<float[]> intensity, IReadOnlyList<float[]> frames, IReadOnlyList<double> frameTimes) => f with
    {
        Width = width,
        Height = height,
        Intensity = intensity,
        Frames = frames,
        FrameTimes = frameTimes,
    };
}
