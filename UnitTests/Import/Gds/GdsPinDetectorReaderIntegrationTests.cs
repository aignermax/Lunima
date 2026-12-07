using CAP_DataAccess.Import.Gds;
using Shouldly;
using static UnitTests.Import.Gds.GdsPinDetectorFixture;
using System.IO;

namespace UnitTests.Import.Gds;

/// <summary>Real GDS reader and flattener fixtures exercise label and port-shape detection.</summary>
public class GdsPinDetectorReaderIntegrationTests
{
    [Fact]
    public async Task EndToEnd_PortShapeOnly_PinDetectedThroughRealReader()
    {
        // gdsfactory-style cell sized by a DevRec outline on (2,0) and a port
        // marker on the default port layer (1,10); no port labels at all.
        var gds = GdsTestWriter.Create()
            .StandardPrologue()
            .BeginCell("CELL")
                .Boundary(2, 0, (0, 0), (10000, 0), (10000, 4000), (0, 4000), (0, 0))
                .Boundary(1, 10, (0, 1500), (500, 1500), (500, 2500), (0, 2500), (0, 1500))
            .EndCell()
            .EndLibrary()
            .ToArray();

        using var stream = new MemoryStream(gds);
        var library = await new GdsReader().ReadAsync(stream);
        var flattener = new GdsCellFlattener(library);
        var flattened = flattener.Flatten("CELL");
        var bbox = flattener.GetBoundingBox("CELL");

        var pins = GdsPinDetector.Detect(flattened, bbox);

        var pin = pins.ShouldHaveSingleItem();
        pin.Source.ShouldBe(DetectedPinSource.PortShape);
        pin.XUm.ShouldBe(0, Tolerance);
        pin.YUm.ShouldBe(2, Tolerance);
        pin.WidthUm.ShouldBe(1, Tolerance);
        pin.AngleDegrees.ShouldBe(180, Tolerance);
    }

    [Fact]
    public async Task EndToEnd_GdsFactoryStyleWaveguide_PartlyLabelledCell_GetsOnlyItsLabelPin()
    {
        // 10 × 0.5 µm waveguide ending at the left/right bbox edges, a DevRec-style
        // marker on a non-waveguide layer sizing the cell to 10 × 4 µm, and a port
        // label on (1, 10) covering the left end face. 1000 db units = 1 µm.
        var gds = GdsTestWriter.Create()
            .StandardPrologue()
            .BeginCell("WG")
                .Boundary(1, 0, (0, 1750), (10000, 1750), (10000, 2250), (0, 2250), (0, 1750))
                .Boundary(2, 0, (0, 0), (10000, 0), (10000, 4000), (0, 4000), (0, 0))
                .Text(1, 10, "o1", 0, 2000)
            .EndCell()
            .EndLibrary()
            .ToArray();

        using var stream = new MemoryStream(gds);
        var library = await new GdsReader().ReadAsync(stream);
        var flattener = new GdsCellFlattener(library);
        var flattened = flattener.Flatten("WG");
        var bbox = flattener.GetBoundingBox("WG");

        var pins = GdsPinDetector.Detect(flattened, bbox);

        // The label makes the cell's pin set authoritative: the unlabelled
        // right end face gets no guessed pin.
        var pin = pins.ShouldHaveSingleItem();
        pin.Name.ShouldBe("o1");
        pin.Source.ShouldBe(DetectedPinSource.Label);
        pin.XUm.ShouldBe(0, Tolerance);
        pin.YUm.ShouldBe(2, Tolerance);
        pin.AngleDegrees.ShouldBe(180, Tolerance);
    }
}
