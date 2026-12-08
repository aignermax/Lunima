using System.Numerics;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation.AbsolutePower;
using static UnitTests.Simulation.Snapshots.SnapshotPhysicsOracle;

namespace UnitTests.Simulation.AbsolutePower;

/// <summary>
/// Builds small canvases for absolute-power tests: lossless source couplers (fiber pin 0 →
/// chip pin 1) wired into fixture components whose transfer amplitudes set the path loss.
/// </summary>
internal sealed class AbsolutePowerCircuit
{
    /// <summary>The canvas under test.</summary>
    public DesignCanvasViewModel Canvas { get; } = new();

    /// <summary>Adds an enabled light source with the given laser output power.</summary>
    public Component AddSource(double laserPowerMw, double inputPower = 1.0)
    {
        var source = CreateComponent(2, (0, 1, Complex.One));
        source.IsUserMarkedLightSource = true;
        var vm = new ComponentViewModel(source);
        vm.LaserConfig!.InputPower = inputPower;
        vm.LaserConfig.OutputPowerMw = laserPowerMw;
        Canvas.Components.Add(vm);
        return source;
    }

    /// <summary>Adds a passive fixture component with <paramref name="pins"/> pins and the given transfers.</summary>
    public Component AddPassive(int pins, params (int From, int To, Complex Value)[] transfers)
    {
        var component = CreateComponent(pins, transfers);
        Canvas.Components.Add(new ComponentViewModel(component));
        return component;
    }

    /// <summary>Wires <paramref name="from"/>'s pin to <paramref name="to"/>'s pin with a lossless waveguide.</summary>
    public void Connect(Component from, int fromPin, Component to, int toPin)
    {
        var wire = Wire(from, fromPin, to, toPin);
        Canvas.ConnectionManager.AddExistingConnection(wire);
        Canvas.Connections.Add(new WaveguideConnectionViewModel(wire));
    }

    /// <summary>Runs the regular simulation service on the canvas.</summary>
    public async Task<SimulationResult> SimulateAsync()
    {
        var result = await new SimulationService().RunAsync(Canvas).WaitAsync(TimeSpan.FromSeconds(10));
        if (!result.Success)
            throw new InvalidOperationException(result.ErrorMessage);
        return result;
    }

    /// <summary>Light leaving pin <paramref name="pin"/> of <paramref name="component"/>: (normalized, absolute).</summary>
    public static (double Normalized, OpticalPower Absolute) Out(SimulationResult result, Component component, int pin)
    {
        var flowId = component.PhysicalPins[pin].LogicalPin.IDOutFlow;
        var field = result.FieldResults!.TryGetValue(flowId, out var value) ? value : Complex.Zero;
        return (field.Magnitude * field.Magnitude, AbsoluteFieldScaling.PowerAt(result.AbsoluteFieldsSqrtMw!, flowId));
    }
}
