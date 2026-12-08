using System.Globalization;
using CAP_Core.LightCalculation.AbsolutePower;
using Shouldly;
using Xunit;

namespace UnitTests.LightCalculation.AbsolutePower;

/// <summary>Unit conversions and validation of the absolute <see cref="OpticalPower"/> value type.</summary>
public class OpticalPowerTests
{
    private const double ThreeDecibelLossFactor = 0.50118723362727224; // 10^(−0.3)

    [Fact]
    public void OneMilliwatt_IsZeroDbm()
    {
        OpticalPower.FromMilliwatts(1.0).Dbm.ShouldBe(0.0, 1e-12);
        OpticalPower.DefaultLaserMilliwatts.ShouldBe(1.0);
    }

    [Theory]
    [InlineData(10.0, 10.0)]
    [InlineData(0.1, -10.0)]
    [InlineData(ThreeDecibelLossFactor, -3.0)]
    public void Dbm_IsTenLog10OfMilliwatts(double milliwatts, double expectedDbm)
    {
        OpticalPower.FromMilliwatts(milliwatts).Dbm.ShouldBe(expectedDbm, 1e-9);
    }

    [Fact]
    public void FromDbm_InvertsDbm()
    {
        OpticalPower.FromDbm(-3.0).Milliwatts.ShouldBe(ThreeDecibelLossFactor, 1e-12);
        OpticalPower.FromDbm(OpticalPower.FromMilliwatts(2.5).Dbm).Milliwatts.ShouldBe(2.5, 1e-12);
    }

    [Fact]
    public void ZeroPower_IsMinusInfinityDbm_AndBack()
    {
        double.IsNegativeInfinity(OpticalPower.FromMilliwatts(0).Dbm).ShouldBeTrue();
        OpticalPower.FromDbm(double.NegativeInfinity).Milliwatts.ShouldBe(0);
    }

    [Theory]
    [InlineData(-0.001)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void FromMilliwatts_RejectsUnphysicalValues(double milliwatts)
    {
        OpticalPower.IsValidMilliwatts(milliwatts).ShouldBeFalse();
        Should.Throw<ArgumentOutOfRangeException>(() => OpticalPower.FromMilliwatts(milliwatts));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void FromDbm_RejectsUndefinedLevels(double dbm)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => OpticalPower.FromDbm(dbm));
    }

    [Fact]
    public void FromDbm_RejectsOverflow()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => OpticalPower.FromDbm(double.MaxValue));
    }

    [Fact]
    public void ToString_NamesBothUnits_IndependentOfCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            OpticalPower.FromMilliwatts(ThreeDecibelLossFactor).ToString().ShouldBe("0.501 mW (-3.00 dBm)");
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }
}
