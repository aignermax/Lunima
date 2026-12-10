using System.Numerics;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Panels.DesignModels;
using CAP.Avalonia.ViewModels.Panels.NativeDesign;
using CAP_Core.Analysis.LogicAnalysis.PassiveGateEvaluation;
using CAP_Core.Components.Core;
using CAP_Core.Routing;
using CAP_DataAccess.Persistence.DTOs;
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
    private const double StageLinkLength = 100;
    private const double SplitterFeedLength = 150;
    private const double ReferenceLength = 200;
    private const double LossyLength = 1200;
    // 300 µm adds a wrapped phase of about -1.22 rad, far from a multiple of 2π, so phase errors are visible.
    private const double LengthExtension = 300;
    private const double MinimumObservablePhaseRadians = 0.5;
    private const double InputPhaseRadians = 0.67;
    private const double StageBX = 350;
    private const double SplitterX = 750;
    private static readonly (double X, double Y) ReferencePlacement = (1200, 7.5);
    private static readonly (double X, double Y) LossyPlacement = (2200, 67.5);
    // Synthetic decision level: high `reference` (≈0.1016 mW) passes; `lossy` and every low output fail.
    private const double ThresholdMilliwatts = 0.1;
    // Selects which expectation applies; lies between the pinned 0.1 and 1 sqrt(mW) input amplitudes.
    private const double HighInputMinimumAmplitude = 0.5;
    private const double PowerTolerance = 1e-13;
    private const double RatioTolerance = 1e-12;
    private static readonly string[] OutputNames = ["reference", "lossy"];

    /// <summary>Both levels follow saved connectivity; single-branch loss, length and disconnection edits remain local.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(0.01)]
    public async Task ConnectedRoundTripPreservesRawFieldsAndBranchLocalChanges(double inputPower)
    {
        var templates = new[] { LogicGateFixtureFactory.CreateCombinerTemplate(), LogicGateFixtureFactory.CreateWaveguideTemplate() };
        var outer = CreateCascade(templates);
        var field = Complex.FromPolarCoordinates(Math.Sqrt(inputPower), InputPhaseRadians);
        var original = await Solve(outer, field);
        AssertOutputs(original, field, LossyLength, LossDbPerCm);
        var directory = Path.Combine(Path.GetTempPath(), "passive-cascade-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var journey = new Journey(new NativeDesignFileStore(), Path.Combine(directory, "cascade.lun"), templates, field);
            var saved = await journey.RoundTripAsync(Capture(outer, templates));
            var intact = await journey.SolveReopenedAsync(saved, AssertReopenedStructure);
            AssertOutputs(intact, field, LossyLength, LossDbPerCm);
            foreach (var name in OutputNames) AssertField(intact.Outputs[name].Field, original.Outputs[name].Field);
            await AssertLossChangeIsLocal(journey, saved, intact);
            await AssertLengthChangeIsLocal(journey, saved, intact);
            await AssertDisconnectionIsLocal(journey, saved, intact);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static async Task AssertLossChangeIsLocal(Journey journey, DesignFileData saved, PassiveGateResult intact)
    {
        var branch = LossyBranch(saved);
        branch.PropagationLossDbPerCm.ShouldBe(LossDbPerCm);
        branch.PropagationLossDbPerCm = ChangedLossDbPerCm;
        var changed = await journey.SolveReopenedAsync(saved);
        AssertOutputs(changed, journey.Field, LossyLength, ChangedLossDbPerCm);
        var attenuation = Math.Pow(10, -(ChangedLossDbPerCm - LossDbPerCm) * LossyLength / 10000 / 20);
        AssertField(changed.Outputs["lossy"].Field, intact.Outputs["lossy"].Field * attenuation);
        AssertField(changed.Outputs["reference"].Field, intact.Outputs["reference"].Field);
        branch.PropagationLossDbPerCm = LossDbPerCm;
    }

    private static async Task AssertLengthChangeIsLocal(Journey journey, DesignFileData saved, PassiveGateResult intact)
    {
        ExtendLossyBranch(saved, LengthExtension);
        var changed = await journey.SolveReopenedAsync(saved, AssertRoutesMeetPins);
        AssertOutputs(changed, journey.Field, LossyLength + LengthExtension, LossDbPerCm);
        var expectedRatio = Transfer(LengthExtension, LossDbPerCm);
        Math.Abs(expectedRatio.Phase).ShouldBeGreaterThan(MinimumObservablePhaseRadians);
        var ratio = changed.Outputs["lossy"].Field / intact.Outputs["lossy"].Field;
        ratio.Magnitude.ShouldBe(Math.Pow(10, -LossDbPerCm * LengthExtension / 10000 / 20), RatioTolerance);
        Math.IEEERemainder(ratio.Phase - expectedRatio.Phase, 2 * Math.PI).ShouldBe(0, RatioTolerance);
        AssertField(changed.Outputs["reference"].Field, intact.Outputs["reference"].Field);
    }

    private static async Task AssertDisconnectionIsLocal(Journey journey, DesignFileData saved, PassiveGateResult intact)
    {
        CascadeGroup(saved).GroupDto.InternalPaths.Remove(LossyBranch(saved)).ShouldBeTrue();
        var disconnected = await journey.SolveReopenedAsync(saved);
        disconnected.Outputs["lossy"].PowerMilliwatts.ShouldBe(0);
        (disconnected.Outputs["lossy"].Field - intact.Outputs["lossy"].Field).Magnitude.ShouldBeGreaterThan(1e-3);
        AssertField(disconnected.Outputs["reference"].Field, intact.Outputs["reference"].Field);
    }

    private static Task<PassiveGateResult> Solve(ComponentGroup group, Complex field)
    {
        var snapshot = PassiveGateSnapshot.Capture(group, ["input"], OutputNames, ["biasA", "biasB", "biasSplit"], WavelengthNm);
        return snapshot.EvaluateAsync(new Dictionary<string, Complex> { ["input"] = field },
            new Dictionary<string, Complex> { ["biasA"] = Complex.Zero, ["biasB"] = Complex.Zero, ["biasSplit"] = Complex.Zero });
    }

    private static void AssertOutputs(PassiveGateResult result, Complex input, double lossyLength, double lossyLoss)
    {
        result.Source.ShouldBe("generic");
        result.WavelengthNm.ShouldBe(WavelengthNm);
        var splitterInput = input / 2 * Transfer(StageLinkLength, LossDbPerCm) * Transfer(SplitterFeedLength, LossDbPerCm);
        var expected = new Dictionary<string, Complex>
        {
            ["reference"] = splitterInput / Math.Sqrt(2) * Transfer(ReferenceLength, LossDbPerCm),
            ["lossy"] = splitterInput * Complex.ImaginaryOne / Math.Sqrt(2) * Transfer(lossyLength, lossyLoss)
        };
        foreach (var name in OutputNames)
        {
            AssertField(result.Outputs[name].Field, expected[name]);
            result.Outputs[name].PowerMilliwatts.ShouldBe(expected[name].Magnitude * expected[name].Magnitude, PowerTolerance);
            result.Outputs[name].PowerMilliwatts.ShouldBeGreaterThan(0);
        }
        result.Outputs.Values.Sum(output => output.PowerMilliwatts).ShouldBeLessThan(splitterInput.Magnitude * splitterInput.Magnitude);
        result.Outputs["lossy"].PowerMilliwatts.ShouldBeLessThan(ThresholdMilliwatts);
        if (input.Magnitude > HighInputMinimumAmplitude) result.Outputs["reference"].PowerMilliwatts.ShouldBeGreaterThan(ThresholdMilliwatts);
        else result.Outputs["reference"].PowerMilliwatts.ShouldBeLessThan(ThresholdMilliwatts);
    }

    private static Complex Transfer(double lengthUm, double loss) => Complex.FromPolarCoordinates(
        Math.Pow(10, -loss * lengthUm / 10000 / 20), -2 * Math.PI * EffectiveIndex * lengthUm / (WavelengthNm / 1000.0));

    private static DesignFileData Capture(ComponentGroup outer, ComponentTemplate[] templates)
    {
        var canvas = new DesignCanvasViewModel();
        canvas.AddComponent(outer);
        var groups = new NativeGroupCapture(canvas, new ComponentTemplateResolver(canvas.Components, templates))
            .Capture(canvas.Components.ToList(), _ => null);
        return new DesignFileData { Groups = groups };
    }

    private static DesignGroupData CascadeGroup(DesignFileData saved) => saved.Groups!.Single(group => group.GroupDto.GroupName == "Cascade");
    private static FrozenPathDto LossyBranch(DesignFileData saved) => CascadeGroup(saved).GroupDto.InternalPaths.Single(route => route.EndComponentId == "lossy");

    private static void ExtendLossyBranch(DesignFileData saved, double extension)
    {
        CascadeGroup(saved).ChildComponents.Single(child => child.Identifier == "lossy").X += extension;
        var segment = LossyBranch(saved).Segments.Single();
        segment.Type.ShouldBe("straight");
        segment.EndX += extension;
    }

    private static void AssertReopenedStructure(ComponentGroup reopened)
    {
        reopened.ChildComponents.OfType<ComponentGroup>().Count().ShouldBe(2);
        reopened.InternalPaths.Count.ShouldBe(4);
        AssertRoutesMeetPins(reopened);
    }

    private static void AssertRoutesMeetPins(ComponentGroup reopened)
    {
        foreach (var route in reopened.InternalPaths.OfType<FrozenWaveguidePath>())
        {
            var end = route.Path.Segments.Last().EndPoint;
            var (pinX, pinY) = route.EndPin!.GetAbsolutePosition();
            end.X.ShouldBe(pinX, RatioTolerance);
            end.Y.ShouldBe(pinY, RatioTolerance);
        }
    }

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
        var second = Stage(templates[0], "Stage B", StageBX);
        var split = ComponentTemplates.CreateFromTemplate(templates[0], SplitterX, 0);
        var reference = ComponentTemplates.CreateFromTemplate(templates[1], ReferencePlacement.X, ReferencePlacement.Y);
        var lossy = ComponentTemplates.CreateFromTemplate(templates[1], LossyPlacement.X, LossyPlacement.Y);
        reference.Identifier = "reference";
        lossy.Identifier = "lossy";
        foreach (var child in new Component[] { first, second, split, reference, lossy }) outer.AddChild(child);
        Connect(outer, Pin(first, "y"), Pin(second, "a"), StageLinkLength);
        Connect(outer, Pin(second, "y"), Endpoint(split, "in1"), SplitterFeedLength);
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

    /// <summary>Writes, re-reads and reopens the persisted cascade so every edit is solved from a fresh file.</summary>
    private sealed record Journey(NativeDesignFileStore Store, string FilePath, ComponentTemplate[] Templates, Complex Field)
    {
        public async Task<DesignFileData> RoundTripAsync(DesignFileData data)
        {
            await Store.WriteAsync(FilePath, data);
            return NativeDesignCodec.Parse(await Store.ReadAsync(FilePath))!;
        }

        public async Task<PassiveGateResult> SolveReopenedAsync(DesignFileData data, Action<ComponentGroup>? inspect = null)
        {
            var reopened = Load(await RoundTripAsync(data), Templates);
            inspect?.Invoke(reopened);
            return await Solve(reopened, Field);
        }
    }
}
