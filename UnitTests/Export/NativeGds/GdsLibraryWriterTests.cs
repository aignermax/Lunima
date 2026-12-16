using CAP_Core.Export.NativeGds;
using CAP_Core.Export.NativeGds.Gdsii;
using CAP_DataAccess.Import.Gds;
using Shouldly;
using Xunit;

namespace UnitTests.Export.NativeGds;

/// <summary>
/// Round-trips the native GDSII writer through the import path's independent
/// <see cref="GdsReader"/>: records, units, transforms, arrays and 8-byte reals.
/// </summary>
public class GdsLibraryWriterTests
{
    private const double Nm = 0.001;

    private static GdsLayoutLibrary SampleLibrary()
    {
        var library = new GdsLayoutLibrary("TESTLIB");
        var leaf = new GdsLayoutCell("LEAF");
        leaf.Elements.Add(new GdsBoundaryElement(new GdsLayerSpec(1, 0), new[]
        {
            new GdsLayoutPoint(0, 0), new GdsLayoutPoint(10.5, 0), new GdsLayoutPoint(10.5, 2.25), new GdsLayoutPoint(0, 2.25),
        }));
        leaf.Elements.Add(new GdsPathElement(new GdsLayerSpec(11, 0), 3.0, 2, new[] { new GdsLayoutPoint(0, 5), new GdsLayoutPoint(20, 5) }));
        leaf.Elements.Add(new GdsTextElement(new GdsLayerSpec(1, 10), "a0", new GdsLayoutPoint(-1.234, 0.5)));
        library.Cells.Add(leaf);

        var top = new GdsLayoutCell("TOP");
        top.Elements.Add(new GdsReferenceElement("LEAF", new GdsLayoutPoint(100.001, -50.002), 90, Reflected: true, Magnification: 2));
        top.Elements.Add(new GdsReferenceElement("LEAF", new GdsLayoutPoint(0, 0))
        {
            Columns = 3, Rows = 2, ColumnStep = new GdsLayoutPoint(30, 0), RowStep = new GdsLayoutPoint(0, 12),
        });
        library.Cells.Add(top);
        return library;
    }

    private static async Task<GdsLibrary> ReadBack(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return await new GdsReader().ReadAsync(stream);
    }

    [Fact]
    public async Task RoundTrip_IndependentReader_RecoversUnitsCellsAndElements()
    {
        var read = await ReadBack(GdsLibraryWriter.ToBytes(SampleLibrary()));

        read.Name.ShouldBe("TESTLIB");
        read.DatabaseUnitInMeters.ShouldBe(1e-9, 1e-18);
        read.UserUnitsPerDatabaseUnit.ShouldBe(1e-3, 1e-12);
        read.TopCellCandidates.ShouldBe(new[] { "TOP" });

        var leaf = read.Cells["LEAF"].Elements;
        var polygon = leaf.OfType<GdsPolygon>().Single();
        polygon.Layer.ShouldBe(1);
        polygon.Points.Count.ShouldBe(5, "the writer closes the ring");
        polygon.Points[2].X.ShouldBe(10.5, Nm);
        polygon.Points[2].Y.ShouldBe(2.25, Nm);
        var path = leaf.OfType<GdsPath>().Single();
        (path.Layer, path.PathType).ShouldBe((11, 2));
        path.WidthMicrometers.ShouldBe(3.0, Nm);
        var text = leaf.OfType<GdsText>().Single();
        (text.Layer, text.TextType, text.Text).ShouldBe((1, 10, "a0"));
        text.Position.X.ShouldBe(-1.234, Nm);
    }

    [Fact]
    public async Task RoundTrip_SrefAndAref_KeepTransformAndLattice()
    {
        var read = await ReadBack(GdsLibraryWriter.ToBytes(SampleLibrary()));
        var refs = read.Cells["TOP"].Elements.OfType<GdsReference>().ToList();

        var sref = refs.Single(r => !r.IsArray);
        sref.Offset.X.ShouldBe(100.001, Nm);
        sref.Offset.Y.ShouldBe(-50.002, Nm);
        sref.AngleDegrees.ShouldBe(90, 1e-9);
        sref.Reflected.ShouldBeTrue();
        sref.Magnification.ShouldBe(2, 1e-12);

        var aref = refs.Single(r => r.IsArray);
        (aref.Columns, aref.Rows).ShouldBe((3, 2));
        aref.ColumnSpacingMicrometers.ShouldBe(30, Nm);
        aref.RowSpacingMicrometers.ShouldBe(12, Nm);
        new GdsCellFlattener(read).Flatten("TOP").Polygons.Count.ShouldBe(14, "7 LEAF instances (1 SREF + 3x2 AREF), each a boundary plus an outlined path");
    }

    [Theory]
    [InlineData(1e-3, 0x3E4189374BC6A7F0UL)]
    [InlineData(1e-9, 0x3944B82FA09B5A54UL)]
    [InlineData(1.0, 0x4110000000000000UL)]
    [InlineData(-90.0, 0xC25A000000000000UL)]
    public void ToReal8_MatchesTheReferenceEncoding(double value, ulong expected)
    {
        GdsRecordWriter.ToReal8(value).ShouldBe(expected);
        GdsRecordWriter.FromReal8(expected).ShouldBe(value, Math.Abs(value) * 1e-15);
    }

    [Fact]
    public void Write_SameLibraryTwice_IsByteIdentical()
    {
        GdsLibraryWriter.ToBytes(SampleLibrary()).ShouldBe(GdsLibraryWriter.ToBytes(SampleLibrary()));
    }

    [Fact]
    public void Write_TooManyVertices_Throws()
    {
        var library = new GdsLayoutLibrary("L");
        var cell = new GdsLayoutCell("C");
        var ring = Enumerable.Range(0, GdsLibraryWriter.MaxXyPoints + 1)
            .Select(i => new GdsLayoutPoint(Math.Cos(i * 0.001) * 1000, Math.Sin(i * 0.001) * 1000)).ToList();
        cell.Elements.Add(new GdsBoundaryElement(new GdsLayerSpec(1, 0), ring));
        library.Cells.Add(cell);

        Should.Throw<InvalidOperationException>(() => GdsLibraryWriter.ToBytes(library));
    }

    [Fact]
    public void Write_NonAsciiLabel_Throws()
    {
        var library = new GdsLayoutLibrary("L");
        var cell = new GdsLayoutCell("C");
        cell.Elements.Add(new GdsTextElement(new GdsLayerSpec(1, 10), "µ", new GdsLayoutPoint(0, 0)));
        library.Cells.Add(cell);

        Should.Throw<ArgumentException>(() => GdsLibraryWriter.ToBytes(library));
    }
}
