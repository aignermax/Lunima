using System.Collections.Immutable;
using System.Numerics;
using CAP_Core.Analysis.LogicAnalysis;
using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;
using Shouldly;
using static UnitTests.Analysis.LogicAnalysis.PassiveLogicReport.PassiveLogicReportTests;

namespace UnitTests.Analysis.LogicAnalysis.PassiveLogicReport;

/// <summary>Boundary and rejection checks keep incomplete experiments from becoming successful reports.</summary>
public sealed class PassiveLogicReportValidationTests
{
    /// <summary>The threshold belongs to the high class, including when a low bit was expected.</summary>
    [Fact]
    public async Task EqualityPassesOneButFailsZero()
    {
        var snapshot = PassiveLogicReportSnapshot.Capture([Gate("G", 1, 0.5)], [], 1550);
        var launches = snapshot.PrimarySignals.Keys.ToDictionary(p => p,
            _ => new PassiveLogicLaunch(new(Complex.One, "Synthetic off field equal to on field."), new(Complex.One, "Unit on field.")));
        var report = await snapshot.EvaluateAsync(snapshot.AllCombinations(2), launches,
            new Dictionary<LogicPinRef, ReportValue<Complex>>(), new(2, "Synthetic normalized reference, mW."));
        var result = report.Outputs.Single();
        result.Samples.Single(s => s.ExpectedOne).Failed.ShouldBeFalse();
        result.Samples.Single(s => !s.ExpectedOne).Failed.ShouldBeTrue();
        result.Samples.ShouldAllBe(s => s.MarginDb.Value == 0);
    }

    /// <summary>Neither cancellation nor unsupported logic may yield a partial verdict.</summary>
    [Fact]
    public async Task CancellationAndLogicalCyclesNeverPublishReports()
    {
        var a = Gate("A", 0.5); var b = Gate("B", 0.5);
        var snapshot = PassiveLogicReportSnapshot.Capture([a, b], [Wire(a, b), Wire(b, a)], 1550);
        await Should.ThrowAsync<NotSupportedException>(() => Run(snapshot));
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        await Should.ThrowAsync<OperationCanceledException>(() => Run(snapshot, token: stopped.Token));
    }

    /// <summary>Coverage and numeric assumptions must be explicit and internally consistent.</summary>
    [Fact]
    public void InvalidCoverageAndUnlabelledAssumptionsAreRejected()
    {
        var snapshot = PassiveLogicReportSnapshot.Capture([Gate("G", 1)], [], 1550);
        var launches = snapshot.PrimarySignals.Keys.ToDictionary(p => p,
            _ => new PassiveLogicLaunch(new(Complex.Zero, "off"), new(Complex.One, "on")));
        var biases = new Dictionary<LogicPinRef, ReportValue<Complex>>();
        var vectors = snapshot.AllCombinations(2);
        Should.Throw<ArgumentException>(() => snapshot.EvaluateAsync([vectors[0], vectors[0]], launches, biases, new(1, "reference")));
        Should.Throw<ArgumentException>(() => snapshot.EvaluateAsync([], launches, biases, new(1, "reference")));
        Should.Throw<ArgumentException>(() => snapshot.EvaluateAsync([ImmutableDictionary<string, bool>.Empty], launches, biases, new(1, "reference")));
        Should.Throw<ArgumentException>(() => snapshot.EvaluateAsync(vectors, launches, biases, new(1, "")));
        Should.Throw<ArgumentOutOfRangeException>(() => snapshot.EvaluateAsync(vectors, launches, biases, new(0, "reference")));
    }

    /// <summary>A dark expected-high output has no finite logarithmic margin.</summary>
    [Fact]
    public async Task ExactZeroExpectedOneHasNegativeInfiniteMargin()
    {
        var snapshot = PassiveLogicReportSnapshot.Capture([Gate("G", 1)], [], 1550);
        var launches = snapshot.PrimarySignals.Keys.ToDictionary(p => p,
            _ => new PassiveLogicLaunch(new(Complex.Zero, "off"), new(Complex.Zero, "disabled laser")));
        var report = await snapshot.EvaluateAsync(snapshot.AllCombinations(2), launches,
            new Dictionary<LogicPinRef, ReportValue<Complex>>(), new(1, "synthetic reference"));
        report.WeakestMarginDb.Value.ShouldBe(double.NegativeInfinity);
        report.Outputs.Single().One!.MinimumMilliwatts.Value.ShouldBe(0);
        report.Outputs.Single().DominantCause.ShouldBe("unknown/mixed");
    }
}
