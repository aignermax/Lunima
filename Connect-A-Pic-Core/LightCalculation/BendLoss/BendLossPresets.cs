namespace CAP_Core.LightCalculation.BendLoss;

/// <summary>
/// Default bend-loss coefficients per waveguide family. Each set is a rounded, conservative
/// fit to representative published bend-loss curves; the derivation and the references are
/// documented in <c>docs/BEND-LOSS-MODEL.md</c>. All radii in µm, all losses in dB.
/// </summary>
public static class BendLossPresets
{
    /// <summary>
    /// Platform-agnostic default used when no PDK process is resolvable. A 90° bend at the
    /// 10 µm default radius loses 0.04 dB radiation + 2 × 0.005 dB junctions = 0.05 dB, the
    /// former constant, so legacy designs stay comparable; tighter bends lose far more
    /// (≈ 0.44 dB at 5 µm), gentle bends almost nothing (≈ 0.003 dB at 20 µm).
    /// </summary>
    public static BendLossModel Generic { get; } = new()
    {
        Family = WaveguideFamily.Generic,
        RadiationLossDbPer90AtReference = 0.04,
        RadiationReferenceRadiusMicrometers = 10.0,
        RadiationDecayLengthMicrometers = 2.17,
        CalibratedMinRadiusMicrometers = 5.0,
        JunctionLossDbAtReference = 0.005,
        JunctionReferenceRadiusMicrometers = 10.0,
        Source = "Generic (calibrated to the former 0.05 dB per 90° bend at R = 10 µm)",
    };

    /// <summary>
    /// SOI 220 nm strip (TE, 1550 nm), anchored to 3D data. The radiation term is fitted to
    /// the measured 445 × 220 nm wires of Vlasov &amp; McNab, Opt. Express 12, 1622 (2004):
    /// 0.086 dB per 90° at R = 1 µm and 0.013 dB at 2 µm. The junction loss is 0.02 dB per
    /// straight↔bend transition at 1 µm, below the ≈ 0.05 dB full-vector 3D FEM estimate of
    /// Kakihara et al., Opt. Express 14, 11128 (2006), so the corner total stays at
    /// ≈ 0.1 dB at 1 µm. Corner totals: 0.096 dB at 1 µm, 0.015 at 2, 0.0016 at 5, 0.0004 at 10
    /// (Kakihara et al. give ≈ 0.0026 dB at 10 µm for 500 nm wires; the 1/R² junction law cannot
    /// meet that and the 1 µm anchor together).
    /// This is the production default; the 2D effective-index FDTD fit is
    /// <see cref="SoiStrip2dEimReference"/>, which is opt-in only.
    /// </summary>
    public static BendLossModel SoiStrip { get; } = new()
    {
        Family = WaveguideFamily.SoiStrip,
        RadiationLossDbPer90AtReference = 0.056,
        RadiationReferenceRadiusMicrometers = 1.0,
        RadiationDecayLengthMicrometers = 0.43,
        CalibratedMinRadiusMicrometers = 1.0,
        JunctionLossDbAtReference = 0.02,
        JunctionReferenceRadiusMicrometers = 1.0,
        Source = "SOI 220 nm strip — 3D-anchored: Vlasov & McNab (2004) radiation, Kakihara et al. (2006) junctions",
    };

    /// <summary>
    /// Opt-in, not a default: SOI 500 nm strip fitted to the normalized 2D effective-index Meep
    /// reference in <c>docs/benchmarks/bend-reference/</c> (<c>scripts/bend_reference/calibrate.py</c>;
    /// all 21 points at 0.75–10 µm and 1500–1600 nm within max(0.02 dB, 25 %)). The 2D reduction
    /// overestimates real 3D strip bend loss about 10× at 1 µm and about 20× at R ≥ 5 µm, so this
    /// preset reproduces that 2D model, not a fabricated device. It is never returned by
    /// <see cref="ForFamily"/>; a PDK opts in by copying the coefficients into its
    /// <c>bendLoss</c> block.
    /// </summary>
    public static BendLossModel SoiStrip2dEimReference { get; } = new()
    {
        Family = WaveguideFamily.SoiStrip,
        RadiationLossDbPer90AtReference = 0.21,
        RadiationReferenceRadiusMicrometers = 1.0,
        RadiationDecayLengthMicrometers = 0.18,
        CalibratedMinRadiusMicrometers = 0.75,
        JunctionLossDbAtReference = 0.32,
        JunctionReferenceRadiusMicrometers = 1.0,
        Source = "SOI strip — fit to the 2D effective-index Meep bend reference (not a 3D or measured model)",
    };

    /// <summary>Silicon nitride strip (~300 nm core): radiation significant below ~50 µm.</summary>
    public static BendLossModel SiliconNitride { get; } = new()
    {
        Family = WaveguideFamily.SiliconNitride,
        RadiationLossDbPer90AtReference = 0.05,
        RadiationReferenceRadiusMicrometers = 30.0,
        RadiationDecayLengthMicrometers = 8.7,
        CalibratedMinRadiusMicrometers = 20.0,
        JunctionLossDbAtReference = 0.01,
        JunctionReferenceRadiusMicrometers = 30.0,
        Source = "SiN strip — conservative fit, see docs/BEND-LOSS-MODEL.md",
    };

    /// <summary>Deep-etched InP: radii down to ~10 µm usable.</summary>
    public static BendLossModel InpDeepEtch { get; } = new()
    {
        Family = WaveguideFamily.InpDeepEtch,
        RadiationLossDbPer90AtReference = 0.05,
        RadiationReferenceRadiusMicrometers = 10.0,
        RadiationDecayLengthMicrometers = 4.3,
        CalibratedMinRadiusMicrometers = 10.0,
        JunctionLossDbAtReference = 0.02,
        JunctionReferenceRadiusMicrometers = 10.0,
        Source = "InP deep etch — conservative fit, see docs/BEND-LOSS-MODEL.md",
    };

    /// <summary>Shallow-etched InP rib: weak lateral confinement, radii of hundreds of µm.</summary>
    public static BendLossModel InpShallowRib { get; } = new()
    {
        Family = WaveguideFamily.InpShallowRib,
        RadiationLossDbPer90AtReference = 0.05,
        RadiationReferenceRadiusMicrometers = 150.0,
        RadiationDecayLengthMicrometers = 21.7,
        CalibratedMinRadiusMicrometers = 100.0,
        JunctionLossDbAtReference = 0.02,
        JunctionReferenceRadiusMicrometers = 150.0,
        Source = "InP shallow rib — conservative fit, see docs/BEND-LOSS-MODEL.md",
    };

    /// <summary>No bend loss (metal traces; isolating propagation loss in tests).</summary>
    public static BendLossModel None { get; } = new()
    {
        Family = WaveguideFamily.None,
        Source = "No bend loss",
    };

    /// <summary>The default coefficient set of <paramref name="family"/> (Generic for Custom).</summary>
    public static BendLossModel ForFamily(WaveguideFamily family) => family switch
    {
        WaveguideFamily.SoiStrip => SoiStrip,
        WaveguideFamily.SiliconNitride => SiliconNitride,
        WaveguideFamily.InpDeepEtch => InpDeepEtch,
        WaveguideFamily.InpShallowRib => InpShallowRib,
        WaveguideFamily.None => None,
        _ => Generic,
    };
}
