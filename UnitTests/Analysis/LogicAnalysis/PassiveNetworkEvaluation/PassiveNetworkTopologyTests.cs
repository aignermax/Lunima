using System.Numerics;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Analysis.LogicAnalysis;
using CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Routing;
using CAP_Core.Routing.CrossingInsertion;
using Shouldly;
using static UnitTests.Analysis.LogicAnalysis.PassiveNetworkEvaluation.PassiveNetworkSnapshotTests;

namespace UnitTests.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

/// <summary>Logic wiring follows signal paths; physics keeps crosstalk, reflection, loss and phase.</summary>
public sealed class PassiveNetworkTopologyTests
{
    /// <summary>
    /// A lossy, phased wire between two reflecting gate ports: the field leaving A is
    /// s / (1 - rA rB t^2), B receives t times that and emits s t times that.
    /// </summary>
    [Fact]
    public async Task LossyPhasedFabryPerotMatchesClosedForm()
    {
        const double reflection = 0.3;
        var a = Gate("A"); var b = Gate("B");
        foreach (var (group, port) in new[] { (a, "y"), (b, "a") })
        {
            var matrix = group.ChildComponents.Single().WaveLengthToSMatrixMap[1550];
            matrix.SMat.Multiply(0.5, matrix.SMat);
            var pin = Pin(group, port).LogicalPin!;
            matrix.SetValues(new() { [(pin.IDInFlow, pin.IDOutFlow)] = reflection });
        }
        var wire = Wire(a, "y", b, "a");
        var route = new RoutedPath();
        route.Segments.Add(new StraightSegment(0, 0, 1000, 0, 0));
        wire.PropagationLossDbPerCm = 20;
        wire.RestoreCachedPath(route);
        var snapshot = PassiveNetworkSnapshot.Capture([a, b], [wire], 1550);
        var result = await snapshot.EvaluateAsync(new Dictionary<LogicPinRef, Complex> { [new("A", "a")] = 1 },
            Biases(snapshot));

        var t = Complex.FromPolarCoordinates(Math.Pow(10, -2.0 / 20),
            -2 * Math.PI * WaveguideConnection.DefaultEffectiveIndex * 1000 / 1.55);
        var s = 0.5 / Math.Sqrt(2);
        var leaving = s / (1 - reflection * reflection * t * t);
        (result.Gates[0].Outputs["y"].Field - leaving).Magnitude.ShouldBeLessThan(1e-12);
        (result.Gates[1].Inputs["a"].Field - t * leaving).Magnitude.ShouldBeLessThan(1e-12);
        (result.Gates[1].Outputs["y"].Field - s * t * leaving).Magnitude.ShouldBeLessThan(1e-12);
    }

    /// <summary>Crosstalk of a crossing outside the catalog is physics, not a logical loop.</summary>
    [Fact]
    public async Task FeedForwardThroughUncataloguedCrossingIsNotACycle()
    {
        var a = Gate("A"); var b = Gate("B"); var c = Gate("C");
        var crossing = Crossing();
        var wires = new[]
        {
            ToCrossing(a, "y", crossing, "port 1"), FromCrossing(crossing, "port 2", b, "a"),
            ToCrossing(b, "y", crossing, "port 3"), FromCrossing(crossing, "port 4", c, "a"),
        };
        var snapshot = PassiveNetworkSnapshot.Capture([c, b, crossing, a], wires, 1550);
        var result = await snapshot.EvaluateAsync(new Dictionary<LogicPinRef, Complex> { [new("A", "a")] = 1 },
            Biases(snapshot));
        result.Gates.Select(gate => gate.GateId).ShouldBe(new[] { "A", "B", "C" });
        result.Gates[2].Inputs["a"].PowerMilliwatts.ShouldBeGreaterThan(0);
        result.PrimaryOutputs[new("C", "y")].PowerMilliwatts.ShouldBeGreaterThan(0);
    }

    /// <summary>A real wire loop through the straight axes of a crossing remains a combinational cycle.</summary>
    [Fact]
    public async Task WireLoopThroughCrossingIsStillACycle()
    {
        var a = Gate("A"); var b = Gate("B");
        var crossing = Crossing();
        var wires = new[]
        {
            ToCrossing(a, "y", crossing, "port 1"), FromCrossing(crossing, "port 2", b, "a"),
            ToCrossing(b, "y", crossing, "port 3"), FromCrossing(crossing, "port 4", a, "a"),
        };
        var snapshot = PassiveNetworkSnapshot.Capture([a, crossing, b], wires, 1550);
        PassiveNetworkResult? completed = null;
        var error = await Should.ThrowAsync<NotSupportedException>(async () => completed =
            await snapshot.EvaluateAsync(new Dictionary<LogicPinRef, Complex>(), Biases(snapshot)));
        error.Message.ShouldContain("cycles");
        completed.ShouldBeNull();
    }

    /// <summary>A gate input wired only to an open launch port would stay dark; it fails and names the port.</summary>
    [Fact]
    public async Task InputFedFromOpenComponentPortIsRejected()
    {
        var b = Gate("B");
        var template = TestPdkLoader.LoadAllTemplates()
            .Single(template => template.Name == "Grating Coupler" && template.PdkSource == "Demo PDK");
        var coupler = ComponentTemplates.CreateFromTemplate(template, 0, 0);
        var wire = new WaveguideConnection
        {
            StartPin = coupler.PhysicalPins.Single(pin => pin.Name == "waveguide"), EndPin = Pin(b, "a"),
        };
        var snapshot = PassiveNetworkSnapshot.Capture([coupler, b], [wire], 1550);
        snapshot.PrimaryInputs.ShouldBeEmpty();
        PassiveNetworkResult? completed = null;
        var error = await Should.ThrowAsync<ArgumentException>(async () => completed =
            await snapshot.EvaluateAsync(new Dictionary<LogicPinRef, Complex>(), Biases(snapshot)));
        error.Message.ShouldContain("'B.a'");
        error.Message.ShouldContain($"{coupler.Identifier}.waveguide");
        completed.ShouldBeNull();
    }

    /// <summary>A custom dense model without crossing semantics cannot receive a guessed order.</summary>
    [Fact]
    public async Task UndeclaredDenseTransfersRejectWithoutPublishing()
    {
        var a = Gate("A"); var b = Gate("B");
        var crossing = Crossing();
        crossing.TemplateName = "Custom four-port component";
        var snapshot = PassiveNetworkSnapshot.Capture([b, crossing, a],
            [ToCrossing(a, "y", crossing, "port 1"), FromCrossing(crossing, "port 2", b, "a")], 1550);
        PassiveNetworkResult? completed = null;
        var error = await Should.ThrowAsync<NotSupportedException>(async () => completed =
            await snapshot.EvaluateAsync(new Dictionary<LogicPinRef, Complex> { [new("A", "a")] = 1 }, Biases(snapshot)));
        error.Message.ShouldContain("Ambiguous signal paths");
        error.Message.ShouldContain(crossing.Identifier);
        completed.ShouldBeNull();
    }

    /// <summary>Crossing axes come from captured semantics even when crosstalk exceeds through transmission.</summary>
    [Fact]
    public async Task CrossingAxesDoNotDependOnCoefficientStrength()
    {
        var a = Gate("A"); var b = Gate("B"); var c = Gate("C");
        var crossing = Crossing();
        var matrix = crossing.WaveLengthToSMatrixMap[1550];
        matrix.SMat.Multiply(0.1, matrix.SMat);
        var ports = crossing.PhysicalPins;
        foreach (var (from, to) in new[] { ("port 1", "port 2"), ("port 2", "port 1"),
                     ("port 3", "port 4"), ("port 4", "port 3") })
            matrix.SetValues(new() { [(ports.Single(pin => pin.Name == from).LogicalPin.IDInFlow,
                ports.Single(pin => pin.Name == to).LogicalPin.IDOutFlow)] = 0.001 });
        var snapshot = PassiveNetworkSnapshot.Capture([c, b, crossing, a],
            [ToCrossing(a, "y", crossing, "port 1"), FromCrossing(crossing, "port 2", b, "a"),
                ToCrossing(b, "y", crossing, "port 3"), FromCrossing(crossing, "port 4", c, "a")], 1550);
        crossing.TemplateName = null;
        foreach (var pin in ports) pin.AngleDegrees = 0;
        var result = await snapshot.EvaluateAsync(new Dictionary<LogicPinRef, Complex> { [new("A", "a")] = 1 },
            Biases(snapshot));
        result.Gates.Select(gate => gate.GateId).ShouldBe(new[] { "A", "B", "C" });
        result.Gates[2].Inputs["a"].PowerMilliwatts.ShouldBeGreaterThan(0);
    }

    /// <summary>Declared crossing semantics require unambiguous opposite ports.</summary>
    [Fact]
    public void CrossingWithAmbiguousAxesRejectsCapture()
    {
        var crossing = Crossing();
        foreach (var pin in crossing.PhysicalPins) pin.AngleDegrees = 0;
        var error = Should.Throw<NotSupportedException>(() =>
            PassiveNetworkSnapshot.Capture([Gate("A"), crossing], [], 1550));
        error.Message.ShouldContain(crossing.Identifier);
        error.Message.ShouldContain("Ambiguous signal paths");
    }

    private static Component Crossing()
    {
        var template = TestPdkLoader.LoadAllTemplates()
            .Single(template => template.Name == "Waveguide Crossing" && template.PdkSource == "Demo PDK");
        var crossing = ComponentTemplates.CreateFromTemplate(template, 0, 0);
        crossing.NazcaFunctionName = "custom.foundry_crossing";
        CrossingComponentCatalog.IsCrossing(crossing).ShouldBeFalse();
        return crossing;
    }

    private static WaveguideConnection ToCrossing(ComponentGroup gate, string pin, Component crossing, string port) =>
        new() { StartPin = Pin(gate, pin), EndPin = crossing.PhysicalPins.Single(candidate => candidate.Name == port) };

    private static WaveguideConnection FromCrossing(Component crossing, string port, ComponentGroup gate, string pin) =>
        new() { StartPin = crossing.PhysicalPins.Single(candidate => candidate.Name == port), EndPin = Pin(gate, pin) };
}
