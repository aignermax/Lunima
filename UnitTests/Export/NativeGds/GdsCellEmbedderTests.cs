using CAP.Avalonia.Services.NativeGdsExport;
using CAP_Core.Export.NativeGds;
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

        source.GdsPath.ShouldBe(file);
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
}
