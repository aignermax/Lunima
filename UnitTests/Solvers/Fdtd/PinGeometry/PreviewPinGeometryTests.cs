using CAP.Avalonia.Services.Solvers;
using CAP_Core.Export;
using CAP_Core.Solvers.Fdtd.PinGeometry;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.PinGeometry;

public class PreviewPinGeometryTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(17)]
    public void PreviewAndRequestShareCoreLayerSelection(int drawnLayer)
    {
        var preview = new NazcaPreviewResult
        {
            Pins = [new() { Name = "a0", Angle = 180, Width = 0.5 }, new() { Name = "b0", X = 20 }],
            Polygons = [new() { Layer = drawnLayer, Vertices = [(0, -0.25), (0.5, -0.25), (0.5, 0.25), (0, 0.25)] }]
        };
        var request = ComponentFdtdRequestFactory.BuildFromPreview(preview, ["a0", "b0"]);
        PreviewPinGeometry.Check(preview).ShouldBe(PinGeometryCheck.Check(request.Ports, request.Polygons));
        request.PinDiagnostics.ShouldBe(PreviewPinGeometry.Check(preview));
        request.WithTimeout(TimeSpan.FromMinutes(1)).PinDiagnostics.ShouldBe(request.PinDiagnostics);
        request.Polygons.Single().Layer.ShouldBe(1);
    }

    [Fact]
    public void NonCoreOverlaysCannotHideAMisplacedPin()
    {
        var preview = new NazcaPreviewResult
        {
            Pins = [new() { Name = "b0", X = 20 }],
            Polygons = [
                new() { Layer = 1, Vertices = [(0, -0.25), (0.5, -0.25), (0.5, 0.25), (0, 0.25)] },
                new() { Layer = 99, Vertices = [(0, -5), (20, -5), (20, 5), (0, 5)] }]
        };
        PreviewPinGeometry.Check(preview).Single().DistanceUm.ShouldBe(19.5);
    }

    [Fact]
    public void DeclaredWidthDoesNotHideMissingGeometry()
    {
        var preview = new NazcaPreviewResult
        {
            Pins = [new() { Name = "b0", X = 20, Width = 0.5 }]
        };
        PreviewPinGeometry.Check(preview).Single().IsError.ShouldBeTrue();
    }
}
