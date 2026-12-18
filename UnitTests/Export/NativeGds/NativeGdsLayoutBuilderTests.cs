using System.Globalization;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Export;
using CAP_Core.Export.NativeGds;
using CAP_Core.Export.NativeGds.Gdsii;
using CAP_Core.Routing;
using CAP_DataAccess.Import.Gds;
using Shouldly;
using Xunit;

namespace UnitTests.Export.NativeGds;

/// <summary>
/// Coordinate convention, routes, embedded cells, determinism and culture independence of
/// <see cref="NativeGdsLayoutBuilder"/>, read back through the import path's GDS reader.
/// </summary>
public class NativeGdsLayoutBuilderTests
{
    private const double Nm = 0.0011;

    private static Component Straight(double x, double y, int rotationSteps = 0, bool mirrored = false, string func = "demo_pdk.wg")
    {
        var comp = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        comp.PhysicalX = x;
        comp.PhysicalY = y;
        comp.WidthMicrometers = 250;
        comp.HeightMicrometers = 60;
        comp.PhysicalPins[0].OffsetYMicrometers = 20;
        comp.PhysicalPins[1].OffsetYMicrometers = 45;
        comp.NazcaFunctionName = func;
        comp.NazcaOriginOffsetY = 30;
        comp.IsMirroredHorizontally = mirrored;
        for (var i = 0; i < rotationSteps; i++)
            RotateLikeApp(comp);
        return comp;
    }

    /// <summary>The app's rotate command: offsets rotate 90° CCW about the box centre, size swaps.</summary>
    private static void RotateLikeApp(Component comp)
    {
        double w = comp.WidthMicrometers, h = comp.HeightMicrometers;
        foreach (var pin in comp.PhysicalPins)
        {
            double x = pin.OffsetXMicrometers - w / 2, y = pin.OffsetYMicrometers - h / 2;
            pin.OffsetXMicrometers = -y + h / 2;
            pin.OffsetYMicrometers = x + w / 2;
        }
        comp.WidthMicrometers = h;
        comp.HeightMicrometers = w;
        comp.RotationDegrees = (comp.RotationDegrees + 90) % 360;
    }

    private static async Task<(GdsLibrary Library, FlattenedGdsCell Top)> BuildAndRead(
        NativeGdsDesignInput input, IReadOnlyDictionary<GdsCellSource, EmbeddedGdsCell>? embedded = null)
    {
        var bytes = GdsLibraryWriter.ToBytes(NativeGdsLayoutBuilder.Build(input, new NativeGdsExportReport(), embedded));
        using var stream = new MemoryStream(bytes);
        var library = await new GdsReader().ReadAsync(stream);
        return (library, new GdsCellFlattener(library).Flatten(input.TopCellName));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public async Task PinLabels_LandOnTheNazcaPinPositions(int rotationSteps, bool mirrored)
    {
        var comp = Straight(1234.5, 678.25, rotationSteps, mirrored);
        var input = new NativeGdsDesignInput { Components = new[] { comp }, Connections = Array.Empty<WaveguideConnection>() };

        var (_, top) = await BuildAndRead(input);

        foreach (var pin in comp.PhysicalPins)
        {
            var (x, y) = NazcaCoordinateMapper.GetPinNazcaPosition(pin);
            var label = top.Texts.Single(t => t.Text == pin.Name && t.Layer == 1 && t.TextType == 10);
            label.Position.X.ShouldBe(x, Nm, $"{pin.Name} x");
            label.Position.Y.ShouldBe(y, Nm, $"{pin.Name} y");
        }
    }

    [Fact]
    public async Task PlaceholderBody_CoversTheAppBox_OnTheBlackBoxLayer()
    {
        var comp = Straight(100, 50, rotationSteps: 1);
        var report = new NativeGdsExportReport();
        var input = new NativeGdsDesignInput { Components = new[] { comp }, Connections = Array.Empty<WaveguideConnection>() };
        NativeGdsLayoutBuilder.Build(input, report);
        var (_, top) = await BuildAndRead(input);

        var body = top.Polygons.Single(p => p.Layer == NativeGdsLayers.PlaceholderBody.Layer);
        body.Points.Min(p => p.X).ShouldBe(100, Nm);
        body.Points.Max(p => p.X).ShouldBe(100 + comp.WidthMicrometers, Nm);
        body.Points.Max(p => p.Y).ShouldBe(-50, Nm);
        body.Points.Min(p => p.Y).ShouldBe(-50 - comp.HeightMicrometers, Nm);
        report.PlaceholderComponents.ShouldBe(new[] { "demo_pdk.wg" });
    }

    [Fact]
    public async Task RoutedStraight_HitsBothPins_WithCompanionBand()
    {
        var a = Straight(0, 0);
        var b = Straight(400, 25);
        var connection = new WaveguideConnection { StartPin = a.PhysicalPins[1], EndPin = b.PhysicalPins[0] };
        var (startX, startY) = connection.StartPin.GetAbsolutePosition();
        var (endX, endY) = connection.EndPin.GetAbsolutePosition();
        var path = new CAP_Core.Routing.RoutedPath();
        path.Segments.Add(new CAP_Core.Routing.StraightSegment(startX, startY, endX, endY, 0));
        connection.RestoreCachedPath(path);
        var band = new CAP_Core.Routing.WaveguideCompanions.WaveguideCompanionSpec(new[]
        {
            new CAP_Core.Routing.WaveguideCompanions.WaveguideCompanionLayer(
                "TRENCH", 2, 0, CAP_Core.Routing.WaveguideCompanions.WaveguideCompanionRole.Trench, 8.0, null),
        });
        var input = new NativeGdsDesignInput
        {
            Components = new[] { a, b }, Connections = new[] { connection }, CompanionProvider = (_, _) => band,
        };

        var (_, top) = await BuildAndRead(input);

        var core = top.Polygons.Single(p => p.Layer == 1 && p.DataType == 0 && p.Points.Max(q => q.X) > 255);
        var (sx, sy) = NazcaCoordinateMapper.GetPinNazcaPosition(connection.StartPin);
        var (ex, _) = NazcaCoordinateMapper.GetPinNazcaPosition(connection.EndPin);
        core.Points.Min(p => p.X).ShouldBe(sx, Nm);
        core.Points.Max(p => p.X).ShouldBe(ex, Nm);
        var coreWidth = new CAP_Core.Routing.InterconnectRouting.InterconnectSettings().WidthMicrometers;
        (core.Points.Max(p => p.Y) - core.Points.Min(p => p.Y)).ShouldBe(coreWidth, Nm, "unstamped pins: the interconnect width, as the Nazca header's WG_WIDTH");
        ((core.Points.Max(p => p.Y) + core.Points.Min(p => p.Y)) / 2).ShouldBe(sy, Nm);
        var trench = top.Polygons.Single(p => p.Layer == 2);
        (trench.Points.Max(p => p.Y) - trench.Points.Min(p => p.Y)).ShouldBe(coreWidth + 16, Nm);
    }

    [Fact]
    public async Task EmbeddedCell_IsReanchoredOntoTheAppBox_AndReported()
    {
        var comp = Straight(300, 40, func: "nazca_imported_cell");
        comp.NazcaOriginOffsetY = 0;
        comp.WidthMicrometers = 10;
        comp.HeightMicrometers = 20;
        var source = new GdsLayoutCell("EMB");
        source.Elements.Add(new GdsBoundaryElement(new GdsLayerSpec(1, 0), new[]
        {
            new GdsLayoutPoint(5, 5), new GdsLayoutPoint(15, 5), new GdsLayoutPoint(15, 25), new GdsLayoutPoint(5, 25),
        }));
        var report = new NativeGdsExportReport();
        var gds = new GdsCellSource("emb.gds", "EMB");
        var input = new NativeGdsDesignInput
        {
            Components = new[] { comp }, Connections = Array.Empty<WaveguideConnection>(),
            CellSources = new Dictionary<Component, GdsCellSource> { [comp] = gds },
        };
        var embedded = new Dictionary<GdsCellSource, EmbeddedGdsCell> { [gds] = new("EMB", new[] { source }, 5, 5) };
        NativeGdsLayoutBuilder.Build(input, report, embedded);
        var (library, top) = await BuildAndRead(input, embedded);

        library.Cells.ShouldContainKey("EMB");
        var body = top.Polygons.Single(p => p.Layer == 1 && p.DataType == 0);
        body.Points.Min(p => p.X).ShouldBe(300, Nm);
        body.Points.Max(p => p.Y).ShouldBe(-40, Nm);
        body.Points.Min(p => p.Y).ShouldBe(-60, Nm);
        report.EmbeddedComponents.ShouldBe(new[] { "nazca_imported_cell" });
        report.PlaceholderComponents.ShouldBeEmpty();
    }

    [Fact]
    public void SameDesign_IsByteIdentical_AndCultureIndependent()
    {
        static byte[] Export()
        {
            var a = Straight(0.1, 0.2, rotationSteps: 1);
            var b = Straight(700.25, 300.5);
            var connection = new WaveguideConnection { StartPin = a.PhysicalPins[1], EndPin = b.PhysicalPins[0] };
            var path = new RoutedPath();
            path.Segments.Add(new StraightSegment(10, 0, 50, 0, 0));
            path.Segments.Add(new BendSegment(50, 50, 50, 0, 90));
            connection.RestoreCachedPath(path);
            var input = new NativeGdsDesignInput { Components = new[] { a, b }, Connections = new[] { connection } };
            return GdsLibraryWriter.ToBytes(NativeGdsLayoutBuilder.Build(input, new NativeGdsExportReport()));
        }

        var invariant = Export();
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Export().ShouldBe(invariant);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
        Export().ShouldBe(invariant);
    }

    [Theory]
    [InlineData(1, 90.0000001)]
    [InlineData(1, 269.9999999)]
    [InlineData(0, 180.0000001)]
    [InlineData(0, 0.0000001)]
    [InlineData(0, 359.9999999)]
    public void UnrotatedSize_TreatsFloatNoiseAroundAQuarterTurnAsThatTurn(int rotationSteps, double rotation)
    {
        var comp = Straight(0, 0, rotationSteps);
        comp.RotationDegrees = rotation;

        NativeGdsComponentCapture.UnrotatedSize(comp).ShouldBe((250.0, 60.0));
    }
}
