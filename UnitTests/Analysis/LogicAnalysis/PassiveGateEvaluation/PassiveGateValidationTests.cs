using System.Numerics;
using CAP_Core.Analysis.LogicAnalysis.PassiveGateEvaluation;
using CAP_Core.Components.FormulaReading;
using Shouldly;
using static UnitTests.Analysis.LogicAnalysis.PassiveGateEvaluation.PassiveGateSnapshotTests;

namespace UnitTests.Analysis.LogicAnalysis.PassiveGateEvaluation;

/// <summary>Invalid specifications and unsupported physics cannot become successful optical results.</summary>
public sealed class PassiveGateValidationTests
{
    /// <summary>Both real and imaginary parts, and the resulting absolute power, must be finite.</summary>
    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(double.PositiveInfinity, 0)]
    [InlineData(0, double.NegativeInfinity)]
    [InlineData(double.MaxValue, 0)]
    public void InvalidFieldsAndBiasesFailExplicitly(double real, double imaginary)
    {
        var snapshot = Capture(LogicGateFixtureFactory.CreateCombinerGroup());
        var bad = new Complex(real, imaginary);
        Should.Throw<ArgumentException>(() => snapshot.EvaluateAsync(new Dictionary<string, Complex> { ["a"] = bad }, ZeroBias()));
        Should.Throw<ArgumentException>(() => snapshot.EvaluateAsync(new Dictionary<string, Complex> { ["a"] = 1 },
            new Dictionary<string, Complex> { ["b"] = bad }));
    }

    /// <summary>Every boundary role and field is explicit and refers to a distinct declared port.</summary>
    [Fact]
    public void MissingUnknownDuplicateAndAliasedSpecificationsFail()
    {
        var group = LogicGateFixtureFactory.CreateCombinerGroup();
        var snapshot = Capture(group);
        Should.Throw<ArgumentException>(() => snapshot.EvaluateAsync(new Dictionary<string, Complex>(), ZeroBias()));
        Should.Throw<ArgumentException>(() => snapshot.EvaluateAsync(new Dictionary<string, Complex> { ["unknown"] = 1 }, ZeroBias()));
        Should.Throw<ArgumentException>(() => snapshot.EvaluateAsync(new Dictionary<string, Complex> { ["a"] = 1 }, new Dictionary<string, Complex>()));
        Should.Throw<ArgumentNullException>(() => snapshot.EvaluateAsync(null!, ZeroBias()));
        Should.Throw<ArgumentException>(() => PassiveGateSnapshot.Capture(group, ["a"], ["y"], [], 1550));
        Should.Throw<ArgumentException>(() => PassiveGateSnapshot.Capture(group, ["a", "a"], ["y"], ["b"], 1550));
        Should.Throw<ArgumentException>(() => PassiveGateSnapshot.Capture(group, ["unknown"], ["y"], ["b"], 1550));
        Should.Throw<ArgumentOutOfRangeException>(() => PassiveGateSnapshot.Capture(group, ["a"], ["y"], ["b"], 0));
        group.ExternalPins.Single(pin => pin.Name == "b").InternalPin = Pin(group, "a");
        Should.Throw<ArgumentException>(() => Capture(group));
    }

    /// <summary>Field dependencies are unsupported even when the model's iteration flag is wrong.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NonlinearModelsAreRejectedBeforeTheirDelegateCanRun(bool innerLoopFlag)
    {
        var group = LogicGateFixtureFactory.CreateCombinerGroup();
        var matrix = group.ChildComponents.Single().WaveLengthToSMatrixMap[1550];
        var input = Pin(group, "a").LogicalPin!.IDInFlow;
        var output = Pin(group, "y").LogicalPin!.IDOutFlow;
        matrix.NonLinearConnections.Add((input, output), new ConnectionFunction(
            _ => throw new Exception("Live delegate must not run"), "PIN1", [input], IsInnerLoopFunction: innerLoopFlag));
        Should.Throw<NotSupportedException>(() => Capture(group)).Message.ShouldContain("absolute-power");
        matrix.NonLinearConnections.Count.ShouldBe(1);
    }

    /// <summary>Only rebuilt formula definitions run; live numeric coefficients and delegates stay untouched.</summary>
    [Fact]
    public async Task LinearFormulaUsesPrivateEvaluationAndLeavesLiveModelUnchanged()
    {
        var group = LogicGateFixtureFactory.CreateCombinerGroup();
        var matrix = group.ChildComponents.Single().WaveLengthToSMatrixMap[1550];
        foreach (var pair in matrix.GetNonNullValues())
            matrix.NonLinearConnections.Add(pair.Key, new ConnectionFunction(
                _ => throw new Exception("Live delegate must not run"), "ToComplex(0.25, 0)", [], IsInnerLoopFunction: false));
        var before = matrix.SMat.Clone();
        var result = await Capture(group).EvaluateAsync(new Dictionary<string, Complex> { ["a"] = 1 }, ZeroBias());
        result.Outputs["y"].PowerMilliwatts.ShouldBe(0.0625, 1e-14);
        matrix.SMat.Equals(before).ShouldBeTrue();
        matrix.NonLinearConnections.Count.ShouldBe(8);
    }

    /// <summary>Invalid model coefficients fail before numeric factorization or solving.</summary>
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public async Task InvalidModelCoefficientsCannotProduceSuccess(double coefficient)
    {
        var group = LogicGateFixtureFactory.CreateCombinerGroup();
        var matrix = group.ChildComponents.Single().WaveLengthToSMatrixMap[1550];
        matrix.SetValues(new() { [(Pin(group, "a").LogicalPin!.IDInFlow, Pin(group, "y").LogicalPin!.IDOutFlow)] = coefficient });
        await Should.ThrowAsync<InvalidDataException>(() => Capture(group).EvaluateAsync(
            new Dictionary<string, Complex> { ["a"] = 1 }, ZeroBias()));
    }

    /// <summary>Missing simulation definitions and stateful registers are outside this API's contract.</summary>
    [Fact]
    public void MissingPhysicsAndRegistersFailExplicitly()
    {
        var group = LogicGateFixtureFactory.CreateCombinerGroup();
        group.TruthTablePinAssignment = new() { IsRegister = true };
        Should.Throw<NotSupportedException>(() => Capture(group));
        group.TruthTablePinAssignment = null;
        group.ChildComponents.Single().WaveLengthToSMatrixMap.Clear();
        Should.Throw<InvalidDataException>(() => Capture(group));
    }

    /// <summary>Dangling matrix endpoints and non-optical ports cannot acquire an invented power reference.</summary>
    [Fact]
    public void MissingMatrixPortsAndNonOpticalPortsFailExplicitly()
    {
        var group = LogicGateFixtureFactory.CreateCombinerGroup();
        group.ChildComponents.Single().WaveLengthToSMatrixMap[1550] = new CAP_Core.LightCalculation.SMatrix([], []);
        Should.Throw<InvalidDataException>(() => Capture(group));
        group = LogicGateFixtureFactory.CreateCombinerGroup();
        Pin(group, "a").LogicalPin!.MatterType = CAP_Core.Components.Core.MatterType.None;
        Should.Throw<NotSupportedException>(() => Capture(group));
    }

    /// <summary>Both amplification and optical feedback require a different evaluation contract.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GainAndFeedbackAreUnsupported(bool feedback)
    {
        var group = LogicGateFixtureFactory.CreateCombinerGroup();
        var matrix = group.ChildComponents.Single().WaveLengthToSMatrixMap[1550];
        var input = Pin(group, "a").LogicalPin!.IDInFlow;
        var output = Pin(group, "y").LogicalPin!.IDOutFlow;
        matrix.SetValues(new() { [(feedback ? output : input, feedback ? input : output)] = feedback ? 0.1 : 2 });
        var snapshot = Capture(group);
        await Should.ThrowAsync<NotSupportedException>(() => snapshot.EvaluateAsync(new Dictionary<string, Complex> { ["a"] = 1 }, ZeroBias()));
    }

    /// <summary>Interpolation must not hide amplification in numeric or evaluated formula coefficients.</summary>
    [Theory]
    [InlineData(1500, false)]
    [InlineData(1550, false)]
    [InlineData(1600, false)]
    [InlineData(1500, true)]
    [InlineData(1550, true)]
    [InlineData(1600, true)]
    public async Task AmplifyingWavelengthStopsAreRejected(int wavelength, bool useFormula)
    {
        var group = LogicGateFixtureFactory.CreateCombinerGroup();
        var matrices = group.ChildComponents.Single().WaveLengthToSMatrixMap;
        var matrix = matrices[1550];
        var transfer = (Pin(group, "a").LogicalPin!.IDInFlow, Pin(group, "y").LogicalPin!.IDOutFlow);
        if (useFormula)
            matrix.NonLinearConnections.Add(transfer, new ConnectionFunction(
                _ => throw new Exception("Live delegate must not run"), "ToComplex(2, 0)", [], IsInnerLoopFunction: false));
        else
            matrix.SetValues(new() { [transfer] = 2 });
        matrices.Clear();
        matrices.Add(1500, matrix);
        matrices.Add(1600, matrix);
        var before = matrix.SMat.Clone();
        var snapshot = PassiveGateSnapshot.Capture(group, ["a"], ["y"], ["b"], wavelength);

        var error = await Should.ThrowAsync<NotSupportedException>(() => snapshot.EvaluateAsync(
            new Dictionary<string, Complex> { ["a"] = 1 }, ZeroBias()));

        error.Message.ShouldContain("gain");
        matrix.SMat.Equals(before).ShouldBeTrue();
        matrix.NonLinearConnections.Count.ShouldBe(useFormula ? 1 : 0);
    }

    /// <summary>Pre-canceled capture and evaluation fail, while the same snapshot remains reusable.</summary>
    [Fact]
    public async Task PreCanceledWorkNeverReturnsAPartialResult()
    {
        var group = LogicGateFixtureFactory.CreateCombinerGroup();
        var snapshot = Capture(group);
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Should.Throw<OperationCanceledException>(() => PassiveGateSnapshot.Capture(group, ["a"], ["y"], ["b"], 1550, stop.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => snapshot.EvaluateAsync(new Dictionary<string, Complex> { ["a"] = 1 }, ZeroBias(), stop.Token));
        (await snapshot.EvaluateAsync(new Dictionary<string, Complex> { ["a"] = 1 }, ZeroBias())).Outputs["y"].PowerMilliwatts.ShouldBe(0.5, 1e-14);
    }
}
