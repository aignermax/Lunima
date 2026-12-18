using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Export.LayoutPlan;
using CAP_Core.Export.NativeGds;
using CAP_Core.Export.NativeGds.Gdsii;
using CAP_Core.Routing;
using CAP_Core.Routing.MetalRouting;
using CAP_Core.Routing.WaveguideCompanions;
using Shouldly;
using Xunit;

namespace UnitTests.Export.NativeGds;

/// <summary>
/// What the native writer draws for the layout plan's decisions the Nazca export also follows:
/// styled curves, the process core layer, companion bands, route-less fallbacks and bridge markers.
/// </summary>
public class NativeGdsPlanEmissionTests
{
    private const double Nm = 0.0011;

    private static Component Straight(double x, double y, bool electrical = false)
    {
        var comp = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        (comp.PhysicalX, comp.PhysicalY) = (x, y);
        (comp.WidthMicrometers, comp.HeightMicrometers) = (250, 250);
        if (electrical)
            comp.PhysicalPins.ForEach(p => p.LogicalPin!.MatterType = MatterType.Electricity);
        return comp;
    }

    private static List<GdsBoundaryElement> TopPolygons(NativeGdsDesignInput input, NativeGdsExportReport? report = null)
    {
        var library = NativeGdsLayoutBuilder.Build(input, report ?? new NativeGdsExportReport());
        return library.Find(input.TopCellName)!.Elements.OfType<GdsBoundaryElement>().ToList();
    }

    private static readonly WaveguideCompanionSpec Trench = new(new[]
    {
        new WaveguideCompanionLayer("TRENCH", 2, 0, WaveguideCompanionRole.Trench, 8.0, null),
    });

    [Fact]
    public void StyledSBend_IsDrawnAsTheSinebend_FromPinToPin()
    {
        var (a, b) = (Straight(0, 0), Straight(400, 40));
        var connection = new WaveguideConnection { StartPin = a.PhysicalPins[1], EndPin = b.PhysicalPins[0], Type = WaveguideType.SBend };

        var core = TopPolygons(new NativeGdsDesignInput { Components = new[] { a, b }, Connections = new[] { connection } })
            .Where(p => p.Layer == NativeGdsLayers.DefaultWaveguide).ToList();

        core.Count.ShouldBe(1);
        var points = core[0].Points;
        points.Min(p => p.X).ShouldBe(250, Nm);
        points.Max(p => p.X).ShouldBe(400, Nm);
        points.Max(p => p.Y).ShouldBe(-125 + connection.WidthMicrometers / 2, 0.01);
        points.Min(p => p.Y).ShouldBe(-165 - connection.WidthMicrometers / 2, 0.01);
    }

    [Fact]
    public void UnstampedRoute_UsesTheProcessCoreLayer_AtTheInterconnectWidth()
    {
        var (a, b) = (Straight(0, 0), Straight(400, 0));
        var connection = Routed(a, b);

        var polygons = TopPolygons(new NativeGdsDesignInput
        {
            Components = new[] { a, b }, Connections = new[] { connection }, ProcessCoreLayer = new LayoutLayer(30, 2),
        });

        var core = polygons.Single(p => p.Layer == new GdsLayerSpec(30, 2));
        (core.Points.Max(p => p.Y) - core.Points.Min(p => p.Y)).ShouldBe(new CAP_Core.Routing.InterconnectRouting.InterconnectSettings().WidthMicrometers, Nm);
    }

    [Fact]
    public void SiepicOnlyDesignWithoutAPlan_RoutesOnTheProfileCrossSection_AsTheAppPlanDoes()
    {
        var (a, b) = (Straight(0, 0), Straight(400, 0));
        foreach (var comp in new[] { a, b })
        {
            comp.NazcaModuleName = "siepic_ebeam_pdk";
            comp.PhysicalPins.ForEach(p => (p.Layer, p.WaveguideWidthMicrometers) = (7, 0.8));
        }

        var polygons = TopPolygons(new NativeGdsDesignInput { Components = new[] { a, b }, Connections = new[] { Routed(a, b) } });

        var core = polygons.Single(p => p.Layer == new GdsLayerSpec(7, 0));
        (core.Points.Max(p => p.Y) - core.Points.Min(p => p.Y)).ShouldBe(0.8, Nm);
    }

    [Fact]
    public void RouteLessOpticalConnection_IsAStraightWithoutCompanions_AndWarned()
    {
        var (a, b) = (Straight(0, 0), Straight(400, 0));
        var connection = new WaveguideConnection { StartPin = a.PhysicalPins[1], EndPin = b.PhysicalPins[0] };
        var report = new NativeGdsExportReport();

        var polygons = TopPolygons(new NativeGdsDesignInput
        {
            Components = new[] { a, b }, Connections = new[] { connection }, CompanionProvider = (_, _) => Trench,
        }, report);

        polygons.Count(p => p.Layer == NativeGdsLayers.DefaultWaveguide).ShouldBe(1);
        polygons.ShouldNotContain(p => p.Layer == new GdsLayerSpec(2, 0), "Nazca's sbend_p2p fallback draws no companion band either");
        report.Warnings.ShouldContain(w => w.Contains("pin-to-pin straight"));
    }

    [Fact]
    public void MetalCrossingAWaveguide_DrawsASquareBridgeMarker()
    {
        var (a, b) = (Straight(0, 0), Straight(400, 0));
        var (m, n) = (Straight(250, -300, electrical: true), Straight(250, 300, electrical: true));
        var metal = new WaveguideConnection { StartPin = m.PhysicalPins[1], EndPin = n.PhysicalPins[1] };
        var path = new RoutedPath();
        path.Segments.Add(new StraightSegment(300, -175, 300, 425, 90));
        metal.RestoreCachedPath(path);
        var spec = MetalRoutingSpec.Default with { CrossingPolicy = ElectricalCrossingPolicy.BridgeRequired };

        var polygons = TopPolygons(new NativeGdsDesignInput
        {
            Components = new[] { a, b, m, n }, Connections = new[] { Routed(a, b), metal }, Metal = spec,
        });

        var marker = polygons.Single(p => p.Layer == new GdsLayerSpec(spec.BridgeGdsLayer, 0));
        marker.Points.Min(p => p.X).ShouldBe(300 - spec.TraceWidthMicrometers, Nm);
        marker.Points.Max(p => p.X).ShouldBe(300 + spec.TraceWidthMicrometers, Nm);
        marker.Points.Min(p => p.Y).ShouldBe(-125 - spec.TraceWidthMicrometers, Nm);
        marker.Points.Max(p => p.Y).ShouldBe(-125 + spec.TraceWidthMicrometers, Nm);
        polygons.ShouldContain(p => p.Layer == new GdsLayerSpec(spec.MetalGdsLayer, spec.MetalGdsDatatype));
    }

    private static WaveguideConnection Routed(Component a, Component b)
    {
        var connection = new WaveguideConnection { StartPin = a.PhysicalPins[1], EndPin = b.PhysicalPins[0] };
        var (sx, sy) = connection.StartPin.GetAbsolutePosition();
        var (ex, ey) = connection.EndPin.GetAbsolutePosition();
        var path = new RoutedPath();
        path.Segments.Add(new StraightSegment(sx, sy, ex, ey, 0));
        connection.RestoreCachedPath(path);
        return connection;
    }
}
