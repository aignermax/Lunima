using System.Numerics;
using CAP_Core.ExternalPorts.LaserSpectrum;
using Shouldly;
using Xunit;

namespace UnitTests.Simulation.AbsolutePower;

/// <summary>
/// Absolute optical power through the regular simulation service: each source's field scales
/// with the square root of its laser power in mW, the normalized results stay untouched.
/// </summary>
public class AbsolutePowerSimulationTests
{
    private static readonly double ThreeDecibelAmplitude = Math.Sqrt(Math.Pow(10, -0.3));
    private static readonly Complex HalfPowerSplit = new(1 / Math.Sqrt(2), 0);

    [Fact]
    public async Task OneMilliwattLaser_ThroughThreeDecibelPath_GivesHalfAMilliwattAndMinusThreeDbm()
    {
        var circuit = new AbsolutePowerCircuit();
        var source = circuit.AddSource(laserPowerMw: 1.0);
        var path = circuit.AddPassive(2, (0, 1, new Complex(ThreeDecibelAmplitude, 0)));
        circuit.Connect(source, 1, path, 0);

        var result = await circuit.SimulateAsync();

        var (_, absolute) = AbsolutePowerCircuit.Out(result, path, 1);
        absolute.Milliwatts.ShouldBe(0.501, 0.0005);
        absolute.Dbm.ShouldBe(-3.00, 0.01);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1e-24)]
    public async Task SourcesOnSeparatePaths_ScaleExactlyWithTheirOwnLaserPower(double powerScale)
    {
        var circuit = new AbsolutePowerCircuit();
        var strong = circuit.AddSource(laserPowerMw: 2.0 * powerScale);
        var weak = circuit.AddSource(laserPowerMw: powerScale);
        var strongPath = circuit.AddPassive(2, (0, 1, new Complex(0.6, 0)));
        var weakPath = circuit.AddPassive(2, (0, 1, new Complex(0.8, 0)));
        circuit.Connect(strong, 1, strongPath, 0);
        circuit.Connect(weak, 1, weakPath, 0);

        var result = await circuit.SimulateAsync();

        var strongOut = AbsolutePowerCircuit.Out(result, strongPath, 1);
        var weakOut = AbsolutePowerCircuit.Out(result, weakPath, 1);
        strongOut.Normalized.ShouldBe(0.36, 1e-12);
        weakOut.Normalized.ShouldBe(0.64, 1e-12);
        strongOut.Absolute.Milliwatts.ShouldBe(2.0 * powerScale * strongOut.Normalized, powerScale * 1e-12);
        weakOut.Absolute.Milliwatts.ShouldBe(powerScale * weakOut.Normalized, powerScale * 1e-12);
        result.SourceConfigs.Select(s => s.EmittedPower.Milliwatts)
            .ShouldBe(new[] { 2.0 * powerScale, powerScale }, ignoreOrder: true);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(Math.PI / 2)]
    [InlineData(Math.PI)]
    public async Task CoherentSourcesOnACombiner_SuperposeWithSquareRootScaledAmplitudes(double phase)
    {
        const double strongMw = 2.0, weakMw = 1.0;
        var circuit = new AbsolutePowerCircuit();
        var strong = circuit.AddSource(strongMw);
        var weak = circuit.AddSource(weakMw);
        var phasedSplit = HalfPowerSplit * Complex.FromPolarCoordinates(1, phase);
        var combiner = circuit.AddPassive(3, (0, 2, HalfPowerSplit), (1, 2, phasedSplit));
        circuit.Connect(strong, 1, combiner, 0);
        circuit.Connect(weak, 1, combiner, 1);

        var result = await circuit.SimulateAsync();

        var (normalized, absolute) = AbsolutePowerCircuit.Out(result, combiner, 2);
        var analytic = Complex.Abs(Math.Sqrt(strongMw) * HalfPowerSplit + Math.Sqrt(weakMw) * phasedSplit);
        absolute.Milliwatts.ShouldBe(analytic * analytic, 1e-12);
        normalized.ShouldBe(1 + Math.Cos(phase), 1e-12);
    }

    [Fact]
    public async Task EqualLaserPowers_ScaleEveryFieldByTheSameFactor()
    {
        var circuit = new AbsolutePowerCircuit();
        var a = circuit.AddSource(laserPowerMw: 2.5);
        var b = circuit.AddSource(laserPowerMw: 2.5, inputPower: 0.4);
        var combiner = circuit.AddPassive(3, (0, 2, HalfPowerSplit), (1, 2, HalfPowerSplit));
        circuit.Connect(a, 1, combiner, 0);
        circuit.Connect(b, 1, combiner, 1);

        var result = await circuit.SimulateAsync();

        foreach (var (id, field) in result.FieldResults!)
            (result.AbsoluteFieldsSqrtMw![id] - field * Math.Sqrt(2.5)).Magnitude.ShouldBeLessThan(1e-12);
    }

    /// <summary>Ideal sources interfere only within the same wavelength, for either scaling path.</summary>
    [Theory]
    [InlineData(2.0, 1.0, 0.0, false)]
    [InlineData(2.0, 2.0, 0.0, false)]
    [InlineData(2.0, 1.0, Math.PI, false)]
    [InlineData(2.0, 2.0, Math.PI, false)]
    [InlineData(2.0, 1.0, 0.0, true)]
    [InlineData(2.0, 2.0, 0.0, true)]
    [InlineData(2.0, 1.0, Math.PI, true)]
    [InlineData(2.0, 2.0, Math.PI, true)]
    public async Task IdealSources_CombineAbsolutePowerByWavelength(
        double firstMw, double secondMw, double phase, bool sameWavelength)
    {
        var circuit = new AbsolutePowerCircuit();
        var first = circuit.AddSource(firstMw);
        var second = circuit.AddSource(secondMw);
        circuit.Canvas.Components.Single(c => c.Component == first).LaserConfig!.WavelengthNm = 1550;
        circuit.Canvas.Components.Single(c => c.Component == second).LaserConfig!.WavelengthNm =
            sameWavelength ? 1550 : 1560;
        var phasedSplit = HalfPowerSplit * Complex.FromPolarCoordinates(1, phase);
        var combiner = circuit.AddPassive(3, (0, 2, HalfPowerSplit), (1, 2, phasedSplit));
        circuit.Connect(first, 1, combiner, 0);
        circuit.Connect(second, 1, combiner, 1);

        var result = await circuit.SimulateAsync();

        var (normalized, absolute) = AbsolutePowerCircuit.Out(result, combiner, 2);
        var expected = (firstMw + secondMw) / 2;
        if (sameWavelength) expected += Math.Sqrt(firstMw * secondMw) * Math.Cos(phase);
        absolute.Milliwatts.ShouldBe(expected, 1e-12);
        normalized.ShouldBe(1 + Math.Cos(phase), 1e-12, "legacy normalized behavior remains unchanged");
    }

    [Fact]
    public async Task LaserPower_NeverChangesTheNormalizedResult()
    {
        var defaultPower = await CombinedNormalizedPowerAsync(1.0);
        var tenMilliwatts = await CombinedNormalizedPowerAsync(10.0);

        tenMilliwatts.ShouldBe(defaultPower, "normalized powers do not depend on the laser's mW");
        defaultPower.ShouldBe(Math.Pow(1 + 0.5, 2) / 2, 1e-12);
    }

    [Fact]
    public async Task DefaultSources_ReportAbsoluteFieldsEqualToTheNormalizedOnes()
    {
        var circuit = new AbsolutePowerCircuit();
        var source = circuit.AddSource(laserPowerMw: 1.0, inputPower: 0.7);
        var path = circuit.AddPassive(2, (0, 1, new Complex(0.5, 0.5)));
        circuit.Connect(source, 1, path, 0);

        var result = await circuit.SimulateAsync();

        result.AbsoluteFieldsSqrtMw.ShouldNotBeNull();
        foreach (var (id, field) in result.FieldResults!)
            (result.AbsoluteFieldsSqrtMw[id] - field).Magnitude.ShouldBeLessThan(1e-15);
        AbsolutePowerCircuit.Out(result, path, 1).Absolute.Milliwatts.ShouldBe(0.7 * 0.5, 1e-12);
    }

    [Fact]
    public async Task SpectralSourceWithMixedPowers_AddsWavelengthsIncoherentlyInMilliwatts()
    {
        var circuit = new AbsolutePowerCircuit();
        var broad = circuit.AddSource(laserPowerMw: 3.0);
        var broadVm = circuit.Canvas.Components.Single(c => c.Component == broad);
        broadVm.LaserConfig!.LineShape = LaserLineShape.Gaussian;
        broadVm.LaserConfig.LinewidthFwhmNm = 2;
        var ideal = circuit.AddSource(laserPowerMw: 1.0);
        var broadPath = circuit.AddPassive(2, (0, 1, new Complex(0.9, 0)));
        var idealPath = circuit.AddPassive(2, (0, 1, new Complex(0.5, 0)));
        circuit.Connect(broad, 1, broadPath, 0);
        circuit.Connect(ideal, 1, idealPath, 0);

        var result = await circuit.SimulateAsync();

        var broadOut = AbsolutePowerCircuit.Out(result, broadPath, 1);
        var idealOut = AbsolutePowerCircuit.Out(result, idealPath, 1);
        broadOut.Normalized.ShouldBe(0.81, 1e-9, "the samples' weights add up to the full source power");
        broadOut.Absolute.Milliwatts.ShouldBe(3.0 * broadOut.Normalized, 1e-9);
        idealOut.Absolute.Milliwatts.ShouldBe(idealOut.Normalized, 1e-12);
    }

    /// <summary>A unit source (laser at <paramref name="strongMw"/>) and a quarter-power 1 mW source on a combiner.</summary>
    private static async Task<double> CombinedNormalizedPowerAsync(double strongMw)
    {
        var circuit = new AbsolutePowerCircuit();
        var strong = circuit.AddSource(strongMw);
        var weak = circuit.AddSource(1.0, inputPower: 0.25);
        var combiner = circuit.AddPassive(3, (0, 2, HalfPowerSplit), (1, 2, HalfPowerSplit));
        circuit.Connect(strong, 1, combiner, 0);
        circuit.Connect(weak, 1, combiner, 1);
        var result = await circuit.SimulateAsync();
        return AbsolutePowerCircuit.Out(result, combiner, 2).Normalized;
    }
}
