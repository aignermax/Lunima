using System.Numerics;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Analysis.LogicAnalysis;
using CAP_Core.Analysis.LogicAnalysis.PassiveGateEvaluation;
using CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;
using CAP_Core.Components.Core;
using CAP_Core.Components.FormulaReading;
using CAP_Core.LightCalculation;
using Shouldly;
using static UnitTests.Analysis.LogicAnalysis.PassiveNetworkEvaluation.PassiveNetworkSnapshotTests;

namespace UnitTests.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

/// <summary>Unsupported topology and invalid fields fail rather than producing partial or restored results.</summary>
public sealed class PassiveNetworkValidationTests
{
    /// <summary>
    /// Two connected reflections form a Fabry-Perot between gates: the field leaving A is
    /// s / (1 - rA rB t^2) summed to all orders, and it is not a logical cycle.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ConnectedGateReflectionsAreSolvedExactly(bool reflectDriver, bool reverseEndpoints)
    {
        var a = Gate("A"); var b = Gate("B");
        foreach (var (group, port, reflection) in new[] { (a, "y", reflectDriver ? 0.1 : 0), (b, "a", 0.1) })
        {
            var matrix = group.ChildComponents.Single().WaveLengthToSMatrixMap[1550];
            matrix.SMat.Multiply(0.5, matrix.SMat);
            var pin = Pin(group, port).LogicalPin!;
            matrix.SetValues(new() { [(pin.IDInFlow, pin.IDOutFlow)] = reflection });
            var isolated = PassiveGateSnapshot.Capture(group, ["a"], ["y"], ["b"], 1550);
            var result = await isolated.EvaluateAsync(new Dictionary<string, Complex> { ["a"] = 1 },
                new Dictionary<string, Complex> { ["b"] = 0 });
            result.Outputs["y"].PowerMilliwatts.ShouldBe(0.125, 1e-14);
        }
        var wire = reverseEndpoints ? Wire(b, "a", a, "y") : Wire(a, "y", b, "a");
        var snapshot = PassiveNetworkSnapshot.Capture([b, a], [wire], 1550);
        var fields = new Dictionary<LogicPinRef, Complex> { [new("A", "a")] = 1 };
        var completed = await snapshot.EvaluateAsync(fields, Biases(snapshot));
        completed.Gates.Select(gate => gate.GateId).ShouldBe(new[] { "A", "B" });
        var roundTrip = (reflectDriver ? 0.1 : 0) * 0.1;
        var driven = 0.5 / Math.Sqrt(2) / (1 - roundTrip);
        completed.Gates[0].Outputs["y"].Field.Real.ShouldBe(driven, 1e-14);
        completed.Gates[1].Inputs["a"].PowerMilliwatts.ShouldBe(driven * driven, 1e-14);
        completed.PrimaryOutputs[new("B", "y")].PowerMilliwatts.ShouldBe(0.125 * driven * driven, 1e-14);
    }

    /// <summary>A lossless loop exactly on resonance has no steady state and fails without a result.</summary>
    [Fact]
    public async Task LosslessResonantFeedbackFailsExplicitly()
    {
        var a = Gate("A"); var b = Gate("B");
        foreach (var (group, port) in new[] { (a, "y"), (b, "a") })
        {
            var matrix = group.ChildComponents.Single().WaveLengthToSMatrixMap[1550];
            matrix.SMat.Clear();
            var pin = Pin(group, port).LogicalPin!;
            matrix.SetValues(new() { [(pin.IDInFlow, pin.IDOutFlow)] = 1 });
        }
        var snapshot = PassiveNetworkSnapshot.Capture([a, b], [Wire(a, "y", b, "a")], 1550);
        PassiveNetworkResult? completed = null;
        var error = await Should.ThrowAsync<NonConvergentCircuitException>(async () => completed = await snapshot.EvaluateAsync(
            new Dictionary<LogicPinRef, Complex> { [new("A", "a")] = 1 }, Biases(snapshot)));
        error.LoopComponentNames.ShouldBe(new[] { "A", "B" }, ignoreOrder: true);
        completed.ShouldBeNull();
    }

    /// <summary>Multiple wires cannot duplicate a driver's power.</summary>
    [Fact]
    public void DirectFanOutIsExplicitlyUnsupported()
    {
        var a = Gate("A"); var b = Gate("B"); var c = Gate("C");
        Should.Throw<NotSupportedException>(() => PassiveNetworkSnapshot.Capture([a, b, c],
            [Wire(a, "y", b, "a"), Wire(a, "y", c, "a")], 1550)).Message.ShouldContain("splitter");
    }

    /// <summary>A structural cycle fails even with zero drives.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CombinationalCycleFailsBeforeAnyGateResult(bool fullyAttenuated)
    {
        var a = Gate("A"); var b = Gate("B");
        if (fullyAttenuated)
            foreach (var gate in new[] { a, b }) gate.ChildComponents.Single().WaveLengthToSMatrixMap[1550].SMat.Clear();
        var snapshot = PassiveNetworkSnapshot.Capture([a, b], [Wire(a, "y", b, "a"), Wire(b, "y", a, "a")], 1550);
        var error = await Should.ThrowAsync<NotSupportedException>(() =>
            snapshot.EvaluateAsync(new Dictionary<LogicPinRef, Complex>(), Biases(snapshot)));
        error.Message.ShouldContain("cycles");
    }

    /// <summary>Register roles and field-dependent model delegates cannot enter a passive snapshot.</summary>
    [Fact]
    public void RegistersAndNonlinearModelsFailExplicitly()
    {
        var a = Gate("A");
        a.TruthTablePinAssignment!.IsRegister = true;
        Should.Throw<NotSupportedException>(() => PassiveNetworkSnapshot.Capture([a], [], 1550)).Message.ShouldContain("Registers");
        a.TruthTablePinAssignment.IsRegister = false;
        var input = Pin(a, "a").LogicalPin!.IDInFlow;
        a.ChildComponents.Single().WaveLengthToSMatrixMap[1550].NonLinearConnections.Add(
            (input, Pin(a, "y").LogicalPin!.IDOutFlow),
            new ConnectionFunction(_ => throw new Exception("Live delegate executed"), "PIN1", [input], false));
        Should.Throw<NotSupportedException>(() => PassiveNetworkSnapshot.Capture([a], [], 1550)).Message.ShouldContain("nonlinear");
    }

    /// <summary>Input signal aliases still require separate physical launch fields.</summary>
    [Fact]
    public void FieldsAreExactFiniteAndPerPhysicalPin()
    {
        var a = Gate("A"); var b = Gate("B");
        a.TruthTablePinAssignment!.InputSignalNames = new() { ["a"] = "shared" };
        b.TruthTablePinAssignment!.InputSignalNames = new() { ["a"] = "shared" };
        var snapshot = PassiveNetworkSnapshot.Capture([a, b], [], 1550);
        snapshot.PrimaryInputs.Length.ShouldBe(2);
        var fields = snapshot.PrimaryInputs.ToDictionary(pin => pin, _ => Complex.One);
        Should.Throw<ArgumentException>(() => snapshot.EvaluateAsync(fields, new Dictionary<LogicPinRef, Complex>()));
        fields[new("A", "a")] = double.NaN;
        Should.Throw<ArgumentException>(() => snapshot.EvaluateAsync(fields, Biases(snapshot)));
        fields.Remove(new("A", "a"));
        Should.Throw<ArgumentException>(() => snapshot.EvaluateAsync(fields, Biases(snapshot)));
    }

    /// <summary>Both capture and solve honor cancellation, and canceled work does not poison snapshot reuse.</summary>
    [Fact]
    public async Task CancellationNeverReturnsPartialSuccess()
    {
        var a = Gate("A");
        var snapshot = PassiveNetworkSnapshot.Capture([a], [], 1550);
        var fields = new Dictionary<LogicPinRef, Complex> { [new("A", "a")] = 1 };
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Should.Throw<OperationCanceledException>(() => PassiveNetworkSnapshot.Capture([a], [], 1550, stop.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => snapshot.EvaluateAsync(fields, Biases(snapshot), stop.Token));
        (await snapshot.EvaluateAsync(fields, Biases(snapshot))).Gates.Length.ShouldBe(1);
    }

    /// <summary>A static phase parameter is supported only while electrical contacts have no transfer coefficients.</summary>
    [Fact]
    public async Task UnusedElectricalContactsMustBeCompletelyDecoupled()
    {
        var template = TestPdkLoader.LoadAllTemplates().Single(template => template.Name == "Phase Shifter" && template.PdkSource == "Demo PDK");
        var phase = ComponentTemplates.CreateFromTemplate(template, 0, 0);
        var group = new ComponentGroup("Phase");
        group.AddChild(phase);
        foreach (var name in new[] { "in", "out" })
            group.AddExternalPin(new GroupPin { Name = name, InternalPin = phase.PhysicalPins.Single(pin => pin.Name == name) });
        group.TruthTablePinAssignment = new() { InputPinNames = ["in"], OutputPinNames = ["out"] };
        var snapshot = PassiveNetworkSnapshot.Capture([group], [], 1550);
        var result = await snapshot.EvaluateAsync(new Dictionary<LogicPinRef, Complex> { [new("Phase", "in")] = 1 }, Biases(snapshot));
        result.Gates[0].Outputs["out"].PowerMilliwatts.ShouldBe(1, 1e-14);
        var electric = phase.PhysicalPins.Single(pin => pin.Name == "elec1").LogicalPin!;
        phase.WaveLengthToSMatrixMap[1550].SetValues(new()
            { [(electric.IDInFlow, Pin(group, "out").LogicalPin!.IDOutFlow)] = 0.1 });
        Should.Throw<NotSupportedException>(() => PassiveNetworkSnapshot.Capture([group], [], 1550)).Message.ShouldContain("Electrical");
    }

    /// <summary>Unused exposed optical ports are matched only when there is no actual wire on them.</summary>
    [Fact]
    public async Task UnassignedGatePortsAreMatchedButCannotHideWires()
    {
        var a = Gate("A"); var b = Gate("B");
        a.TruthTablePinAssignment!.BiasPinNames.Clear();
        var snapshot = PassiveNetworkSnapshot.Capture([a], [], 1550);
        snapshot.BiasInputs.ShouldBeEmpty();
        var result = await snapshot.EvaluateAsync(new Dictionary<LogicPinRef, Complex> { [new("A", "a")] = 1 }, Biases(snapshot));
        result.Gates[0].Outputs["y"].PowerMilliwatts.ShouldBe(0.5, 1e-14);
        Should.Throw<ArgumentException>(() => PassiveNetworkSnapshot.Capture([a, b], [Wire(b, "y", a, "b")], 1550));
    }

    /// <summary>An unused name must not alias a driven port and thereby conceal a connection.</summary>
    [Fact]
    public void UnassignedGatePortCannotAliasAssignedPort()
    {
        var group = Gate("A");
        group.TruthTablePinAssignment!.BiasPinNames.Clear();
        group.ExternalPins.Single(pin => pin.Name == "b").InternalPin = Pin(group, "a");
        Should.Throw<ArgumentException>(() => PassiveNetworkSnapshot.Capture([group], [], 1550))
            .Message.ShouldContain("distinct optical ports");
    }
}
