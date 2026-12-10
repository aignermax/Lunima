using System.Text.Json;
using CAP_Core.Analysis.PowerBudget;
using Shouldly;

namespace UnitTests.AgentBridge.Headless;

internal static class ChipletBudgetAssertions
{
    private const double DbTolerance = 1e-8;

    internal static void Check(PowerBudgetReport report, double couplingLoss)
    {
        report.RequiredMarginDb.ShouldBe(ChipletBudgetFixture.RequiredMarginDb);
        report.Paths.ShouldNotBeEmpty();
        report.LinkBreakdown.ShouldNotBeEmpty();
        report.LinkBreakdown.ShouldAllBe(l => Math.Abs(l.Contribution.LossDb - couplingLoss) < DbTolerance);
        foreach (var path in report.Paths)
        {
            path.TotalLossDb.ShouldBe(path.Breakdown.Sum(b => b.LossDb), DbTolerance);
            path.ReceivedPowerDbm.ShouldBe(path.LaunchPowerDbm - path.TotalLossDb, DbTolerance);
            path.MarginDb.ShouldBe(path.ReceivedPowerDbm - path.Sensitivity.SensitivityDbm, DbTolerance);
            path.Sensitivity.SensitivityDbm.ShouldBe(-20);
            path.Status.ShouldBe(path.MarginDb >= report.RequiredMarginDb ? "pass" : "fail");
            foreach (var link in path.Breakdown.Where(b => b.Kind == "chiplet_link"))
            {
                link.LossDb.ShouldBe(couplingLoss, DbTolerance);
                link.Source.ShouldNotBeNullOrWhiteSpace();
                link.SourceLabel.ShouldNotBeNullOrWhiteSpace();
            }
        }
    }

    internal static void CompareMargins(PowerBudgetReport before, PowerBudgetReport after, double crossingDrop, double localDrop, double sourceDrop = 0)
    {
        var expected = before.Paths.ToDictionary(Key);
        after.Paths.Select(Key).Order().ShouldBe(expected.Keys.Order());
        foreach (var actual in after.Paths)
        {
            var previous = expected[Key(actual)];
            var drop = previous.Breakdown.Any(b => b.Kind == "chiplet_link") ? crossingDrop : localDrop;
            actual.LaunchPowerDbm.ShouldBe(previous.LaunchPowerDbm - sourceDrop, DbTolerance);
            actual.TotalLossDb.ShouldBe(previous.TotalLossDb + drop - sourceDrop, DbTolerance);
            actual.MarginDb.ShouldBe(previous.MarginDb - drop, DbTolerance);
            actual.ReceivedPowerDbm.ShouldBe(previous.ReceivedPowerDbm - drop, DbTolerance);
        }
    }

    internal static void Roundtrip(PowerBudgetReport before, PowerBudgetReport after)
    {
        Check(after, 0);
        CompareMargins(before, after, 0, 0);
        after.LinkBreakdown.Select(l => (l.WavelengthNm, l.Contribution.Element, l.Contribution.LossDb, l.Contribution.Source))
            .Order().ShouldBe(before.LinkBreakdown.Select(l => (l.WavelengthNm, l.Contribution.Element, l.Contribution.LossDb, l.Contribution.Source)).Order());
        after.RequiredMarginDb.ShouldBe(before.RequiredMarginDb);
        after.MinimumTransmission.ShouldBe(before.MinimumTransmission);
        after.Method.ShouldBe(before.Method);
        after.Warnings.Order().ShouldBe(before.Warnings.Order());
        Key(after.WeakestPath!).ShouldBe(Key(before.WeakestPath!));
        foreach (var actual in after.Paths)
        {
            var expected = before.Paths.Single(p => Key(p) == Key(actual));
            actual.TotalLossDb.ShouldBe(expected.TotalLossDb, DbTolerance);
            actual.LaunchPowerDbm.ShouldBe(expected.LaunchPowerDbm, DbTolerance);
            JsonSerializer.Serialize(actual.Sensitivity).ShouldBe(JsonSerializer.Serialize(expected.Sensitivity));
            actual.Status.ShouldBe(expected.Status);
            actual.Breakdown.Count.ShouldBe(expected.Breakdown.Count);
            foreach (var (a, e) in actual.Breakdown.Zip(expected.Breakdown))
            {
                a.Kind.ShouldBe(e.Kind);
                a.Element.ShouldBe(e.Element);
                a.Source.ShouldBe(e.Source);
                a.SourceLabel.ShouldBe(e.SourceLabel);
                a.LossDb.ShouldBe(e.LossDb, DbTolerance);
            }
        }
    }

    private static string Key(PowerBudgetPath path) => $"{path.Source}|{path.Detector}|{path.WavelengthNm}";
}
