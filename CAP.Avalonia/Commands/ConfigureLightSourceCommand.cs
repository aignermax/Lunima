using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Simulation;

namespace CAP.Avalonia.Commands;

/// <summary>
/// Changes a light source's laser — on/off, wavelength, normalized input power and absolute
/// output power in mW — in one undoable step. Values left null keep their current setting.
/// </summary>
public class ConfigureLightSourceCommand : IUndoableCommand
{
    private readonly LaserConfig _laser;
    private readonly string _name;
    private readonly LaserState _before;
    private readonly LaserState _after;

    /// <summary>Creates the command for a light-source component.</summary>
    /// <param name="source">The light-source component.</param>
    /// <param name="enabled">Laser on (input) or off (output).</param>
    /// <param name="wavelengthNm">Laser wavelength in nm.</param>
    /// <param name="power">Normalized input power, linear 0..1.</param>
    /// <param name="outputPowerMw">Absolute laser output power in mW.</param>
    /// <exception cref="ArgumentException">The component is not a light source.</exception>
    public ConfigureLightSourceCommand(ComponentViewModel source, bool? enabled, int? wavelengthNm, double? power,
        double? outputPowerMw = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        _laser = source.LaserConfig ?? throw new ArgumentException($"'{source.Name}' is not a light source.", nameof(source));
        _name = source.Name;
        _before = new LaserState(_laser.IsEnabled, _laser.WavelengthNm, _laser.InputPower, _laser.OutputPowerMw);
        _after = new LaserState(enabled ?? _before.Enabled, wavelengthNm ?? _before.WavelengthNm,
            power ?? _before.Power, outputPowerMw ?? _before.OutputPowerMw);
    }

    /// <inheritdoc/>
    public string Description => $"Configure light source '{_name}'";

    /// <inheritdoc/>
    public void Execute() => Apply(_after);

    /// <inheritdoc/>
    public void Undo() => Apply(_before);

    private void Apply(LaserState state)
    {
        _laser.IsEnabled = state.Enabled;
        _laser.WavelengthNm = state.WavelengthNm;
        _laser.InputPower = state.Power;
        _laser.OutputPowerMw = state.OutputPowerMw;
    }

    private readonly record struct LaserState(bool Enabled, int WavelengthNm, double Power, double OutputPowerMw);
}
