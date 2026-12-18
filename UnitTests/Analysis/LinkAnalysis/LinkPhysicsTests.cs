using CAP_Core.Analysis.EyeDiagram;
using CAP_Core.Analysis.LinkAnalysis;
using CAP_Core.LightCalculation.Photodetection;
using Shouldly;
using Xunit;

namespace UnitTests.Analysis.LinkAnalysis;

/// <summary>
/// Hand-computed references for the link physics: Q from BER (inverse of ½·erfc(Q/√2)),
/// the closed-form required mark power on the receiver noise budget, and energy per bit.
/// </summary>
public class LinkPhysicsTests
{
    private const double BitRate = 25e9;
    private const double Bandwidth = 0.75 * BitRate;

    /// <summary>Ideal 1 A/W receiver without dark current, so only shot, thermal and RIN noise remain.</summary>
    private static readonly PhotodetectorDescription IdealDetector =
        new(1, 0, -20, BitRate, 1e-12, 1550, "custom", "test receiver");

    [Theory]
    [InlineData(1e-3, 3.0902323061678136)]
    [InlineData(1e-9, 5.997807015007687)]
    [InlineData(1e-12, 7.034483825301131)]
    public void QFactorFromBer_MatchesInverseErfcReference(double ber, double expectedQ)
    {
        QFactorFromBer.Solve(ber).ShouldBe(expectedQ, 1e-5);
    }

    [Theory]
    [InlineData(1e-3)]
    [InlineData(1e-12)]
    [InlineData(1e-20)]
    public void QFactorFromBer_RoundTripsThroughTheBerEstimateRelation(double ber)
    {
        QFactorFromBer.BerAt(QFactorFromBer.Solve(ber)).ShouldBe(ber, ber * 1e-6);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.5)]
    [InlineData(double.NaN)]
    public void QFactorFromBer_RejectsNonPhysicalBer(double ber)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => QFactorFromBer.Solve(ber));
    }

    /// <summary>
    /// Thermal + shot only, 50 Ω at 300 K, B = 18.75 GHz: σ_th = √(4kTB/R) = 2.4926 µA,
    /// a = 2qB = 6.0082 nA; Q = 7.0345 → I = 2Qσ_th + Q²a = 35.365 µA → −14.514 dBm at 1 A/W.
    /// </summary>
    [Fact]
    public void RequiredReceivedPower_ThermalAndShot_MatchesHandComputedSensitivity()
    {
        var noise = new NoiseModel { Detector = IdealDetector, BandwidthHz = Bandwidth, RinDbPerHz = double.NegativeInfinity };

        var watts = RequiredReceivedPower.MarkPowerWatts(7.034483825301131, noise);

        watts.ShouldBe(3.536523754529072e-5, 1e-9);
    }

    /// <summary>RIN −130 dB/Hz: r = 10^-13·B = 1.875e-3, I = (2Qσ₀ + Q²a)/(1 − Q²r) = 38.98 µA (dark 6 nA included).</summary>
    [Fact]
    public void RequiredReceivedPower_WithRin_MatchesHandComputedSensitivity()
    {
        var detector = new PhotodetectorDescription(1, 6, -20, BitRate, 1e-12, 1550, "custom", "test receiver");
        var noise = new NoiseModel { Detector = detector, BandwidthHz = Bandwidth, RinDbPerHz = -130 };

        RequiredReceivedPower.MarkPowerWatts(7.034483825301131, noise).ShouldBe(3.898220278443269e-5, 1e-9);
        RequiredReceivedPower.RinLimitedQ(noise).ShouldBe(23.09401076758503, 1e-9);
    }

    [Theory]
    [InlineData(-145)]
    [InlineData(-130)]
    [InlineData(double.NegativeInfinity)]
    public void RequiredReceivedPower_ReachesExactlyTheTargetQOnTheNoiseBudget(double rin)
    {
        var noise = new NoiseModel { Detector = PhotodetectorResolver.Generic, BandwidthHz = Bandwidth, RinDbPerHz = rin };
        var targetQ = QFactorFromBer.Solve(1e-12);

        var budget = ReceiverNoiseBudget.Calculate(RequiredReceivedPower.MarkPowerWatts(targetQ, noise), noise);

        budget.QFactor.ShouldBe(targetQ, 1e-9);
        budget.Ber.ShouldBe(1e-12, 1e-17);
    }

    [Fact]
    public void RequiredReceivedPower_IsUnreachableWhenRinCapsQBelowTheTarget()
    {
        var noise = new NoiseModel { Detector = IdealDetector, BandwidthHz = Bandwidth, RinDbPerHz = -100 };

        RequiredReceivedPower.RinLimitedQ(noise).ShouldBeLessThan(7);
        RequiredReceivedPower.MarkPowerWatts(7, noise).ShouldBe(double.PositiveInfinity);
    }

    /// <summary>2 mW at 10 % → 20 mW / 25 Gb/s = 0.8 pJ; 1 pJ modulator; 20 mW / 25 Gb/s = 0.8 pJ → 2.6 pJ/bit.</summary>
    [Fact]
    public void EnergyPerBit_SumsLaserModulatorAndReceiverContributions()
    {
        var energy = LinkEnergyBudget.Calculate(2e-3, new LinkAssumptions());

        energy.LaserJoulesPerBit.ShouldBe(0.8e-12, 1e-18);
        energy.ModulatorJoulesPerBit.ShouldBe(1e-12, 1e-18);
        energy.ReceiverJoulesPerBit.ShouldBe(0.8e-12, 1e-18);
        energy.TotalPicojoulesPerBit.ShouldBe(2.6, 1e-9);
        energy.Source.ShouldBe("generic");
    }

    [Fact]
    public void EnergyPerBit_ScalesInverselyWithBitRateForPowerTerms()
    {
        var energy = LinkEnergyBudget.Calculate(1e-3, new LinkAssumptions(BitRateHz: 10e9,
            LaserWallPlugEfficiency: 0.2, ModulatorDriveEnergyPerBitJoules: 0.5e-12, ReceiverPowerWatts: 10e-3));

        // 1 mW / 0.2 = 5 mW → 0.5 pJ; 0.5 pJ; 10 mW / 10 Gb/s = 1 pJ → 2 pJ/bit.
        energy.TotalPicojoulesPerBit.ShouldBe(2.0, 1e-9);
    }

    [Theory]
    [InlineData(0, 1e-12, 0.1)]
    [InlineData(25e9, 0.5, 0.1)]
    [InlineData(25e9, 1e-12, 0)]
    [InlineData(25e9, 1e-12, 1.5)]
    public void Assumptions_RejectNonPhysicalValues(double bitRate, double ber, double efficiency)
    {
        var assumptions = new LinkAssumptions(BitRateHz: bitRate, TargetBer: ber, LaserWallPlugEfficiency: efficiency);

        Should.Throw<ArgumentOutOfRangeException>(assumptions.Validate);
    }

    [Fact]
    public void LaserDatasheet_ConvertsLinewidthFromNanometersToHertz()
    {
        // Δν = c·Δλ/λ² = 2.998e8 · 1e-12 / (1.55e-6)² ≈ 124.8 MHz for 1 pm at 1550 nm.
        var laser = LaserDatasheet.FromLinewidthNm("laser", 1550, 1, -145, 0.001);

        laser.LinewidthHz.ShouldBe(2.998e8 * 1e-12 / (1.55e-6 * 1.55e-6), 1);
    }
}
