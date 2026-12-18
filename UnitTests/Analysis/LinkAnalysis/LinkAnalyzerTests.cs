using CAP_Core.Analysis.LinkAnalysis;
using CAP_Core.Analysis.PowerBudget;
using CAP_Core.LightCalculation.Photodetection;
using Shouldly;
using Xunit;

namespace UnitTests.Analysis.LinkAnalysis;

/// <summary>
/// The link verdict combines the simulated received power with the noise budget, the
/// target-BER sensitivity, the required launch power and the energy per bit.
/// </summary>
public class LinkAnalyzerTests
{
    private const string Receiver = "rx_pd";
    private const string Source = "tx_laser.fiber";
    private const double LaunchDbm = 3.0103; // 2 mW

    /// <summary>
    /// Ideal receiver without dark current and without RIN; unless a test sets one, the extinction
    /// ratio is infinite (zero space level): required mark power −14.514 dBm (see LinkPhysicsTests).
    /// </summary>
    private static readonly PhotodetectorDescription Detector =
        new(1, 0, -20, 25e9, 1e-12, 1550, "custom", "test receiver");

    private const double RequiredReceivedDbm = -14.514234204526641;

    [Fact]
    public void Analyze_ComputesMarginsRequiredLaunchAndEnergyFromHandValues()
    {
        // 2 mW launch, 0.1 mW (-10 dBm) received: 13.01 dB link loss.
        var report = LinkAnalyzer.Analyze(Input(receivedWatts: 1e-4));

        var row = report.Receivers.ShouldHaveSingleItem();
        row.LaunchPowerDbm.ShouldBe(LaunchDbm, 1e-4);
        row.ReceivedPowerDbm!.Value.ShouldBe(-10, 1e-9);
        row.LinkLossDb!.Value.ShouldBe(13.0103, 1e-4);
        row.SensitivityMarginDb!.Value.ShouldBe(10, 1e-9);
        row.RequiredReceivedPowerDbm!.Value.ShouldBe(RequiredReceivedDbm, 1e-6);
        row.TargetBerMarginDb!.Value.ShouldBe(-10 - RequiredReceivedDbm, 1e-6);
        row.RequiredLaunchPowerDbm!.Value.ShouldBe(RequiredReceivedDbm + 13.0103, 1e-4);
        row.Energy.TotalPicojoulesPerBit.ShouldBe(2.6, 1e-3);
        row.Paths.ShouldHaveSingleItem().Detector.ShouldBe(Receiver);
        row.Status.ShouldBe(LinkAnalyzer.PassStatus);
        report.TargetQFactor.ShouldBe(7.0345, 1e-4);
        report.QFactorIsAboveTarget().ShouldBeTrue();
        report.Passes.ShouldBeTrue();
    }

    [Fact]
    public void Analyze_FailsWhenTheTargetBerMarginIsBelowTheRequiredHeadroom()
    {
        // -13 dBm is 1.5 dB above the -14.51 dBm sensitivity: closes, but without the 3 dB margin.
        var report = LinkAnalyzer.Analyze(Input(receivedWatts: Math.Pow(10, -13 / 10.0) / 1000));

        report.Receivers[0].TargetBerMarginDb!.Value.ShouldBe(1.514, 1e-3);
        report.Receivers[0].Ber.ShouldBeLessThan(1e-12);
        report.Status.ShouldBe(LinkAnalyzer.FailStatus);
    }

    [Fact]
    public void Analyze_DarkReceiverHasNoPowerValuesAndFails()
    {
        var report = LinkAnalyzer.Analyze(Input(receivedWatts: 0));

        var row = report.Receivers[0];
        row.ReceivedPowerDbm.ShouldBeNull();
        row.LinkLossDb.ShouldBeNull();
        row.RequiredLaunchPowerDbm.ShouldBeNull();
        row.Ber.ShouldBe(0.5);
        report.SummaryBer.ShouldBe(0.5);
        report.Passes.ShouldBeFalse();
    }

    [Fact]
    public void Analyze_RinLimitedReceiverHasNoRequiredLaunchPower()
    {
        var report = LinkAnalyzer.Analyze(Input(receivedWatts: 1e-3, rin: -100));

        report.Receivers[0].RequiredReceivedPowerDbm.ShouldBeNull();
        report.Receivers[0].RequiredLaunchPowerDbm.ShouldBeNull();
        report.Passes.ShouldBeFalse();
    }

    [Fact]
    public void Analyze_WorseEyeResultAtTheSameBitRateDominatesTheSummary()
    {
        var report = LinkAnalyzer.Analyze(Input(receivedWatts: 1e-4) with { Eye = new MeasuredEye(4, 3e-5, 25e9) });

        report.SummaryBer.ShouldBe(3e-5);
        report.Eye.ShouldNotBeNull();
        report.Passes.ShouldBeFalse("a transient eye worse than the target BER must fail the link");
    }

    [Fact]
    public void Analyze_IgnoresAnEyeResultAtAnotherBitRate()
    {
        var report = LinkAnalyzer.Analyze(Input(receivedWatts: 1e-4) with { Eye = new MeasuredEye(4, 3e-5, 10e9) });

        report.Eye.ShouldBeNull();
        report.Warnings.ShouldContain(w => w.Contains("different bit rate"));
        report.Passes.ShouldBeTrue();
    }

    [Fact]
    public void Analyze_WithoutReceiversCannotPass()
    {
        var report = LinkAnalyzer.Analyze(Input(receivedWatts: 1e-4) with { Receivers = [] });

        report.WeakestReceiver.ShouldBeNull();
        report.Passes.ShouldBeFalse();
    }

    [Fact]
    public void Analyze_WeakestReceiverIsTheOneWithTheSmallestTargetMargin()
    {
        var input = Input(receivedWatts: 1e-4);
        input = input with
        {
            Receivers = [.. input.Receivers, new LinkReceiverInput("rx_weak", Detector, 1e-5, double.NegativeInfinity)],
        };

        var report = LinkAnalyzer.Analyze(input);

        report.WeakestReceiver!.Receiver.ShouldBe("rx_weak");
        // No simple path reaches rx_weak: its launch falls back to all sources.
        report.WeakestReceiver.LaunchPowerDbm.ShouldBe(LaunchDbm, 1e-4);
    }

    /// <summary>
    /// Default 6 dB extinction ratio, same ideal receiver: the required mark power rises to
    /// −13.233 dBm, 1.281 dB above the ideal zero-space level (see FiniteExtinctionReceiverTests).
    /// </summary>
    [Fact]
    public void Analyze_DefaultExtinctionRatio_RaisesTheRequiredPowerByItsPenalty()
    {
        var report = LinkAnalyzer.Analyze(Input(receivedWatts: 1e-4, extinctionRatioDb: LinkAssumptions.DefaultExtinctionRatioDb));

        var row = report.Receivers[0];
        row.RequiredReceivedPowerDbm!.Value.ShouldBe(-13.233256830171484, 1e-6);
        row.ExtinctionPenaltyDb!.Value.ShouldBe(1.2809773743551567, 1e-6);
        row.TargetBerMarginDb!.Value.ShouldBe(3.233256830171484, 1e-6);
        report.Assumptions.ExtinctionRatioSource.ShouldBe("generic");
        report.Warnings.ShouldContain(w => w.Contains("extinction ratio (6 dB"));
        report.Warnings.ShouldContain(w => w.Contains("Johnson noise"));
        report.Warnings.ShouldContain(w => w.Contains("assumed driver"));
        report.Warnings.ShouldContain(w => w.Contains("per receiver"));
    }

    [Fact]
    public void Analyze_HugeQ_ReportsTheBerFloorInsteadOfZero()
    {
        var report = LinkAnalyzer.Analyze(Input(receivedWatts: 1));

        report.Receivers[0].Ber.ShouldBe(FiniteExtinctionReceiver.BerFloor);
        report.SummaryBer.ShouldBeGreaterThan(0);
    }

    private static LinkAnalysisInput Input(double receivedWatts, double rin = double.NegativeInfinity,
        double extinctionRatioDb = double.PositiveInfinity)
    {
        var path = new PowerBudgetPath("path-1", Source, Receiver, 1550, LaunchDbm, 13.0103, LaunchDbm - 13.0103,
            Detector, 10, "pass", Array.Empty<PowerBudgetLoss>());
        var budget = new PowerBudgetReport(3, 1e-8, [path], path, Array.Empty<string>(), Array.Empty<PowerBudgetLink>());
        var laser = new LaserDatasheet(Source, 1550, 2, -145, 0);
        return new LinkAnalysisInput([laser], [new LinkReceiverInput(Receiver, Detector, receivedWatts, rin)],
            budget, new LinkAssumptions(ExtinctionRatioDb: extinctionRatioDb));
    }
}

internal static class LinkReportTestExtensions
{
    internal static bool QFactorIsAboveTarget(this LinkAnalysisReport report) =>
        report.WeakestReceiver!.QFactor > report.TargetQFactor;
}
