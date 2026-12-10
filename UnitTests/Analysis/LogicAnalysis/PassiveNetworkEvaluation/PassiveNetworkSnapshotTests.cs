using System.Numerics;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Analysis.LogicAnalysis;
using CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation.MaterialDispersion;
using CAP_Core.Routing;
using Shouldly;

namespace UnitTests.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

/// <summary>Analytic controls for automatic matched field handoff through real wiring.</summary>
public sealed class PassiveNetworkSnapshotTests
{
    /// <summary>All stages lose power while the existing Boolean evaluator restores each high level.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(0.01)]
    [InlineData(1e-24)]
    public async Task ThreeGateChainComposesAttenuationWithoutRestoringLevels(double power)
    {
        var a = Gate("A"); var b = Gate("B"); var c = Gate("C");
        var wires = new[] { Wire(a, "y", b, "a"), Wire(b, "y", c, "a") };
        var snapshot = PassiveNetworkSnapshot.Capture([c, b, a], wires, 1550);
        var field = Complex.FromPolarCoordinates(Math.Sqrt(power), 0.63);
        var result = await snapshot.EvaluateAsync(new Dictionary<LogicPinRef, Complex> { [new("A", "a")] = field }, Biases(snapshot));
        result.Gates.Select(gate => gate.GateId).ShouldBe(new[] { "A", "B", "C" });
        for (var index = 0; index < 3; index++)
        {
            var gate = result.Gates[index];
            gate.Inputs["a"].PowerMilliwatts.ShouldBe(power / Math.Pow(2, index), Math.Max(power * 1e-12, 1e-40));
            gate.Outputs["y"].PowerMilliwatts.ShouldBe(power / Math.Pow(2, index + 1), Math.Max(power * 1e-12, 1e-40));
            (gate.Outputs["y"].Field - field / Math.Pow(Math.Sqrt(2), index + 1)).Magnitude
                .ShouldBeLessThan(Math.Max(Math.Sqrt(power) * 1e-12, 1e-40));
        }
        result.PrimaryOutputs.Keys.ShouldBe(new[] { new LogicPinRef("C", "y") });
        result.Source.ShouldBe("generic");
        var instances = new List<LogicGateInstance>();
        foreach (var group in new[] { a, b, c })
        {
            // 0.3 is an illustrative threshold, not a calibrated receiver specification.
            var table = await TruthTableSnapshot.Capture(group, ["a", "b"], ["y"], [], 0.3, 1550).SolveAsync();
            instances.Add(new(group, LogicGateModel.FromTruthTable(table), new GateRoleAssignment(["a", "b"], ["y"], [], 0.3)));
        }
        var ideal = new LogicNetworkBuilder().Build(instances, wires).Evaluate(new Dictionary<string, bool>
            { ["A.a"] = power >= 0.3, ["A.b"] = false, ["B.b"] = false, ["C.b"] = false });
        ideal["C.y"].ShouldBe(power == 1);
        result.PrimaryOutputs[new("C", "y")].PowerMilliwatts.ShouldBeLessThan(0.3);
        result.PrimaryOutputs[new("C", "y")].PowerMilliwatts.ShouldBeGreaterThan(0);
    }

    /// <summary>A real ungrouped splitter carries both its amplitude and quadrature phase to consumers.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RealSplitterHalvesDriverPowerIntoEachConsumer(bool shippedOneByTwo)
    {
        var a = Gate("A"); var b = Gate("B"); var c = Gate("C");
        var template = shippedOneByTwo
            ? TestPdkLoader.LoadAllTemplates().Single(template => template.Name == "1x2 MMI Splitter" && template.PdkSource == "Demo PDK")
            : LogicGateFixtureFactory.CreateCombinerTemplate();
        var splitter = ComponentTemplates.CreateFromTemplate(template, 0, 0);
        if (shippedOneByTwo) splitter.GetAllSliders().Single(slider => slider.Number == 0).Value = 0;
        PhysicalPin Port(string name) => splitter.PhysicalPins.Single(pin => pin.Name == name);
        WaveguideConnection[] wires =
        [new() { StartPin = Pin(a, "y"), EndPin = Port(shippedOneByTwo ? "in" : "in1") },
            new() { StartPin = Port("out1"), EndPin = Pin(b, "a") },
            new() { StartPin = Port("out2"), EndPin = Pin(c, "a") }];
        var snapshot = PassiveNetworkSnapshot.Capture([c, splitter, b, a], wires, 1550);
        var result = await snapshot.EvaluateAsync(new Dictionary<LogicPinRef, Complex> { [new("A", "a")] = 1 }, Biases(snapshot));
        var first = result.Gates.Single(gate => gate.GateId == "B");
        var second = result.Gates.Single(gate => gate.GateId == "C");
        first.Inputs["a"].PowerMilliwatts.ShouldBe(0.25, 1e-14);
        second.Inputs["a"].PowerMilliwatts.ShouldBe(0.25, 1e-14);
        (first.Inputs["a"].Field - 0.5).Magnitude.ShouldBeLessThan(1e-14);
        (second.Inputs["a"].Field - (shippedOneByTwo ? new Complex(0.5, 0) : new Complex(0, 0.5)))
            .Magnitude.ShouldBeLessThan(1e-14);
    }

    /// <summary>Requested-wavelength loss overrides stale cached transmission; capture preserves the live route.</summary>
    [Fact]
    public async Task WireUsesPersistedLossAndPhaseAndSnapshotSurvivesEdits()
    {
        var a = Gate("A"); var b = Gate("B");
        var wire = Wire(a, "y", b, "a");
        var route = new RoutedPath();
        route.Segments.Add(new StraightSegment(0, 0, 1000, 0, 0));
        wire.PropagationLossDbPerCm = 0;
        wire.RestoreCachedPath(route);
        var cached = wire.TransmissionCoefficient;
        wire.PropagationLossDbPerCm = 20;
        var snapshot = PassiveNetworkSnapshot.Capture([b, a], [wire], 1550);
        wire.TransmissionCoefficient.ShouldBe(cached);
        var fields = new Dictionary<LogicPinRef, Complex> { [new("A", "a")] = new(0, 1) };
        var running = snapshot.EvaluateAsync(fields, Biases(snapshot));
        fields[new("A", "a")] = 100;
        wire.PropagationLossDbPerCm = 100;
        route.Segments.Clear();
        a.ChildComponents.Single().WaveLengthToSMatrixMap.Clear();
        b.ExternalPins.Clear();
        var result = await running;
        var expected = Complex.ImaginaryOne * Complex.FromPolarCoordinates(0.5 * Math.Pow(10, -2.0 / 20),
            -2 * Math.PI * WaveguideConnection.DefaultEffectiveIndex * 1000 / 1.55);
        (result.Gates[1].Outputs["y"].Field - expected).Magnitude.ShouldBeLessThan(1e-12);
        var repeat = await snapshot.EvaluateAsync(new Dictionary<LogicPinRef, Complex> { [new("A", "a")] = new(0, 1) }, Biases(snapshot));
        repeat.Gates[1].Outputs["y"].ShouldBe(result.Gates[1].Outputs["y"]);
    }

    /// <summary>Coherent explicit biases are not replaced with unit fields or powers.</summary>
    [Fact]
    public async Task ExplicitBiasInterferesWithRawUpstreamField()
    {
        var a = Gate("A"); var b = Gate("B");
        var snapshot = PassiveNetworkSnapshot.Capture([a, b], [Wire(a, "y", b, "a")], 1550);
        var biases = Biases(snapshot);
        biases[new("B", "b")] = new Complex(0, 1 / Math.Sqrt(2));
        var result = await snapshot.EvaluateAsync(new Dictionary<LogicPinRef, Complex> { [new("A", "a")] = 1 }, biases);
        result.Gates[1].Outputs["y"].PowerMilliwatts.ShouldBeLessThan(1e-28);
        result.Gates[1].Biases["b"].PowerMilliwatts.ShouldBe(0.5, 1e-14);
    }

    /// <summary>Nested persisted paths retain dispersion and reverse endpoint ordering without flattening the live group.</summary>
    [Theory]
    [InlineData(1500)]
    [InlineData(1600)]
    public async Task NestedWrapperUsesFrozenWireDispersionAtRequestedWavelength(int wavelength)
    {
        var a = Gate("A"); var b = Gate("B");
        var wrapper = new ComponentGroup("Wrapper");
        wrapper.AddChild(b);
        wrapper.AddChild(a);
        var route = new RoutedPath();
        route.Segments.Add(new StraightSegment(0, 0, 1000, 0, 0));
        var path = new FrozenWaveguidePath
        {
            StartPin = Pin(b, "a"), EndPin = Pin(a, "y"), Path = route,
            PropagationLossDbPerCm = 100,
            DispersionModel = new ConstantDispersion(nEff: 1.37, lossDbPerCm: 20)
        };
        wrapper.AddInternalPath(path);
        var snapshot = PassiveNetworkSnapshot.Capture([wrapper], [], wavelength);
        var result = await snapshot.EvaluateAsync(
            new Dictionary<LogicPinRef, Complex> { [new("Wrapper/A", "a")] = 1 }, Biases(snapshot));
        result.Gates.Select(gate => gate.GateId).ShouldBe(new[] { "Wrapper/A", "Wrapper/B" });
        var expected = Complex.FromPolarCoordinates(0.5 * Math.Pow(10, -2.0 / 20),
            -2 * Math.PI * 1.37 * 1000 / (wavelength / 1000.0));
        (result.Gates[1].Outputs["y"].Field - expected).Magnitude.ShouldBeLessThan(1e-12);
        wrapper.InternalPaths.Single().ShouldBeSameAs(path);
        wrapper.ChildComponents.ShouldBe(new[] { b, a });
    }

    internal static ComponentGroup Gate(string name)
    {
        var gate = LogicGateFixtureFactory.CreateCombinerGroup();
        gate.GroupName = name;
        gate.TruthTablePinAssignment = new() { InputPinNames = ["a"], OutputPinNames = ["y"], BiasPinNames = ["b"] };
        return gate;
    }

    internal static PhysicalPin Pin(ComponentGroup group, string name) => group.ExternalPins.Single(pin => pin.Name == name).InternalPin!;
    internal static WaveguideConnection Wire(ComponentGroup a, string output, ComponentGroup b, string input) =>
        new() { StartPin = Pin(a, output), EndPin = Pin(b, input) };
    internal static Dictionary<LogicPinRef, Complex> Biases(PassiveNetworkSnapshot snapshot) =>
        snapshot.BiasInputs.ToDictionary(pin => pin, _ => Complex.Zero);
}
