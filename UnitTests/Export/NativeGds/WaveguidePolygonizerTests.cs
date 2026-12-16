using CAP_Core.Export.NativeGds;
using CAP_Core.Export.NativeGds.Gdsii;
using CAP_Core.Routing;
using Shouldly;
using Xunit;

namespace UnitTests.Export.NativeGds;

/// <summary>Arc tolerance, Y convention and GDS vertex limits of <see cref="WaveguidePolygonizer"/>.</summary>
public class WaveguidePolygonizerTests
{
    private const double Width = 0.45;

    [Theory]
    [InlineData(50, 0, 90)]
    [InlineData(10, 45, -90)]
    [InlineData(200, 180, 30)]
    [InlineData(5, 270, -180)]
    public void Bend_EveryChordStaysWithinTheArcTolerance(double radius, double startAngle, double sweep)
    {
        var bend = new BendSegment(100, 200, radius, startAngle, sweep);
        var center = new GdsLayoutPoint(100, -200);
        var outer = radius + Width / 2;
        var tolerance = WaveguidePolygonizer.DefaultArcToleranceMicrometers;

        var ring = WaveguidePolygonizer.Polygonize(bend, Width).ShouldHaveSingleItem();
        var outerEdge = ring.Take(ring.Count / 2).ToList();

        foreach (var vertex in outerEdge)
            Distance(vertex, center).ShouldBe(outer, 1e-9, "vertices lie on the true arc");
        for (var i = 1; i < outerEdge.Count; i++)
        {
            var mid = new GdsLayoutPoint((outerEdge[i - 1].X + outerEdge[i].X) / 2, (outerEdge[i - 1].Y + outerEdge[i].Y) / 2);
            (outer - Distance(mid, center)).ShouldBeLessThanOrEqualTo(tolerance + 1e-12, "chord sagitta ≤ tolerance");
        }
    }

    [Fact]
    public void Bend_EndsOnTheSegmentEndpoints_WithYNegated()
    {
        var bend = new BendSegment(0, 0, 50, 0, 90);
        var ring = WaveguidePolygonizer.Polygonize(bend, Width).Single();
        var n = ring.Count / 2;

        Midpoint(ring[0], ring[^1]).ShouldBe(new GdsLayoutPoint(bend.StartPoint.X, -bend.StartPoint.Y), new PointComparer());
        Midpoint(ring[n - 1], ring[n]).ShouldBe(new GdsLayoutPoint(bend.EndPoint.X, -bend.EndPoint.Y), new PointComparer());
    }

    [Fact]
    public void Straight_IsARectangleOfTheWidth_AlongTheNegatedYAxis()
    {
        var ring = WaveguidePolygonizer.Polygonize(new StraightSegment(10, 20, 10, 120, 90), Width).Single();

        ring.Count.ShouldBe(4);
        ring.Select(p => p.Y).Min().ShouldBe(-120, 1e-9);
        ring.Select(p => p.Y).Max().ShouldBe(-20, 1e-9);
        (ring.Select(p => p.X).Max() - ring.Select(p => p.X).Min()).ShouldBe(Width, 1e-9);
    }

    [Fact]
    public void ZeroLengthStraight_ProducesNoPolygon()
    {
        WaveguidePolygonizer.Polygonize(new StraightSegment(5, 5, 5, 5, 0), Width).ShouldBeEmpty();
    }

    [Fact]
    public void HugeBend_IsSplitBelowTheGdsVertexLimit_WithSharedEdges()
    {
        var bend = new BendSegment(0, 0, 20000, 0, 180);

        var rings = WaveguidePolygonizer.Polygonize(bend, Width);

        rings.Count.ShouldBeGreaterThan(1);
        rings.ShouldAllBe(r => r.Count + 1 <= GdsLibraryWriter.MaxXyPoints);
        for (var i = 1; i < rings.Count; i++)
            rings[i][0].ShouldBe(rings[i - 1][rings[i - 1].Count / 2 - 1], new PointComparer());
    }

    [Fact]
    public void StepsFor_TighterToleranceNeedsMoreSteps()
    {
        WaveguidePolygonizer.StepsFor(50, Math.PI / 2, 0.0001)
            .ShouldBeGreaterThan(WaveguidePolygonizer.StepsFor(50, Math.PI / 2, 0.01));
    }

    private static double Distance(GdsLayoutPoint a, GdsLayoutPoint b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static GdsLayoutPoint Midpoint(GdsLayoutPoint a, GdsLayoutPoint b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    private sealed class PointComparer : IEqualityComparer<GdsLayoutPoint>
    {
        public bool Equals(GdsLayoutPoint a, GdsLayoutPoint b) => Math.Abs(a.X - b.X) < 1e-6 && Math.Abs(a.Y - b.Y) < 1e-6;
        public int GetHashCode(GdsLayoutPoint p) => 0;
    }
}
