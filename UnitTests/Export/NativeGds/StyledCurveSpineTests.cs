using System.Text.Json;
using CAP_Core.Components.Connections;
using CAP_Core.Export.InterconnectRouting;
using CAP_Core.Export.NativeGds;
using CAP_Core.Export.NativeGds.Gdsii;
using Shouldly;
using Xunit;

namespace UnitTests.Export.NativeGds;

/// <summary>
/// The native sinebend and cobra outlines against vertices Nazca 0.6.1 wrote for the same calls
/// (<c>Reference/nazca_styled_curves.json</c>, sampled from <c>nd.sinebend</c> / <c>nd.cobra</c>
/// GDS output). Every Nazca vertex must lie on the native outline.
/// </summary>
public class StyledCurveSpineTests
{
    private const double ToleranceMicrometers = 0.002;

    /// <summary>Indices into the reference file.</summary>
    public static TheoryData<int> Cases => new() { 0, 1, 2, 3, 4 };

    [Theory]
    [MemberData(nameof(Cases))]
    public void NazcaVertices_LieOnTheNativeOutline(int index)
    {
        var reference = Load()[index];
        var rings = StyledCurveSpine.Rings(StyledCurveSpine.Sample(Primitive(reference), WaveguidePolygonizer.DefaultArcToleranceMicrometers), reference.Width);

        var worst = reference.Points.Max(p => rings.Min(ring => DistanceToRing(ring, p[0], p[1])));

        worst.ShouldBeLessThan(ToleranceMicrometers, $"{reference.Type} #{index}");
    }

    [Fact]
    public void SineBend_EndsAtOffsetWithZeroSlope()
    {
        var curve = StyledCurveSpine.SineBend(100, 20);
        var end = curve(1);
        end.X.ShouldBe(100, 1e-9);
        end.Y.ShouldBe(20, 1e-9);
        end.Dy.ShouldBe(0, 1e-9);
        curve(0).Dy.ShouldBe(0, 1e-9);
    }

    [Fact]
    public void GenericBend_HitsTheTargetPointAndAngle()
    {
        var curve = StyledCurveSpine.GenericBend(80, 40, 30);
        var end = curve(1);
        end.X.ShouldBe(80, 1e-6);
        end.Y.ShouldBe(40, 1e-6);
        (Math.Atan2(end.Dy, end.Dx) * 180 / Math.PI).ShouldBe(30, 1e-6);
    }

    [Fact]
    public void Rings_SplitLongSpines_WithoutGaps()
    {
        var spine = StyledCurveSpine.Sample(Primitive(Load()[0]), 1e-6);
        var rings = StyledCurveSpine.Rings(spine, 0.5, maxPointsPerRing: 100);

        rings.Count.ShouldBeGreaterThan(1);
        rings.ShouldAllBe(r => r.Count <= 100);
        for (var i = 1; i < rings.Count; i++)
            rings[i][0].ShouldBe(rings[i - 1][rings[i - 1].Count / 2 - 1], "consecutive rings share their seam");
    }

    private static StyledConnectionPrimitive Primitive(ReferenceCurve c) => c.Type == "sinebend"
        ? new StyledConnectionPrimitive(WaveguideType.SBend, 0, 0, 0, c.Distance, c.Offset, 0, c.Width)
        : new StyledConnectionPrimitive(WaveguideType.Cobra, 0, 0, 0, c.Dx, c.Dy, c.Da, c.Width);

    private static double DistanceToRing(IReadOnlyList<GdsLayoutPoint> ring, double x, double y)
    {
        var best = double.MaxValue;
        for (var i = 0; i < ring.Count; i++)
        {
            var (a, b) = (ring[i], ring[(i + 1) % ring.Count]);
            best = Math.Min(best, DistanceToSegment(a, b, x, y));
        }
        return best;
    }

    private static double DistanceToSegment(GdsLayoutPoint a, GdsLayoutPoint b, double x, double y)
    {
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        var lengthSquared = dx * dx + dy * dy;
        var t = lengthSquared == 0 ? 0 : Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / lengthSquared, 0, 1);
        return Math.Sqrt(Math.Pow(a.X + t * dx - x, 2) + Math.Pow(a.Y + t * dy - y, 2));
    }

    private sealed record ReferenceCurve(
        string Type, double Width, double Distance, double Offset, double Dx, double Dy, double Da, double[][] Points);

    private static List<ReferenceCurve> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Export", "NativeGds", "Reference", "nazca_styled_curves.json");
        return JsonSerializer.Deserialize<List<ReferenceCurve>>(File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }
}
