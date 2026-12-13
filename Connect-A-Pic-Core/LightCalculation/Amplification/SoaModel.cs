namespace CAP_Core.LightCalculation.Amplification;

/// <summary>
/// Steady-state gain saturation and amplified spontaneous emission (ASE) of a semiconductor
/// optical amplifier, as a pure function of absolute power. Law (source label: literature):
/// G. P. Agrawal, <i>Fiber-Optic Communication Systems</i>, Wiley, chapter on semiconductor
/// optical amplifiers (gain saturation of a homogeneously broadened amplifier), and
/// M. J. Connelly, <i>Semiconductor Optical Amplifiers</i>, Kluwer, 2002:
/// <code>G = G0 · exp(−(G − 1) · Pin / Ps)</code>, equivalently ln(G/G0) = −(G − 1)·Pin/Ps,
/// with the 3-dB output saturation power P_out,3dB = G0·ln2/(G0 − 2) · Ps.
/// The model is a single-wavelength, CW, polarization-independent idealisation: no gain
/// dynamics, no pattern effects, no wavelength dependence of G0.
/// </summary>
public static class SoaModel
{
    private const double PlanckJouleSeconds = 6.62607015e-34;
    private const double SpeedOfLightMetresPerSecond = 299_792_458.0;
    private const double MilliwattsPerWatt = 1e3;
    private const int BisectionSteps = 200;

    /// <summary>
    /// Internal saturation power Ps in mW derived from the description's 3-dB output
    /// saturation power: Ps = P_out,3dB · (G0 − 2) / (G0 · ln 2).
    /// </summary>
    public static double SaturationPowerMw(SoaDescription soa)
    {
        ArgumentNullException.ThrowIfNull(soa);
        double g0 = soa.SmallSignalGainLinear;
        double pOut3Db = Math.Pow(10, soa.SaturationOutputPowerDbm / 10);
        return pOut3Db * (g0 - 2) / (g0 * Math.Log(2));
    }

    /// <summary>
    /// Saturated power gain G (linear) for a CW input power in mW, the unique root of
    /// ln(G/G0) + (G − 1)·Pin/Ps = 0 on [1, G0], found by bisection. Zero input gives G0.
    /// </summary>
    public static double SaturatedGain(SoaDescription soa, double inputPowerMw)
    {
        ArgumentNullException.ThrowIfNull(soa);
        if (!double.IsFinite(inputPowerMw) || inputPowerMw < 0)
            throw new ArgumentOutOfRangeException(nameof(inputPowerMw), "Input power must be finite and nonnegative.");
        double g0 = soa.SmallSignalGainLinear;
        if (inputPowerMw == 0) return g0;
        double ratio = inputPowerMw / SaturationPowerMw(soa);
        double low = 1, high = g0;
        for (int i = 0; i < BisectionSteps && high - low > 1e-15 * high; i++)
        {
            double mid = 0.5 * (low + high);
            // The residual rises with G, so a positive value means the root lies below mid.
            if (Residual(mid, g0, ratio) > 0) high = mid; else low = mid;
        }
        return 0.5 * (low + high);
    }

    /// <summary>Amplified signal output power in mW for a CW input power in mW.</summary>
    public static double OutputPowerMw(SoaDescription soa, double inputPowerMw) =>
        SaturatedGain(soa, inputPowerMw) * inputPowerMw;

    /// <summary>
    /// Residual of the saturation equation, ln(G/G0) + (G − 1)·Pin/Ps; zero at the solution.
    /// Exposed for verification.
    /// </summary>
    public static double Residual(double gain, double smallSignalGain, double inputOverSaturation) =>
        Math.Log(gain / smallSignalGain) + (gain - 1) * inputOverSaturation;

    /// <summary>
    /// ASE output power in mW within an optical bandwidth:
    /// P_ASE = n_sp · h·ν · (G − 1) · B_o · m, with m polarization modes (2 for an unpolarized
    /// receiver). n_sp follows exactly from the linear noise figure of a signal-spontaneous
    /// beat-noise limited amplifier, NF = (1 + 2·n_sp·(G − 1)) / G, i.e.
    /// n_sp = (NF·G − 1) / (2·(G − 1)); for high gain this tends to NF/2.
    /// Agrawal, chapter on optical amplifier noise. The stated NF is taken as gain-independent.
    /// </summary>
    /// <param name="soa">Amplifier description (noise figure and wavelength).</param>
    /// <param name="gain">Operating power gain G (linear), e.g. from <see cref="SaturatedGain"/>.</param>
    /// <param name="opticalBandwidthHz">Optical filter bandwidth B_o in Hz.</param>
    /// <param name="polarizationModes">1 or 2.</param>
    public static double AsePowerMw(SoaDescription soa, double gain, double opticalBandwidthHz,
        int polarizationModes = 2)
    {
        ArgumentNullException.ThrowIfNull(soa);
        if (!double.IsFinite(gain) || gain < 1)
            throw new ArgumentOutOfRangeException(nameof(gain), "Gain must be finite and at least 1.");
        if (!double.IsFinite(opticalBandwidthHz) || opticalBandwidthHz <= 0)
            throw new ArgumentOutOfRangeException(nameof(opticalBandwidthHz), "Bandwidth must be positive.");
        if (polarizationModes is not (1 or 2))
            throw new ArgumentOutOfRangeException(nameof(polarizationModes), "Use 1 or 2 polarization modes.");
        if (gain == 1) return 0;
        double noiseFigure = Math.Pow(10, soa.NoiseFigureDb / 10);
        double nsp = Math.Max(0, (noiseFigure * gain - 1) / (2 * (gain - 1)));
        double photonEnergy = PlanckJouleSeconds * SpeedOfLightMetresPerSecond / (soa.WavelengthNm * 1e-9);
        return nsp * photonEnergy * (gain - 1) * opticalBandwidthHz * polarizationModes * MilliwattsPerWatt;
    }

    /// <summary>
    /// Generic default (source label: generic): G0 = 20 dB, P_out,3dB = 10 dBm, NF = 7 dB at
    /// 1550 nm. Values typical of published SOAs (e.g. the ranges discussed by Connelly, 2002),
    /// not one measured device and not foundry data.
    /// </summary>
    public static SoaDescription Generic { get; } = new(20, 10, 7, 1550, "generic",
        "Illustrative SOA values typical of the literature (G0 20 dB, Pout,3dB 10 dBm, NF 7 dB at 1550 nm; " +
        "ranges as discussed in M. J. Connelly, Semiconductor Optical Amplifiers, 2002). " +
        "Not one measured device and not foundry data.");
}
