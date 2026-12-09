using System.Numerics;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Panels.DesignModels;
using CAP.Avalonia.ViewModels.Panels.NativeDesign;
using CAP_Core.Analysis.LogicAnalysis.PassiveGateEvaluation;
using CAP_Core.Components.Core;
using CAP_Core.Routing;
using CAP_DataAccess.Persistence.NativeDesign;
using Shouldly;
using static UnitTests.Analysis.LogicAnalysis.PassiveGateEvaluation.PassiveGateSnapshotTests;

namespace UnitTests.Analysis.LogicAnalysis.PassiveGateEvaluation;

/// <summary>Connected native cascade evidence with explicit splitting and unequal route losses.</summary>
public sealed class PersistedPassiveCascadeTests
{
    private const int WavelengthNm = 1550;
    private const double EffectiveIndex = 2.45;
    private const double LossDbPerCm = 20;
    private const double ChangedLossDbPerCm = 40;
    private const double ReferenceLength = 200;
    private const double LossyLength = 1200;
    private const double ThresholdMilliwatts = 0.1;
    private static readonly string[] OutputNames = ["reference", "lossy"];

    /// <summary>Both levels follow saved connectivity; a single branch edit and disconnection remain local.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(0.01)]
    public async Task ConnectedRoundTripPreservesRawFieldsAndBranchLocalChanges(double inputPower)
    {
        var templates = new[] { LogicGateFixtureFactory.CreateCombinerTemplate(), LogicGateFixtureFactory.CreateWaveguideTemplate() };
        var outer = CreateCascade(templates);
        var field = Complex.FromPolarCoordinates(Math.Sqrt(inputPower), 0.67);
        var original = await Solve(outer, field);
        AssertOutputs(original, field, LossDbPerCm);
        var canvas = new DesignCanvasViewModel();
        canvas.AddComponent(outer);
        var data = new DesignFileData
        {
            Groups = new NativeGroupCapture(canvas, new ComponentTemplateResolver(canvas.Components, templates))
                .Capture(canvas.Components.ToList(), _ => null)
        };
        var directory = Path.Combine(Path.GetTempPath(), "passive-cascade-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new NativeDesignFileStore();
            var path = Path.Combine(directory, "cascade.lun");
            await store.WriteAsync(path, data);
            var saved = NativeDesignCodec.Parse(await store.ReadAsync(path))!;
            var reopened = Load(saved, templates);
            reopened.ChildComponents.OfType<ComponentGroup>().Count().ShouldBe(2);
            reopened.InternalPaths.Count.ShouldBe(4);
            var intact = await Solve(reopened, field);
            AssertOutputs(intact, field, LossDbPerCm);
            foreach (var name in OutputNames) AssertField(intact.Outputs[name].Field, original.Outputs[name].Field);

            var paths = saved.Groups!.Single(group => group.GroupDto.GroupName == "Cascade").GroupDto.InternalPaths;
            var branch = paths.Single(route => route.EndComponentId == "lossy");
            branch.PropagationLossDbPerCm.ShouldBe(LossDbPerCm);
            branch.PropagationLossDbPerCm = ChangedLossDbPerCm;
            await store.WriteAsync(path, saved);
            var changed = await Solve(Load(NativeDesignCodec.Parse(await store.ReadAsync(path))!, templates), field);
            AssertOutputs(changed, field, ChangedLossDbPerCm);
            var attenuation = Math.Pow(10, -(ChangedLossDbPerCm - LossDbPerCm) * LossyLength / 10000 / 20);
            AssertField(changed.Outputs["lossy"].Field, intact.Outputs["lossy"].Field * attenuation);
            AssertField(changed.Outputs["reference"].Field, intact.Outputs["reference"].Field);

            paths.Remove(branch).ShouldBeTrue();
            await store.WriteAsync(path, saved);
            var disconnected = await Solve(Load(NativeDesignCodec.Parse(await store.ReadAsync(path))!, templates), field);
            disconnected.Outputs["lossy"].PowerMilliwatts.ShouldBe(0);
            (disconnected.Outputs["lossy"].Field - intact.Outputs["lossy"].Field).Magnitude.ShouldBeGreaterThan(1e-3);
            AssertField(disconnected.Outputs["reference"].Field, intact.Outputs["reference"].Field);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static Task<PassiveGateResult> Solve(ComponentGroup group, Complex field)
    {
        var snapshot = PassiveGateSnapshot.Capture(group, ["input"], OutputNames, ["biasA", "biasB", "biasSplit"], WavelengthNm);
        return snapshot.EvaluateAsync(new Dictionary<string, Complex> { ["input"] = field },
            new Dictionary<string, Complex> { ["biasA"] = Complex.Zero, ["biasB"] = Complex.Zero, ["biasSplit"] = Complex.Zero });
    }

    private static void AssertOutputs(PassiveGateResult result, Complex input, double branchLoss)
    {
        result.Source.ShouldBe("generic");
        result.WavelengthNm.ShouldBe(WavelengthNm);
        var splitterInput = input / 2 * Transfer(100, LossDbPerCm) * Transfer(150, LossDbPerCm);
        var expected = new Dictionary<string, Complex>
        {
            ["reference"] = splitterInput / Math.Sqrt(2) * Transfer(ReferenceLength, LossDbPerCm),
            ["lossy"] = splitterInput * Complex.ImaginaryOne / Math.Sqrt(2) * Transfer(LossyLength, branchLoss)
        };
        foreach (var name in OutputNames)
        {
            AssertField(result.Outputs[name].Field, expected[name]);
            result.Outputs[name].PowerMilliwatts.ShouldBe(expected[name].Magnitude * expected[name].Magnitude, 1e-13);
            result.Outputs[name].PowerMilliwatts.ShouldBeGreaterThan(0);
        }
        result.Outputs.Values.Sum(output => output.PowerMilliwatts)
            .ShouldBeLessThan(splitterInput.Magnitude * splitterInput.Magnitude);
        result.Outputs["lossy"].PowerMilliwatts.ShouldBeLessThan(ThresholdMilliwatts);
        if (input.Magnitude > 0.5) result.Outputs["reference"].PowerMilliwatts.ShouldBeGreaterThan(ThresholdMilliwatts);
        else result.Outputs["reference"].PowerMilliwatts.ShouldBeLessThan(ThresholdMilliwatts);
    }

    private static Complex Transfer(double lengthUm, double loss) => Complex.FromPolarCoordinates(
        Math.Pow(10, -loss * lengthUm / 10000 / 20), -2 * Math.PI * EffectiveIndex * lengthUm / (WavelengthNm / 1000.0));

    private static ComponentGroup Load(DesignFileData data, ComponentTemplate[] templates)
    {
        var canvas = new DesignCanvasViewModel();
        var failures = new List<string>();
        new NativeGroupLoader(canvas, new ComponentTemplateResolver(canvas.Components, templates)).LoadGroups(data.Groups!, _ => null, failures);
        failures.ShouldBeEmpty();
        return (ComponentGroup)canvas.Components.Single().Component;
    }

    private static ComponentGroup CreateCascade(ComponentTemplate[] templates)
    {
        var outer = new ComponentGroup("Cascade");
        var first = Stage(templates[0], "Stage A", 0);
        var second = Stage(templates[0], "Stage B", 350);
        var split = ComponentTemplates.CreateFromTemplate(templates[0], 750, 0);
        var reference = ComponentTemplates.CreateFromTemplate(templates[1], 1200, 7.5);
        var lossy = ComponentTemplates.CreateFromTemplate(templates[1], 2200, 67.5);
        reference.Identifier = "reference";
        lossy.Identifier = "lossy";
        foreach (var child in new Component[] { first, second, split, reference, lossy }) outer.AddChild(child);
        Connect(outer, Pin(first, "y"), Pin(second, "a"), 100);
        Connect(outer, Pin(second, "y"), Endpoint(split, "in1"), 150);
        Connect(outer, Endpoint(split, "out1"), Endpoint(reference, "a0"), ReferenceLength);
        Connect(outer, Endpoint(split, "out2"), Endpoint(lossy, "a0"), LossyLength);
        Expose(outer, "input", Pin(first, "a"));
        Expose(outer, "biasA", Pin(first, "b"));
        Expose(outer, "biasB", Pin(second, "b"));
        Expose(outer, "biasSplit", Endpoint(split, "in2"));
        Expose(outer, "reference", Endpoint(reference, "b0"));
        Expose(outer, "lossy", Endpoint(lossy, "b0"));
        return outer;
    }

    private static ComponentGroup Stage(ComponentTemplate template, string name, double x)
    {
        var group = new ComponentGroup(name);
        var child = ComponentTemplates.CreateFromTemplate(template, x, 0);
        group.AddChild(child);
        Expose(group, "a", Endpoint(child, "in1"));
        Expose(group, "b", Endpoint(child, "in2"));
        Expose(group, "y", Endpoint(child, "out1"));
        return group;
    }

    private static PhysicalPin Endpoint(Component component, string name) => component.PhysicalPins.Single(pin => pin.Name == name);
    private static void Expose(ComponentGroup group, string name, PhysicalPin pin) => group.AddExternalPin(new GroupPin { Name = name, InternalPin = pin });

    private static void Connect(ComponentGroup group, PhysicalPin start, PhysicalPin end, double length)
    {
        var (x, y) = start.GetAbsolutePosition();
        var (endX, endY) = end.GetAbsolutePosition();
        endX.ShouldBe(x + length);
        endY.ShouldBe(y);
        var route = new RoutedPath();
        route.Segments.Add(new StraightSegment(x, y, endX, endY, 0));
        group.AddInternalPath(new FrozenWaveguidePath { StartPin = start, EndPin = end, Path = route, PropagationLossDbPerCm = LossDbPerCm });
    }
}
