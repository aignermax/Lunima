using System.Numerics;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Panels.DesignModels;
using CAP.Avalonia.ViewModels.Panels.NativeDesign;
using CAP_Core.Analysis.LogicAnalysis;
using CAP_Core.Components.Core;
using CAP_DataAccess.Persistence.NativeDesign;
using Shouldly;
using static UnitTests.Analysis.LogicAnalysis.PassiveGateEvaluation.PassiveGateSnapshotTests;

namespace UnitTests.Analysis.LogicAnalysis.PassiveGateEvaluation;

/// <summary>Native persistence and matched feed-forward field handoff, compared with ideal Boolean lookup.</summary>
public sealed class PassiveGatePersistenceTests
{
    /// <summary>Two persisted passive stages retain loss and phase for pinned low and high input levels.</summary>
    [Theory]
    [InlineData(0.01)]
    [InlineData(1)]
    public async Task NativeRoundTripThenRawFieldHandoffDiffersFromIdealLogic(double inputPower)
    {
        const double illustrativeThresholdMilliwatts = 0.3;
        var template = LogicGateFixtureFactory.CreateCombinerTemplate();
        var canvas = new DesignCanvasViewModel();
        foreach (var name in new[] { "A", "B" })
        {
            var child = ComponentTemplates.CreateFromTemplate(template, name == "A" ? 0 : 500, 0);
            var group = new ComponentGroup(name);
            group.AddChild(child);
            foreach (var (external, internalName) in new[] { ("a", "in1"), ("b", "in2"), ("y", "out1") })
                group.AddExternalPin(new GroupPin { Name = external, InternalPin = child.PhysicalPins.Single(pin => pin.Name == internalName) });
            group.TruthTablePinAssignment = new() { InputPinNames = ["a", "b"], OutputPinNames = ["y"], Threshold = illustrativeThresholdMilliwatts };
            canvas.AddComponent(group);
        }
        var resolver = new ComponentTemplateResolver(canvas.Components, [template]);
        var data = new DesignFileData { Groups = new NativeGroupCapture(canvas, resolver).Capture(canvas.Components.ToList(), _ => null) };
        var directory = Path.Combine(Path.GetTempPath(), "passive-gates-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new NativeDesignFileStore();
            var path = Path.Combine(directory, "two-stages.lun");
            await store.WriteAsync(path, data);
            var saved = NativeDesignCodec.Parse(await store.ReadAsync(path))!;
            var reopened = new DesignCanvasViewModel();
            var failures = new List<string>();
            new NativeGroupLoader(reopened, new ComponentTemplateResolver(reopened.Components, [template]))
                .LoadGroups(saved.Groups!, _ => null, failures);
            failures.ShouldBeEmpty();
            var groups = reopened.Components.Select(vm => (ComponentGroup)vm.Component).OrderBy(group => group.GroupName).ToArray();
            groups.Length.ShouldBe(2);
            var field = Complex.FromPolarCoordinates(Math.Sqrt(inputPower), 0.67);
            var a = await Capture(groups[0]).EvaluateAsync(new Dictionary<string, Complex> { ["a"] = field }, ZeroBias());
            // External matched handoff only: no reflective inter-stage network is being solved.
            var b = await Capture(groups[1]).EvaluateAsync(new Dictionary<string, Complex> { ["a"] = a.Outputs["y"].Field }, ZeroBias());
            AssertField(b.Outputs["y"].Field, field / 2);
            b.Outputs["y"].PowerMilliwatts.ShouldBe(inputPower / 4, 1e-14);
            b.Outputs["y"].PowerMilliwatts.ShouldBeLessThan(illustrativeThresholdMilliwatts);
            b.Outputs["y"].PowerMilliwatts.ShouldBeGreaterThan(0);
            var ideal = new List<LogicGateModel>();
            foreach (var group in groups)
                ideal.Add(LogicGateModel.FromTruthTable(await TruthTableSnapshot.Capture(group,
                    ["a", "b"], ["y"], [], illustrativeThresholdMilliwatts, 1550).SolveAsync()));
            var idealA = ideal[0].Evaluate(new Dictionary<string, bool> { ["a"] = inputPower >= illustrativeThresholdMilliwatts, ["b"] = false });
            var idealB = ideal[1].Evaluate(new Dictionary<string, bool> { ["a"] = idealA["y"], ["b"] = false });
            idealB["y"].ShouldBe(inputPower == 1);
            if (inputPower == 1) a.Outputs["y"].PowerMilliwatts.ShouldBeGreaterThan(illustrativeThresholdMilliwatts);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
