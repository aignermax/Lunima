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
    // Regression pin of the exact solve at 1550 nm, 1 sqrt(mW) on every launch and bias; documented in
    // docs/PASSIVE-NETWORK-EVALUATION.md. Tolerance only absorbs LU rounding across platforms.
    private const double PinnedRelativeTolerance = 1e-6;
    private static readonly Dictionary<string, double> PinnedOutputMilliwatts = new()
    {
        ["H1N1A1"] = 0.2572353268, ["H1N21"] = 0.4315942406, ["H1N31"] = 0.1897056487,
        ["H1SUM1"] = 0.80194326, ["H1CARRY"] = 0.807564438, ["H2N1A"] = 0.6641996166,
        ["H2N1B"] = 1.324580957, ["H2N2"] = 1.249229502, ["H2N3"] = 0.593620054,
        ["H2SUM"] = 0.4442275698, ["H2N5"] = 0.3064315021, ["H2CARRY"] = 0.4535778063,
        ["ORNOT1"] = 1.293771087, ["ORNOT2"] = 0.8632492292, ["OROUT"] = 0.3319489692,
    };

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
                FormattableString.Invariant($"{pair.Key}={pair.Value.PowerMilliwatts:G10} mW"));
            output.WriteLine($"{gate.GateId}: {string.Join(", ", levels)}");
        }
        foreach (var gate in result.Gates) gate.Outputs.Values.ShouldAllBe(level => level.PowerMilliwatts > 0);
        var outputs = result.Gates.ToDictionary(gate => gate.GateId, gate => gate.Outputs["Y"].PowerMilliwatts);
        foreach (var (gateId, expected) in PinnedOutputMilliwatts)
            outputs[gateId].ShouldBe(expected, expected * PinnedRelativeTolerance, gateId);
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
