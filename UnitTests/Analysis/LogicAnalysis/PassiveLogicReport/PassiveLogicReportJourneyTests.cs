using System.Collections.Immutable;
using CAP_Core.Analysis;
using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;
using CAP_Core.Components.Core;
using Shouldly;
using UnitTests.Integration;
using Xunit.Abstractions;
using static UnitTests.Analysis.LogicAnalysis.PassiveLogicReport.PassiveLogicReportTests;

namespace UnitTests.Analysis.LogicAnalysis.PassiveLogicReport;

/// <summary>Headless link-model and unchanged shipped-design acceptance journeys.</summary>
public sealed class PassiveLogicReportJourneyTests(ITestOutputHelper output)
{
    /// <summary>Link loss must agree with the existing model and an independent Gaussian calculation.</summary>
    [Fact]
    public async Task TwoChipletsIncludeExistingGaussianLinkLossExactlyOnce()
    {
        var a = Gate("A", 1); var b = Gate("B", 1);
        var left = a.ChildComponents.Single(); var right = b.ChildComponents.Single();
        left.TemplateName = right.TemplateName = "Edge Coupler";
        var link = Wire(a, b);
        var (x, y) = link.StartPin.GetAbsolutePosition();
        var (endX, endY) = link.EndPin.GetAbsolutePosition();
        b.MoveGroup(x - endX + 5, y - endY + 1.5);
        link.IsCrossChipletFacetLink.ShouldBeTrue();
        var expectedPower = Math.Exp(-1) / (1 + Math.Pow(5 * 1.55 / (2 * Math.PI * 1.5 * 1.5), 2));
        var factor = ChipletEdgeCouplerCoupling.FieldFactor(link, 1550);
        (factor * factor).ShouldBe(expectedPower, 1e-12);
        var snapshot = PassiveLogicReportSnapshot.Capture([a, b], [link], 1550);
        b.MoveGroup(20, 10);
        var report = await Run(snapshot);
        var result = report.Outputs.Single(o => o.Pin.GateId == "B");
        result.One!.MinimumMilliwatts.Value.ShouldBe(expectedPower, 1e-12);
        result.One.WorstMarginDb.Value.ShouldBe(10 * Math.Log10(expectedPower / 0.3), 1e-10);
        result.DominantCause.ShouldBe("chiplet link loss");
        report.FirstFailureDepth!.Value.ShouldBe(2);
        var contributions = report.Contributions.Where(c => c.Kind == "chiplet link loss").ToArray();
        contributions.Length.ShouldBe(2, "one entry per direction, never added together");
        foreach (var loss in contributions) loss.LossDb.Value.ShouldBe(-10 * Math.Log10(expectedPower), 1e-10);
        AssertSources(report);
    }

    /// <summary>The generic-model baseline is measured over explicit vectors, never assumed exhaustive.</summary>
    [Fact]
    [Trait("Category", "Heavy")]
    public async Task UnchangedFourBitAdderReportsMeasuredSampleBaseline()
    {
        var canvas = await LogicGateHalfAdderExampleTests.LoadCanvas(
            Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), "Logic Gate 4-Bit Adder.lun"));
        var snapshot = PassiveLogicReportSnapshot.Capture(canvas.Components.Select(vm => vm.Component).ToArray(),
            canvas.Connections.Select(vm => vm.Connection).ToArray(), 1550);
        var signals = snapshot.PrimarySignals.Values.Distinct().OrderBy(s => s).ToArray();
        signals.ShouldBe(new[] { "A0", "A1", "A2", "A3", "B0", "B1", "B2", "B3", "Cin" });
        var vectors = new[] { signals.ToImmutableDictionary(s => s, _ => false), signals.ToImmutableDictionary(s => s, _ => true) };
        var report = await Run(snapshot, vectors: vectors);
        report.Exhaustive.ShouldBeFalse();
        report.EvaluatedCombinations.Value.ShouldBe(2);
        report.PossibleCombinations.Value.ShouldBe(new System.Numerics.BigInteger(512));
        report.Outputs.Length.ShouldBe(344);
        report.FirstFailureDepth.ShouldNotBeNull();
        report.Outputs.ShouldAllBe(o => o.Samples.Length == 2);
        output.WriteLine($"First failure depth={report.FirstFailureDepth!.Value}; weakest={report.WeakestOutput}; margin={report.WeakestMarginDb.Value:R} dB");
        foreach (var gate in report.Outputs.Where(o => o.Samples.Any(s => s.Failed)).OrderBy(o => o.Depth.Value).Take(5))
            output.WriteLine($"{gate.Pin}: depth={gate.Depth.Value}; cause={gate.DominantCause}; margins={string.Join(",", gate.Samples.Select(s => s.MarginDb.Value))}");
        AssertSources(report);
    }
}
