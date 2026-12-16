using CAP_Core.Analysis.EyeDiagram;
using CAP_Core.Analysis.PowerBudget;
using CAP_Core.LightCalculation.AbsolutePower;

namespace CAP_Core.Analysis.LinkAnalysis;

/// <summary>
/// Optical interconnect link analysis: for every receiver, combines the simulated received
/// power with the receiver noise budget (Q, BER), the target-BER sensitivity, the required
/// launch power and the energy per bit; the simple-path power budget supplies the itemized
/// losses. Purely analytic — no transient re-runs.
/// </summary>
public static class LinkAnalyzer
{
    /// <summary>Status of a receiver or link that closes with the required margin.</summary>
    public const string PassStatus = "pass";

    /// <summary>Status of a receiver or link that does not close.</summary>
    public const string FailStatus = "fail";

    /// <summary>Relative bit-rate tolerance under which an eye result counts as the same operating point.</summary>
    private const double BitRateMatchTolerance = 1e-6;

    private const double MilliwattsPerWatt = 1000;

    /// <summary>Analyzes all receivers; an input without receivers yields a failing report.</summary>
    public static LinkAnalysisReport Analyze(LinkAnalysisInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        input.Assumptions.Validate();
        var targetQ = QFactorFromBer.Solve(input.Assumptions.TargetBer);
        var warnings = new List<string>(input.Budget.Warnings);
        warnings.AddRange(AssumptionNotes(input.Assumptions));
        var results = new List<LinkReceiverResult>();
        foreach (var receiver in input.Receivers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(AnalyzeReceiver(receiver, input, targetQ));
        }
        if (results.Count == 0) warnings.Add("No optical receiver found; a link needs a photodetector or a listen-only coupler.");
        var weakest = results.MinBy(r => r.TargetBerMarginDb ?? double.NegativeInfinity);
        var eye = UsableEye(input, warnings);
        double summaryBer = Math.Max(weakest?.Ber ?? 0.5, eye?.Ber ?? 0);
        bool passes = results.Count > 0 && results.All(r => r.Status == PassStatus)
            && (eye == null || eye.Ber <= input.Assumptions.TargetBer);
        return new LinkAnalysisReport(input.Assumptions, targetQ, input.Lasers, results, weakest, eye,
            summaryBer, passes ? PassStatus : FailStatus, warnings);
    }

    private static LinkReceiverResult AnalyzeReceiver(LinkReceiverInput receiver, LinkAnalysisInput input, double targetQ)
    {
        var assumptions = input.Assumptions;
        var paths = input.Budget.Paths.Where(path => path.Detector == receiver.Name).ToArray();
        double launchMw = LaunchMilliwatts(paths, input.Lasers);
        var noise = new NoiseModel { Detector = receiver.Detector, BandwidthHz = assumptions.ReceiverBandwidthHz,
            RinDbPerHz = receiver.RinDbPerHz };
        double extinction = assumptions.ExtinctionRatioDb;
        double q = FiniteExtinctionReceiver.QFactor(receiver.ReceivedPowerWatts, noise, extinction);
        double? received = Dbm(receiver.ReceivedPowerWatts);
        double launchDbm = OpticalPower.FromMilliwatts(launchMw).Dbm;
        double? loss = received.HasValue && launchMw > 0 ? launchDbm - received.Value : null;
        double? required = Dbm(FiniteExtinctionReceiver.MarkPowerWatts(targetQ, noise, extinction));
        double? penalty = required - Dbm(RequiredReceivedPower.MarkPowerWatts(targetQ, noise));
        double? berMargin = received - required;
        double? sensitivityMargin = received - receiver.Detector.SensitivityDbm;
        bool passes = berMargin >= assumptions.RequiredMarginDb && sensitivityMargin >= assumptions.RequiredMarginDb;
        return new LinkReceiverResult(receiver.Name, launchDbm, loss, received, receiver.Detector.SensitivityDbm,
            sensitivityMargin, q, FiniteExtinctionReceiver.Ber(q), required, berMargin, required + loss,
            double.IsFinite(receiver.RinDbPerHz) ? receiver.RinDbPerHz : null, receiver.Detector,
            LinkEnergyBudget.Calculate(launchMw / MilliwattsPerWatt, assumptions),
            passes ? PassStatus : FailStatus, paths, penalty);
    }

    private static IEnumerable<string> AssumptionNotes(LinkAssumptions assumptions)
    {
        yield return "Received power is the coherent CW simulation at the current modulator setting, taken as the mark level; " +
            $"the space level is the mark divided by the extinction ratio ({assumptions.ExtinctionRatioDb:0.#} dB, " +
            $"'{assumptions.ExtinctionRatioSource}'), with its own shot and RIN noise; no ISI.";
        yield return "Thermal noise is the Johnson noise of a 50 ohm load at 300 K ('generic'); a real TIA adds input-referred " +
            "noise, so the required received power is optimistic.";
        yield return $"Energy assumptions (wall-plug efficiency, modulator drive energy, receiver power) are labelled " +
            $"'{assumptions.EnergySource}'. The modulator term is an assumed driver per link, charged whether or not the " +
            "path holds a modulator.";
        yield return "Energy per bit is per receiver: each row charges the full launch of the sources reaching it, one " +
            "modulator driver and one receiver; in fan-out designs a shared laser is counted once per receiver.";
    }

    /// <summary>Launch of the sources that reach this receiver; all sources when no simple path is known.</summary>
    private static double LaunchMilliwatts(IReadOnlyList<PowerBudgetPath> paths, IReadOnlyList<LaserDatasheet> lasers)
    {
        if (paths.Count == 0) return lasers.Sum(laser => laser.LaunchPowerMw);
        return paths.GroupBy(path => (path.Source, path.WavelengthNm))
            .Sum(group => OpticalPower.FromDbm(group.First().LaunchPowerDbm).Milliwatts);
    }

    private static MeasuredEye? UsableEye(LinkAnalysisInput input, List<string> warnings)
    {
        var eye = input.Eye;
        if (eye == null) return null;
        double rate = input.Assumptions.BitRateHz;
        if (Math.Abs(eye.BitRateHz - rate) <= BitRateMatchTolerance * rate) return eye;
        warnings.Add("The last eye analysis ran at a different bit rate and is not combined with this link.");
        return null;
    }

    private static double? Dbm(double watts) =>
        double.IsFinite(watts) && watts > 0 ? OpticalPower.FromMilliwatts(watts * MilliwattsPerWatt).Dbm : null;
}
