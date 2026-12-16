using CAP_Core.Export.NativeGds;
using CAP_Core.Export.NativeGds.Gdsii;
using CAP_DataAccess.Import.Gds;
using Shouldly;
using Xunit;

namespace UnitTests.Export.NativeGds;

/// <summary>
/// One element GDSII cannot hold must never abort the whole export: degenerate, oversized,
/// out-of-range and non-finite elements are fixed or dropped with a warning.
/// </summary>
public class GdsLayoutSanitizerTests
{
    private static readonly GdsLayerSpec Core = new(1, 0);

    private static NativeGdsCapturedDesign Design(params GdsBoundaryElement[] polygons) => new()
    {
        TopCellName = "TOP",
        ArcToleranceMicrometers = WaveguidePolygonizer.DefaultArcToleranceMicrometers,
        Components = Array.Empty<CapturedComponent>(),
        Routes = Array.Empty<CapturedRoute>(),
        Polygons = polygons,
        SkippedConnections = Array.Empty<string>(),
        Warnings = Array.Empty<string>(),
    };

    private static GdsLayoutPoint[] Circle(int vertices, double radius) => Enumerable.Range(0, vertices)
        .Select(i => new GdsLayoutPoint(radius * Math.Cos(2 * Math.PI * i / vertices), radius * Math.Sin(2 * Math.PI * i / vertices)))
        .ToArray();

    private static async Task<GdsLibrary> Read(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return await new GdsReader().ReadAsync(stream);
    }

    private static double Area(IReadOnlyList<(double X, double Y)> ring)
    {
        var sum = 0.0;
        for (var i = 0; i < ring.Count; i++)
            sum += ring[i].X * ring[(i + 1) % ring.Count].Y - ring[(i + 1) % ring.Count].X * ring[i].Y;
        return Math.Abs(sum) / 2;
    }

    [Fact]
    public async Task DegeneratePolygon_IsSkippedWithAWarning_AndTheRestIsWritten()
    {
        var sliver = new GdsBoundaryElement(Core, new[] { new GdsLayoutPoint(0, 0), new GdsLayoutPoint(0.0002, 0), new GdsLayoutPoint(0.0001, 0.0003) });
        var collinear = new GdsBoundaryElement(Core, new[] { new GdsLayoutPoint(0, 0), new GdsLayoutPoint(1, 1), new GdsLayoutPoint(2, 2) });
        var good = new GdsBoundaryElement(Core, new[] { new GdsLayoutPoint(0, 0), new GdsLayoutPoint(5, 0), new GdsLayoutPoint(5, 5) });
        var report = new NativeGdsExportReport();

        var bytes = GdsLibraryWriter.ToBytes(NativeGdsLayoutBuilder.Build(Design(sliver, collinear, good), null, report));

        (await Read(bytes)).Cells["TOP"].Elements.OfType<GdsPolygon>().ShouldHaveSingleItem();
        report.Warnings.ShouldContain(w => w.Contains("2 degenerate polygon(s) on 1/0"));
    }

    [Fact]
    public async Task OversizedPolygon_IsFracturedIntoValidSlabs_CoveringTheSameArea()
    {
        var circle = Circle(20000, 500);
        var report = new NativeGdsExportReport();

        var bytes = GdsLibraryWriter.ToBytes(NativeGdsLayoutBuilder.Build(Design(new GdsBoundaryElement(Core, circle)), null, report));

        var pieces = (await Read(bytes)).Cells["TOP"].Elements.OfType<GdsPolygon>().ToList();
        pieces.Count.ShouldBeGreaterThan(1);
        pieces.ShouldAllBe(p => p.Points.Count <= GdsLibraryWriter.MaxXyPoints);
        var expected = Area(circle.Select(p => (p.X, p.Y)).ToList());
        pieces.Sum(p => Area(p.Points.Take(p.Points.Count - 1).Select(q => (q.X, q.Y)).ToList())).ShouldBe(expected, expected * 1e-6);
        report.Warnings.ShouldContain(w => w.Contains("fractured into slabs"));
    }

    [Fact]
    public void OversizedPath_IsSplitIntoChainedPieces()
    {
        var library = new GdsLayoutLibrary("L");
        var cell = new GdsLayoutCell("C");
        var points = Enumerable.Range(0, 20000).Select(i => new GdsLayoutPoint(i * 0.01, i % 2 * 0.01)).ToList();
        cell.Elements.Add(new GdsPathElement(new GdsLayerSpec(11, 0), 1.0, 0, points));
        library.Cells.Add(cell);
        var warnings = new List<string>();

        GdsLayoutSanitizer.Sanitize(library, warnings);

        var paths = cell.Elements.OfType<GdsPathElement>().ToList();
        paths.ShouldAllBe(p => p.Points.Count <= GdsLibraryWriter.MaxXyPoints);
        for (var i = 1; i < paths.Count; i++)
            paths[i].Points[0].ShouldBe(paths[i - 1].Points[^1]);
        paths.Sum(p => p.Points.Count - 1).ShouldBe(points.Count - 1);
        Should.NotThrow(() => GdsLibraryWriter.ToBytes(library));
        warnings.ShouldHaveSingleItem().ShouldContain("split into chained pieces");
    }

    [Fact]
    public void OutOfRangeLayer_AndNonFiniteCoordinates_AreSkippedWithWarnings()
    {
        var huge = new GdsBoundaryElement(new GdsLayerSpec(40000, 0), new[] { new GdsLayoutPoint(0, 0), new GdsLayoutPoint(1, 0), new GdsLayoutPoint(1, 1) });
        var nan = new GdsBoundaryElement(Core, new[] { new GdsLayoutPoint(0, 0), new GdsLayoutPoint(double.NaN, 0), new GdsLayoutPoint(1, 1) });
        var report = new NativeGdsExportReport();

        var library = NativeGdsLayoutBuilder.Build(Design(huge, nan), null, report);

        Should.NotThrow(() => GdsLibraryWriter.ToBytes(library));
        library.Cells.Single().Elements.ShouldBeEmpty();
        report.Warnings.ShouldContain(w => w.Contains("layer 40000/0 outside 0..32767"));
        report.Warnings.ShouldContain(w => w.Contains("non-finite coordinates"));
    }

    [Fact]
    public void Writer_RejectsAnOutOfRangeLayer_WithAClearMessage()
    {
        var library = new GdsLayoutLibrary("L");
        var cell = new GdsLayoutCell("C");
        cell.Elements.Add(new GdsTextElement(new GdsLayerSpec(1, 70000), "x", new GdsLayoutPoint(0, 0)));
        library.Cells.Add(cell);

        Should.Throw<InvalidOperationException>(() => GdsLibraryWriter.ToBytes(library)).Message.ShouldContain("1/70000");
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ToDatabaseUnits_RejectsNonFiniteValues(double value)
    {
        Should.Throw<InvalidOperationException>(() => GdsLibraryWriter.ToDatabaseUnits(value));
    }
}
