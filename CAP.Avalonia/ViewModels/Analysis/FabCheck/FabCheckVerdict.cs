using System.Globalization;
using CAP.Avalonia.Services.Localization;
using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;

namespace CAP.Avalonia.ViewModels.Analysis.FabCheck;

/// <summary>
/// The cascade check's answer in plain language, computed from the unchanged core report:
/// whether 0 and 1 stay distinguishable, after how many gates they stop being so, and where
/// the worst (or tightest) output sits relative to its threshold.
/// </summary>
/// <param name="Passed">True when no evaluated combination misreads any gate output.</param>
/// <param name="Headline">One-line answer, e.g. "Fails after the first gate".</param>
/// <param name="Detail">How many outputs fail and what happens at the weakest one.</param>
/// <param name="Coverage">Evaluated input combinations and checked gate outputs.</param>
public sealed record FabCheckVerdict(bool Passed, string Headline, string Detail, string Coverage)
{
    private const string Prefix = "FabCheck.Verdict.";

    /// <summary>Builds the localized verdict for <paramref name="report"/>.</summary>
    public static FabCheckVerdict From(PassiveLogicReport report)
    {
        var weakest = report.Outputs.First(o => o.Pin == report.WeakestOutput);
        var critical = CriticalLevel.Of(weakest);
        var where = new object[] { FabCheckPresentation.Label(weakest.Pin), weakest.Depth.Value, Decibels(critical.MarginDb) };
        var coverage = Format("Coverage", report.EvaluatedCombinations.Value, report.PossibleCombinations.Value,
            Text(report.Exhaustive ? "Exhaustive" : "Partial"), report.Outputs.Length);
        if (report.FirstFailureDepth is not { } failure)
            return new(true, PassHeadline(report), Format(critical.IsOne ? "TightestOne" : "TightestZero", where), coverage);

        var failing = report.Outputs.Count(o => o.Samples.Any(s => s.Failed));
        var headline = failure.Value == 1 ? Text("FailFirst") : Format("FailAfter", failure.Value);
        var detail = Format("FailCount", failing, report.Outputs.Length) + Environment.NewLine
            + Format(critical.IsOne ? "WorstOne" : "WorstZero", where);
        return new(false, headline, detail, coverage);
    }

    /// <summary>A margin's distance from the threshold, without sign, for sentences that say above/below.</summary>
    internal static string Decibels(double marginDb) => double.IsInfinity(marginDb)
        ? "∞"
        : Math.Abs(marginDb).ToString("0.0", CultureInfo.CurrentCulture);

    private static string PassHeadline(PassiveLogicReport report)
    {
        var depth = report.Outputs.Max(o => o.Depth.Value);
        return report.Exhaustive
            ? Format("Pass", report.EvaluatedCombinations.Value, depth)
            : Format("PassPartial", report.EvaluatedCombinations.Value, report.PossibleCombinations.Value, depth);
    }

    private static string Text(string key) => LocalizationService.Instance.Translate(Prefix + key);

    private static string Format(string key, params object[] values) =>
        string.Format(CultureInfo.CurrentCulture, Text(key), values);
}
