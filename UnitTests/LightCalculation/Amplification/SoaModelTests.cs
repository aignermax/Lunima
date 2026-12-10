using CAP_Core.LightCalculation.Amplification;
using Shouldly;
using Xunit;

namespace UnitTests.LightCalculation.Amplification;

/// <summary>Saturation and ASE of the generic SOA model against closed forms, not the solver itself.</summary>
public class SoaModelTests
{
    private static readonly SoaDescription Soa = new(20, 10, 7, 1550, "generic", "Test amplifier");

    [Fact]
    public void SmallSignalInput_GainsG0()
    {
        // 1 nW is ~1e-7 of the saturation power: gain stays within 1e-5 of G0 = 100.
        double outMw = SoaModel.OutputPowerMw(Soa, 1e-6);
        (10 * Math.Log10(outMw / 1e-6)).ShouldBe(20, 1e-4);
        SoaModel.SaturatedGain(Soa, 0).ShouldBe(100, 1e-12);
    }

    [Fact]
    public void ThreeDbPoint_OutputEqualsSaturationOutputPower()
    {
        // Independent: at G = G0/2 the saturation law gives Pin = ln2·Ps/(G0/2 − 1).
        double ps = 10.0 * (100 - 2) / (100 * Math.Log(2)); // P_out,3dB = 10 mW
        double pin = Math.Log(2) * ps / (100 / 2.0 - 1);
        SoaModel.SaturationPowerMw(Soa).ShouldBe(ps, 1e-12);
        SoaModel.SaturatedGain(Soa, pin).ShouldBe(50, 1e-9);
        SoaModel.OutputPowerMw(Soa, pin).ShouldBe(10, 1e-9);
    }

    [Theory]
    [InlineData(1e-3)]
    [InlineData(0.1)]
    [InlineData(1)]
    [InlineData(100)]
    public void DeepAndModerateSaturation_SatisfyTheImplicitLaw(double pinMw)
    {
        double gain = SoaModel.SaturatedGain(Soa, pinMw);
        double ps = SoaModel.SaturationPowerMw(Soa);
        // ln(G/G0) = −(G − 1)·Pin/Ps
        (Math.Log(gain / 100) + (gain - 1) * pinMw / ps).ShouldBe(0, 1e-9);
        gain.ShouldBeInRange(1, 100);
    }

    [Fact]
    public void Gain_CompressesMonotonically_OutputStillRises()
    {
        double previousGain = double.MaxValue, previousOut = 0;
        foreach (var pin in new[] { 1e-6, 1e-4, 1e-2, 0.1, 1, 10, 100 })
        {
            double gain = SoaModel.SaturatedGain(Soa, pin);
            double output = SoaModel.OutputPowerMw(Soa, pin);
            gain.ShouldBeLessThan(previousGain);
            output.ShouldBeGreaterThan(previousOut);
            previousGain = gain;
            previousOut = output;
        }
        // Very deep saturation tends to transparency (G → 1).
        SoaModel.SaturatedGain(Soa, 1e5).ShouldBeLessThan(1.01);
    }

    [Fact]
    public void ZeroLevel_IsAmplifiedLikeTheOneLevel()
    {
        // Gain alone does not restore logic levels: a weak "0" gets more gain than a strong "1",
        // so the extinction ratio shrinks rather than grows.
        double one = 0.5, zero = 0.05;
        double erIn = one / zero;
        double erOut = SoaModel.OutputPowerMw(Soa, one) / SoaModel.OutputPowerMw(Soa, zero);
        SoaModel.OutputPowerMw(Soa, zero).ShouldBeGreaterThan(zero);
        erOut.ShouldBeLessThan(erIn);
    }

    [Fact]
    public void Ase_MatchesClosedForm()
    {
        const double h = 6.62607015e-34, c = 299792458.0;
        double nu = c / 1550e-9;
        double nf = Math.Pow(10, 0.7);
        double nsp = (nf * 100 - 1) / (2 * (100 - 1)); // exact n_sp from NF = (1 + 2·n_sp·(G − 1))/G
        double expectedMw = nsp * h * nu * (100 - 1) * 12.5e9 * 2 * 1e3;
        SoaModel.AsePowerMw(Soa, 100, 12.5e9).ShouldBe(expectedMw, expectedMw * 1e-12);
        SoaModel.AsePowerMw(Soa, 100, 12.5e9, 1).ShouldBe(expectedMw / 2, expectedMw * 1e-12);
        SoaModel.AsePowerMw(Soa, 1, 12.5e9).ShouldBe(0);
        // High-gain limit: n_sp → NF/2.
        double highGain = SoaModel.AsePowerMw(Soa, 1e6, 12.5e9) / (h * nu * (1e6 - 1) * 12.5e9 * 2 * 1e3);
        highGain.ShouldBe(nf / 2, 1e-5);
    }

    [Theory]
    [InlineData(3.0, 10, 7, 1550, "generic", "s")]
    [InlineData(20, 10, 2.9, 1550, "generic", "s")]
    [InlineData(20, 10, 3.0, 1550, "generic", "s")]
    [InlineData(20, double.NaN, 7, 1550, "generic", "s")]
    [InlineData(20, 10, 7, 0, "generic", "s")]
    [InlineData(20, 10, 7, 1550, "measured", "s")]
    [InlineData(20, 10, 7, 1550, "generic", " ")]
    public void InvalidDescriptions_AreRejected(double g0, double psat, double nf, double wl, string provenance, string source)
    {
        Should.Throw<ArgumentException>(() => new SoaDescription(g0, psat, nf, wl, provenance, source));
    }

    [Fact]
    public void InvalidInputs_AreRejected()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => SoaModel.SaturatedGain(Soa, -1));
        Should.Throw<ArgumentOutOfRangeException>(() => SoaModel.SaturatedGain(Soa, double.NaN));
        Should.Throw<ArgumentOutOfRangeException>(() => SoaModel.AsePowerMw(Soa, 0.5, 1e9));
        Should.Throw<ArgumentOutOfRangeException>(() => SoaModel.AsePowerMw(Soa, 10, 0));
        Should.Throw<ArgumentOutOfRangeException>(() => SoaModel.AsePowerMw(Soa, 10, 1e9, 3));
    }

    [Fact]
    public void Generic_IsLabelledGenericWithASource()
    {
        SoaModel.Generic.Provenance.ShouldBe("generic");
        SoaModel.Generic.Source.ShouldNotBeNullOrWhiteSpace();
        SoaModel.Generic.MaxFieldGain.ShouldBe(10, 1e-12);
    }
}
