using CAP_Core.LightCalculation.Amplification;
using Shouldly;
using Xunit;

namespace UnitTests.LightCalculation.Amplification;

/// <summary>Validation of the persisted amplifier description (linear small-signal gain only).</summary>
public class SoaDescriptionTests
{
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
    public void MaxFieldGain_IsTheSquareRootOfTheSmallSignalPowerGain()
    {
        var soa = new SoaDescription(20, 10, 7, 1550, "generic", "Test amplifier");
        soa.SmallSignalGainLinear.ShouldBe(100, 1e-9);
        soa.MaxFieldGain.ShouldBe(10, 1e-9);
    }
}
