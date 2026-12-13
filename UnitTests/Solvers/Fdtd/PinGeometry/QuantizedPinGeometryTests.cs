using System.Text.Json;
using CAP.Avalonia.Controls.Canvas.ComponentPreview;
using CAP.Avalonia.Services.Solvers;
using CAP_Core.Export;
using CAP_Core.Solvers.Fdtd.PinGeometry;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.PinGeometry;

public class QuantizedPinGeometryTests
{
    [Theory]
    [InlineData(37, 0.001)]
    [InlineData(143, 0.001)]
    [InlineData(217, 0.001)]
    [InlineData(323, 0.001)]
    [InlineData(37, 0.01)]
    [InlineData(37, 0.0001)]
    public void QuantizedPreviewAndPreflightAcceptBothUnroundedEndPins(double angle, double grid)
    {
        var preview = Preview(angle, grid);
        preview.Success.ShouldBeTrue();
        preview.Polygons.Single().CoordinateResolutionUm.ShouldBe(grid);
        PreviewPinGeometry.Check(preview).ShouldBeEmpty();
        PreviewPinGeometry.Check(Preview(angle, grid, width: 0.5)).ShouldBeEmpty();
        var request = ComponentFdtdRequestFactory.BuildFromPreview(preview, ["a0", "b0"]);
        request.PinDiagnostics.ShouldBeEmpty();
        request.GeometryWarnings.ShouldBeEmpty();
        request.Ports[1].Width.ShouldBe(0.5, 2 * grid);
    }

    [Theory]
    [InlineData(0.001)]
    [InlineData(0.01)]
    [InlineData(0.0001)]
    public void QuantizationDoesNotHideRealPositionDirectionOrWidthErrors(double grid)
    {
        PreviewPinGeometry.Check(Preview(37, grid, offset: 4 * grid))
            .ShouldContain(d => d.PinName == "b0" && d.Code == "Away" && d.IsError);
        PreviewPinGeometry.Check(Preview(37, grid, offset: -4 * grid))
            .ShouldContain(d => d.PinName == "b0" && d.IsError);
        PreviewPinGeometry.Check(Preview(37, grid, inward: true))
            .ShouldContain(d => d.PinName == "b0" && d.Code == "Inward" && d.IsError);
        PreviewPinGeometry.Check(Preview(37, grid, width: 0.5 + 4 * grid))
            .ShouldContain(d => d.PinName == "b0" && d.Code == "Width" && !d.IsError);
    }

    [Fact]
    public void CachedPreviewPreservesNondefaultExportGrid()
    {
        var restored = NazcaPreviewResultDto.Deserialize(NazcaPreviewResultDto.Serialize(Preview(37, 0.01)));
        restored.ShouldNotBeNull();
        restored.Polygons.Single().CoordinateResolutionUm.ShouldBe(0.01);
    }

    private static NazcaPreviewResult Preview(double angle, double grid,
        double offset = 0, bool inward = false, double? width = null)
    {
        var radians = angle * Math.PI / 180;
        double[] Rotate(double x, double y) =>
            [x * Math.Cos(radians) - y * Math.Sin(radians), x * Math.Sin(radians) + y * Math.Cos(radians)];
        var vertices = new[] { (0.0, -0.25), (0.5, -0.25), (0.5, 0.25), (0.0, 0.25) }
            .Select(p => Rotate(p.Item1, p.Item2).Select(v => Math.Round(v / grid) * grid).ToArray()).ToArray();
        var end = Rotate(0.5 + offset, 0);
        return NazcaComponentPreviewService.ParseOutput(JsonSerializer.Serialize(new
        {
            success = true,
            bbox = new { xmin = -1, ymin = -1, xmax = 1, ymax = 1 },
            polygons = new[] { new { layer = 1, vertices, coordinate_resolution_um = grid } },
            pins = new[]
            {
                new { name = "a0", x = 0.0, y = 0.0, angle = angle + 180, width = (double?)0.5 },
                new { name = "b0", x = end[0], y = end[1], angle = angle + (inward ? 180 : 0), width }
            }
        }));
    }
}
