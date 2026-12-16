using CAP_Core.LightCalculation.TimeDomainSimulation.PhaseNoise;

namespace CAP_Core.Analysis.LinkAnalysis;

/// <summary>
/// A laser described purely by its datasheet: emitted optical power, relative intensity
/// noise and linewidth. No laser dynamics (threshold, gain saturation) are modelled; the
/// source is a linear CW field. RIN feeds the receiver noise budget; the linewidth drives
/// the phase-noise path of the transient simulation (Eye/BER tab).
/// </summary>
/// <param name="Name">Source component and pin label.</param>
/// <param name="WavelengthNm">Center wavelength in nm.</param>
/// <param name="LaunchPowerMw">Optical power emitted into the circuit, in mW.</param>
/// <param name="RinDbPerHz">Relative intensity noise in dB/Hz.</param>
/// <param name="LinewidthHz">Optical linewidth (FWHM) in Hz; 0 for an ideal monochromatic source.</param>
public sealed record LaserDatasheet(string Name, int WavelengthNm, double LaunchPowerMw,
    double RinDbPerHz, double LinewidthHz)
{
    /// <summary>Builds a datasheet from the source's linewidth given in nm (FWHM), converted by Δν = c·Δλ/λ².</summary>
    public static LaserDatasheet FromLinewidthNm(string name, int wavelengthNm, double launchPowerMw,
        double rinDbPerHz, double linewidthFwhmNm) =>
        new(name, wavelengthNm, launchPowerMw, rinDbPerHz,
            PhaseNoiseSettings.LinewidthFwhmNmToHz(linewidthFwhmNm, wavelengthNm));
}
