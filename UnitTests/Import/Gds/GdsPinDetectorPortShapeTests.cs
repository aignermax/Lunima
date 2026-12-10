using CAP_DataAccess.Import.Gds;
using Shouldly;
using static UnitTests.Import.Gds.GdsPinDetectorFixture;

namespace UnitTests.Import.Gds;

/// <summary>Configured port shapes provide positions, widths, kinds, and duplicate suppression.</summary>
public class GdsPinDetectorPortShapeTests
{
    /// <summary>Interior markers remain authoritative even when their direction cannot be extracted.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InteriorPortShape_WithLargerEnvelope_PreventsGuessedPorts(bool separateMarkerLayer)
    {
        var cell = Cell(
            Poly(1, 0, (1, 1.75), (9, 1.75), (9, 2.25), (1, 2.25), (1, 1.75)),
            Poly(68, 0, (0, 0), (10, 0), (10, 4), (0, 4), (0, 0)));
        var options = new GdsPinDetectionOptions
        {
            PortMarkerLayers = separateMarkerLayer ? [(42, 0)] : null,
        };
        var unmarked = GdsPinDetector.Detect(cell, Box10x4, options);
        unmarked.Count.ShouldBe(2);
        unmarked.ShouldAllBe(pin => pin.Source == DetectedPinSource.EdgeHeuristic);
        cell.Polygons.Add(separateMarkerLayer
            ? Poly(42, 0, (1, 1.5), (1.5, 1.5), (1.5, 2.5), (1, 2.5), (1, 1.5))
            : Poly(1, 10, (1, 1.5), (1.5, 1.5), (1.5, 2.5), (1, 2.5), (1, 1.5)));

        GdsPinDetector.Detect(cell, Box10x4, options).ShouldBeEmpty();
    }

    [Fact]
    public void PortShape_Pin_CarriesThePortShapesLayer()
    {
        var cell = Cell(Poly(1, 10, (0, 1.5), (0.5, 1.5), (0.5, 2.5), (0, 2.5), (0, 1.5)));

        var pins = GdsPinDetector.Detect(cell, Box10x4);

        var pin = pins.ShouldHaveSingleItem();
        pin.Source.ShouldBe(DetectedPinSource.PortShape);
        pin.Layer.ShouldBe(1);
    }

    [Fact]
    public void PortShape_OnConfiguredLayer_NoLabel_BecomesHeurPinWithWidthAndDirection()
    {
        var cell = Cell(Poly(1, 10, (0, 1.5), (0.5, 1.5), (0.5, 2.5), (0, 2.5), (0, 1.5)));

        var pins = GdsPinDetector.Detect(cell, Box10x4);

        var pin = pins.ShouldHaveSingleItem();
        pin.Source.ShouldBe(DetectedPinSource.PortShape);
        pin.Name.ShouldBe("heur_1");
        pin.XUm.ShouldBe(0, Tolerance);
        pin.YUm.ShouldBe(2, Tolerance);
        pin.AngleDegrees.ShouldBe(180, Tolerance);
        pin.WidthUm.ShouldBe(1, Tolerance);
    }

    [Fact]
    public void PortShape_LabelNearby_AdoptsMidpointAndWidth()
    {
        // A label sitting on the marker polygon gets the shape's exact boundary
        // midpoint and width; the shape itself is not emitted separately.
        var cell = Cell(
            Poly(1, 10, (0, 1.5), (0.5, 1.5), (0.5, 2.5), (0, 2.5), (0, 1.5)),
            Label(1, 10, "o1", x: 0.2, y: 2));

        var pins = GdsPinDetector.Detect(cell, Box10x4);

        var pin = pins.ShouldHaveSingleItem();
        pin.Source.ShouldBe(DetectedPinSource.Label);
        pin.Name.ShouldBe("o1");
        pin.XUm.ShouldBe(0, Tolerance);
        pin.YUm.ShouldBe(2, Tolerance);
        pin.WidthUm.ShouldBe(1, Tolerance);
        pin.AngleDegrees.ShouldBe(180, Tolerance);
    }

    [Fact]
    public void PortShape_ElectricalLayer_InfersElectrical()
    {
        var options = new GdsPinDetectionOptions
        {
            PortLayers = [(11, 0)],
            ElectricalLayers = [(11, 0)],
        };
        var cell = Cell(Poly(11, 0, (0, 1.5), (0.5, 1.5), (0.5, 2.5), (0, 2.5), (0, 1.5)));

        var pins = GdsPinDetector.Detect(cell, Box10x4, options);

        var pin = pins.ShouldHaveSingleItem();
        pin.Source.ShouldBe(DetectedPinSource.PortShape);
        pin.IsElectrical.ShouldBe(true);
    }

    [Fact]
    public void PortShape_NonPortLayer_IsIgnored()
    {
        var cell = Cell(Poly(2, 0, (0, 1.5), (0.5, 1.5), (0.5, 2.5), (0, 2.5), (0, 1.5)));

        GdsPinDetector.Detect(cell, Box10x4).ShouldBeEmpty();
    }

    [Fact]
    public void PortShape_AdjacentOnSameEdge_AreMerged()
    {
        // Two abutting port markers on the left edge represent one physical port.
        var cell = Cell(
            Poly(1, 10, (0, 1), (0.5, 1), (0.5, 2), (0, 2), (0, 1)),
            Poly(1, 10, (0, 2), (0.5, 2), (0.5, 3), (0, 3), (0, 2)));

        var pins = GdsPinDetector.Detect(cell, Box10x4);

        pins.Count.ShouldBe(1);
        pins[0].Source.ShouldBe(DetectedPinSource.PortShape);
        pins[0].WidthUm.ShouldBe(2, Tolerance);
    }

    [Fact]
    public void PortShape_OffCenter_YFlipConvertsGdsYToAppY()
    {
        var cell = Cell(Poly(1, 10, (0, 0.5), (0.5, 0.5), (0.5, 1.5), (0, 1.5), (0, 0.5)));

        var pins = GdsPinDetector.Detect(cell, Box10x4);

        var pin = pins.ShouldHaveSingleItem();
        pin.Source.ShouldBe(DetectedPinSource.PortShape);
        pin.XUm.ShouldBe(0, Tolerance);
        pin.YUm.ShouldBe(3, Tolerance);
        pin.AngleDegrees.ShouldBe(180, Tolerance);
        pin.WidthUm.ShouldBe(1, Tolerance);
    }

    [Fact]
    public void PortShape_SwitchesOffEdgeHeuristicForTheWholeCell()
    {
        var cell = Cell(
            Poly(1, 0, (7, 1.75), (10, 1.75), (10, 2.25), (7, 2.25), (7, 1.75)),
            Poly(1, 10, (0, 1.5), (0.5, 1.5), (0.5, 2.5), (0, 2.5), (0, 1.5)));

        var pins = GdsPinDetector.Detect(cell, Box10x4);

        var pin = pins.ShouldHaveSingleItem();
        pin.Source.ShouldBe(DetectedPinSource.PortShape);
        pin.XUm.ShouldBe(0, Tolerance);
    }
}
