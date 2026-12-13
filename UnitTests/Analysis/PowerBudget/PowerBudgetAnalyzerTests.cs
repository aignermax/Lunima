using CAP_Core.Analysis.PowerBudget;
using CAP_Core.LightCalculation.Photodetection;
using CAP_Core.LightCalculation.Snapshots;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation.BendLoss;
using System.Numerics;
using static UnitTests.Simulation.Snapshots.SnapshotPhysicsOracle;
using Shouldly;
using Xunit;

namespace UnitTests.Analysis.PowerBudget;

public class PowerBudgetAnalyzerTests
{
    [Fact]
    public void ExactComponentWaveguideAndChipletLossesSumToReceivedPower()
    {
        var fixture = new PowerBudgetFixture();
        fixture.Wires[2].IsCrossChipletFacetLink.ShouldBeTrue();
        var report = PowerBudgetAnalyzer.Analyze(fixture.Capture());
        var path = report.Paths.ShouldHaveSingleItem();
        var expectedLoss = 2 + 1.25 + 10 / Math.Log(10);
        path.TotalLossDb.ShouldBe(expectedLoss, 1e-10);
        path.ReceivedPowerDbm.ShouldBe(-expectedLoss, 0.001);
        path.MarginDb.ShouldBe(20 - expectedLoss, 0.001);
        path.Breakdown.Sum(line => line.LossDb).ShouldBe(path.TotalLossDb, 1e-12);
        path.Breakdown.Single(line => line.Element == "attenuator").LossDb.ShouldBe(2, 1e-12);
        path.Breakdown.Single(line => line.Kind == "chiplet_link").LossDb.ShouldBe(10 / Math.Log(10), 1e-10);
        path.Breakdown.ShouldAllBe(line => new[] { "generic", "literature", "foundry" }.Contains(line.SourceLabel));
        path.Status.ShouldBe("pass");
    }

    [Theory]
    [InlineData(7.5)]
    [InlineData(15)]
    public void LowerLaunchReducesEveryMarginByExactlyTheSameAmount(double reduction)
    {
        var fixture = new PowerBudgetFixture();
        var before = PowerBudgetAnalyzer.Analyze(fixture.Capture()).Paths.Single();
        var after = PowerBudgetAnalyzer.Analyze(fixture.Capture(-reduction));
        after.Paths.Single().MarginDb.ShouldBe(before.MarginDb - reduction, 1e-10);
        after.WeakestPath.ShouldBe(after.Paths.Single());
        if (reduction == 15) after.WeakestPath!.Status.ShouldBe("fail");
    }

    [Fact]
    public void RequiredMarginAndQualifiedDetectorAssumptionsArePreserved()
    {
        var detector = new PhotodetectorDescription(1, 6, -20, 10e9, 1e-12, 1550, "foundry", "Receiver qualification fixture");
        var input = new PowerBudgetFixture().Capture(detector: detector);
        var path = PowerBudgetAnalyzer.Analyze(input, requiredMarginDb: 20).Paths.Single();
        path.Status.ShouldBe("fail");
        path.Sensitivity.ShouldBeSameAs(detector);
        PowerBudgetAnalyzer.Analyze(input, requiredMarginDb: path.MarginDb).Paths.Single().Status.ShouldBe("pass");
    }

    [Fact]
    public void CapturedModelsDoNotObserveLaterDocumentEdits()
    {
        var fixture = new PowerBudgetFixture();
        var input = fixture.Capture();
        fixture.ChipB.MoveGroup(100, 0);
        fixture.Wires[1].PropagationLossDbPerCm = 20;
        fixture.Attenuator.WaveLengthToSMatrixMap.Clear();
        PowerBudgetAnalyzer.Analyze(input).Paths.Single().TotalLossDb.ShouldBe(3.25 + 10 / Math.Log(10), 1e-10);
    }

    [Fact]
    public void TransmissionFloorAndCancellationNeverFabricateAPassingPath()
    {
        var input = new PowerBudgetFixture().Capture();
        var report = PowerBudgetAnalyzer.Analyze(input, minimumTransmission: 0.9);
        report.Paths.ShouldBeEmpty();
        report.WeakestPath.ShouldBeNull();
        Should.Throw<ArgumentOutOfRangeException>(() => PowerBudgetAnalyzer.Analyze(input, minimumTransmission: 0));
        Should.Throw<ArgumentOutOfRangeException>(() => PowerBudgetAnalyzer.Analyze(input, double.NaN));
        Should.Throw<OperationCanceledException>(() => PowerBudgetAnalyzer.Analyze(input, cancellationToken: new CancellationToken(true)));
    }

    [Fact]
    public void BranchesHaveIndependentMarginsAndIdentifyTheWeakestReceiver()
    {
        var source = CreateComponent(2, (0, 1, Complex.One));
        var splitter = CreateComponent(3, (0, 1, new Complex(0.5, 0)), (0, 2, new Complex(0.25, 0)));
        var bright = CreateComponent(1);
        var weak = CreateComponent(1);
        PowerBudgetInput Capture(double powerMw) => PowerBudgetCapture.Capture([source, splitter, bright, weak],
            [Wire(source, 1, splitter, 0), Wire(splitter, 1, bright, 0), Wire(splitter, 2, weak, 0)],
            [new SimulationSourceInput(source.PhysicalPins[0].LogicalPin.IDInFlow, 1550, Complex.One, powerMw)],
            [new(bright.PhysicalPins[0].LogicalPin.IDInFlow, "bright", PhotodetectorResolver.Generic),
                new(weak.PhysicalPins[0].LogicalPin.IDInFlow, "weak", PhotodetectorResolver.Generic)]);
        var initial = PowerBudgetAnalyzer.Analyze(Capture(1), requiredMarginDb: 10);
        initial.Paths.Count.ShouldBe(2);
        initial.WeakestPath!.Detector.ShouldBe("weak");
        initial.WeakestPath.Status.ShouldBe("fail");
        initial.Paths.Single(path => path.Detector == "bright").Status.ShouldBe("pass");
        var lower = PowerBudgetAnalyzer.Analyze(Capture(0.1));
        foreach (var path in initial.Paths)
            lower.Paths.Single(other => other.Detector == path.Detector).MarginDb.ShouldBe(path.MarginDb - 10, 1e-10);
    }

    [Fact]
    public void DarkSourcesAndBlockedFacetLinksDoNotProducePaths()
    {
        var fixture = new PowerBudgetFixture();
        PowerBudgetAnalyzer.Analyze(fixture.Capture(double.NegativeInfinity)).Paths.ShouldBeEmpty();
        fixture.EdgeB.PhysicalPins[0].AngleDegrees = 90;
        PowerBudgetAnalyzer.Analyze(fixture.Capture()).Paths.ShouldBeEmpty();
    }

    [Fact]
    public void NestedFrozenPathsPreserveTheBudget()
    {
        var fixture = new PowerBudgetFixture();
        var expected = PowerBudgetAnalyzer.Analyze(fixture.Capture()).Paths.Single().TotalLossDb;
        var nested = new ComponentGroup("nested");
        nested.AddChild(fixture.Source);
        nested.AddChild(fixture.Attenuator);
        fixture.ChipA.AddChild(nested);
        foreach (var wire in fixture.Wires.Take(2))
            fixture.ChipA.InternalPaths.Add(new FrozenWaveguidePath
            {
                StartPin = wire.StartPin, EndPin = wire.EndPin,
                Path = wire.RoutedPath ?? Path(0), PropagationLossDbPerCm = wire.PropagationLossDbPerCm
            });
        var input = PowerBudgetCapture.Capture([fixture.ChipA, fixture.ChipB, fixture.Receiver], fixture.Wires.Skip(2),
            [new SimulationSourceInput(fixture.Source.PhysicalPins[0].LogicalPin.IDInFlow, 1550, Complex.One)],
            [new(fixture.Receiver.PhysicalPins[0].LogicalPin.IDInFlow, "detector", PhotodetectorResolver.Generic)]);
        PowerBudgetAnalyzer.Analyze(input).Paths.Single().TotalLossDb.ShouldBe(expected, 1e-10);
    }

    [Fact]
    public void CycleIsReportedWithoutCountingRepeatedRoundTrips()
    {
        var source = CreateComponent(2, (0, 1, Complex.One));
        var loop = CreateComponent(3, (0, 1, new Complex(0.5, 0)), (0, 2, new Complex(0.5, 0)));
        var detector = CreateComponent(1);
        var input = PowerBudgetCapture.Capture([source, loop, detector],
            [Wire(source, 1, loop, 0), Wire(loop, 1, loop, 0), Wire(loop, 2, detector, 0)],
            [new SimulationSourceInput(source.PhysicalPins[0].LogicalPin.IDInFlow, 1550, Complex.One)],
            [new(detector.PhysicalPins[0].LogicalPin.IDInFlow, "receiver", PhotodetectorResolver.Generic)]);
        var report = PowerBudgetAnalyzer.Analyze(input);
        report.Paths.ShouldHaveSingleItem().TotalLossDb.ShouldBe(-20 * Math.Log10(0.5), 1e-10);
        report.Warnings.ShouldContain(warning => warning.Contains("Cycles"));
    }

    [Fact]
    public void LiteratureLabelsAreNotAppliedToUnqualifiedExcessLoss()
    {
        var fixture = new PowerBudgetFixture();
        var wire = fixture.Wires[1];
        wire.BendLoss = BendLossPresets.SoiStrip;
        var before = PowerBudgetAnalyzer.Analyze(fixture.Capture()).Paths.Single();
        before.Breakdown.Single(line => line.ElementId == wire.Id && line.Kind == "waveguide_bends")
            .SourceLabel.ShouldBe("literature");
        wire.ExcessBendLossDbPer90Deg = 1;
        var after = PowerBudgetAnalyzer.Analyze(fixture.Capture()).Paths.Single();
        after.Breakdown.Single(line => line.ElementId == wire.Id && line.Kind == "waveguide_bends")
            .SourceLabel.ShouldBe("generic");
    }

    [Fact]
    public void TwoDimensionalBendFit_IsNotLabelledLiterature()
    {
        var fixture = new PowerBudgetFixture();
        var wire = fixture.Wires[1];
        wire.BendLoss = BendLossPresets.SoiStrip2dEimReference;
        var path = PowerBudgetAnalyzer.Analyze(fixture.Capture()).Paths.Single();
        path.Breakdown.Single(line => line.ElementId == wire.Id && line.Kind == "waveguide_bends")
            .SourceLabel.ShouldNotBe("literature");
    }
}
