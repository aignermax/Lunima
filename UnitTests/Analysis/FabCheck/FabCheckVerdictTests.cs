using System.Globalization;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Analysis.FabCheck;
using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;
using Shouldly;
using Xunit;
using static UnitTests.Analysis.LogicAnalysis.PassiveLogicReport.PassiveLogicReportTests;

namespace UnitTests.Analysis.FabCheck;

/// <summary>The plain-language verdict against analytically known passive chains.</summary>
public sealed class FabCheckVerdictTests
{
    public FabCheckVerdictTests() => LocalizationService.Instance.SetLanguage("en");

    [Fact]
    public async Task ChainThatLosesTheOneNamesFirstFailureAndWeakestOne()
    {
        var a = Gate("A", 0.5); var b = Gate("B", 0.5); var c = Gate("C", 0.5);
        var report = await Run(PassiveLogicReportSnapshot.Capture([a, b, c], [Wire(a, b), Wire(b, c)], 1550));

        var verdict = VerdictOf(report);

        verdict.Passed.ShouldBeFalse();
        verdict.Headline.ShouldBe("Fails after 2 gates in series");
        verdict.Detail.ShouldBe("2 of 3 gate outputs can no longer tell 0 from 1." + Environment.NewLine +
            "Worst case: at C.Y (depth 3) a logical 1 arrives 3.8 dB below the threshold, so it reads as 0.");
        verdict.Coverage.ShouldBe("2 of 2 input combinations checked (complete, limit 64) · 3 gate outputs");
    }

    [Fact]
    public async Task ThresholdAboveTheFirstGatesOneFailsAfterTheFirstGate()
    {
        var report = await Run(PassiveLogicReportSnapshot.Capture([Gate("G", 0.5)], [], 1550), reference: 2);

        var verdict = VerdictOf(report);

        verdict.Passed.ShouldBeFalse();
        verdict.Headline.ShouldBe("Fails after the first gate");
        verdict.Detail.ShouldEndWith("a logical 1 arrives 0.8 dB below the threshold, so it reads as 0.");
    }

    [Fact]
    public async Task LeakyZeroIsReportedAsZeroReadAsOne()
    {
        var report = await Run(PassiveLogicReportSnapshot.Capture([Gate("G", 1)], [], 1550), zero: 0.7);

        var verdict = VerdictOf(report);

        verdict.Passed.ShouldBeFalse();
        verdict.Detail.ShouldEndWith("at G.Y (depth 1) a logical 0 arrives 2.1 dB above the threshold, so it reads as 1.");
    }

    [Fact]
    public async Task PassingDesignNamesDepthCoverageAndTightestOutput()
    {
        var a = Gate("A", 0.8); var b = Gate("B", 0.8);
        var report = await Run(PassiveLogicReportSnapshot.Capture([a, b], [Wire(a, b)], 1550));

        var verdict = VerdictOf(report);

        verdict.Passed.ShouldBeTrue();
        verdict.Headline.ShouldBe("All 2 input combinations stay distinguishable through depth 2");
        verdict.Detail.ShouldBe("Tightest output: B.Y (depth 2), where a logical 1 stays 3.3 dB above the threshold.");
    }

    [Fact]
    public async Task PartialCoverageAndInfiniteMarginStayExplicit()
    {
        var snapshot = PassiveLogicReportSnapshot.Capture([Gate("G", 1)], [], 1550);
        var report = await Run(snapshot, vectors: [snapshot.AllCombinations(2)[0]]);

        var verdict = VerdictOf(report);

        verdict.Passed.ShouldBeTrue();
        verdict.Headline.ShouldBe("The 1 tested of 2 input combinations stay distinguishable through depth 1");
        verdict.Detail.ShouldContain("a logical 0 stays ∞ dB below the threshold");
        verdict.Coverage.ShouldContain("(partial, limit 64)");
    }

    [Fact]
    public async Task VerdictFollowsTheActiveLanguage()
    {
        var report = await Run(PassiveLogicReportSnapshot.Capture([Gate("G", 0.5)], [], 1550), reference: 2);
        try
        {
            LocalizationService.Instance.SetLanguage("de");
            VerdictOf(report).Headline.ShouldBe("Scheitert schon nach dem ersten Gatter");
        }
        finally { LocalizationService.Instance.SetLanguage("en"); }
    }

    /// <summary>Sentences embed numbers in the user's number format; pin it so expectations are locale-free.</summary>
    private static FabCheckVerdict VerdictOf(CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport.PassiveLogicReport report)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try { return FabCheckVerdict.From(report); }
        finally { CultureInfo.CurrentCulture = previous; }
    }
}
