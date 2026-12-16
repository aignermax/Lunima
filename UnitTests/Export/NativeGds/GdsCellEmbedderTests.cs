using CAP.Avalonia.Services.NativeGdsExport;
using CAP_Core.Export.NativeGds;
using CAP_Core.Export.NativeGds.Gdsii;
using CAP_DataAccess.Export.NativeGds;
using CAP_DataAccess.Import.Gds;
using Shouldly;
using UnitTests.Import.Gds;
using Xunit;

namespace UnitTests.Export.NativeGds;

/// <summary>
/// Converting a read GDS cell hierarchy into embeddable cells, and finding the
/// GDS source behind an imported component's raw Nazca code.
/// </summary>
public class GdsCellEmbedderTests
{
    private static GdsLibrary Read(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return new GdsReader().ReadAsync(stream).GetAwaiter().GetResult();
    }

    private static GdsLibrary Hierarchy() => Read(GdsTestWriter.Create().StandardPrologue()
        .BeginCell("LEAF").Boundary(1, 0, (0, 0), (2000, 0), (2000, 1000), (0, 1000), (0, 0)).Text(1, 10, "o1", 0, 500).EndCell()
        .BeginCell("TOP").SRef("LEAF", 5000, 3000).ARef("LEAF", 2, 1, 5000, 10000, 4000, 0).EndCell()
        .EndLibrary().ToArray());

    [Fact]
    public void Convert_EmitsChildrenBeforeParents_WithBoundingBox()
    {
        var embedded = GdsCellEmbedder.Convert(Hierarchy(), "TOP");

        embedded.CellName.ShouldBe("TOP");
        embedded.Cells.Select(c => c.Name).ShouldBe(new[] { "LEAF", "TOP" });
        embedded.MinX.ShouldBe(5, 1e-9);
        embedded.MinY.ShouldBe(3, 1e-9);
        var aref = embedded.Cells[1].Elements.OfType<GdsReferenceElement>().Single(r => r.IsArray);
        (aref.Columns, aref.Rows).ShouldBe((2, 1));
        aref.ColumnStep.X.ShouldBe(4, 1e-9);
    }

    [Fact]
    public async Task Convert_RoundTripsThroughTheWriter_WithTheSameFlattenedGeometry()
    {
        var source = Hierarchy();
        var embedded = GdsCellEmbedder.Convert(source, "TOP");
        var library = new GdsLayoutLibrary("RT");
        library.Cells.AddRange(embedded.Cells);

        using var stream = new MemoryStream(GdsLibraryWriter.ToBytes(library));
        var read = await new GdsReader().ReadAsync(stream);

        var expected = new GdsCellFlattener(source).Flatten("TOP").Polygons.SelectMany(p => p.Points).OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        var actual = new GdsCellFlattener(read).Flatten("TOP").Polygons.SelectMany(p => p.Points).OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        actual.Count.ShouldBe(expected.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            actual[i].X.ShouldBe(expected[i].X, 1e-6);
            actual[i].Y.ShouldBe(expected[i].Y, 1e-6);
        }
    }

    [Fact]
    public void Convert_MissingCell_Throws()
    {
        Should.Throw<InvalidDataException>(() => GdsCellEmbedder.Convert(Hierarchy(), "NOPE"));
    }

    [Fact]
    public void Convert_DanglingReference_Throws()
    {
        var library = Read(GdsTestWriter.Create().StandardPrologue()
            .BeginCell("TOP").SRef("GHOST", 0, 0).EndCell().EndLibrary().ToArray());

        Should.Throw<InvalidDataException>(() => GdsCellEmbedder.Convert(library, "TOP"));
    }

    [Theory]
    [InlineData("cell = nd.load_gds(filename=\"C:\\\\chips\\\\mmi.gds\", cellname=\"MMI_1x2\", topcellsonly=False)", "C:\\chips\\mmi.gds", "MMI_1x2")]
    [InlineData("nd.load_gds(filename=\"/home/u/a \\\"q\\\".gds\", cellname=\"A\")", "/home/u/a \"q\".gds", "A")]
    public void TryParseLoadGds_FindsFileAndCell(string rawCode, string file, string cell)
    {
        var source = NativeGdsSnapshotFactory.TryParseLoadGds(rawCode).ShouldNotBeNull();

        source.GdsPath.ShouldBe(Path.GetFullPath(file));
        source.CellName.ShouldBe(cell);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nd.strt(length=10).put()")]
    public void TryParseLoadGds_WithoutLoadGds_ReturnsNull(string? rawCode)
    {
        NativeGdsSnapshotFactory.TryParseLoadGds(rawCode).ShouldBeNull();
    }
    [Fact]
    public void TwoTopCellsOfOneFile_ShareTheirCommonChild_InTheOutput()
    {
        var library = Read(GdsTestWriter.Create().StandardPrologue()
            .BeginCell("LEAF").Boundary(1, 0, (0, 0), (1000, 0), (1000, 1000), (0, 0)).EndCell()
            .BeginCell("TOP_A").SRef("LEAF", 0, 0).EndCell()
            .BeginCell("TOP_B").SRef("LEAF", 2000, 0).EndCell()
            .EndLibrary().ToArray());
        var a = new GdsCellSource("chip.gds", "TOP_A");
        var b = new GdsCellSource("chip.gds", "TOP_B");
        var embedded = new Dictionary<GdsCellSource, EmbeddedGdsCell>
        {
            [a] = GdsCellEmbedder.Convert(library, "TOP_A") with { FileKey = a.FileKey },
            [b] = GdsCellEmbedder.Convert(library, "TOP_B") with { FileKey = b.FileKey },
        };
        var design = new NativeGdsCapturedDesign
        {
            TopCellName = "TOP", ArcToleranceMicrometers = 0.001,
            Components = new[] { Imported("a", a), Imported("b", b) },
            Routes = Array.Empty<CapturedRoute>(), Polygons = Array.Empty<GdsBoundaryElement>(),
            SkippedConnections = Array.Empty<string>(), Warnings = Array.Empty<string>(),
        };

        var output = NativeGdsLayoutBuilder.Build(design, embedded, new NativeGdsExportReport());

        output.Cells.Count(c => c.Name.StartsWith("LEAF", StringComparison.Ordinal)).ShouldBe(1);
        output.Cells.Select(c => c.Name).ShouldBe(output.Cells.Select(c => c.Name).Distinct());
    }

    [Fact]
    public void CellSource_ComparesNormalizedPaths_CaseInsensitiveOnlyOnWindows()
    {
        var plain = new GdsCellSource(Path.Combine("lib", "chip.gds"), "C");
        var dotted = new GdsCellSource(Path.Combine("lib", "sub", "..", "chip.gds"), "C");
        var upper = new GdsCellSource(Path.Combine("LIB", "CHIP.gds"), "C");

        dotted.ShouldBe(plain);
        dotted.GetHashCode().ShouldBe(plain.GetHashCode());
        upper.Equals(plain).ShouldBe(OperatingSystem.IsWindows());
        new GdsCellSource(plain.GdsPath, "other").ShouldNotBe(plain);
    }

    private static CapturedComponent Imported(string kind, GdsCellSource source) => new(
        kind, kind, new CapturedPlacement(new GdsLayoutPoint(0, 0), 0, false), source,
        Array.Empty<GdsLayoutElement>(), Array.Empty<GdsTextElement>(), Array.Empty<GdsTextElement>());
}
