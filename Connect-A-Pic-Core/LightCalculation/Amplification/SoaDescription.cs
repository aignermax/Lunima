using System.Text.Json.Serialization;

namespace CAP_Core.LightCalculation.Amplification;

/// <summary>
/// Immutable, labelled description of a semiconductor optical amplifier (SOA) at a stated
/// wavelength. A component carrying one is a declared gain element: the passivity check
/// accepts its gain up to <see cref="MaxFieldGain"/> and rejects anything above it. Only the
/// linear small-signal gain is simulated; gain saturation and amplifier noise are not modelled.
/// </summary>
public sealed class SoaDescription
{
    /// <summary>
    /// Smallest accepted small-signal gain (G0 &gt; 2 linear, the range in which a datasheet
    /// 3-dB output saturation power is defined). Kept so stored descriptions validate as before.
    /// </summary>
    public const double MinimumSmallSignalGainDb = 3.02;

    /// <summary>Quantum limit of an ideal high-gain optical amplifier's noise figure, 10·log10(2) ≈ 3.01 dB.</summary>
    public const double MinimumNoiseFigureDb = 3.010299956639812;

    /// <summary>Creates a validated description; every value must be finite and labelled.</summary>
    [JsonConstructor]
    public SoaDescription(double smallSignalGainDb = double.NaN, double saturationOutputPowerDbm = double.NaN,
        double noiseFigureDb = double.NaN, double wavelengthNm = double.NaN,
        string provenance = "", string source = "")
    {
        Finite(smallSignalGainDb, nameof(smallSignalGainDb));
        if (smallSignalGainDb < MinimumSmallSignalGainDb)
            throw new ArgumentOutOfRangeException(nameof(smallSignalGainDb),
                $"Small-signal gain must be at least {MinimumSmallSignalGainDb} dB (G0 > 2).");
        Finite(saturationOutputPowerDbm, nameof(saturationOutputPowerDbm));
        Finite(noiseFigureDb, nameof(noiseFigureDb));
        if (noiseFigureDb < MinimumNoiseFigureDb)
            throw new ArgumentOutOfRangeException(nameof(noiseFigureDb),
                "Noise figure cannot be below the 10·log10(2) ≈ 3.01 dB quantum limit.");
        Finite(wavelengthNm, nameof(wavelengthNm));
        if (wavelengthNm <= 0) throw new ArgumentOutOfRangeException(nameof(wavelengthNm), "Value must be positive.");
        if (provenance is not ("generic" or "literature" or "foundry" or "custom"))
            throw new ArgumentException("Provenance must be generic, literature, foundry or custom.", nameof(provenance));
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        SmallSignalGainDb = smallSignalGainDb;
        SaturationOutputPowerDbm = saturationOutputPowerDbm;
        NoiseFigureDb = noiseFigureDb;
        WavelengthNm = wavelengthNm;
        Provenance = provenance;
        Source = source;
    }

    /// <summary>Unsaturated power gain G0 in dB.</summary>
    [JsonPropertyName("smallSignalGainDb")]
    public double SmallSignalGainDb { get; }

    /// <summary>
    /// Output power in dBm at which the gain has dropped 3 dB below G0 (datasheet quantity).
    /// Informational only: gain saturation is a nonlinear effect and is not simulated.
    /// </summary>
    [JsonPropertyName("saturationOutputPowerDbm")]
    public double SaturationOutputPowerDbm { get; }

    /// <summary>Noise figure in dB; at least the 10·log10(2) ≈ 3.01 dB quantum limit. Informational only.</summary>
    [JsonPropertyName("noiseFigureDb")]
    public double NoiseFigureDb { get; }

    /// <summary>
    /// Wavelength in nm at which the values were stated. Documentation only: the gain is not checked against the simulation wavelength and
    /// has no wavelength dependence in this model.
    /// </summary>
    [JsonPropertyName("wavelengthNm")]
    public double WavelengthNm { get; }

    /// <summary>Explicit data origin: generic, literature, foundry or custom.</summary>
    [JsonPropertyName("provenance")]
    public string Provenance { get; }

    /// <summary>Citation, assumption statement or qualification document.</summary>
    [JsonPropertyName("source")]
    public string Source { get; }

    /// <summary>Small-signal power gain G0 as a linear ratio.</summary>
    [JsonIgnore]
    public double SmallSignalGainLinear => Math.Pow(10, SmallSignalGainDb / 10);

    /// <summary>
    /// Largest field (amplitude) gain the component may show in a linear S-matrix:
    /// sqrt(G0). The linear simulation models the small-signal regime.
    /// </summary>
    [JsonIgnore]
    public double MaxFieldGain => Math.Sqrt(SmallSignalGainLinear);

    internal static void Finite(double value, string name)
    {
        if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(name, "Value must be finite.");
    }
}
