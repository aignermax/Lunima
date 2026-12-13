namespace CAP_Core.Solvers.Fdtd.RunPlanning;

/// <summary>
/// MPI rank count and default timeout of a local Meep run. The solver and the run
/// estimate both use this, so the estimate predicts the run that actually starts.
/// </summary>
public static class FdtdRankPlanner
{
    /// <summary>Rank cap of a 3D run: each rank holds a slice of the 3D grid plus DFT monitors.</summary>
    public const int MaxRanks3D = 8;

    /// <summary>Rank cap of a 2D run.</summary>
    public const int MaxRanks2D = 16;

    /// <summary>Timeout of a run without an estimate, and the floor of an estimated one.</summary>
    public static readonly TimeSpan DefaultSolveTimeout = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Ranks for a run: <paramref name="requested"/> when positive, otherwise the processor
    /// count capped per dimensionality. 3D is capped lower because too many ranks exhausted
    /// RAM and the OS killed the run (the original 24-rank out-of-memory kill).
    /// </summary>
    public static int Resolve(bool is3D, int requested) => Resolve(is3D, requested, Environment.ProcessorCount);

    /// <summary><see cref="Resolve(bool,int)"/> for a given <paramref name="processorCount"/>.</summary>
    public static int Resolve(bool is3D, int requested, int processorCount)
    {
        if (requested > 0)
            return requested;
        var available = Math.Max(1, processorCount);
        return Math.Min(available, is3D ? MaxRanks3D : MaxRanks2D);
    }
}
