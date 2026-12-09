using System.Text.Json;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Tools;
using CAP.Avalonia.Services.AgentBridge.Tools.Analysis;
using CAP_Core.Analysis.EyeDiagram;
using CAP_Core.LightCalculation.Photodetection;
using Shouldly;
using Xunit;
using CAP.Avalonia.ViewModels.Analysis;
using System.Collections.Immutable;
using CAP_Core.LightCalculation.TimeDomainSimulation;

namespace UnitTests.Simulation.AbsolutePower;

public class NoiseBudgetToolTests
{
    [Fact]
    public void ProcessDetectorAndResponsivityOverrideReachPlacedAndClonedComponents()
    {
        var detector = new PhotodetectorDescription(0.9, 12, -19, 10e9, 1e-12, 1550, "custom", "test process");
        var draft = new CAP_DataAccess.Components.ComponentDraftMapper.DTOs.PdkComponentDraft
        {
            Name = "receiver",
            CompactModelParameters = new() { [PhotodetectorResolver.ResponsivityKey] = 0.6 }
        };
        var template = PdkTemplateConverter.ConvertToTemplate(draft, "test", null,
            process: new CAP_DataAccess.Components.ComponentDraftMapper.DTOs.ProcessDefinition { Photodetector = detector });
        var component = CAP.Avalonia.ViewModels.Library.ComponentTemplates.CreateFromTemplate(template, 0, 0);
        component.Photodetector!.ResponsivityAmpsPerWatt.ShouldBe(0.6);
        component.Photodetector.DarkCurrentNa.ShouldBe(12);
        ((CAP_Core.Components.Core.Component)component.Clone()).Photodetector.ShouldBeSameAs(component.Photodetector);
    }

    [Fact]
    public void EyeRequestUsesCapturedLaserWattsThroughTheCircuit()
    {
        var fixture = new AbsolutePowerCircuit();
        var source = fixture.AddSource(0.001);
        var sink = fixture.AddPassive(1);
        fixture.Connect(source, 1, sink, 0);
        var (circuit, excitation) = TransientCircuitFactory.Capture(fixture.Canvas);
        var ids = ImmutableHashSet.Create(sink.PhysicalPins[0].LogicalPin.IDInFlow);
        var request = new EyeAnalysisRequest(circuit, excitation, 25e9, PrbsOrder.Prbs7, 0.5,
            ids, false, new("no signal", "below floor", "multiple"));
        source.LaserOutputPowerMw = 1;
        var low = request.Solve();
        low.Error.ShouldBeNull();
        var (_, stronger) = TransientCircuitFactory.Capture(fixture.Canvas);
        var high = (request with { Excitation = stronger }).Solve();
        high.Error.ShouldBeNull();
        high.Metrics!.QFactor.ShouldBeGreaterThan(low.Metrics!.QFactor * 10);
        low.Metrics.BerEstimate.ShouldBeGreaterThan(high.Metrics.BerEstimate);
        request.Solve().Metrics.ShouldBe(low.Metrics);
    }

    [Theory]
    [InlineData(0.25)]
    [InlineData(0.5)]
    [InlineData(0.75)]
    public void WeakEyeMatchesAnalyticReceiverBudget(double thresholdRelative)
    {
        var fixture = new AbsolutePowerCircuit();
        var source = fixture.AddSource(0.001);
        var sink = fixture.AddPassive(1);
        fixture.Connect(source, 1, sink, 0);
        var (circuit, excitation) = TransientCircuitFactory.Capture(fixture.Canvas);
        var detector = new PhotodetectorDescription(1, 0, -20, 25e9, 1e-12, 1550, "custom", "analytic");
        var request = new EyeAnalysisRequest(circuit, excitation, 25e9, PrbsOrder.Prbs7,
            thresholdRelative, ImmutableHashSet.Create(sink.PhysicalPins[0].LogicalPin.IDInFlow),
            false, new("no signal", "below floor", "multiple")) { Detector = detector };

        var outcome = request.Solve();

        const double power = 1e-6;
        const double bandwidth = 18.75e9;
        double thermalVariance = 4 * 1.380649e-23 * 300 * bandwidth / 50;
        double shotVariance = 2 * 1.602176634e-19 * power * bandwidth;
        double rinVariance = Math.Pow(10, excitation.RinDbPerHz / 10) * power * power * bandwidth;
        double expectedQ = power / (Math.Sqrt(thermalVariance) +
            Math.Sqrt(thermalVariance + shotVariance + rinVariance));
        outcome.Error.ShouldBeNull();
        outcome.Metrics!.QFactor.ShouldBe(expectedQ, expectedQ * 1e-6);
        outcome.Metrics.BerEstimate.ShouldBe(0.5 * BerEstimator.Erfc(expectedQ / Math.Sqrt(2)), 1e-8);
    }

    [Fact]
    public async Task McpReportsAbsoluteNoiseAndEachDetector()
    {
        var circuit = new AbsolutePowerCircuit();
        var source = circuit.AddSource(1);
        var sink = circuit.AddPassive(1);
        sink.Photodetector = new(0.7, 42, -20, 10e9, 1e-12, 1550, "custom", "test receiver");
        circuit.Connect(source, 1, sink, 0);
        var session = new AgentDesignSession(circuit.Canvas, new CommandManager(), () => null,
            new ExampleDesignsService(new FileExampleCatalog()));
        var tool = new NoiseBudgetTool(session, new SimulationService());
        var result = await tool.ExecuteAsync(JsonSerializer.SerializeToElement(new { bit_rate_hz = 10e9 }));
        result.IsError.ShouldBeFalse();
        var json = JsonDocument.Parse(result.Content.Single().Text!).RootElement;
        var output = json.GetProperty("outputs").EnumerateArray().ShouldHaveSingleItem();
        output.GetProperty("component").GetString().ShouldBe(sink.Identifier);
        var budget = output.GetProperty("budget");
        budget.GetProperty("mark_power_watts").GetDouble().ShouldBe(0.001, 1e-12);
        var expected = ReceiverNoiseBudget.Calculate(0.001, new NoiseModel
            { Detector = sink.Photodetector, BandwidthHz = 7.5e9 });
        budget.GetProperty("snr").GetDouble().ShouldBe(expected.Snr, 1e-8);
        budget.GetProperty("q_factor").GetDouble().ShouldBe(expected.QFactor, 1e-10);
        budget.GetProperty("ber").GetDouble().ShouldBe(expected.Ber, 1e-20);
        foreach (var name in new[] { "shot_ampere", "thermal_ampere", "dark_current_ampere", "rin_ampere" })
            budget.GetProperty("mark").GetProperty(name).GetDouble().ShouldBeGreaterThan(0);
        output.GetProperty("detector").GetProperty("responsivityAmpsPerWatt").GetDouble().ShouldBe(0.7);

        circuit.Canvas.Components.Single(c => c.Component == source).LaserConfig!.RinDbPerHz = -120;
        var noisy = await tool.ExecuteAsync(JsonSerializer.SerializeToElement(new { bit_rate_hz = 10e9 }));
        noisy.IsError.ShouldBeFalse();
        var noisyJson = JsonDocument.Parse(noisy.Content.Single().Text!).RootElement;
        noisyJson.GetProperty("outputs")[0].GetProperty("rin_db_per_hz").GetDouble().ShouldBe(-120, 1e-10);
        noisyJson.GetProperty("outputs")[0].GetProperty("budget").GetProperty("q_factor").GetDouble()
            .ShouldBeLessThan(expected.QFactor);
    }
}
