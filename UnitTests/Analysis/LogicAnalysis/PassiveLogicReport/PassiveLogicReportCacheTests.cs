using CAP_Core.Analysis.LogicAnalysis;
using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;
using Shouldly;
using static UnitTests.Analysis.LogicAnalysis.PassiveLogicReport.PassiveLogicReportTests;

namespace UnitTests.Analysis.LogicAnalysis.PassiveLogicReport;

/// <summary>Pin-labelled lookup models must preserve each gate's external interface.</summary>
public sealed class PassiveLogicReportCacheTests
{
    /// <summary>Identical physics must not alias differently named input or output pins.</summary>
    [Theory]
    [InlineData("OtherInput", "Y")]
    [InlineData("X", "OtherOutput")]
    [InlineData("OtherInput", "OtherOutput")]
    public async Task IdenticalPhysicsPreservesExternalPinNames(string input, string output)
    {
        var a = Gate("A", 1);
        var b = Gate("B", 1);
        b.ExternalPins[0].Name = input;
        b.ExternalPins[1].Name = output;
        b.TruthTablePinAssignment!.InputPinNames = [input];
        b.TruthTablePinAssignment.OutputPinNames = [output];
        var firstTable = TruthTableSnapshot.Capture(a, ["X"], ["Y"], [], 0.3, 1550);
        var secondTable = TruthTableSnapshot.Capture(b, [input], [output], [], 0.3, 1550);
        firstTable.ClassificationIdentity().ShouldBe(secondTable.ClassificationIdentity());
        var snapshot = PassiveLogicReportSnapshot.Capture([a, b], [], 1550);
        var report = await Run(snapshot);
        report.Outputs.Length.ShouldBe(2);
        report.FirstFailureDepth.ShouldBeNull();
        foreach (var (pin, signal) in new[]
                 { (new LogicPinRef("A", "Y"), "A.X"), (new LogicPinRef("B", output), $"B.{input}") })
        {
            var result = report.Outputs.Single(o => o.Pin == pin);
            foreach (var sample in result.Samples)
            {
                sample.ExpectedOne.ShouldBe(sample.Inputs[signal]);
                sample.PowerMilliwatts.Value.ShouldBe(sample.ExpectedOne ? 1 : 0, 1e-12);
            }
        }
    }
}
