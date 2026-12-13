namespace CAP_Core.Solvers.Fdtd.RunPlanning;

/// <summary>
/// Predicts wall time and peak memory of a Meep run before it starts. The model is the
/// one of the 3D bend-loss reference benchmark (<c>scripts/bend_reference_3d/plan.py</c>,
/// <c>estimated_seconds</c>): voxels × time steps over a measured throughput, with memory
/// fitted to the peak RSS of its convergence runs (e.g. R = 2 µm at 40 px/µm: 9.3 M voxels,
/// about 2250 s and 1.85 GB on 4 MPI ranks). Like the benchmark, a z-symmetric 3D stack is
/// simulated as its upper half, so the voxels counted are the ones actually stepped.
/// </summary>
public static class FdtdRunEstimator
{
    /// <summary>Voxel updates per second measured with four MPI ranks.</summary>
    public const double VoxelStepsPerSecondAtReferenceRanks = 2.5e7;

    /// <summary>Rank count the throughput was measured with.</summary>
    public const int ReferenceRanks = 4;

    /// <summary>Simulated time (Meep units) the reference bend needed until its fields decayed.</summary>
    public const double ReferenceSimulatedTime = 100.0;

    /// <summary>Centreline length of the reference bend in µm (R = 2 µm plus 1 µm arms).</summary>
    public const double ReferencePathUm = 5.14;

    /// <summary>Extra simulated time per µm of light path (pulse transit at group index about 4.2).</summary>
    public const double SimulatedTimePerUm = 4.2;

    /// <summary>Meep time steps per time unit and pixel/µm (Courant factor 0.5).</summary>
    public const double StepsPerTimeUnitPerResolution = 2.0;

    /// <summary>Peak memory per simulated voxel, fitted to the benchmark's measured RSS.</summary>
    public const double BytesPerVoxel = 150.0;

    /// <summary>Memory of one MPI rank before any field is allocated (Python, Meep, MPI).</summary>
    public const double BaselineBytesPerRank = 110.0 * 1024 * 1024;

    /// <summary>Six complex double DFT components per stepped voxel kept for the 3D field viewer.</summary>
    public const double FieldVolumeBytesPerVoxel = 6 * 16.0;

    /// <summary>
    /// One complex double component of the whole volume, which every rank receives while the
    /// volume is read out (Meep's get_dft_array is collective).
    /// </summary>
    public const double GatheredComponentBytesPerVoxel = 16.0;

    /// <summary>The master's working copies while it box-averages one gathered component.</summary>
    public const double VolumeReductionBytesPerVoxel = 32.0;

    /// <summary>PML thickness the 2D path keeps (gplugins' default).</summary>
    public const double PmlUm2D = 1.5;

    /// <summary>Estimates the run described by <paramref name="footprint"/> on <paramref name="ranks"/> MPI ranks.</summary>
    public static FdtdRunEstimate Estimate(FdtdRunFootprint footprint, int ranks)
    {
        ArgumentNullException.ThrowIfNull(footprint);
        ranks = Math.Max(1, ranks);
        var is3D = footprint.Dimensionality == FdtdDimensionality.ThreeD;
        var pml = is3D ? footprint.Stack.PmlUm : PmlUm2D;
        var interiorX = Math.Max(0, footprint.WidthUm) + 2 * footprint.XMarginUm;
        var interiorY = Math.Max(0, footprint.HeightUm) + 2 * footprint.YMarginUm;
        var n = Math.Max(1, footprint.Resolution);

        var zCells = is3D ? Cells(footprint.Stack.CellHeightUm, n) : 1;
        if (footprint.UsesZMirror)
            zCells = (zCells + 1) / 2;
        var voxels = Cells(interiorX + 2 * pml, n) * Cells(interiorY + 2 * pml, n) * zCells;
        var simulatedTime = ReferenceSimulatedTime + SimulatedTimePerUm * (interiorX + interiorY - ReferencePathUm);
        var stepsPerSimulation = (long)Math.Ceiling(Math.Max(ReferenceSimulatedTime, simulatedTime)
                                                    * StepsPerTimeUnitPerResolution * n);
        var simulations = Math.Max(1, footprint.PortCount);
        var seconds = voxels * (double)stepsPerSimulation * simulations / Throughput(ranks);

        var memory = (long)(ranks * BaselineBytesPerRank + voxels * BytesPerVoxel
                            + (footprint.CapturesFieldVolume ? VolumeReadoutBytes(voxels, footprint.UsesZMirror, ranks) : 0));
        return new FdtdRunEstimate(footprint.Dimensionality, voxels, stepsPerSimulation, simulations,
            ranks, TimeSpan.FromSeconds(seconds), memory, n);
    }

    /// <summary>
    /// Voxel-steps per second on <paramref name="ranks"/> ranks. Linear up to the measured four
    /// ranks; beyond that MPI communication grows, so the gain is taken as the square root.
    /// </summary>
    internal static double Throughput(int ranks)
    {
        var perRank = VoxelStepsPerSecondAtReferenceRanks / ReferenceRanks;
        return ranks <= ReferenceRanks
            ? perRank * ranks
            : VoxelStepsPerSecondAtReferenceRanks * Math.Sqrt((double)ranks / ReferenceRanks);
    }

    /// <summary>
    /// Extra peak memory of a recorded field volume: its DFT on the stepped voxels, plus during
    /// read-out one gathered component of the whole (mirror-expanded) volume on every rank and
    /// the master's reduction copies.
    /// </summary>
    private static double VolumeReadoutBytes(long steppedVoxels, bool zMirror, int ranks)
    {
        var wholeVolume = steppedVoxels * (zMirror ? 2.0 : 1.0);
        return steppedVoxels * FieldVolumeBytesPerVoxel
               + wholeVolume * (GatheredComponentBytesPerVoxel * ranks + VolumeReductionBytesPerVoxel);
    }

    private static long Cells(double extentUm, int resolution) =>
        Math.Max(1, (long)Math.Ceiling(extentUm * resolution));
}
