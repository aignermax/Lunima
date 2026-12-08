using System.Numerics;
using CAP_Core.LightCalculation.AbsolutePower;
using Shouldly;
using Xunit;

namespace UnitTests.LightCalculation.AbsolutePower;

/// <summary>Per-source √P field scaling that turns normalized fields into absolute ones.</summary>
public class AbsoluteFieldScalingTests
{
    [Fact]
    public void AmplitudeScale_IsSquareRootOfLaserPower()
    {
        AbsoluteFieldScaling.AmplitudeScale(4.0).ShouldBe(2.0, 1e-15);
        AbsoluteFieldScaling.AmplitudeScale(1.0).ShouldBe(1.0);
        Should.Throw<ArgumentOutOfRangeException>(() => AbsoluteFieldScaling.AmplitudeScale(-1));
    }

    [Fact]
    public void UniformAmplitudeScale_EqualPowersShareOneFactor()
    {
        AbsoluteFieldScaling.UniformAmplitudeScale(new[] { 2.0, 2.0, 2.0 })!.Value.ShouldBe(Math.Sqrt(2), 1e-15);
    }

    [Fact]
    public void UniformAmplitudeScale_MixedPowersNeedTheirOwnPropagation()
    {
        AbsoluteFieldScaling.UniformAmplitudeScale(new[] { 2.0, 1.0 }).ShouldBeNull();
    }

    [Fact]
    public void UniformAmplitudeScale_NoSources_IsTheDefaultLaser()
    {
        AbsoluteFieldScaling.UniformAmplitudeScale(Array.Empty<double>()).ShouldBe(1.0);
    }

    [Fact]
    public void Scale_MultipliesTheFieldSoPowerScalesWithTheSquare()
    {
        var pin = Guid.NewGuid();
        var fields = new Dictionary<Guid, Complex> { [pin] = new Complex(0.3, 0.4) };

        var scaled = AbsoluteFieldScaling.Scale(fields, Math.Sqrt(3.0));

        AbsoluteFieldScaling.PowerAt(scaled, pin).Milliwatts.ShouldBe(3.0 * 0.25, 1e-12);
        scaled[pin].Phase.ShouldBe(fields[pin].Phase, 1e-12);
    }

    [Fact]
    public void PowerAt_MissingFlow_IsZero()
    {
        AbsoluteFieldScaling.PowerAt(new Dictionary<Guid, Complex>(), Guid.NewGuid()).Milliwatts.ShouldBe(0);
    }
}
