using System.Numerics;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Analysis.OnaAnalysis;
using CAP_Core.Analysis.WavelengthSpectrum;
using CAP_Core.Components.Core;
using CAP_Core.ExternalPorts;
using CAP_Core.Grid;
using CAP_Core.LightCalculation;
using Shouldly;
using UnitTests.Integration;
using Xunit;

namespace UnitTests.Scope;

/// <summary>
/// The shipped Mach-Zehnder example simulates as a linear, passive photonic circuit: light
/// reaches both detectors, no more power leaves than enters, and the transmission does not
/// depend on the input power — doubling the input amplitude leaves every output's share of
/// the input unchanged, which a power-dependent (nonlinear) element would break.
/// </summary>
public class ShippedExampleLinearSimulationTests
{
    private const string ExampleFileName = "Mach-Zehnder Interferometer.lun";
    private const int CenterWavelengthNm = 1550;
    private const double LinearityTolerance = 1e-9;
    private const double PassivityMargin = 1e-9;

    [Fact]
    public async Task MachZehnderExample_SimulatesLinearlyAndPassively()
    {
        var (canvas, fileOps, _) = await MziFringeAnalysis.LoadExample(ExampleFileName);
        await fileOps.PostLoadRouting;
        var outputs = new[] { Pin(canvas, "mzi_detector_bar", "in"), Pin(canvas, "mzi_detector_cross", "in") };

        var unit = await OutputPowersAsync(canvas, outputs, amplitude: 1.0);
        var doubled = await OutputPowersAsync(canvas, outputs, amplitude: 2.0);

        unit.Sum().ShouldBeGreaterThan(0, "light must reach the detectors");
        unit.Sum().ShouldBeLessThanOrEqualTo(1.0 + PassivityMargin, "a passive circuit never emits more than it receives");
        for (int i = 0; i < unit.Length; i++)
            doubled[i].ShouldBe(unit[i], LinearityTolerance,
                "the transmission of a linear circuit is independent of the input power");
    }

    private static PhysicalPin Pin(DesignCanvasViewModel canvas, string identifier, string pinName) =>
        MziFringeAnalysis.FindPin(MziFringeAnalysis.FindComponent(canvas, identifier), pinName);

    private static async Task<double[]> OutputPowersAsync(
        DesignCanvasViewModel canvas, IReadOnlyList<PhysicalPin> outputs, double amplitude)
    {
        var input = Pin(canvas, "mzi_input_coupler", "fiber");
        var ports = new PhysicalExternalPortManager();
        ports.AddLightSource(new ExternalInput("laser", LaserType.Red, 0, new Complex(amplitude, 0)), input.LogicalPin!.IDInFlow);
        var tiles = new ComponentListTileManager();
        foreach (var component in canvas.Components)
            tiles.AddComponent(component.Component);
        var grid = GridManager.CreateForSimulation(tiles, canvas.ConnectionManager, ports);
        var sweeper = new WavelengthSweeper(new SystemMatrixBuilder(grid), ports);
        var sweep = await sweeper.RunSweepAsync(new WavelengthSweepConfiguration(CenterWavelengthNm, CenterWavelengthNm + 1, 2), grid);
        return outputs
            .Select(pin => TransmissionSpectrumBuilder.DbToLinear(sweep.DataPoints[0].InsertionLossDb[pin.LogicalPin!.IDInFlow]))
            .ToArray();
    }
}
