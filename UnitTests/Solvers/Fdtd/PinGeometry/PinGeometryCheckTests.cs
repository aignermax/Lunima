using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.PinGeometry;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.PinGeometry;

public class PinGeometryCheckTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(37)]
    [InlineData(90)]
    [InlineData(180)]
    public void EndFacesAndMeasuredWidthsAreRotationInvariant(double angle)
    {
        var end = Rotate(0.5, 0, angle);
        PinGeometryCheck.Check([
            new() { Name = "a0", Orientation = angle + 180, Width = 0.5 },
            new() { Name = "b0", X = end.X, Y = end.Y, Orientation = angle }
        ], [Rectangle(angle)]).ShouldBeEmpty();
    }

    [Fact]
    public void FieldExampleReportsPinAndExactDistance()
    {
        var diagnostic = PinGeometryCheck.Check([new() { Name = "b0", X = 20 }], [Rectangle()]).Single();
        diagnostic.PinName.ShouldBe("b0");
        diagnostic.Code.ShouldBe("Away");
        diagnostic.DistanceUm.ShouldBe(19.5);
        diagnostic.IsError.ShouldBeTrue();
    }

    [Fact]
    public void InwardEndIsAnError() =>
        PinGeometryCheck.Check([new() { Name = "a0" }], [Rectangle()]).Single().Code.ShouldBe("Inward");

    [Fact]
    public void WidthMismatchIsOnlyAWarning()
    {
        var diagnostic = PinGeometryCheck.Check([new() { X = 0.5, Width = 0.8 }], [Rectangle()]).Single();
        diagnostic.Code.ShouldBe("Width");
        diagnostic.IsError.ShouldBeFalse();
        diagnostic.DeclaredWidthUm.ShouldBe(0.8);
        diagnostic.MeasuredWidthUm.ShouldBe(0.5);
    }

    [Fact]
    public void InteriorPinsAreNotEndFaces() =>
        PinGeometryCheck.Check([new() { X = 0.25 }], [Rectangle()])
            .ShouldContain(d => d.IsError);

    [Fact]
    public void OutwardDirectionDoesNotRequireAnUnspecifiedAngleTolerance() =>
        PinGeometryCheck.Check([new() { X = 0.5, Orientation = 30 }], [Rectangle()]).ShouldBeEmpty();

    [Fact]
    public void TouchingPolygonsDoNotCreateAnEndInsideTheCore()
    {
        var second = new FdtdPolygon { Points = Rectangle().Points.Select(p => new FdtdPoint(p.X + 0.5, p.Y)).ToList() };
        PinGeometryCheck.Check([new() { X = 0.5 }], [Rectangle(), second]).Single().IsError.ShouldBeTrue();
    }

    [Fact]
    public void EmptyGeometryCannotValidateAPin() =>
        PinGeometryCheck.Check([new() { Name = "a0" }], []).Single().Code.ShouldBe("NoEnd");

    [Theory]
    [InlineData(-0.25)]
    [InlineData(0.25)]
    public void OutsideCornersHaveNoCoreOnBothSidesOfThePin(double y) =>
        PinGeometryCheck.Check([new() { X = 0.5, Y = y }], [Rectangle()]).Single().IsError.ShouldBeTrue();

    [Fact]
    public void TransversePolygonSeamStillHasAValidEndFace()
    {
        var bottom = new FdtdPolygon { Points = [new(0, -0.25), new(0.5, -0.25), new(0.5, 0), new(0, 0)] };
        var top = new FdtdPolygon { Points = [new(0, 0), new(0.5, 0), new(0.5, 0.25), new(0, 0.25)] };
        PinGeometryCheck.Check([new() { X = 0.5, Width = 0.5 }], [bottom, top]).ShouldBeEmpty();
    }

    private static FdtdPolygon Rectangle(double angle = 0) => new()
    {
        Layer = 1,
        Points = new[] { (0.0, -0.25), (0.5, -0.25), (0.5, 0.25), (0.0, 0.25) }
            .Select(p => Rotate(p.Item1, p.Item2, angle)).ToList()
    };

    private static FdtdPoint Rotate(double x, double y, double angle)
    {
        var r = angle * Math.PI / 180;
        return new(x * Math.Cos(r) - y * Math.Sin(r), x * Math.Sin(r) + y * Math.Cos(r));
    }
}
