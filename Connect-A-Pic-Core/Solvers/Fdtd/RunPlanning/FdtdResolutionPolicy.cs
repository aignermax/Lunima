namespace CAP_Core.Solvers.Fdtd.RunPlanning;

/// <summary>
/// Default mesh resolution per mode and what it buys. 3D runs at 32 px/µm: in the 3D
/// bend-loss convergence study (R = 2 µm SOI bend) 32 px/µm gave 0.066 dB against about
/// 0.074 dB extrapolated, i.e. within about 10 % of the converged loss. 2D keeps 20 px/µm;
/// it is an approximation without vertical confinement, so a finer mesh would not make
/// its losses trustworthy.
/// </summary>
public static class FdtdResolutionPolicy
{
    /// <summary>Default resolution of 2D runs in pixels per µm.</summary>
    public const int TwoD = 20;

    /// <summary>Default resolution of 3D runs in pixels per µm.</summary>
    public const int ThreeD = 32;

    /// <summary>Expected deviation of a 3D run at <see cref="ThreeD"/> from the converged loss, in percent.</summary>
    public const int ThreeDExpectedDeviationPercent = 10;

    /// <summary>Default resolution of <paramref name="dimensionality"/>.</summary>
    public static int For(FdtdDimensionality dimensionality) =>
        dimensionality == FdtdDimensionality.ThreeD ? ThreeD : TwoD;
}
