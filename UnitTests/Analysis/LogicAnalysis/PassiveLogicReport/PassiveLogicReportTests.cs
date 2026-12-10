using System.Collections.Immutable;
using System.Numerics;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Analysis.LogicAnalysis;
using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;
using CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Routing;
using Shouldly;

namespace UnitTests.Analysis.LogicAnalysis.PassiveLogicReport;

/// <summary>Independent analytical checks for sourced levels, coverage and causal evidence.</summary>
public sealed class PassiveLogicReportTests
{
    /// <summary>A shared closure must retain the phase and amplitude of each independent vector.</summary>
    [Fact]
    public async Task PreparedVectorsMatchIndividualNetworkSolves()
    {
        var a = Gate("A", 0.5); var b = Gate("B", 0.5);
        var wire = Wire(a, b); AddLoss(wire, 2);
        var snapshot = PassiveLogicReportSnapshot.Capture([a, b], [wire], 1550);
        var network = PassiveNetworkSnapshot.Capture([a, b], [wire], 1550);
        var vectors = snapshot.AllCombinations(2);
        var launches = snapshot.PrimarySignals.Keys.ToDictionary(pin => pin, _ => new PassiveLogicLaunch(
            new(new Complex(0.1, 0), "Synthetic low field."), new(Complex.ImaginaryOne, "Synthetic quadrature high field.")));
        var report = await snapshot.EvaluateAsync(vectors, launches,
            new Dictionary<LogicPinRef, ReportValue<Complex>>(), new(1, "Synthetic reference mW."));
        for (var index = 0; index < vectors.Length; index++)
        {
            var fields = launches.ToDictionary(p => p.Key,
                p => vectors[index][snapshot.PrimarySignals[p.Key]] ? p.Value.One.Value : p.Value.Zero.Value);
            var direct = await network.EvaluateAsync(fields, new Dictionary<LogicPinRef, Complex>());
            foreach (var gate in direct.Gates)
            {
                var sample = report.Outputs.Single(o => o.Pin.GateId == gate.GateId).Samples[index];
                (sample.Field.Value - gate.Outputs["Y"].Field).Magnitude.ShouldBeLessThan(1e-12);
            }
        }
    }

    /// <summary>A real splitter's branch coefficient supplies an independently checkable fan-out cause.</summary>
    [Fact]
    public async Task RealSplitterReportsFanOutFromUniquePathCoefficients()
    {
        var a = Gate("A", 1, 0.6); var b = Gate("B", 1, 0.6); var c = Gate("C", 1, 0.6);
        var template = TestPdkLoader.LoadAllTemplates().Single(t => t.Name == "1x2 MMI Splitter" && t.PdkSource == "Demo PDK");
        var splitter = ComponentTemplates.CreateFromTemplate(template, 0, 0);
        splitter.GetAllSliders().Single(s => s.Number == 0).Value = 0;
        PhysicalPin Port(string name) => splitter.PhysicalPins.Single(p => p.Name == name);
        WaveguideConnection[] wires =
        [new() { StartPin = a.ExternalPins[1].InternalPin!, EndPin = Port("in") },
            new() { StartPin = Port("out1"), EndPin = b.ExternalPins[0].InternalPin! },
            new() { StartPin = Port("out2"), EndPin = c.ExternalPins[0].InternalPin! }];
        var report = await Run(PassiveLogicReportSnapshot.Capture([c, splitter, b, a], wires, 1550));
        report.FirstFailureDepth!.Value.ShouldBe(2);
        foreach (var gate in report.Outputs.Where(o => o.Pin.GateId != "A"))
        {
            gate.One!.MinimumMilliwatts.Value.ShouldBe(0.5, 1e-12);
            gate.DominantCause.ShouldBe("splitter fan-out");
            gate.Samples.Single(s => s.ExpectedOne).SinglePathLossDb["splitter fan-out"].Value
                .ShouldBe(10 * Math.Log10(2), 1e-10);
        }
        report.Contributions.Count(c => c.Kind == "splitter fan-out").ShouldBe(2);
    }

    /// <summary>Depth changes must track gate placement while margins track physical attenuation.</summary>
    [Fact]
    public async Task ChainDepthAndWirePerturbationsHaveAnalyticalMagnitude()
    {
        var a = Gate("A", 0.5); var b = Gate("B", 0.5); var c = Gate("C", 0.5);
        var ab = Wire(a, b); var bc = Wire(b, c);
        var baseline = await Run(PassiveLogicReportSnapshot.Capture([a, b, c], [ab, bc], 1550));
        baseline.FirstFailureDepth!.Value.ShouldBe(2);
        baseline.WeakestOutput.ShouldBe(new LogicPinRef("C", "Y"));
        baseline.WeakestMarginDb.Value.ShouldBe(10 * Math.Log10(0.125 / 0.3), 1e-10);
        baseline.Outputs.Single(o => o.Pin.GateId == "A").One!.MinimumMilliwatts.Value.ShouldBe(0.5, 1e-12);

        var lead = Gate("Lead", 1);
        var extended = await Run(PassiveLogicReportSnapshot.Capture([c, b, a, lead], [ab, bc, Wire(lead, a)], 1550));
        extended.FirstFailureDepth!.Value.ShouldBe(3);
        extended.WeakestMarginDb.Value.ShouldBe(baseline.WeakestMarginDb.Value, 1e-10);

        AddLoss(ab, 4);
        var lossy = await Run(PassiveLogicReportSnapshot.Capture([a, b, c], [ab, bc], 1550));
        lossy.Outputs.Single(o => o.Pin.GateId == "B").One!.MinimumMilliwatts.Value
            .ShouldBe(0.25 * Math.Pow(10, -0.4), 1e-12);
        lossy.WeakestMarginDb.Value.ShouldBe(baseline.WeakestMarginDb.Value - 4, 1e-10);
        // A lossy input link to a unity stage advances the first failed gate by one.
        var first = Gate("First", 1); var second = Gate("Second", 0.5); var third = Gate("Third", 0.5);
        var loss = Wire(first, second); AddLoss(loss, 4);
        var wires = new[] { loss, Wire(second, third) };
        var before = await Run(PassiveLogicReportSnapshot.Capture([first, second, third], wires, 1550));
        before.FirstFailureDepth!.Value.ShouldBe(2);
        before.Outputs.Single(o => o.Pin.GateId == "Second").DominantCause.ShouldBe("wire loss");
        loss.PropagationLossDbPerCm = 0;
        var after = await Run(PassiveLogicReportSnapshot.Capture([first, second, third], wires, 1550));
        after.FirstFailureDepth!.Value.ShouldBe(3);
    }

    /// <summary>Two valid low inputs can coherently combine into an invalid low output.</summary>
    [Fact]
    public async Task FiniteExtinctionReportsCreepInsteadOfLoss()
    {
        var gate = LogicGateFixtureFactory.CreateCombinerGroup();
        gate.TruthTablePinAssignment = new()
            { InputPinNames = ["a", "b"], OutputPinNames = ["y"], Threshold = 0.15 };
        var snapshot = PassiveLogicReportSnapshot.Capture([gate], [], 1550);
        var launches = snapshot.PrimarySignals.Keys.ToDictionary(pin => pin, pin =>
        {
            var phase = pin.PinName == "a" ? Complex.One : -Complex.ImaginaryOne;
            return new PassiveLogicLaunch(new(phase * Math.Sqrt(0.1), "Synthetic 10 dB extinction; 0.1 mW low per input."),
                new(phase, "Synthetic 1 mW high; phases align at the combiner output."));
        });
        var report = await snapshot.EvaluateAsync(snapshot.AllCombinations(4), launches,
            new Dictionary<LogicPinRef, ReportValue<Complex>>(), new(1, "Synthetic 1 mW normalized reference."));
        var result = report.Outputs.Single();
        0.1.ShouldBeLessThan(result.ThresholdMilliwatts.Value);
        result.Zero!.MaximumMilliwatts.Value.ShouldBe(0.2, 1e-12);
        result.Zero.WorstMarginDb.Value.ShouldBe(10 * Math.Log10(0.15 / 0.2), 1e-10);
        result.DominantCause.ShouldBe("zero-level creep");
        result.Samples.Single(s => !s.ExpectedOne).ControlPowerMilliwatts["zero-level creep"].Value.ShouldBe(0);
        report.FirstFailureDepth!.Value.ShouldBe(1);
    }

    /// <summary>Shared signal names constrain bits, while missing coverage never fabricates finite margins.</summary>
    [Fact]
    public async Task NamedSignalsCoverageZeroAndEmptyClassesAreExplicit()
    {
        var a = Gate("A", 1); var b = Gate("B", 1);
        a.TruthTablePinAssignment!.InputSignalNames = new() { ["X"] = "shared" };
        b.TruthTablePinAssignment!.InputSignalNames = new() { ["X"] = "shared" };
        var snapshot = PassiveLogicReportSnapshot.Capture([a, b], [], 1550);
        snapshot.AllCombinations(2).Length.ShouldBe(2);
        Should.Throw<ArgumentOutOfRangeException>(() => snapshot.AllCombinations(1));
        var report = await Run(snapshot);
        report.Exhaustive.ShouldBeTrue();
        report.PossibleCombinations.Value.ShouldBe(new BigInteger(2));
        report.FirstFailureDepth.ShouldBeNull();
        report.Outputs.ShouldAllBe(o => double.IsPositiveInfinity(o.Zero!.WorstMarginDb.Value));
        var sampled = await Run(snapshot, vectors: [snapshot.AllCombinations(2)[0]]);
        sampled.Exhaustive.ShouldBeFalse();
        sampled.Outputs.ShouldAllBe(o => o.One == null);
        sampled.Outputs.ShouldAllBe(o => o.Samples.Single().PowerMilliwatts.Value == 0);
        AssertSources(report);
    }

    /// <summary>Absolute thresholds depend on the caller's reference, not later live edits.</summary>
    [Fact]
    public async Task ReferenceIsExplicitAndCaptureIsDetached()
    {
        var gate = Gate("G", 0.5);
        var snapshot = PassiveLogicReportSnapshot.Capture([gate], [], 1550);
        gate.TruthTablePinAssignment!.Threshold = 0.9;
        gate.ChildComponents.Single().WaveLengthToSMatrixMap.Clear();
        var report = await Run(snapshot, reference: 2);
        report.Outputs.Single().ThresholdMilliwatts.Value.ShouldBe(0.6);
        report.Outputs.Single().NormalizedThreshold.Value.ShouldBe(0.3);
        report.FirstFailureDepth!.Value.ShouldBe(1);
        report.WeakestMarginDb.Value.ShouldBe(10 * Math.Log10(0.5 / 0.6), 1e-10);
    }

    internal static ComponentGroup Gate(string name, double transmission, double threshold = 0.3)
    {
        var component = ComponentTemplates.CreateFromTemplate(LogicGateFixtureFactory.CreateWaveguideTemplate(), 0, 0);
        var matrix = component.WaveLengthToSMatrixMap[1550];
        for (var r = 0; r < matrix.SMat.RowCount; r++)
        for (var c = 0; c < matrix.SMat.ColumnCount; c++) matrix.SMat[r, c] *= Math.Sqrt(transmission);
        var group = new ComponentGroup(name);
        group.AddChild(component);
        group.AddExternalPin(new() { Name = "X", InternalPin = component.PhysicalPins[0] });
        group.AddExternalPin(new() { Name = "Y", InternalPin = component.PhysicalPins[1] });
        group.TruthTablePinAssignment = new() { InputPinNames = ["X"], OutputPinNames = ["Y"], Threshold = threshold };
        return group;
    }

    internal static WaveguideConnection Wire(ComponentGroup a, ComponentGroup b) => new()
        { StartPin = a.ExternalPins.Single(p => p.Name == "Y").InternalPin!, EndPin = b.ExternalPins.Single(p => p.Name == "X").InternalPin! };

    private static void AddLoss(WaveguideConnection wire, double db)
    {
        var path = new RoutedPath();
        path.Segments.Add(new StraightSegment(0, 0, 1000, 0, 0));
        wire.RestoreCachedPath(path);
        wire.PropagationLossDbPerCm = db * 10;
    }

    internal static Task<CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport.PassiveLogicReport> Run(
        PassiveLogicReportSnapshot snapshot, double zero = 0, double reference = 1,
        IReadOnlyList<ImmutableDictionary<string, bool>>? vectors = null, CancellationToken token = default) =>
        snapshot.EvaluateAsync(vectors ?? snapshot.AllCombinations(512),
            snapshot.PrimarySignals.Keys.ToDictionary(p => p, _ => new PassiveLogicLaunch(
                new(new Complex(zero, 0), "Synthetic finite-extinction off field in sqrt(mW)."),
                new(Complex.One, "Independent coherent unit field per physical primary port, sqrt(mW)."))),
            snapshot.BiasInputs.ToDictionary(p => p, _ => new ReportValue<Complex>(Complex.One, "Explicit unit bias, sqrt(mW).")),
            new(reference, "Synthetic reference mW; normalized threshold scaling, not calibrated sensitivity."), token);

    internal static void AssertSources(object value)
    {
        var type = value.GetType();
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ReportValue<>))
        {
            type.GetProperty("Source")!.GetValue(value).ShouldBe("generic");
            ((string)type.GetProperty("Assumption")!.GetValue(value)!).ShouldNotBeNullOrWhiteSpace();
            return;
        }
        if (value is string || value is bool || value is LogicPinRef) return;
        if (value is System.Collections.IEnumerable sequence)
        {
            foreach (var item in sequence) if (item != null) AssertSources(item);
            return;
        }
        type.IsPrimitive.ShouldBeFalse("Numeric report leaves must be wrapped with provenance.");
        foreach (var property in type.GetProperties().Where(p => p.GetIndexParameters().Length == 0))
            if (property.GetValue(value) is { } child) AssertSources(child);
    }
}
