using Avalonia.Headless.XUnit;
using CAP.Avalonia.ViewModels.Analysis.EyeDiagram;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Analysis.EyeDiagram;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation.Photodetection;
using Shouldly;

namespace UnitTests.Analysis.Snapshots;

public sealed class GroupedEyeReceiverTests
{
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task GroupedReceiver_PreservesEyeAndMonteCarloNoiseParameters(int depth)
    {
        await using var fixture = new MonteCarloEyeFixture();
        var detector = new PhotodetectorDescription(0.01, 100000, -20, 1e9, 1e-9, 1550,
            "custom", "Grouped receiver regression");
        fixture.Circuit.Second.Photodetector = detector;
        var ungrouped = await fixture.Capture().SampleAsync(default);
        var reference = await CaptureEye(fixture);
        var expected = reference.Solve();
        expected.Error.ShouldBeNull();

        fixture.Canvas.Components.Remove(fixture.Output);
        Component output = fixture.Circuit.Second;
        for (var level = 0; level < depth; level++)
        {
            var group = new ComponentGroup($"receiver-{level}");
            group.AddChild(output);
            foreach (var pin in output.PhysicalPins)
                group.AddExternalPin(new GroupPin { Name = pin.Name, InternalPin = pin });
            group.SyncPhysicalPinsFromExternalPins();
            output = group;
        }
        fixture.Canvas.Components.Add(new ComponentViewModel(output));

        var request = await CaptureEye(fixture);
        foreach (var pin in output.PhysicalPins)
        {
            request.Detectors[pin.LogicalPin.IDInFlow].ShouldBeSameAs(detector);
            request.Detectors[pin.LogicalPin.IDOutFlow].ShouldBeSameAs(detector);
        }
        var actual = request.Solve();
        actual.Error.ShouldBeNull();
        actual.Metrics!.QFactor.ShouldBe(expected.Metrics!.QFactor, 1e-10);
        actual.Metrics.BerEstimate.ShouldBe(expected.Metrics.BerEstimate, 1e-10);
        (await fixture.Capture().SampleAsync(default)).Single().ShouldBe(ungrouped.Single(), 1e-10);

        fixture.Circuit.Second.Photodetector = PhotodetectorResolver.Generic;
        var generic = await fixture.Capture().SampleAsync(default);
        Math.Abs(generic.Single() - ungrouped.Single()).ShouldBeGreaterThan(1e-6);
        var genericEye = (await CaptureEye(fixture)).Solve();
        Math.Abs(genericEye.Metrics!.QFactor - actual.Metrics.QFactor).ShouldBeGreaterThan(1);
    }

    private static async Task<EyeAnalysisRequest> CaptureEye(MonteCarloEyeFixture fixture)
    {
        var runner = new CaptureRunner();
        await using var panel = new EyeDiagramViewModel(runner: runner);
        panel.Configure(fixture.Canvas);
        await panel.RunEyeAnalysisCommand.ExecuteAsync(null);
        runner.Request.ShouldNotBeNull();
        return runner.Request!;
    }

    private sealed class CaptureRunner : IEyeAnalysisRunner
    {
        internal EyeAnalysisRequest? Request { get; private set; }
        public Task<EyeAnalysisOutcome> RunAsync(EyeAnalysisRequest request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(new EyeAnalysisOutcome(null, null, "Capture only", null, []));
        }
    }
}
