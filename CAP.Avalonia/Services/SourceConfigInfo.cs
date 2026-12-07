using CAP_Core.LightCalculation.AbsolutePower;

namespace CAP.Avalonia.Services;

/// <summary>
/// Records the configuration applied to a single light source during simulation.
/// A source with a finite linewidth (Issue #819) is expanded into several
/// weighted wavelength samples listed in <see cref="SampleWavelengthsNm"/>.
/// </summary>
public class SourceConfigInfo
{
    public string ComponentId { get; }

    /// <summary>Center wavelength of the source in nm.</summary>
    public int WavelengthNm { get; }

    /// <summary>Total optical input power of the source (normalized, linear).</summary>
    public double InputPower { get; }

    /// <summary>Absolute laser output power in mW that one normalized power unit stands for.</summary>
    public double LaserOutputPowerMw { get; }

    /// <summary>Absolute power the source injects: <see cref="InputPower"/> times <see cref="LaserOutputPowerMw"/>.</summary>
    public OpticalPower EmittedPower => OpticalPower.FromMilliwatts(InputPower * LaserOutputPowerMw);

    /// <summary>True when the source spectrum spans more than one wavelength sample.</summary>
    public bool HasSpectralLinewidth { get; }

    /// <summary>All wavelength samples this source injects (just the center for ideal sources).</summary>
    public IReadOnlyList<int> SampleWavelengthsNm { get; }

    public SourceConfigInfo(
        string componentId,
        int wavelengthNm,
        double inputPower,
        IReadOnlyList<int>? sampleWavelengthsNm = null,
        double laserOutputPowerMw = OpticalPower.DefaultLaserMilliwatts)
    {
        ComponentId = componentId;
        WavelengthNm = wavelengthNm;
        InputPower = inputPower;
        LaserOutputPowerMw = laserOutputPowerMw;
        SampleWavelengthsNm = sampleWavelengthsNm ?? new[] { wavelengthNm };
        HasSpectralLinewidth = SampleWavelengthsNm.Count > 1;
    }
}
