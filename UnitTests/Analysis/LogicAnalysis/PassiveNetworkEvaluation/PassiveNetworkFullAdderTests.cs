using System.Globalization;
using System.Numerics;
using CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;
using CAP_Core.Components.Core;
using Shouldly;
using UnitTests.Integration;
using Xunit.Abstractions;

namespace UnitTests.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

/// <summary>
/// The unchanged shipped full adder has real optical feedback (crossing reflections joined by a
/// wire) despite its acyclic logic topology. Traversal must finish with finite raw levels for
/// every gate; it is not asserted to work as logic.
/// </summary>
public sealed class PassiveNetworkFullAdderTests(ITestOutputHelper output)
{
    /// <summary>Every gate of the shipped design gets finite raw input and output levels, feedback included.</summary>
    [Fact]
    public async Task ShippedFullAdderTraversalFinishesWithFiniteLevelsForEveryGate()
    {
        var canvas = await LogicGateHalfAdderExampleTests.LoadCanvas(
            Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), "Logic Gate Full Adder.lun"));
        var components = canvas.Components.Select(vm => vm.Component).ToArray();
        var snapshot = PassiveNetworkSnapshot.Capture(components,
            canvas.Connections.Select(vm => vm.Connection).ToArray(), 1550);
        AssertCrossingReflectionsAreUnchanged(canvas.Connections.Select(vm => vm.Connection));

        var result = await snapshot.EvaluateAsync(snapshot.PrimaryInputs.ToDictionary(pin => pin, _ => Complex.One),
            snapshot.BiasInputs.ToDictionary(pin => pin, _ => Complex.One));

        var gateCount = components.Sum(CountGates);
        result.Gates.Length.ShouldBe(gateCount);
        result.Gates.Select(gate => gate.GateId).Distinct().Count().ShouldBe(gateCount);
        result.Source.ShouldBe("generic");
        foreach (var gate in result.Gates)
        {
            gate.Outputs.ShouldNotBeEmpty();
            foreach (var level in gate.Inputs.Values.Concat(gate.Biases.Values).Concat(gate.Outputs.Values))
                double.IsFinite(level.PowerMilliwatts).ShouldBeTrue();
            var levels = gate.Outputs.Select(pair =>
                FormattableString.Invariant($"{pair.Key}={pair.Value.PowerMilliwatts:G6} mW"));
            output.WriteLine($"{gate.GateId}: {string.Join(", ", levels)}");
        }
        result.PrimaryOutputs.ShouldNotBeEmpty();
        result.PrimaryOutputs.Values.ShouldAllBe(level => double.IsFinite(level.PowerMilliwatts));
    }

    private void AssertCrossingReflectionsAreUnchanged(IEnumerable<CAP_Core.Components.Connections.WaveguideConnection> wires)
    {
        var wire = wires.Single(wire =>
            wire.StartPin.ParentComponent.Identifier == "Waveguide Crossing_1506"
            && wire.EndPin.ParentComponent.Identifier == "Waveguide Crossing_1507");
        wire.StartPin.Name.ShouldBe("port 3");
        wire.EndPin.Name.ShouldBe("port 3");
        wire.TransmissionCoefficient.Magnitude.ShouldBeGreaterThan(0);
        foreach (var port in new[] { wire.StartPin, wire.EndPin })
        {
            var matrix = port.ParentComponent.WaveLengthToSMatrixMap[1550];
            var pin = port.LogicalPin!;
            var reflection = matrix.SMat[matrix.PinReference[pin.IDOutFlow], matrix.PinReference[pin.IDInFlow]];
            (reflection - new Complex(-0.01, 0)).Magnitude.ShouldBeLessThan(1e-14);
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{port.ParentComponent.Identifier} / {port.Name}: reflection={reflection}; wavelength=1550 nm; source=generic"));
        }
    }

    private static int CountGates(Component component) => component switch
    {
        ComponentGroup { TruthTablePinAssignment: not null } => 1,
        ComponentGroup group => group.ChildComponents.Sum(CountGates),
        _ => 0,
    };
}
