using System.Numerics;
using System.Text.Json;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Tools;
using CAP.Avalonia.Services.AgentBridge.Tools.Analysis;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;
using CAP_Core.Components.Connections;
using CAP_Core.Analysis.EyeDiagram;
using Shouldly;
using Xunit;

namespace UnitTests.Simulation.AbsolutePower;

public class NoiseBudgetSourceTests
{
    [Fact]
    public async Task DisconnectedNoisyLaserDoesNotChangeExistingReceiver()
    {
        var circuit = new AbsolutePowerCircuit();
        var source = circuit.AddSource(1);
        var sink = circuit.AddPassive(1);
        circuit.Connect(source, 1, sink, 0);
        var before = (await Report(circuit)).GetProperty("outputs")[0];
        var noisy = circuit.AddSource(1);
        SetLaser(circuit, noisy, -100, 1550);
        var otherSink = circuit.AddPassive(1);
        circuit.Connect(noisy, 1, otherSink, 0);
        var outputs = (await Report(circuit)).GetProperty("outputs").EnumerateArray().ToArray();
        outputs.Length.ShouldBe(2);
        var unchanged = outputs.Single(o => o.GetProperty("component_instance_id").GetGuid() == sink.Id);
        unchanged.GetProperty("budget").GetRawText().ShouldBe(before.GetProperty("budget").GetRawText());
        outputs.Single(o => o.GetProperty("component_instance_id").GetGuid() == otherSink.Id)
            .GetProperty("rin_db_per_hz").GetDouble().ShouldBe(-100, 1e-10);
    }

    [Theory]
    [InlineData(false, 0.125)]
    [InlineData(true, 0.125)]
    [InlineData(true, 0.0)]
    public async Task CombinedSourcesUseReceivedContributions(bool sameWavelength, double secondTransfer)
    {
        var circuit = new AbsolutePowerCircuit();
        var first = circuit.AddSource(1);
        var second = circuit.AddSource(4);
        SetLaser(circuit, first, -140, 1550);
        SetLaser(circuit, second, -120, sameWavelength ? 1550 : 1310);
        var combiner = circuit.AddPassive(3, (0, 2, new Complex(0.5, 0)), (1, 2, new Complex(secondTransfer, 0)));
        var sink = circuit.AddPassive(1);
        circuit.Connect(first, 1, combiner, 0);
        circuit.Connect(second, 1, combiner, 1);
        circuit.Connect(combiner, 2, sink, 0);
        var output = (await Report(circuit)).GetProperty("outputs").EnumerateArray().ShouldHaveSingleItem();
        var firstField = 0.5;
        var secondField = 2 * secondTransfer;
        var totalField = firstField + secondField;
        var watts = (sameWavelength ? totalField * totalField
            : firstField * firstField + secondField * secondField) / 1000;
        var firstResponse = firstField * (sameWavelength ? totalField : firstField) / 1000;
        var secondResponse = secondField * (sameWavelength ? totalField : secondField) / 1000;
        var expectedRin = Math.Sqrt((1e-14 * firstResponse * firstResponse
            + 1e-12 * secondResponse * secondResponse) * 7.5e9);
        var budget = output.GetProperty("budget");
        budget.GetProperty("mark_power_watts").GetDouble().ShouldBe(watts, 1e-12);
        budget.GetProperty("mark").GetProperty("rin_ampere").GetDouble().ShouldBe(expectedRin, 1e-12);
    }

    [Fact]
    public async Task SpectralSamplesOfOneLaserShareItsIntensityNoise()
    {
        var circuit = new AbsolutePowerCircuit();
        var source = circuit.AddSource(1);
        var sink = circuit.AddPassive(1);
        circuit.Connect(source, 1, sink, 0);
        var config = circuit.Canvas.Components.Single(vm => vm.Component == source).LaserConfig!;
        config.LineShape = CAP_Core.ExternalPorts.LaserSpectrum.LaserLineShape.Gaussian;
        config.LinewidthFwhmNm = 4;
        config.RinDbPerHz = -120;
        var output = (await Report(circuit)).GetProperty("outputs")[0];
        output.GetProperty("rin_db_per_hz").GetDouble().ShouldBe(-120, 1e-10);
        output.GetProperty("budget").GetProperty("mark_power_watts").GetDouble().ShouldBe(0.001, 1e-12);
        output.GetProperty("budget").GetProperty("mark").GetProperty("rin_ampere").GetDouble()
            .ShouldBe(Math.Sqrt(1e-12 * 0.001 * 0.001 * 7.5e9), 1e-12);
    }

    [Fact]
    public async Task DarkReceiverReportsZeroRinAndFiniteBudget()
    {
        var circuit = new AbsolutePowerCircuit();
        var source = circuit.AddSource(0);
        var sink = circuit.AddPassive(1);
        circuit.Connect(source, 1, sink, 0);
        var output = (await Report(circuit)).GetProperty("outputs")[0];
        output.GetProperty("rin_db_per_hz").ValueKind.ShouldBe(JsonValueKind.Null);
        var budget = output.GetProperty("budget");
        budget.GetProperty("q_factor").GetDouble().ShouldBe(0);
        budget.GetProperty("ber").GetDouble().ShouldBe(0.5);
        budget.GetProperty("mark").GetProperty("rin_ampere").GetDouble().ShouldBe(0);
    }

    [Fact]
    public async Task NestedGroupReportsEveryDetectorWithItsOwnParameters()
    {
        var circuit = new AbsolutePowerCircuit();
        var source = circuit.AddSource(1);
        var splitter = circuit.AddPassive(3, (0, 1, Math.Sqrt(0.5)), (0, 2, Math.Sqrt(0.5)));
        var first = circuit.AddPassive(1);
        var second = circuit.AddPassive(1);
        first.Photodetector = new(0.4, 12, -20, 10e9, 1e-12, 1550, "custom", "first");
        second.Photodetector = new(0.9, 80, -20, 10e9, 1e-12, 1550, "custom", "second");
        circuit.Connect(source, 1, splitter, 0);
        circuit.Connect(splitter, 1, first, 0);
        circuit.Connect(splitter, 2, second, 0);
        var inner = new ComponentGroup("receivers");
        foreach (var vm in circuit.Canvas.Components.ToArray()) inner.AddChild(vm.Component);
        foreach (var wire in circuit.Canvas.ConnectionManager.Connections.ToArray())
        {
            inner.AddInternalPath(new FrozenWaveguidePath { StartPin = wire.StartPin, EndPin = wire.EndPin,
                Path = UnitTests.Simulation.Snapshots.SnapshotPhysicsOracle.Path(0) });
            circuit.Canvas.ConnectionManager.RemoveConnection(wire);
        }
        var outer = new ComponentGroup("outer");
        outer.AddChild(inner);
        circuit.Canvas.Components.Clear();
        circuit.Canvas.Connections.Clear();
        circuit.Canvas.Components.Add(new ComponentViewModel(outer));
        var outputs = (await Report(circuit)).GetProperty("outputs").EnumerateArray().ToArray();
        outputs.Length.ShouldBe(2);
        foreach (var detector in new[] { first, second })
        {
            var output = outputs.Single(o => o.GetProperty("component_instance_id").GetGuid() == detector.Id);
            var expected = ReceiverNoiseBudget.Calculate(0.0005,
                new NoiseModel { Detector = detector.Photodetector, BandwidthHz = 7.5e9 });
            output.GetProperty("budget").GetProperty("q_factor").GetDouble().ShouldBe(expected.QFactor, 1e-8);
            output.GetProperty("budget").GetProperty("mark").GetProperty("dark_current_ampere").GetDouble()
                .ShouldBe(expected.Mark.DarkCurrentAmpere, 1e-12);
            output.GetProperty("detector").GetProperty("responsivityAmpsPerWatt").GetDouble()
                .ShouldBe(detector.Photodetector!.ResponsivityAmpsPerWatt);
        }
    }

    [Fact]
    public async Task ExternallyWiredGroupPinReportsItsPassiveReceiver()
    {
        var circuit = new AbsolutePowerCircuit();
        var source = circuit.AddSource(1);
        var sink = circuit.AddPassive(1);
        sink.Photodetector = new(0.7, 42, -20, 10e9, 1e-12, 1550, "custom", "group receiver");
        var group = new ComponentGroup("receiver");
        group.AddChild(sink);
        group.AddExternalPin(new GroupPin { Name = "input", InternalPin = sink.PhysicalPins[0] });
        group.SyncPhysicalPinsFromExternalPins();
        circuit.Canvas.Components.Remove(circuit.Canvas.Components.Single(vm => vm.Component == sink));
        circuit.Canvas.Components.Add(new ComponentViewModel(group));
        circuit.Connect(source, 1, group, 0);
        circuit.AddPassive(1);

        group.PhysicalPins[0].ShouldNotBeSameAs(sink.PhysicalPins[0]);
        group.PhysicalPins[0].LogicalPin.ShouldBeSameAs(sink.PhysicalPins[0].LogicalPin);
        var output = (await Report(circuit)).GetProperty("outputs").EnumerateArray().ShouldHaveSingleItem();
        output.GetProperty("component_instance_id").GetGuid().ShouldBe(sink.Id);
        var budget = output.GetProperty("budget");
        var expected = ReceiverNoiseBudget.Calculate(0.001,
            new NoiseModel { Detector = sink.Photodetector, BandwidthHz = 7.5e9 });
        budget.GetProperty("mark_power_watts").GetDouble().ShouldBe(0.001, 1e-12);
        budget.GetProperty("snr").GetDouble().ShouldBe(expected.Snr, 1e-8);
        budget.GetProperty("q_factor").GetDouble().ShouldBe(expected.QFactor, 1e-10);
        budget.GetProperty("ber").GetDouble().ShouldBe(expected.Ber, 1e-20);
        foreach (var name in new[] { "shot_ampere", "thermal_ampere", "dark_current_ampere", "rin_ampere" })
            budget.GetProperty("mark").GetProperty(name).GetDouble().ShouldBeGreaterThan(0);
    }

    private static void SetLaser(AbsolutePowerCircuit circuit, Component source, double rin, int wavelength)
    {
        var config = circuit.Canvas.Components.Single(vm => vm.Component == source).LaserConfig!;
        config.RinDbPerHz = rin;
        config.WavelengthNm = wavelength;
    }

    private static async Task<JsonElement> Report(AbsolutePowerCircuit circuit)
    {
        var session = new AgentDesignSession(circuit.Canvas, new CommandManager(), () => null,
            new ExampleDesignsService(new FileExampleCatalog()));
        var result = await new NoiseBudgetTool(session, new SimulationService())
            .ExecuteAsync(JsonSerializer.SerializeToElement(new { bit_rate_hz = 10e9 }));
        result.IsError.ShouldBeFalse();
        using var document = JsonDocument.Parse(result.Content.Single().Text!);
        return document.RootElement.Clone();
    }
}
