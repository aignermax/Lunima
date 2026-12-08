using System.Numerics;
using System.Text.Json;
using CAP.Avalonia.Services.AgentBridge.Tools.Analysis;
using Shouldly;
using Xunit;

namespace UnitTests.Simulation.AbsolutePower;

/// <summary>Report coverage for interference that differs between normalized and absolute fields.</summary>
public class SimulationReportTests
{
    /// <summary>A normalized dark port can still carry absolute optical power.</summary>
    [Theory]
    [InlineData(false, 0.5)]
    [InlineData(true, 2.5)]
    public async Task OpenEnds_IncludeAbsolutePowerAfterNormalizedDestructiveInterference(bool distinctWavelengths, double expectedMw)
    {
        var circuit = new AbsolutePowerCircuit();
        var strong = circuit.AddSource(4.0);
        var weak = circuit.AddSource(1.0);
        if (distinctWavelengths)
            circuit.Canvas.Components.Single(c => c.Component == weak).LaserConfig!.WavelengthNm = 1560;
        var split = new Complex(1 / Math.Sqrt(2), 0);
        var combiner = circuit.AddPassive(3, (0, 2, split), (1, 2, -split));
        circuit.Connect(strong, 1, combiner, 0);
        circuit.Connect(weak, 1, combiner, 1);

        var result = await circuit.SimulateAsync();
        var report = JsonSerializer.SerializeToElement(SimulationReport.Build(circuit.Canvas, result, false));

        var output = report.GetProperty("OpenEnds").EnumerateArray().ShouldHaveSingleItem();
        output.GetProperty("Pin").GetString().ShouldBe($"{combiner.Identifier}.p2");
        output.GetProperty("Power").GetDouble().ShouldBe(0.0, 1e-12);
        output.GetProperty("PowerMw").GetDouble().ShouldBe(expectedMw, 1e-12);
        output.GetProperty("PowerDbm").GetDouble().ShouldBe(10 * Math.Log10(expectedMw), 1e-10);
    }
}
