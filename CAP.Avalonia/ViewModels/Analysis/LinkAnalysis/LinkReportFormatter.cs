using System.Globalization;
using CAP.Avalonia.Services.Localization;
using CAP_Core.Analysis.LinkAnalysis;

namespace CAP.Avalonia.ViewModels.Analysis.LinkAnalysis;

/// <summary>One itemized loss of a simple path feeding a receiver.</summary>
public sealed record LinkLossLine(string Path, string Element, string Kind, string LossDb, string Source);

/// <summary>One contribution to the energy per bit.</summary>
public sealed record LinkEnergyLine(string Label, string PicojoulesPerBit);

/// <summary>Display row of one receiver in the Link tab table.</summary>
public sealed record LinkReceiverRow(string Receiver, string Launch, string Loss, string Received,
    string Sensitivity, string SensitivityMargin, string BerMargin, string Ber, string RequiredLaunch,
    bool IsPass, string Status, IReadOnlyList<LinkLossLine> Breakdown)
{
    /// <summary>True when at least one simple path itemizes this receiver's losses.</summary>
    public bool HasBreakdown => Breakdown.Count > 0;
}

/// <summary>Formats a <see cref="LinkAnalysisReport"/> for the Link tab (invariant numbers, localized labels).</summary>
public static class LinkReportFormatter
{
    private const string Missing = "—";
    private const double BitsPerGigabit = 1e9;
    private const double HertzPerGigahertz = 1e9;
    private const double HertzPerMegahertz = 1e6;
    private const double DecibelsPerDecade = 10;
    private const int LossDecimals = 3;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>One-line verdict: bit rate, BER, Q, margin, pJ/bit and pass/fail.</summary>
    public static string Summary(LinkAnalysisReport report)
    {
        var weakest = report.WeakestReceiver;
        return string.Format(Inv, Text("LinkAnalysis.Summary"),
            Number(report.Assumptions.BitRateHz / BitsPerGigabit, "0.##"), Ber(report.SummaryBer),
            Number(weakest?.QFactor, "F2"), Number(weakest?.TargetBerMarginDb, "+0.0;-0.0"),
            Number(weakest?.Energy.TotalPicojoulesPerBit, "F2"));
    }

    /// <summary>Localized PASS / FAIL label.</summary>
    public static string Verdict(LinkAnalysisReport report) =>
        Text(report.Passes ? "LinkAnalysis.Pass" : "LinkAnalysis.Fail");

    /// <summary>Table rows, one per receiver.</summary>
    public static IReadOnlyList<LinkReceiverRow> Rows(LinkAnalysisReport report) =>
        report.Receivers.Select(row => new LinkReceiverRow(row.Receiver,
            Number(row.LaunchPowerDbm, "F2"), Number(row.LinkLossDb, "F2"), Number(row.ReceivedPowerDbm, "F2"),
            Number(row.SensitivityDbm, "F1"), Number(row.SensitivityMarginDb, "+0.0;-0.0"),
            Number(row.TargetBerMarginDb, "+0.0;-0.0"), Ber(row.Ber), Number(row.RequiredLaunchPowerDbm, "F2"),
            row.Status == LinkAnalyzer.PassStatus,
            Text(row.Status == LinkAnalyzer.PassStatus ? "LinkAnalysis.Pass" : "LinkAnalysis.Fail"),
            row.Paths.SelectMany(path => path.Breakdown.Select(loss => new LinkLossLine(path.Id, loss.Element,
                loss.Kind, Number(WithoutNegativeZero(loss.LossDb, LossDecimals), "F3"), loss.SourceLabel))).ToArray())).ToArray();

    /// <summary>Energy-per-bit contributions of the weakest receiver's link, total last.</summary>
    public static IReadOnlyList<LinkEnergyLine> Energy(LinkAnalysisReport report)
    {
        var energy = report.WeakestReceiver?.Energy;
        if (energy == null) return Array.Empty<LinkEnergyLine>();
        return new[]
        {
            new LinkEnergyLine(Text("LinkAnalysis.EnergyLaser"), Picojoules(energy.LaserJoulesPerBit)),
            new LinkEnergyLine(Text("LinkAnalysis.EnergyModulator"), Picojoules(energy.ModulatorJoulesPerBit)),
            new LinkEnergyLine(Text("LinkAnalysis.EnergyReceiver"), Picojoules(energy.ReceiverJoulesPerBit)),
            new LinkEnergyLine(Text("LinkAnalysis.EnergyTotal"), Picojoules(energy.TotalJoulesPerBit)),
        };
    }

    /// <summary>Required launch power for the target BER plus margin, or why it cannot be reached.</summary>
    public static string RequiredLaunch(LinkAnalysisReport report)
    {
        var weakest = report.WeakestReceiver;
        if (weakest == null) return "";
        if (weakest.RequiredLaunchPowerDbm is not { } required)
            return string.Format(Inv, Text("LinkAnalysis.RequiredUnreachable"), weakest.Receiver);
        return string.Format(Inv, Text("LinkAnalysis.RequiredLaunch"), Ber(report.Assumptions.TargetBer),
            Number(required, "F2"), Number(required + report.Assumptions.RequiredMarginDb, "F2"),
            Number(weakest.LaunchPowerDbm, "F2"));
    }

    /// <summary>Extinction ratio of the run and the sensitivity it costs at the weakest receiver.</summary>
    public static string Extinction(LinkAnalysisReport report)
    {
        var assumptions = report.Assumptions;
        return string.Format(Inv, Text("LinkAnalysis.ExtinctionLine"), Number(assumptions.ExtinctionRatioDb, "0.#"),
            assumptions.ExtinctionRatioSource, Number(report.WeakestReceiver?.ExtinctionPenaltyDb, "F2"));
    }

    /// <summary>One line per laser datasheet: power, RIN, linewidth.</summary>
    public static string Lasers(LinkAnalysisReport report) => string.Join(Environment.NewLine,
        report.Lasers.Select(laser => string.Format(Inv, Text("LinkAnalysis.LaserLine"), laser.Name,
            Number(DecibelsPerDecade * Math.Log10(laser.LaunchPowerMw), "F2"), Number(laser.RinDbPerHz, "F0"),
            Linewidth(laser.LinewidthHz))));

    /// <summary>Transient eye line when an eye result was combined, otherwise empty.</summary>
    public static string Eye(LinkAnalysisReport report) => report.Eye == null ? "" :
        string.Format(Inv, Text("LinkAnalysis.EyeLine"), Number(report.Eye.QFactor, "F2"), Ber(report.Eye.Ber));

    /// <summary>Method and warnings, one per line.</summary>
    public static string Notes(LinkAnalysisReport report) =>
        string.Join(Environment.NewLine, new[] { report.Method }.Concat(report.Warnings));

    private static string Linewidth(double hertz) => hertz <= 0 ? Text("LinkAnalysis.Monochromatic")
        : hertz >= HertzPerGigahertz ? Number(hertz / HertzPerGigahertz, "0.##") + " GHz"
        : Number(hertz / HertzPerMegahertz, "0.##") + " MHz";

    private static string Picojoules(double joules) => Number(joules / LinkEnergyBudget.JoulesPerPicojoule, "F2") + " pJ/bit";

    /// <summary>Rounds and drops the sign of a rounded zero, so a −1e-6 dB element reads 0.000, not −0.000.</summary>
    private static double WithoutNegativeZero(double value, int decimals) => Math.Round(value, decimals) + 0.0;

    private static string Ber(double ber) => ber <= FiniteExtinctionReceiver.BerFloor
        ? "< " + FiniteExtinctionReceiver.BerFloor.ToString("0E+0", Inv)
        : ber.ToString("0.0E+0", Inv);

    private static string Number(double? value, string format) =>
        value is { } v && double.IsFinite(v) ? v.ToString(format, Inv) : Missing;

    private static string Text(string key) => LocalizationService.Instance.Translate(key);
}
