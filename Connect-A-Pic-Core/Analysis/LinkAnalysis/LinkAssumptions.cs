namespace CAP_Core.Analysis.LinkAnalysis;

/// <summary>
/// Explicit operating and power assumptions of an optical interconnect link analysis.
/// Every power figure that is not simulated is an assumption with a source label:
/// <c>generic</c> unless a PDK or the user supplies a qualified value.
/// </summary>
/// <param name="BitRateHz">Line rate in bits/s (on-off keying, one bit per symbol).</param>
/// <param name="TargetBer">Bit error ratio the link must reach, 0 &lt; BER &lt; 0.5.</param>
/// <param name="RequiredMarginDb">Power headroom in dB a receiver needs above the target-BER and sensitivity levels.</param>
/// <param name="LaserWallPlugEfficiency">Optical output power / electrical input power of the laser, 0 &lt; η ≤ 1.</param>
/// <param name="ModulatorDriveEnergyPerBitJoules">Electrical drive energy of the modulator per bit, in J.</param>
/// <param name="ReceiverPowerWatts">Electrical power of the receiver chain (TIA, limiting amplifier), in W.</param>
/// <param name="EnergySource">Source label of the three energy inputs (<c>generic</c>, <c>literature</c>, <c>foundry</c> or <c>custom</c>).</param>
/// <param name="ExtinctionRatioDb">Modulator extinction ratio mark/space in dB, positive; +∞ for an ideal space level of zero.</param>
/// <param name="ExtinctionRatioSource">Source label of the extinction ratio.</param>
public sealed record LinkAssumptions(
    double BitRateHz = LinkAssumptions.DefaultBitRateHz,
    double TargetBer = LinkAssumptions.DefaultTargetBer,
    double RequiredMarginDb = LinkAssumptions.DefaultRequiredMarginDb,
    double LaserWallPlugEfficiency = LinkAssumptions.DefaultLaserWallPlugEfficiency,
    double ModulatorDriveEnergyPerBitJoules = LinkAssumptions.DefaultModulatorDriveEnergyPerBitJoules,
    double ReceiverPowerWatts = LinkAssumptions.DefaultReceiverPowerWatts,
    string EnergySource = LinkAssumptions.GenericSource,
    double ExtinctionRatioDb = LinkAssumptions.DefaultExtinctionRatioDb,
    string ExtinctionRatioSource = LinkAssumptions.GenericSource)
{
    /// <summary>
    /// Generic modulator extinction ratio: 6 dB, a typical silicon Mach-Zehnder modulator at
    /// datacom swing. The space level P₁/ER carries signal, so it costs sensitivity.
    /// </summary>
    public const double DefaultExtinctionRatioDb = 6;

    /// <summary>Default line rate: 25 Gb/s, the Eye/BER tab default.</summary>
    public const double DefaultBitRateHz = 25e9;

    /// <summary>Default target BER: 1e-12, the usual pre-FEC-free datacom requirement.</summary>
    public const double DefaultTargetBer = 1e-12;

    /// <summary>Default receiver headroom, shared with the power budget.</summary>
    public const double DefaultRequiredMarginDb = 3;

    /// <summary>Generic laser wall-plug efficiency (10 %), within the 5–20 % range of uncooled DFB lasers.</summary>
    public const double DefaultLaserWallPlugEfficiency = 0.10;

    /// <summary>Generic modulator drive energy: 1 pJ/bit for a silicon Mach-Zehnder modulator with its driver.</summary>
    public const double DefaultModulatorDriveEnergyPerBitJoules = 1e-12;

    /// <summary>Generic receiver chain power: 20 mW for a TIA plus limiting amplifier.</summary>
    public const double DefaultReceiverPowerWatts = 20e-3;

    /// <summary>
    /// Receiver electrical noise bandwidth per bit rate (0.75 × bit rate), the same
    /// factor the <c>noise_budget</c> tool applies.
    /// </summary>
    public const double ReceiverBandwidthPerBitRate = 0.75;

    /// <summary>Source label of unqualified defaults.</summary>
    public const string GenericSource = "generic";

    private static readonly string[] SourceLabels = { "generic", "literature", "foundry", "custom" };

    /// <summary>Receiver electrical noise bandwidth in Hz.</summary>
    public double ReceiverBandwidthHz => ReceiverBandwidthPerBitRate * BitRateHz;

    /// <summary>Throws when any assumption is non-physical.</summary>
    public void Validate()
    {
        Positive(BitRateHz, nameof(BitRateHz));
        if (!double.IsFinite(TargetBer) || TargetBer <= 0 || TargetBer >= 0.5)
            throw new ArgumentOutOfRangeException(nameof(TargetBer), "Target BER must lie in (0, 0.5).");
        if (!double.IsFinite(RequiredMarginDb))
            throw new ArgumentOutOfRangeException(nameof(RequiredMarginDb));
        Positive(LaserWallPlugEfficiency, nameof(LaserWallPlugEfficiency));
        if (LaserWallPlugEfficiency > 1)
            throw new ArgumentOutOfRangeException(nameof(LaserWallPlugEfficiency), "Wall-plug efficiency cannot exceed 1.");
        Nonnegative(ModulatorDriveEnergyPerBitJoules, nameof(ModulatorDriveEnergyPerBitJoules));
        Nonnegative(ReceiverPowerWatts, nameof(ReceiverPowerWatts));
        if (!SourceLabels.Contains(EnergySource))
            throw new ArgumentException("Source must be generic, literature, foundry or custom.", nameof(EnergySource));
        if (double.IsNaN(ExtinctionRatioDb) || ExtinctionRatioDb <= 0)
            throw new ArgumentOutOfRangeException(nameof(ExtinctionRatioDb), "Extinction ratio must be positive.");
        if (!SourceLabels.Contains(ExtinctionRatioSource))
            throw new ArgumentException("Source must be generic, literature, foundry or custom.", nameof(ExtinctionRatioSource));
    }

    private static void Positive(double value, string name)
    {
        if (!double.IsFinite(value) || value <= 0)
            throw new ArgumentOutOfRangeException(name, "Value must be finite and positive.");
    }

    private static void Nonnegative(double value, string name)
    {
        if (!double.IsFinite(value) || value < 0)
            throw new ArgumentOutOfRangeException(name, "Value must be finite and nonnegative.");
    }
}
