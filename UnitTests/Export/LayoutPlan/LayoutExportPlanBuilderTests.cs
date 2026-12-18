using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Export.LayoutPlan;
using CAP_Core.Routing;
using CAP_Core.Routing.InterconnectRouting;
using CAP_Core.Routing.MetalRouting;
using CAP_Core.Routing.WaveguideCompanions;
using Shouldly;
using Xunit;

namespace UnitTests.Export.LayoutPlan;

/// <summary>
/// The per-connection decisions of <see cref="LayoutExportPlanBuilder"/> that every layout backend
/// (Nazca script, native GDS) now reads instead of deciding on its own.
/// </summary>
public class LayoutExportPlanBuilderTests
{
    private static Component Straight(double x, double y, int? layer = null, double? width = null, bool electrical = false)
    {
        var comp = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        (comp.PhysicalX, comp.PhysicalY) = (x, y);
        (comp.WidthMicrometers, comp.HeightMicrometers) = (250, 250);
        foreach (var pin in comp.PhysicalPins)
        {
            (pin.Layer, pin.WaveguideWidthMicrometers) = (layer, width);
            if (electrical)
                pin.LogicalPin!.MatterType = MatterType.Electricity;
        }
        return comp;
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

    private static LayoutExportPlan Build(IReadOnlyList<Component> components, params WaveguideConnection[] connections) =>
        LayoutExportPlanBuilder.Build(new LayoutPlanInput { Components = components, Connections = connections });

    [Fact]
    public void SingleProcessCanvas_UsesTheBackendDefaultCrossSection_EvenWithStampedPins()
    {
        var (a, b) = (Straight(0, 0, layer: 5, width: 0.8), Straight(400, 0, layer: 5, width: 0.8));

        var plan = Build(new[] { a, b }, Routed(a, b));

        plan.UsesPerProcessCrossSections.ShouldBeFalse();
        var route = plan.Connections.Single();
        route.Kind.ShouldBe(LayoutConnectionKind.Routed);
        route.CrossSection.IsBackendDefault.ShouldBeTrue();
        route.ResolvedCrossSection.ShouldBe(new LayoutCrossSection(0.8, 5));
    }

    [Fact]
    public void TwoProcessStacks_RouteEachConnectionOnItsStampedCrossSection()
    {
        var (a, b) = (Straight(0, 0, layer: 5, width: 0.8), Straight(400, 0, layer: 5, width: 0.8));
        var (c, d) = (Straight(0, 400, layer: 7, width: 1.2), Straight(400, 400, layer: 7, width: 1.2));

        var plan = Build(new[] { a, b, c, d }, Routed(a, b), Routed(c, d));

        plan.UsesPerProcessCrossSections.ShouldBeTrue();
        plan.Connections.Select(r => r.CrossSection).ShouldBe(new[] { new LayoutCrossSection(0.8, 5), new LayoutCrossSection(1.2, 7) });
    }

    [Fact]
    public void RouteLessConnection_IsPinToPin_AndMetalPinsMakeAMetalTrace()
    {
        var (a, b) = (Straight(0, 0), Straight(400, 30));
        var (m, n) = (Straight(0, 600, electrical: true), Straight(400, 600, electrical: true));

        var plan = Build(new[] { a, b, m, n },
            new WaveguideConnection { StartPin = a.PhysicalPins[1], EndPin = b.PhysicalPins[0] },
            new WaveguideConnection { StartPin = m.PhysicalPins[1], EndPin = n.PhysicalPins[0] });

        plan.Connections.Select(r => r.Kind).ShouldBe(new[] { LayoutConnectionKind.PinToPin, LayoutConnectionKind.PinToPin });
        plan.Connections.Select(r => r.IsMetal).ShouldBe(new[] { false, true });
    }

    [Fact]
    public void CompanionBands_GrowFromTheCore_AndAreDrawnOnRoutedConnectionsOnly()
    {
        var (a, b) = (Straight(0, 0), Straight(400, 0));
        var spec = new WaveguideCompanionSpec(new[]
        {
            new WaveguideCompanionLayer("TRENCH", 2, 0, WaveguideCompanionRole.Trench, 8.123456, null),
        });

        var plan = LayoutExportPlanBuilder.Build(new LayoutPlanInput
        {
            Components = new[] { a, b }, Connections = new[] { Routed(a, b) }, CompanionProvider = (_, _) => spec,
        });

        var route = plan.Connections.Single();
        route.DrawsCompanions.ShouldBeTrue();
        route.CompanionBands.Single().ShouldBe(new LayoutCompanionBand(new LayoutLayer(2, 0), 8.1235));
        route.CompanionBands.Single().WidthAround(0.5).ShouldBe(16.747, 1e-9);
    }

    [Fact]
    public void StyledSBend_IsPlannedAsAPrimitive_NotAsCanvasSegments()
    {
        var (a, b) = (Straight(0, 0), Straight(400, 40));
        var connection = new WaveguideConnection { StartPin = a.PhysicalPins[1], EndPin = b.PhysicalPins[0], Type = WaveguideType.SBend };

        var route = Build(new[] { a, b }, connection).Connections.Single();

        route.Kind.ShouldBe(LayoutConnectionKind.Styled);
        route.Styled!.Type.ShouldBe(WaveguideType.SBend);
        route.Styled.LocalDx.ShouldBe(150, 1e-9);
        route.Styled.LocalDy.ShouldBe(-40, 1e-9, "Nazca space: app Y down is Nazca Y up");
    }

    [Fact]
    public void StyledRoute_KeepsItsRoutedCentreLine_AndNamesTheGdsFactoryCrossSectionOwner()
    {
        var (a, b) = (Straight(0, 0), Straight(400, 0));
        b.GdsFactoryRoutingCrossSection = "xs_nc";
        var connection = Routed(a, b);
        connection.Type = WaveguideType.SBend;

        var route = Build(new[] { a, b }, connection).Connections.Single();

        route.Kind.ShouldBe(LayoutConnectionKind.Styled);
        route.Segments.Count.ShouldBe(1, "gdsfactory has no sinebend primitive and draws the routed centre line");
        route.Segments[0].ShouldNotBeSameAs(connection.GetPathSegments()[0]);
        route.GdsFactoryCrossSectionOwner.ShouldBeSameAs(b);
    }

    [Theory]
    [InlineData(9, 9)]
    [InlineData(null, 4)]
    public void DefaultCoreLayer_PrefersTheInterconnectLayer_ThenTheProcessModel(int? interconnectLayer, int expected)
    {
        var plan = LayoutExportPlanBuilder.Build(new LayoutPlanInput
        {
            Components = Array.Empty<Component>(), Connections = Array.Empty<WaveguideConnection>(),
            Interconnect = new InterconnectSettings { GdsLayer = interconnectLayer },
            ProcessCoreLayer = new LayoutLayer(4, 0),
        });

        plan.DefaultCoreLayer!.Value.Layer.ShouldBe(expected);
    }

    [Fact]
    public void MetalTraceOverAWaveguide_GetsABridgeMarker_WhenTheProcessRequiresBridges()
    {
        var (a, b) = (Straight(0, 0), Straight(400, 0));
        var (m, n) = (Straight(250, -300, electrical: true), Straight(250, 300, electrical: true));
        var metal = new WaveguideConnection { StartPin = m.PhysicalPins[1], EndPin = n.PhysicalPins[1] };
        var path = new RoutedPath();
        path.Segments.Add(new StraightSegment(300, -175, 300, 425, 90));
        metal.RestoreCachedPath(path);

        var plan = LayoutExportPlanBuilder.Build(new LayoutPlanInput
        {
            Components = new[] { a, b, m, n }, Connections = new[] { Routed(a, b), metal },
            Metal = MetalRoutingSpec.Default with { CrossingPolicy = ElectricalCrossingPolicy.BridgeRequired },
        });

        plan.DrawsBridgeMarkers.ShouldBeTrue();
        var marker = plan.Connections[1].BridgeMarkers.Single();
        (marker.AppX, marker.AppY).ShouldBe((300.0, 125.0));
        marker.HalfSizeMicrometers.ShouldBe(MetalRoutingSpec.Default.TraceWidthMicrometers);
    }

    private static readonly MetalRoutingSpec Bridges =
        MetalRoutingSpec.Default with { CrossingPolicy = ElectricalCrossingPolicy.BridgeRequired };

    private static WaveguideConnection VerticalMetal(Component m, Component n)
    {
        var metal = new WaveguideConnection { StartPin = m.PhysicalPins[1], EndPin = n.PhysicalPins[1] };
        var path = new RoutedPath();
        path.Segments.Add(new StraightSegment(300, -175, 300, 425, 90));
        metal.RestoreCachedPath(path);
        return metal;
    }

    [Fact]
    public void MetalTraceOverAFrozenMetalTrace_GetsNoBridgeMarker()
    {
        var (m, n) = (Straight(250, -300, electrical: true), Straight(250, 300, electrical: true));
        var (p, q) = (Straight(0, 0, electrical: true), Straight(400, 0, electrical: true));
        var group = new ComponentGroup("frozen metal");
        group.AddChild(p);
        group.AddChild(q);
        var frozenPath = new RoutedPath();
        frozenPath.Segments.Add(new StraightSegment(250, 125, 400, 125, 0));
        group.InternalPaths.Add(new FrozenWaveguidePath { Path = frozenPath, StartPin = p.PhysicalPins[1], EndPin = q.PhysicalPins[0] });

        var plan = LayoutExportPlanBuilder.Build(new LayoutPlanInput
        {
            Components = new Component[] { m, n, group }, Connections = new[] { VerticalMetal(m, n) }, Metal = Bridges,
        });

        plan.Connections[0].BridgeMarkers.ShouldBeEmpty("metal over metal needs no bridge");
    }

    [Fact]
    public void AsDrawnConnections_GetNoBridgeMarkers_AndAreNeverUnresolved()
    {
        var (a, b) = (Straight(0, 0), Straight(400, 0));
        var (m, n) = (Straight(250, -300, electrical: true), Straight(250, 300, electrical: true));
        var drawn = new AsDrawnGeometry(new[] { new OutlinePolygon { Layer = 41, Points = new[] { new OutlinePoint(0, 0), new OutlinePoint(1, 0), new OutlinePoint(1, 1) } } });
        var metal = VerticalMetal(m, n);
        metal.IsRouteFrozen = true;
        metal.AttachAsDrawnGeometry(drawn);
        var optical = Routed(a, b);
        optical.RoutedPath!.IsBlockedFallback = true;
        optical.IsRouteFrozen = true;
        optical.AttachAsDrawnGeometry(drawn);

        var plan = LayoutExportPlanBuilder.Build(new LayoutPlanInput
        {
            Components = new[] { a, b, m, n }, Connections = new[] { optical, metal }, Metal = Bridges,
        });

        plan.Connections.Select(c => c.Kind).ShouldBe(new[] { LayoutConnectionKind.AsDrawn, LayoutConnectionKind.AsDrawn });
        plan.Connections[1].BridgeMarkers.ShouldBeEmpty("an imported layout is written back as it was read");
        plan.UnresolvedCrossings.ShouldBeEmpty();
    }
}
