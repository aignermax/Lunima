using System.Numerics;
using Avalonia;
using CAP.Avalonia.Controls.Plotting;
using CAP.Avalonia.ViewModels.Analysis.FabCheck;
using CAP_Core.Analysis.LogicAnalysis;
using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;
using Shouldly;
using Xunit;
using static UnitTests.Analysis.LogicAnalysis.PassiveLogicReport.PassiveLogicReportTests;

namespace UnitTests.Analysis.FabCheck;

/// <summary>Chart points, value range and pixel layout of the margin-over-depth chart.</summary>
public sealed class MarginDepthChartModelTests
{
    [Fact]
    public async Task ChainPlotsEachOutputsWeakerLevelOverItsDepth()
    {
        var a = Gate("A", 0.5); var b = Gate("B", 0.5); var c = Gate("C", 0.5);
        var report = await Run(PassiveLogicReportSnapshot.Capture([a, b, c], [Wire(a, b), Wire(b, c)], 1550));

        var chart = MarginDepthChartModel.From(report);

        chart.Points.Select(p => p.Output).ShouldBe(["A.Y", "B.Y", "C.Y"]);
        chart.Points.Select(p => p.Depth).ShouldBe([1, 2, 3]);
        chart.Points.Select(p => p.Failed).ShouldBe([false, true, true]);
        chart.Points[2].MarginDb.ShouldBe(10 * Math.Log10(0.125 / 0.3), 1e-10);
        chart.FirstFailureDepth.ShouldBe(2);
        chart.MaxDepth.ShouldBe(3);
        chart.WeakestOutput.ShouldBe("C.Y");
        chart.WorstPerDepth.Select(d => d.Depth).ShouldBe([1, 2, 3]);
        chart.Ticks.ShouldBe([-6, -4, -2, 0, 2, 4]);
    }

    [Fact]
    public async Task EqualMarginsAtOneDepthSpreadInNameOrder()
    {
        var report = await Run(PassiveLogicReportSnapshot.Capture([Gate("B", 1), Gate("A", 1)], [], 1550));

        var chart = MarginDepthChartModel.From(report);

        chart.Points.Select(p => (p.Output, p.SpreadIndex, p.SpreadCount)).ShouldBe([("A.Y", 0, 2), ("B.Y", 1, 2)]);
        chart.FirstFailureDepth.ShouldBeNull();
    }

    [Fact]
    public async Task DistinctMarginsAtOneDepthEachCentreOnTheColumn()
    {
        var report = await Run(PassiveLogicReportSnapshot.Capture([Gate("A", 1), Gate("B", 0.5)], [], 1550));

        var chart = MarginDepthChartModel.From(report);

        chart.Points.Select(p => (p.Output, p.SpreadIndex, p.SpreadCount)).ShouldBe([("A.Y", 0, 1), ("B.Y", 0, 1)]);
    }

    [Fact]
    public async Task DarkOneIsClampedToTheAxisBottomButKeptExact()
    {
        var snapshot = PassiveLogicReportSnapshot.Capture([Gate("G", 1)], [], 1550);
        var dark = new PassiveLogicLaunch(new(Complex.Zero, "Dark low launch."), new(Complex.Zero, "Dark high launch."));
        var report = await snapshot.EvaluateAsync(snapshot.AllCombinations(2),
            snapshot.PrimarySignals.Keys.ToDictionary(pin => pin, _ => dark),
            new Dictionary<LogicPinRef, ReportValue<Complex>>(), new(1, "Unit reference mW."));

        var chart = MarginDepthChartModel.From(report);

        chart.Points.Single().MarginDb.ShouldBe(double.NegativeInfinity);
        chart.Points.Single().PlotMarginDb.ShouldBe(chart.MinimumDb);
        chart.Points.Single().Failed.ShouldBeTrue();
        chart.Ticks.ShouldBe([-4, -2, 0, 2, 4]);
    }

    [Fact]
    public async Task OutputWithOnlyAPerfectZeroIsClampedToTheAxisTop()
    {
        var report = await Run(PassiveLogicReportSnapshot.Capture([Gate("G", 0)], [], 1550));

        var point = MarginDepthChartModel.From(report).Points.Single();

        point.MarginDb.ShouldBe(double.PositiveInfinity);
        point.PlotMarginDb.ShouldBe(4);
        point.Failed.ShouldBeFalse();
    }

    [Theory]
    [InlineData(1.5, 2)]
    [InlineData(3.25, 5)]
    [InlineData(0.7, 1)]
    [InlineData(12, 20)]
    [InlineData(60, 100)]
    [InlineData(2, 2)]
    public void NiceStepRoundsUpToOneTwoOrFive(double raw, double expected) =>
        MarginDepthChartModel.NiceStep(raw).ShouldBe(expected, 1e-12);

    [Fact]
    public async Task LayoutPlacesColumnsAndHitsTheDrawnDot()
    {
        var a = Gate("A", 0.5); var b = Gate("B", 0.5); var c = Gate("C", 0.5);
        var report = await Run(PassiveLogicReportSnapshot.Capture([a, b, c], [Wire(a, b), Wire(b, c)], 1550));
        var chart = MarginDepthChartModel.From(report);
        var width = 300 + MarginDepthChartLayout.LeftGutter + MarginDepthChartLayout.RightGutter;
        var height = 120 + MarginDepthChartLayout.TopGutter + MarginDepthChartLayout.BottomGutter;

        var layout = new MarginDepthChartLayout(chart, new Size(width, height));

        layout.X(1).ShouldBe(MarginDepthChartLayout.LeftGutter + 50, 1e-9);
        layout.Y(chart.MinimumDb).ShouldBe(MarginDepthChartLayout.TopGutter + 120, 1e-9);
        layout.Y(chart.MaximumDb).ShouldBe(MarginDepthChartLayout.TopGutter, 1e-9);
        var weakest = layout.Position(chart.Points[2]);
        layout.HitTest(weakest + new Point(3, -2), 8)!.Output.ShouldBe("C.Y");
        layout.HitTest(new Point(1, 1), 8).ShouldBeNull();
    }
}
