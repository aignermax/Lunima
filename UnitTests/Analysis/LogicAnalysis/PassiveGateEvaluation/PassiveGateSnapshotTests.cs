using System.Numerics;
using CAP_Core.Analysis.LogicAnalysis.PassiveGateEvaluation;
using CAP_Core.Components.Core;
using CAP_Core.Components.Connections;
using CAP_Core.Routing;
using Shouldly;

namespace UnitTests.Analysis.LogicAnalysis.PassiveGateEvaluation;

/// <summary>Analytic field and snapshot ownership checks for isolated passive gates.</summary>
public sealed class PassiveGateSnapshotTests
{
    /// <summary>A terminated coupler transmits half the absolute input power without restoring levels.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(0.1)]
    [InlineData(0.0007)]
    [InlineData(1e-24)]
    [InlineData(0)]
    public async Task AttenuationPreservesAbsolutePowerAndPhase(double power)
    {
        var group = LogicGateFixtureFactory.CreateCombinerGroup();
        var pins = group.PhysicalPins.ToArray();
        var matrix = group.ChildComponents.Single().WaveLengthToSMatrixMap[1550];
        var before = matrix.SMat.Clone();
        var snapshot = Capture(group);
        var field = Complex.FromPolarCoordinates(Math.Sqrt(power), 0.73);
        var result = await snapshot.EvaluateAsync(new Dictionary<string, Complex> { ["a"] = field }, ZeroBias());
        AssertField(result.Outputs["y"].Field, field / Math.Sqrt(2));
        result.Outputs["y"].PowerMilliwatts.ShouldBe(power / 2, Math.Max(power * 1e-12, 1e-40));
        result.Source.ShouldBe("generic");
        result.WavelengthNm.ShouldBe(1550);
        group.PhysicalPins.ShouldBe(pins);
        matrix.SMat.Equals(before).ShouldBeTrue();
    }

    /// <summary>The output follows the complex coupler sum for explicitly powered coherent biases.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1.5707963267948966)]
    [InlineData(-1.5707963267948966)]
    [InlineData(0.42)]
    public async Task CoherentBiasUsesExplicitAmplitudeAndPhase(double phase)
    {
        var snapshot = Capture(LogicGateFixtureFactory.CreateCombinerGroup());
        var a = new Complex(0.3, -0.2);
        var b = Complex.FromPolarCoordinates(0.17, phase);
        var result = await snapshot.EvaluateAsync(new Dictionary<string, Complex> { ["a"] = a },
            new Dictionary<string, Complex> { ["b"] = b });
        // Independent coupler oracle: y = (a + i*b)/sqrt(2).
        var expected = new Complex((a.Real - b.Imaginary) / Math.Sqrt(2),
            (a.Imaginary + b.Real) / Math.Sqrt(2));
        AssertField(result.Outputs["y"].Field, expected);
        result.Outputs["y"].PowerMilliwatts.ShouldBe(expected.Real * expected.Real + expected.Imaginary * expected.Imaginary, 1e-14);
    }

    /// <summary>Neither later live edits nor caller dictionary edits affect private concurrent solves.</summary>
    [Fact]
    public async Task CaptureAndInputCopiesRemainIndependentOfLaterEditsAndConcurrentSolves()
    {
        var group = LogicGateFixtureFactory.CreateCombinerGroup();
        var snapshot = Capture(group);
        var inputs = new Dictionary<string, Complex> { ["a"] = new(0, 0.2) };
        var first = snapshot.EvaluateAsync(inputs, ZeroBias());
        inputs["a"] = 100;
        group.ChildComponents.Single().WaveLengthToSMatrixMap.Clear();
        group.ExternalPins.Clear();
        var second = snapshot.EvaluateAsync(new Dictionary<string, Complex> { ["a"] = 0.4 }, ZeroBias());
        AssertField((await first).Outputs["y"].Field, new Complex(0, 0.2 / Math.Sqrt(2)));
        AssertField((await second).Outputs["y"].Field, new Complex(0.4 / Math.Sqrt(2), 0));
    }

    /// <summary>Propagation preserves phase and does not stop early merely because the incident field is tiny.</summary>
    [Fact]
    public async Task FrozenRouteRetainsPropagationPhaseAndTinyFields()
    {
        var first = LogicGateFixtureFactory.CreateCombinerGroup();
        var second = LogicGateFixtureFactory.CreateCombinerGroup();
        var group = new ComponentGroup("Two internal couplers");
        group.AddChild(first);
        group.AddChild(second);
        var route = new RoutedPath();
        const double lengthUm = 1.1;
        route.Segments.Add(new StraightSegment(0, 0, lengthUm, 0, 0));
        group.AddInternalPath(new FrozenWaveguidePath
        {
            StartPin = Pin(first, "y"), EndPin = Pin(second, "a"), Path = route, PropagationLossDbPerCm = 0
        });
        group.AddExternalPin(new GroupPin { Name = "a", InternalPin = Pin(first, "a") });
        group.AddExternalPin(new GroupPin { Name = "y", InternalPin = Pin(second, "y") });
        var snapshot = PassiveGateSnapshot.Capture(group, ["a"], ["y"], [], 1550);
        var result = await snapshot.EvaluateAsync(new Dictionary<string, Complex> { ["a"] = 1e-12 }, new Dictionary<string, Complex>());
        var phase = -2 * Math.PI * WaveguideConnection.DefaultEffectiveIndex * lengthUm / 1.55;
        var expected = Complex.FromPolarCoordinates(0.5e-12, phase);
        (result.Outputs["y"].Field - expected).Magnitude.ShouldBeLessThan(1e-25);
    }

    internal static PhysicalPin Pin(ComponentGroup group, string name) => group.ExternalPins.Single(pin => pin.Name == name).InternalPin!;
    internal static PassiveGateSnapshot Capture(ComponentGroup group) => PassiveGateSnapshot.Capture(group, ["a"], ["y"], ["b"], 1550);
    internal static Dictionary<string, Complex> ZeroBias() => new() { ["b"] = Complex.Zero };
    internal static void AssertField(Complex actual, Complex expected) => (actual - expected).Magnitude.ShouldBeLessThan(1e-13);
}
