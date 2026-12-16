using CAP_Core.Analysis.EyeDiagram;
using CAP_Core.Analysis.LinkAnalysis;
using CAP_Core.LightCalculation.Photodetection;
using Shouldly;
using Xunit;

namespace UnitTests.Analysis.LinkAnalysis;

/// <summary>
/// Finite extinction ratio: the space level P₁/ER carries signal and its own shot/RIN noise,
/// so the required mark power rises against the ideal zero space level. References were
/// solved independently from Q = (I₁ − I₀)/(σ₁ + σ₀) with σ² = 4kTB/R + 2qB(I + I_dark) + RIN·B·I².
/// </summary>
public class FiniteExtinctionReceiverTests
{
    private const double BitRate = 25e9;
    private const double Bandwidth = 0.75 * BitRate;
    private const double TargetQ = 7.034483825301131;
    private const double IdealRequiredWatts = 3.536523754529072e-5;

    private static readonly PhotodetectorDescription IdealDetector =
        new(1, 0, -20, BitRate, 1e-12, 1550, "custom", "test receiver");

    private static NoiseModel Noise(double rin = double.NegativeInfinity, PhotodetectorDescription? detector = null) =>
        new() { Detector = detector ?? IdealDetector, BandwidthHz = Bandwidth, RinDbPerHz = rin };

    /// <summary>
    /// ER 6 dB (×3.981), thermal + shot only: I₁ = 47.498 µA (−13.233 dBm), 1.281 dB above the
    /// ideal 35.365 µA — close to the thermal-limit penalty ER/(ER − 1) = 1.26 dB at fixed mark power.
    /// </summary>
    [Fact]
    public void MarkPower_SixDbExtinction_MatchesHandSolvedSensitivityAndPenalty()
    {
        var watts = FiniteExtinctionReceiver.MarkPowerWatts(TargetQ, Noise(), 6);

        watts.ShouldBe(4.749788995674688e-5, 1e-11);
        (10 * Math.Log10(watts / IdealRequiredWatts)).ShouldBe(1.2809773743551567, 1e-6);
    }

    /// <summary>ER 6 dB, RIN −130 dB/Hz, 6 nA dark current: 58.020 µA.</summary>
    [Fact]
    public void MarkPower_WithRinAndDarkCurrent_MatchesHandSolvedSensitivity()
    {
        var detector = new PhotodetectorDescription(1, 6, -20, BitRate, 1e-12, 1550, "custom", "test receiver");

        FiniteExtinctionReceiver.MarkPowerWatts(TargetQ, Noise(-130, detector), 6)
            .ShouldBe(5.801999091768262e-5, 1e-11);
    }

    [Theory]
    [InlineData(-145)]
    [InlineData(-130)]
    [InlineData(double.NegativeInfinity)]
    public void InfiniteExtinction_ReproducesTheClosedFormIdealReceiver(double rin)
    {
        var noise = Noise(rin, PhotodetectorResolver.Generic);

        var numeric = FiniteExtinctionReceiver.MarkPowerWatts(TargetQ, noise, double.PositiveInfinity);

        numeric.ShouldBe(RequiredReceivedPower.MarkPowerWatts(TargetQ, noise), 1e-12 + 1e-9 * numeric);
        FiniteExtinctionReceiver.QFactor(numeric, noise, double.PositiveInfinity)
            .ShouldBe(ReceiverNoiseBudget.Calculate(numeric, noise).QFactor, 1e-9);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(10)]
    public void SolvedMarkPower_ReachesExactlyTheTargetQ(double extinctionRatioDb)
    {
        var noise = Noise(-140, PhotodetectorResolver.Generic);

        var watts = FiniteExtinctionReceiver.MarkPowerWatts(TargetQ, noise, extinctionRatioDb);

        FiniteExtinctionReceiver.QFactor(watts, noise, extinctionRatioDb).ShouldBe(TargetQ, 1e-9);
    }

    /// <summary>RIN −130 dB/Hz, ER 6 dB: Q∞ = (1 − 1/ER)/((1 + 1/ER)·√(RIN·B)) = 13.821.</summary>
    [Fact]
    public void RinLimitedQ_ShrinksWithFiniteExtinction()
    {
        FiniteExtinctionReceiver.RinLimitedQ(Noise(-130), 6).ShouldBe(13.821303152505752, 1e-9);
        FiniteExtinctionReceiver.MarkPowerWatts(14, Noise(-130), 6).ShouldBe(double.PositiveInfinity);
    }

    [Fact]
    public void Ber_IsFlooredInsteadOfUnderflowingToZero()
    {
        FiniteExtinctionReceiver.Ber(100).ShouldBe(FiniteExtinctionReceiver.BerFloor);
        FiniteExtinctionReceiver.Ber(0).ShouldBe(0.5);
        FiniteExtinctionReceiver.Ber(TargetQ).ShouldBe(1e-12, 1e-17);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(double.NaN)]
    public void Assumptions_RejectNonPositiveExtinctionRatio(double extinctionRatioDb)
    {
        Should.Throw<ArgumentOutOfRangeException>(new LinkAssumptions(ExtinctionRatioDb: extinctionRatioDb).Validate);
    }
}
