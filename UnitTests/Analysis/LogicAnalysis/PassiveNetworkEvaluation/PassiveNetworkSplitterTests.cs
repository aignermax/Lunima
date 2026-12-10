using System.Numerics;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Analysis.LogicAnalysis;
using CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using Shouldly;
using static UnitTests.Analysis.LogicAnalysis.PassiveNetworkEvaluation.PassiveNetworkSnapshotTests;

namespace UnitTests.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

/// <summary>Actual asymmetric splitter branches retain their dependencies and exact optical levels.</summary>
public sealed class PassiveNetworkSplitterTests
{
    /// <summary>Endpoint and capture permutations cannot omit either consumer's dependency.</summary>
    [Theory]
    [InlineData(90, false, false)]
    [InlineData(90, true, false)]
    [InlineData(90, false, true)]
    [InlineData(90, true, true)]
    [InlineData(10, false, false)]
    [InlineData(73, true, true)]
    public async Task UnequalSplitterOrdersBothConsumersAndPreservesFields(double ratio, bool reverseEndpoints,
        bool reverseComponents)
    {
        var (snapshot, splitter) = Capture(ratio, reverseEndpoints, reverseComponents, cycle: false);
        // The detached snapshot must retain both the ratio and the signal topology.
        splitter.GetAllSliders().Single(slider => slider.Number == 1).Value = 50;
        var launch = Complex.FromPolarCoordinates(2, 0.63);
        var result = await snapshot.EvaluateAsync(new Dictionary<LogicPinRef, Complex> { [new("A", "a")] = launch },
            Biases(snapshot));
        result.Gates[0].GateId.ShouldBe("A");
        result.Gates.Select(gate => gate.GateId).ShouldBe(new[] { "A", "B", "C" }, ignoreOrder: true);
        foreach (var (id, fraction) in new[] { ("B", ratio / 100), ("C", 1 - ratio / 100) })
        {
            var gate = result.Gates.Single(gate => gate.GateId == id);
            var expected = launch / Math.Sqrt(2) * Math.Sqrt(fraction * Math.Pow(10, -0.3 / 10));
            (gate.Inputs["a"].Field - expected).Magnitude.ShouldBeLessThan(1e-12);
            gate.Inputs["a"].PowerMilliwatts.ShouldBe(expected.Magnitude * expected.Magnitude, 1e-12);
            (gate.Outputs["y"].Field - expected / Math.Sqrt(2)).Magnitude.ShouldBeLessThan(1e-12);
            result.PrimaryOutputs[new(id, "y")].PowerMilliwatts
                .ShouldBe(expected.Magnitude * expected.Magnitude / 2, 1e-12);
        }
    }

    /// <summary>A loop through the weak branch fails even with every explicit bias dark.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task WeakBranchCycleRejectsBeforePublishing(bool reverseEndpoints, bool reverseComponents)
    {
        var (snapshot, _) = Capture(90, reverseEndpoints, reverseComponents, cycle: true);
        snapshot.PrimaryInputs.ShouldBeEmpty();
        PassiveNetworkResult? completed = null;
        var error = await Should.ThrowAsync<NotSupportedException>(async () => completed =
            await snapshot.EvaluateAsync(new Dictionary<LogicPinRef, Complex>(), Biases(snapshot)));
        error.Message.ShouldContain("cycles");
        error.Message.ShouldMatch(@"\bA\b");
        error.Message.ShouldMatch(@"\bC\b");
        completed.ShouldBeNull();
    }

    private static (PassiveNetworkSnapshot Snapshot, Component Splitter) Capture(double ratio,
        bool reverseEndpoints, bool reverseComponents, bool cycle)
    {
        var a = Gate("A"); var b = Gate("B"); var c = Gate("C");
        var template = TestPdkLoader.LoadAllTemplates()
            .Single(template => template.Name == "1x2 MMI Splitter" && template.PdkSource == "Demo PDK");
        var splitter = ComponentTemplates.CreateFromTemplate(template, 0, 0);
        splitter.GetAllSliders().Single(slider => slider.Number == 0).Value = 0.3;
        splitter.GetAllSliders().Single(slider => slider.Number == 1).Value = ratio;
        PhysicalPin Port(string name) => splitter.PhysicalPins.Single(pin => pin.Name == name);
        List<WaveguideConnection> wires =
        [new() { StartPin = Pin(a, "y"), EndPin = Port("in") },
            new() { StartPin = Port("out1"), EndPin = Pin(b, "a") },
            new() { StartPin = Port("out2"), EndPin = Pin(c, "a") }];
        if (cycle) wires.Add(Wire(c, "y", a, "a"));
        if (reverseEndpoints)
        {
            wires = wires.Select(wire => new WaveguideConnection { StartPin = wire.EndPin, EndPin = wire.StartPin })
                .Reverse().ToList();
            splitter.PhysicalPins.Reverse();
        }
        Component[] components = [c, b, splitter, a];
        if (reverseComponents) Array.Reverse(components);
        return (PassiveNetworkSnapshot.Capture(components, wires, 1550), splitter);
    }
}
