using CommunityToolkit.Mvvm.ComponentModel;
using CAP_Core.Components.ComponentHelpers;
using CAP_Core.ExternalPorts.LaserSpectrum;
using CAP_Core.LightCalculation.AbsolutePower;

namespace CAP.Avalonia.ViewModels.Simulation;

/// <summary>
/// Configuration for a laser light source (wavelength, normalized input power, absolute
/// output power in mW and — Issue #819 — the spectral model: line shape, linewidth and
/// relative intensity noise). Applied per light source component (Grating Coupler, Edge Coupler).
/// </summary>
public partial class LaserConfig : ObservableObject
{
    private static readonly HashSet<string> PowerOnlyProperties = new()
    {
        nameof(InputPower), nameof(OutputPowerMw), nameof(EmittedPowerMw), nameof(EmittedPowerDbm),
    };

    private readonly CAP_Core.Components.Core.Component? _component;
    private bool _isEnabledLocal = true;
    private double _outputPowerMwLocal = OpticalPower.DefaultLaserMilliwatts;

    /// <summary>Creates a config backed by the given component's core laser flag.</summary>
    /// <param name="component">The owning component; its <c>LaserEnabled</c> flag backs
    /// <see cref="IsEnabled"/> so the state survives ViewModel recreation (grouping,
    /// ungrouping, delete/undo). Null (tests) falls back to a local field.</param>
    public LaserConfig(CAP_Core.Components.Core.Component? component = null)
    {
        _component = component;
    }

    /// <summary>
    /// Whether this coupler's laser emits light (Issue #690). A coupler with its
    /// laser ON is an input; with the laser OFF it is listen-only, i.e. an output.
    /// Defaults to true so existing designs keep today's behaviour. Backed by
    /// <c>Component.LaserEnabled</c> so grouping and undo cannot lose the role.
    /// </summary>
    public bool IsEnabled
    {
        get => _component?.LaserEnabled ?? _isEnabledLocal;
        set
        {
            if (IsEnabled == value)
                return;
            if (_component != null)
                _component.LaserEnabled = value;
            else
                _isEnabledLocal = value;
            OnPropertyChanged();
            OnEmittedPowerChanged();
        }
    }

    /// <summary>
    /// Selected wavelength in nanometers.
    /// </summary>
    [ObservableProperty]
    private int _wavelengthNm = StandardWaveLengths.RedNM;

    /// <summary>
    /// Optical input power (normalized, linear, 0.0 to 1.0): the share of
    /// <see cref="OutputPowerMw"/> the source emits.
    /// </summary>
    [ObservableProperty]
    private double _inputPower = 1.0;

    /// <summary>
    /// Absolute laser output power in mW; the source emits <see cref="InputPower"/> times this.
    /// Backed by <c>Component.LaserOutputPowerMw</c> so it survives ViewModel recreation.
    /// Defaults to 1 mW (0 dBm).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Negative, NaN or infinite power.</exception>
    public double OutputPowerMw
    {
        get => _component?.LaserOutputPowerMw ?? _outputPowerMwLocal;
        set
        {
            var power = OpticalPower.FromMilliwatts(value).Milliwatts;
            if (OutputPowerMw == power)
                return;
            if (_component != null)
                _component.LaserOutputPowerMw = power;
            else
                _outputPowerMwLocal = power;
            OnPropertyChanged();
            OnEmittedPowerChanged();
        }
    }

    /// <summary>Absolute power the source emits: <see cref="InputPower"/> × <see cref="OutputPowerMw"/> when enabled, otherwise zero.</summary>
    public OpticalPower EmittedPower => OpticalPower.FromMilliwatts(IsEnabled ? InputPower * OutputPowerMw : 0);

    /// <summary>Emitted power in mW (see <see cref="EmittedPower"/>), for display.</summary>
    public double EmittedPowerMw => EmittedPower.Milliwatts;

    /// <summary>Emitted power in dBm (see <see cref="EmittedPower"/>), for display.</summary>
    public double EmittedPowerDbm => EmittedPower.Dbm;

    /// <summary>
    /// True for properties that only change the source's power; the live canvas overlay skips
    /// re-simulating for them. Its normalized fields never depend on the mW value, and the
    /// input-power slider streams values the overlay deliberately ignores.
    /// </summary>
    public static bool IsPowerOnlyProperty(string? propertyName) =>
        propertyName != null && PowerOnlyProperties.Contains(propertyName);

    /// <summary>Default linewidth offered when the user switches away from the ideal shape.</summary>
    public const double DefaultLinewidthFwhmNm = 2.0;

    /// <summary>
    /// Spectral line shape of the source. <see cref="LaserLineShape.Ideal"/> (the
    /// default) reproduces today's monochromatic behaviour exactly.
    /// </summary>
    [ObservableProperty]
    private LaserLineShape _lineShape = LaserLineShape.Ideal;

    /// <summary>Linewidth (FWHM) in nm; only applied when <see cref="LineShape"/> is not ideal.</summary>
    [ObservableProperty]
    private double _linewidthFwhmNm = DefaultLinewidthFwhmNm;

    /// <summary>Relative intensity noise in dB/Hz, fed into the eye-diagram receiver noise model.</summary>
    [ObservableProperty]
    private double _rinDbPerHz = LaserSpectrumModel.DefaultRinDbPerHz;

    /// <summary>True when the source has a finite linewidth (non-ideal shape).</summary>
    public bool IsSpectralShape => LineShape != LaserLineShape.Ideal;

    /// <summary>
    /// Display label for the selected wavelength.
    /// </summary>
    public string WavelengthLabel => WavelengthOption.GetLabel(WavelengthNm);

    /// <summary>Builds the core spectrum model for this configuration.</summary>
    public LaserSpectrumModel ToSpectrum() => new(
        WavelengthNm,
        LineShape,
        IsSpectralShape ? LinewidthFwhmNm : 0,
        RinDbPerHz);

    partial void OnInputPowerChanged(double value) => OnEmittedPowerChanged();

    private void OnEmittedPowerChanged()
    {
        OnPropertyChanged(nameof(EmittedPowerMw));
        OnPropertyChanged(nameof(EmittedPowerDbm));
    }

    partial void OnWavelengthNmChanged(int value)
    {
        OnPropertyChanged(nameof(WavelengthLabel));
    }

    partial void OnLineShapeChanged(LaserLineShape value)
    {
        OnPropertyChanged(nameof(IsSpectralShape));
    }
}
