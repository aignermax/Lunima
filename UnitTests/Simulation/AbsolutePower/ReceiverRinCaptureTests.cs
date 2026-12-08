using System.Collections.Immutable;
using CAP.Avalonia.ViewModels.Analysis;
using CAP.Avalonia.ViewModels.Analysis.AnalysisOutput;
using CAP.Avalonia.ViewModels.Analysis.MonteCarloAnalysis;
using CAP_Core.Analysis.EyeDiagram;
using CAP_Core.Components.Core;
using Shouldly;
using Xunit;

namespace UnitTests.Simulation.AbsolutePower;

public class ReceiverRinCaptureTests
{
    [Fact]
    public async Task DisconnectedNoisyLaserCannotChangeCapturedEyeOrMonteCarloHeight()
    {
        var fixture = new AbsolutePowerCircuit();
        var source = fixture.AddSource(1);
        var receiver = fixture.AddSource(1);
        receiver.LaserEnabled = false;
        fixture.Connect(source, 1, receiver, 0);
        var baselineRequest = Capture(fixture, receiver);
        var baseline = baselineRequest.Solve();
        baseline.Error.ShouldBeNull();
        var baselineSampler = new MonteCarloEyeSampler(fixture.Canvas, AnalysisOutputResolver.Resolve(fixture.Canvas));
        var baselineHeight = (await baselineSampler.SampleAsync(default))[0];

        var disconnected = fixture.AddSource(100);
        fixture.Canvas.Components.Single(vm => vm.Component == disconnected).LaserConfig!.RinDbPerHz = -90;
        var disconnectedOutcome = Capture(fixture, receiver).Solve();
        disconnectedOutcome.Metrics.ShouldBe(baseline.Metrics);
        disconnectedOutcome.Histogram!.Counts.ShouldBe(baseline.Histogram!.Counts);
        var disconnectedSampler = new MonteCarloEyeSampler(fixture.Canvas, AnalysisOutputResolver.Resolve(fixture.Canvas));
        (await disconnectedSampler.SampleAsync(default))[0].ShouldBe(baselineHeight);

        fixture.Canvas.Components.Single(vm => vm.Component == source).LaserConfig!.RinDbPerHz = -120;
        var connectedOutcome = Capture(fixture, receiver).Solve();
        connectedOutcome.Metrics!.QFactor.ShouldBeLessThan(baseline.Metrics!.QFactor);
        var connectedSampler = new MonteCarloEyeSampler(fixture.Canvas, AnalysisOutputResolver.Resolve(fixture.Canvas));
        (await connectedSampler.SampleAsync(default))[0].ShouldBeLessThan(baselineHeight);
        baselineRequest.Solve().Metrics.ShouldBe(baseline.Metrics);
        (await baselineSampler.SampleAsync(default))[0].ShouldBe(baselineHeight);
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(1.0)]
    public void TwoConnectedIndependentLasersUseReceivedPowerSquaredWeights(double secondPowerMw)
    {
        var fixture = new AbsolutePowerCircuit();
        var first = fixture.AddSource(1);
        var second = fixture.AddSource(secondPowerMw);
        fixture.Canvas.Components.Single(vm => vm.Component == first).LaserConfig!.RinDbPerHz = -150;
        fixture.Canvas.Components.Single(vm => vm.Component == second).LaserConfig!.RinDbPerHz = -120;
        var combiner = fixture.AddPassive(3, (0, 2, 0.5), (1, 2, 0.5));
        var receiver = fixture.AddSource(1);
        receiver.LaserEnabled = false;
        fixture.Connect(first, 1, combiner, 0);
        fixture.Connect(second, 1, combiner, 1);
        fixture.Connect(combiner, 2, receiver, 0);

        var outcome = Capture(fixture, receiver).Solve();

        outcome.Error.ShouldBeNull();
        double expected = 10 * Math.Log10((1e-15 + 1e-12 * secondPowerMw * secondPowerMw)
            / Math.Pow(1 + secondPowerMw, 2));
        outcome.Receiver!.Noise.RinDbPerHz.ShouldBe(expected, 1e-9);
        outcome.Receiver.PeakPowerWatts.ShouldBe(0.00025 * (1 + secondPowerMw), 1e-10);
    }

    private static EyeAnalysisRequest Capture(AbsolutePowerCircuit fixture, Component receiver)
    {
        var (circuit, excitation) = TransientCircuitFactory.Capture(fixture.Canvas);
        return new(circuit, excitation, 25e9, PrbsOrder.Prbs7, 0.5,
            receiver.PhysicalPins.SelectMany(p => new[] { p.LogicalPin.IDInFlow, p.LogicalPin.IDOutFlow }).ToImmutableHashSet(),
            false, new("no signal", "below floor", "multiple"));
    }
}
