using System.Numerics;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;
using CAP_Core.Components.Connections;
using CAP_Core.ExternalPorts;
using CAP_Core.Grid;
using CAP_Core.LightCalculation;
using CAP_Core.LightCalculation.Amplification;
using CAP_Core.LightCalculation.Snapshots;
using CAP_Core.Routing;
using CAP_Core.Tiles;
using Shouldly;
using static UnitTests.Simulation.Snapshots.SnapshotPhysicsOracle;

namespace UnitTests.Simulation.Snapshots;

public sealed class DeclaredGainSteadyStateTests
{
    [Theory]
    [InlineData(true, 0.75)]
    [InlineData(false, 0.75)]
    [InlineData(true, 0.5)]
    public async Task DeclaredLoopWithoutConvergence_RejectsBothSolvers(bool snapshotSolver, double loss)
    {
        var (components, wires) = Circuit(loss);
        var error = await Should.ThrowAsync<NonConvergentCircuitException>(
            () => Solve(components, wires, snapshotSolver));
        error.Message.ShouldContain("lasing");
        error.Message.ShouldContain("steady state");
        error.Kind.ShouldBe(NonConvergentCircuitKind.DeclaredGainNonConvergence);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BelowThreshold_ConvergesToAnalyticField(bool snapshotSolver)
    {
        var (components, wires) = Circuit(0.25);
        var fields = await Solve(components, wires, snapshotSolver);
        fields[components[1].PhysicalPins[1].LogicalPin.IDOutFlow].Real.ShouldBe(4, 1e-8);
    }

    [Fact]
    public async Task PassiveIterationCap_ReturnsTheLegacyLastIterate()
    {
        var id = Guid.NewGuid();
        var matrix = new SMatrix([id], new());
        matrix.SetValues(new() { [(id, id)] = 0.999999 });
        var input = MathNet.Numerics.LinearAlgebra.Vector<Complex>.Build.Dense(1, Complex.One);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var result = await matrix.CalcFieldAtPinsAfterStepsAsync(input, 3, stop);
        result[id].Real.ShouldBe(1 + 0.999999 + Math.Pow(0.999999, 2) + Math.Pow(0.999999, 3), 1e-12);
        await Should.ThrowAsync<NonConvergentCircuitException>(() =>
            matrix.CalcFieldAtPinsAfterStepsAsync(input, 3, stop, requireConvergence: true));
    }

    [Fact]
    public async Task NestedDeclaration_IsCapturedBeforeLiveAmplifierIsRemoved()
    {
        var (components, wires) = Circuit(0.75);
        var group = new ComponentGroup();
        group.AddChild(components[1]);
        var outer = new ComponentGroup();
        outer.AddChild(group);
        var snapshot = SimulationSnapshotCapture.Capture([components[0], outer, components[2]], wires,
            [new(components[0].PhysicalPins[0].LogicalPin.IDInFlow, 1550, Complex.One)], false);
        components[1].Amplifier = null;
        await Should.ThrowAsync<NonConvergentCircuitException>(() => SimulationSnapshotSolver.RunAsync(snapshot)
            .WaitAsync(TimeSpan.FromSeconds(10)));
    }

    /// <summary>Stopping a declared-gain solve must not turn cancellation into a physics failure.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeclaredGainCancellation_ReturnsEmptyWithoutNonConvergenceFailure(bool cancelBeforeStart)
    {
        var id = Guid.NewGuid();
        var matrix = new SMatrix([id], new());
        matrix.SetValues(new() { [(id, id)] = 1.5 });
        var input = MathNet.Numerics.LinearAlgebra.Vector<Complex>.Build.Dense(1, Complex.One);
        using var stop = new CancellationTokenSource();
        if (cancelBeforeStart) stop.Cancel();
        var running = matrix.CalcFieldAtPinsAfterStepsAsync(input, int.MaxValue, stop, requireConvergence: true);
        if (!cancelBeforeStart)
        {
            await Task.Delay(20);
            running.IsCompleted.ShouldBeFalse();
            stop.Cancel();
        }
        var result = await running.WaitAsync(TimeSpan.FromSeconds(10));
        result.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0.75, false)]
    [InlineData(0.25, true)]
    public async Task CanvasService_RejectsLasingWithoutPublishing_AndPublishesBelowThreshold(double loss, bool succeeds)
    {
        var (components, wires) = Circuit(loss);
        components[0].IsUserMarkedLightSource = true;
        var canvas = new DesignCanvasViewModel();
        foreach (var component in components) canvas.Components.Add(new ComponentViewModel(component));
        foreach (var wire in wires)
        {
            canvas.ConnectionManager.AddExistingConnection(wire);
            canvas.Connections.Add(new WaveguideConnectionViewModel(wire));
        }
        var running = new SimulationService().RunAsync(canvas).WaitAsync(TimeSpan.FromSeconds(15));
        if (!succeeds)
        {
            var error = await Should.ThrowAsync<NonConvergentCircuitException>(() => running);
            error.Message.ShouldContain("lasing");
            canvas.PowerFlowVisualizer.CurrentResult.ShouldBeNull();
            return;
        }
        var result = await running;
        result.Success.ShouldBeTrue();
        result.FieldResults![components[1].PhysicalPins[1].LogicalPin.IDOutFlow].Real.ShouldBe(4, 1e-8);
        canvas.PowerFlowVisualizer.CurrentResult.ShouldNotBeNull();
    }

    internal static (Component[] Components, WaveguideConnection[] Wires) Circuit(double loss)
    {
        // Synthetic small-signal coefficients: field round-trip gain is 2 * loss.
        var injection = CreateComponent(3, (0, 2, Complex.One), (1, 2, Complex.One));
        var amplifier = CreateComponent(2, (0, 1, new Complex(2, 0)));
        amplifier.Amplifier = new SoaDescription(20 * Math.Log10(2), 10, 5, 1550,
            "custom", "Synthetic analytic steady-state regression; not measured device data");
        var attenuator = CreateComponent(2, (0, 1, new Complex(loss, 0)));
        return ([injection, amplifier, attenuator],
            [Wire(injection, 2, amplifier, 0), Wire(amplifier, 1, attenuator, 0), Wire(attenuator, 1, injection, 1)]);
    }

    private static async Task<IReadOnlyDictionary<Guid, Complex>> Solve(
        Component[] components, WaveguideConnection[] wires, bool snapshotSolver)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var source = components[0].PhysicalPins[0].LogicalPin.IDInFlow;
        if (snapshotSolver)
        {
            var snapshot = SimulationSnapshotCapture.Capture(components, wires,
                [new(source, 1550, Complex.One)], false);
            return (await SimulationSnapshotSolver.RunAsync(snapshot, stop.Token)).Fields;
        }
        var tiles = new ComponentListTileManager();
        foreach (var component in components) tiles.AddComponent(component);
        var manager = new WaveguideConnectionManager(new WaveguideRouter());
        foreach (var wire in wires) manager.AddExistingConnection(wire);
        var ports = new PhysicalExternalPortManager();
        ports.AddLightSource(new ExternalInput("synthetic", LaserType.Red, 0, Complex.One), source);
        var grid = GridManager.CreateForSimulation(tiles, manager, ports);
        return await new GridLightCalculator(new SystemMatrixBuilder(grid), grid)
            .CalculateFieldPropagationAsync(stop, 1550);
    }
}
