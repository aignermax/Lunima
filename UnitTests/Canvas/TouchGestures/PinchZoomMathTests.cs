using Avalonia;
using CAP.Avalonia.Controls.Canvas.TouchGestures;
using CAP.Avalonia.ViewModels.Canvas;
using Shouldly;
using Xunit;

namespace UnitTests.Canvas.TouchGestures;

/// <summary>Two-finger viewport math: pinch zooms around the centroid, moving both fingers pans.</summary>
public class PinchZoomMathTests
{
    private static readonly CanvasViewport Start = new(Zoom: 1.5, PanX: 40, PanY: -25);

    [Theory]
    [InlineData(2.0)]
    [InlineData(0.5)]
    [InlineData(1.0)]
    public void Pinch_KeepsTheCanvasPointUnderTheCentroidFixed(double scale)
    {
        var centroid = new Point(300, 180);
        var anchor = Start.ScreenToCanvas(centroid);

        var result = PinchZoomMath.Apply(Start, centroid, 100, centroid, 100 * scale);

        result.Zoom.ShouldBe(Start.Zoom * scale, 1e-9);
        var after = result.CanvasToScreen(anchor);
        after.X.ShouldBe(centroid.X, 1e-9);
        after.Y.ShouldBe(centroid.Y, 1e-9);
    }

    [Fact]
    public void TwoFingerPan_MovesTheViewByTheCentroidDelta()
    {
        var result = PinchZoomMath.Apply(Start, new Point(200, 200), 120, new Point(260, 170), 120);

        result.Zoom.ShouldBe(Start.Zoom, 1e-12);
        result.PanX.ShouldBe(Start.PanX + 60, 1e-9);
        result.PanY.ShouldBe(Start.PanY - 30, 1e-9);
    }

    [Fact]
    public void PanAndZoomTogether_TheStartAnchorFollowsTheMovingCentroid()
    {
        var startCentroid = new Point(150, 120);
        var anchor = Start.ScreenToCanvas(startCentroid);
        var centroid = new Point(400, 90);

        var result = PinchZoomMath.Apply(Start, startCentroid, 80, centroid, 200);

        var after = result.CanvasToScreen(anchor);
        after.X.ShouldBe(centroid.X, 1e-9);
        after.Y.ShouldBe(centroid.Y, 1e-9);
    }

    [Theory]
    [InlineData(1000.0, CanvasZoomLimits.Max)]
    [InlineData(0.0001, CanvasZoomLimits.Min)]
    public void Zoom_IsClampedToTheCanvasLimits(double scale, double expected)
    {
        PinchZoomMath.ScaledZoom(1.0, 100_000, 100_000 * scale).ShouldBe(expected, 1e-12);
    }

    [Fact]
    public void ClampedZoom_StillKeepsTheAnchorUnderTheCentroid()
    {
        var centroid = new Point(320, 200);
        var anchor = Start.ScreenToCanvas(centroid);

        var result = PinchZoomMath.Apply(Start, centroid, 10, centroid, 100_000);

        result.Zoom.ShouldBe(CanvasZoomLimits.Max);
        result.CanvasToScreen(anchor).X.ShouldBe(centroid.X, 1e-9);
    }

    [Fact]
    public void DegenerateSpread_KeepsTheZoom()
    {
        PinchZoomMath.ScaledZoom(2.0, 0.2, 300).ShouldBe(2.0);
        PinchZoomMath.ScaledZoom(2.0, 300, 0).ShouldBe(2.0);
    }

    [Fact]
    public void CentroidAndSpread_OfTwoFingers()
    {
        var a = new Point(100, 100);
        var b = new Point(130, 140);

        PinchZoomMath.Centroid(a, b).ShouldBe(new Point(115, 120));
        PinchZoomMath.Spread(a, b).ShouldBe(50, 1e-12);
    }
}
