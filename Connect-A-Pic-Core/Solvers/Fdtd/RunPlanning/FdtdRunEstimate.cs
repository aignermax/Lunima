namespace CAP_Core.Solvers.Fdtd.RunPlanning;

/// <summary>Predicted cost of one FDTD run, shown before it starts.</summary>
/// <param name="Dimensionality">2D or 3D.</param>
/// <param name="Voxels">Simulated grid cells including the PML.</param>
/// <param name="StepsPerSimulation">Time steps of one excitation.</param>
/// <param name="Simulations">Number of simulations (one per excited port).</param>
/// <param name="Ranks">MPI ranks the run uses.</param>
/// <param name="Duration">Predicted wall time of the whole run.</param>
/// <param name="MemoryBytes">Predicted peak memory of all ranks together.</param>
/// <param name="Resolution">Mesh resolution in pixels per µm the estimate assumes.</param>
public sealed record FdtdRunEstimate(
    FdtdDimensionality Dimensionality,
    long Voxels,
    long StepsPerSimulation,
    int Simulations,
    int Ranks,
    TimeSpan Duration,
    long MemoryBytes,
    int Resolution = 0)
{
    /// <summary>
    /// Wall time after which a run is considered hung: five times the estimate (the
    /// benchmark's timeout factor), never below <paramref name="minimum"/>.
    /// </summary>
    public TimeSpan Timeout(TimeSpan minimum) =>
        TimeSpan.FromSeconds(Math.Max(minimum.TotalSeconds, Duration.TotalSeconds * TimeoutFactor));

    /// <summary>Multiple of the estimate a run may take before it is stopped.</summary>
    public const double TimeoutFactor = 5.0;

    /// <summary>
    /// Progress of a run that has been going for <paramref name="elapsed"/>, from the
    /// estimate alone (0…0.99; the last percent is reserved for the finished result).
    /// </summary>
    public double ProgressAfter(TimeSpan elapsed) =>
        Duration <= TimeSpan.Zero ? 0 : Math.Clamp(elapsed / Duration, 0, MaxEstimatedProgress);

    private const double MaxEstimatedProgress = 0.99;
}

/// <summary>How the predicted memory compares with what the machine has.</summary>
public enum FdtdMemoryVerdict
{
    /// <summary>Comfortably fits.</summary>
    Fits,

    /// <summary>Uses a large share of the memory; the run may slow the machine or fail.</summary>
    Tight,

    /// <summary>Does not fit; starting would only end in an out-of-memory kill.</summary>
    Exceeds,
}

/// <summary>Compares an estimate with the available memory.</summary>
public static class FdtdMemoryGuard
{
    /// <summary>Share of the available memory above which the dialog warns.</summary>
    public const double TightShare = 0.5;

    /// <summary>Share of the available memory above which the run is not started.</summary>
    public const double ExceedsShare = 0.9;

    /// <summary>Verdict for <paramref name="estimate"/> on a machine with <paramref name="availableBytes"/>.</summary>
    public static FdtdMemoryVerdict Judge(FdtdRunEstimate estimate, long availableBytes)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        if (availableBytes <= 0)
            return FdtdMemoryVerdict.Fits;
        var share = (double)estimate.MemoryBytes / availableBytes;
        if (share > ExceedsShare) return FdtdMemoryVerdict.Exceeds;
        return share > TightShare ? FdtdMemoryVerdict.Tight : FdtdMemoryVerdict.Fits;
    }
}
