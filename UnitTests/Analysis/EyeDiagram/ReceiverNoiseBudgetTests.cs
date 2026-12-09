using CAP_Core.Analysis.EyeDiagram;
using CAP_Core.LightCalculation.Photodetection;
using CAP_Core.LightCalculation.TimeDomainSimulation;
using Shouldly;
using Xunit;

namespace UnitTests.Analysis.EyeDiagram;

public class ReceiverNoiseBudgetTests
{
    [Fact]
    public void ZeroDbmMatchesHandCalculationAndDiffersFromNormalizedInput()
    {
        var noise = new NoiseModel { Detector = PhotodetectorResolver.Generic, BandwidthHz = 7.5e9 };
        var source = new TransientSource(Guid.NewGuid(), 1, 1);
        double watts = source.AmplitudeSqrtWatts * source.AmplitudeSqrtWatts;
        watts.ShouldBe(0.001, 1e-18);
        double shotVariance = 2 * 1.602176634e-19 * 0.001 * 7.5e9;
        double thermalVariance = 4 * 1.380649e-23 * 300 * 7.5e9 / 50;
        double darkVariance = 2 * 1.602176634e-19 * 6e-9 * 7.5e9;
        double rinVariance = Math.Pow(10, -14.5) * 1e-6 * 7.5e9;
        double sigma1 = Math.Sqrt(shotVariance + thermalVariance + darkVariance + rinVariance);
        double sigma0 = Math.Sqrt(thermalVariance + darkVariance);
        var budget = ReceiverNoiseBudget.Calculate(watts, noise);
        budget.QFactor.ShouldBe(0.001 / (sigma1 + sigma0), 1e-10);
        budget.Snr.ShouldBe(1e-6 / (sigma1 * sigma1), 1e-8);
        budget.Mark.DarkCurrentAmpere.ShouldBe(Math.Sqrt(darkVariance), 1e-18);
        ReceiverNoiseBudget.Calculate(1, noise).QFactor.ShouldBeGreaterThan(budget.QFactor * 1.2);
        var trace = Enumerable.Range(0, 100).Select(i => i % 2 == 0 ? 0 : watts).ToArray();
        BerEstimator.Estimate(trace, 1, 1, watts / 2, noise, 1, 0).QFactor
            .ShouldBe(budget.QFactor, 1e-10);
    }

    [Fact]
    public void ThermalLimitedQScalesLinearlyWithPower()
    {
        var noise = new NoiseModel { ResponsivityAPerW = 1, RinDbPerHz = double.NegativeInfinity };
        var low = ReceiverNoiseBudget.Calculate(1e-12, noise);
        var high = ReceiverNoiseBudget.Calculate(4e-12, noise);
        (high.QFactor / low.QFactor).ShouldBe(4, 1e-8);
    }

    [Fact]
    public void ShotLimitedQScalesWithSquareRootOfPower()
    {
        var noise = new NoiseModel { ResponsivityAPerW = 1, TemperatureKelvin = 0,
            RinDbPerHz = double.NegativeInfinity };
        var low = ReceiverNoiseBudget.Calculate(1e-6, noise);
        var high = ReceiverNoiseBudget.Calculate(4e-6, noise);
        (high.QFactor / low.QFactor).ShouldBe(2, 1e-12);
    }

    [Theory]
    [InlineData(0, 0.5)]
    [InlineData(1, 0.15865525393145707)]
    [InlineData(3, 0.0013498980316300957)]
    [InlineData(6, 9.865876450376946e-10)]
    [InlineData(10, 7.619853024160593e-24)]
    public void BerMatchesIndependentGaussianTail(double q, double expected)
    {
        (Math.Abs(0.5 * BerEstimator.Erfc(q / Math.Sqrt(2)) - expected) / expected)
            .ShouldBeLessThan(1e-6);
    }

    [Fact]
    public void DarkPortHasZeroSnrAndRandomGuessBer()
    {
        var result = ReceiverNoiseBudget.Calculate(0, new NoiseModel { Detector = PhotodetectorResolver.Generic });
        result.Snr.ShouldBe(0);
        result.QFactor.ShouldBe(0);
        result.Ber.ShouldBe(0.5);
        result.Space.DarkCurrentAmpere.ShouldBeGreaterThan(0);
    }
}
