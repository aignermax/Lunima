using System.Numerics;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.FieldView;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.FieldView;

/// <summary>Heat-map alignment with the outline and the field-vs-|S21|² physics check.</summary>
public class FdtdFieldPhysicsAndAlignmentTests
{
    [Fact]
    public void Transform_MapsTheFieldCornersOntoTheViewportWithYFlipped()
    {
        var field = SyntheticFieldFactory.Bend();
        var transform = FdtdFieldViewTransform.Fit(field, 300, 300);

        transform.ToView(field.MinX, field.MaxY).ShouldBe((0.0, 0.0));
        var (x, y) = transform.ToView(field.MaxX, field.MinY);
        x.ShouldBe(300, 1e-9);
        y.ShouldBe(300, 1e-9);
    }

    [Fact]
    public void Transform_KeepsMicrometresSquareAndCentresTheField()
    {
        var field = SyntheticFieldFactory.Bend();
        var transform = FdtdFieldViewTransform.Fit(field, 600, 300);

        transform.Scale.ShouldBe(50, 1e-9); // 6 µm span into 300 px
        transform.OffsetX.ShouldBe(150, 1e-9);
        transform.OffsetY.ShouldBe(0, 1e-9);
    }

    [Fact]
    public void Outline_AndHeatMapPeak_LandOnTheSameViewPixel()
    {
        var field = SyntheticFieldFactory.Bend(size: 120);
        var transform = FdtdFieldViewTransform.Fit(field, 480, 480);
        // Middle of the arc, on the waveguide centre line: |E|² must peak there.
        var angle = Math.PI / 4;
        var cx = SyntheticFieldFactory.Radius * Math.Sin(angle);
        var cy = SyntheticFieldFactory.Radius - SyntheticFieldFactory.Radius * Math.Cos(angle);

        var index = FdtdFieldViewTransform.PixelIndexAt(field, cx, cy);
        var map = field.Intensity[0];
        map[index].ShouldBeGreaterThan(0.9f);
        // 0.5 µm off the guide (outside the outline) the light is gone.
        map[FdtdFieldViewTransform.PixelIndexAt(field, cx + 0.5, cy - 0.5)].ShouldBeLessThan(0.05f);

        // The view position of that point is inside the drawn image rectangle at the same
        // relative place the pixel occupies in the bitmap (row 0 of the bitmap = top).
        var (vx, vy) = transform.ToView(cx, cy);
        var col = index % field.Width;
        var rowFromTop = field.Height - 1 - index / field.Width;
        Math.Floor(vx / transform.Scale / ((field.MaxX - field.MinX) / field.Width)).ShouldBe(col);
        Math.Floor(vy / transform.Scale / ((field.MaxY - field.MinY) / field.Height)).ShouldBe(rowFromTop);
    }

    [Fact]
    public void PixelIndexAt_OutsideTheGrid_IsMinusOne()
    {
        var field = SyntheticFieldFactory.Bend();

        FdtdFieldViewTransform.PixelIndexAt(field, field.MaxX + 0.1, 0).ShouldBe(-1);
        FdtdFieldViewTransform.PixelIndexAt(field, 0, field.MinY - 0.1).ShouldBe(-1);
    }

    [Fact]
    public void PowerCheck_RealBend_IndependentOverlapAgreesWithS21WithinTolerance()
    {
        var power = new FdtdFieldPortPower("o1", "o2", 1.55, 55.66, 55.23, 295.46, 243.73);

        var check = FdtdFieldPowerCheck.Evaluate(power, 0.8047);

        check.FieldTransmission.ShouldBe(243.73 / 295.46, 1e-12);
        check.Agrees.ShouldBeTrue();
        check.Deviation.ShouldBe(0.020, 0.001);
        check.Deviation.ShouldBeLessThan(check.Tolerance);
    }

    [Fact]
    public void PowerCheck_DiffersBeyondTheTolerance()
    {
        var power = new FdtdFieldPortPower("o1", "o2", 1.55, 1, 1, 1, 0.70);

        var check = FdtdFieldPowerCheck.Evaluate(power, 0.80);

        check.Tolerance.ShouldBe(Math.Max(FdtdFieldPowerCheck.AbsoluteTolerance, 0.05 * 0.80), 1e-12);
        check.Agrees.ShouldBeFalse();
    }

    [Fact]
    public void PowerCheck_FlagsLightOutsideTheFundamentalMode()
    {
        // Real 2D Meep run of a 90° SOI bend (R = 2 µm, 500 nm wide): 99 % of the light
        // reaches o2; the field overlap puts 82.5 % of it in the fundamental mode (|S21|² 0.805).
        var power = new FdtdFieldPortPower("o1", "o2", 1.55, 55.66, 55.23, 295.46, 243.73);

        var check = FdtdFieldPowerCheck.Evaluate(power, 0.8047);

        check.TotalTransmission.ShouldBe(0.9923, 1e-3);
        check.NonFundamentalShare.ShouldBe(0.17, 0.01);
        check.HasNonFundamentalPower.ShouldBeTrue();
    }

    [Fact]
    public void PowerCheck_SingleModeStraight_HasNoNonFundamentalNote()
    {
        var power = new FdtdFieldPortPower("o1", "o2", 1.55, 62.82, 62.83, 321.89, 321.69);

        var check = FdtdFieldPowerCheck.Evaluate(power, 0.9921);

        check.Agrees.ShouldBeTrue();
        check.HasNonFundamentalPower.ShouldBeFalse();
    }

    [Fact]
    public void PowerCheck_FromResult_UsesTheMatchingEntryAtTheNearestWavelength()
    {
        var result = new FdtdSMatrixResult
        {
            Success = true,
            Ports = new[] { "o1", "o2" },
            Wavelengths = new[] { 1.50, 1.55, 1.60 },
            Entries = new[]
            {
                new FdtdSEntry { Key = "o1@0,o1@0", Values = new[] { Complex.Zero, Complex.Zero, Complex.Zero } },
                new FdtdSEntry { Key = "o2@0,o1@0", Values = new[] { new Complex(0.1, 0), new Complex(0.6, 0.6), new Complex(0.2, 0) } },
            },
        };
        var power = new FdtdFieldPortPower("o1", "o2", 1.551, 1, 1, 1, 0.72);

        var check = FdtdFieldPowerCheck.Evaluate(power, result);

        check.ShouldNotBeNull();
        check.SMatrixTransmission.ShouldBe(0.72, 1e-12);
        check.Agrees.ShouldBeTrue();
    }

    [Fact]
    public void PowerCheck_WithoutPortPowerOrEntry_IsNull()
    {
        var result = new FdtdSMatrixResult { Success = true, Wavelengths = new[] { 1.55 } };

        FdtdFieldPowerCheck.Evaluate(null, result).ShouldBeNull();
        FdtdFieldPowerCheck.Evaluate(new FdtdFieldPortPower("o1", "o2", 1.55, 1, 1, 1, 1), result).ShouldBeNull();
    }

    [Fact]
    public void PowerCheck_Stored_RepeatsTheCheckFromTheStampedS21()
    {
        var power = new FdtdFieldPortPower("o1", "o2", 1.55, 1, 1, 1, 0.8) { SMatrixTransmission = 0.8 };

        FdtdFieldPowerCheck.EvaluateStored(power)!.Agrees.ShouldBeTrue();
        FdtdFieldPowerCheck.EvaluateStored(power with { SMatrixTransmission = null }).ShouldBeNull();
    }
}
