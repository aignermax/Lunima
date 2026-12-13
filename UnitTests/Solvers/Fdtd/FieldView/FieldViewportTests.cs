using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using CAP_Core.Solvers.Fdtd.FieldView;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.FieldView;

/// <summary>Zoom and pan math of the light-field view: cursor-anchored zoom, clamping, fit.</summary>
public class FieldViewportTests
{
    private const double Width = 400;
    private const double Height = 300;
    private const double Tolerance = 1e-9;

    [Fact]
    public void Fit_IsTheIdentity()
    {
        var fit = FieldViewport.Fit;

        fit.IsFit.ShouldBeTrue();
        fit.ToView(123, 45).ShouldBe((123.0, 45.0));
    }

    [Theory]
    [InlineData(200, 150, 2)]
    [InlineData(37, 260, 1.25)]
    [InlineData(390, 10, 4)]
    public void ZoomAt_KeepsThePointUnderTheCursor(double x, double y, double factor)
    {
        var start = FieldViewport.Fit.ZoomAt(120, 80, 2, Width, Height);
        var before = start.FromView(x, y);

        var zoomed = start.ZoomAt(x, y, factor, Width, Height);

        var (viewX, viewY) = zoomed.ToView(before.X, before.Y);
        viewX.ShouldBe(x, Tolerance);
        viewY.ShouldBe(y, Tolerance);
        zoomed.Scale.ShouldBe(2 * factor, Tolerance);
    }

    [Fact]
    public void ZoomAt_ClampsTheScale()
    {
        var max = FieldViewport.Fit.ZoomAt(10, 10, 1000, Width, Height);
        var min = max.ZoomAt(10, 10, 1e-6, Width, Height);

        max.Scale.ShouldBe(FieldViewport.MaxScale);
        min.Scale.ShouldBe(FieldViewport.MinScale);
        min.IsFit.ShouldBeTrue("zooming all the way out returns to the fitted view");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ZoomAt_IgnoresInvalidFactors(double factor)
    {
        var start = FieldViewport.Fit.ZoomAt(100, 100, 3, Width, Height);

        start.ZoomAt(50, 50, factor, Width, Height).ShouldBe(start);
    }

    [Fact]
    public void PanBy_MovesTheDrawingButNeverPastItsEdges()
    {
        var zoomed = FieldViewport.Fit.ZoomAt(Width / 2, Height / 2, 2, Width, Height);

        var moved = zoomed.PanBy(30, -20, Width, Height);
        moved.OffsetX.ShouldBe(zoomed.OffsetX + 30, Tolerance);
        moved.OffsetY.ShouldBe(zoomed.OffsetY - 20, Tolerance);

        var farRight = zoomed.PanBy(10_000, 10_000, Width, Height);
        farRight.OffsetX.ShouldBe(0);
        farRight.OffsetY.ShouldBe(0);
        var farLeft = zoomed.PanBy(-10_000, -10_000, Width, Height);
        farLeft.OffsetX.ShouldBe(Width * (1 - zoomed.Scale), Tolerance);
        farLeft.OffsetY.ShouldBe(Height * (1 - zoomed.Scale), Tolerance);
    }

    [Fact]
    public void PanBy_AtTheFittedView_StaysFitted()
    {
        FieldViewport.Fit.PanBy(50, 50, Width, Height).IsFit.ShouldBeTrue();
    }

    [Fact]
    public void ClampedTo_ASmallerView_KeepsTheDrawingCovering()
    {
        var zoomed = FieldViewport.Fit.ZoomAt(Width, Height, 2, Width, Height);

        var shrunk = zoomed.ClampedTo(Width / 4, Height / 4);

        shrunk.OffsetX.ShouldBeGreaterThanOrEqualTo(Width / 4 * (1 - shrunk.Scale));
        shrunk.OffsetY.ShouldBeGreaterThanOrEqualTo(Height / 4 * (1 - shrunk.Scale));
    }

    [Fact]
    public void ZoomedTransform_ScalesAndShiftsTheFittedMapping()
    {
        var fitted = FdtdFieldViewTransform.Fit(-2, -2, 4, 4, 300, 300);

        var zoomed = fitted.Zoomed(2, -100, -50);

        zoomed.Scale.ShouldBe(fitted.Scale * 2, Tolerance);
        var (fx, fy) = fitted.ToView(1, 1);
        var (zx, zy) = zoomed.ToView(1, 1);
        zx.ShouldBe(fx * 2 - 100, Tolerance);
        zy.ShouldBe(fy * 2 - 50, Tolerance);
    }
}
