using CAP_Core.Export.LayoutPlan;
using CAP_Core.Export.NativeGds.Gdsii;
using CAP_Core.Routing;

namespace CAP_Core.Export.NativeGds;

/// <summary>
/// Translates planned routes (<see cref="LayoutConnectionPlan"/>) into GDS polygons. It takes no
/// decision of its own: what is drawn, metal or optical, layer, width, companion bands and the
/// styled curve all come from the layout plan the Nazca export reads too. Only where the plan
/// leaves the backend default (no process stamps), the core goes on
/// <see cref="LayoutExportPlan.DefaultCoreLayer"/> at the interconnect width — the PDK core the
/// Nazca default cross-section is meant to stand for (Nazca itself still writes its stock
/// 1111/0 at 1.0 µm there, issue #1865).
/// Works on plan values only, so it may run on any thread.
/// </summary>
internal sealed class NativeGdsRouteEmitter
{
    /// <summary>The Nazca script writes a styled curve's width with two decimals; drawing the same width keeps both outputs equal.</summary>
    private const int StyledWidthDecimals = 2;

    private readonly LayoutExportPlan _plan;
    private readonly double _tolerance;
    private readonly List<string> _warnings;

    /// <summary>Creates the emitter for <paramref name="plan"/>.</summary>
    public NativeGdsRouteEmitter(LayoutExportPlan plan, double arcTolerance, List<string> warnings)
    {
        _plan = plan;
        _tolerance = arcTolerance;
        _warnings = warnings;
    }

    /// <summary>The polygons of <paramref name="route"/> (none when it is not drawn).</summary>
    public IEnumerable<GdsBoundaryElement> Emit(LayoutConnectionPlan route) => route.Kind switch
    {
        LayoutConnectionKind.AsDrawn => AsDrawn(route),
        LayoutConnectionKind.OutlineRing => new[] { new GdsBoundaryElement(Spec(route.SourceLayer!.Value), route.OutlineRing.Select(Nazca).ToArray()) },
        LayoutConnectionKind.Styled => Styled(route),
        LayoutConnectionKind.Routed => Routed(route, route.UsesPinToPinStraight ? PinToPin(route) : route.Segments),
        LayoutConnectionKind.PinToPin when route.Start != null && route.End != null => Fallback(route),
        _ => Array.Empty<GdsBoundaryElement>(),
    };

    /// <summary>Square bridge markers of a metal trace, on the bridge layer.</summary>
    public IEnumerable<GdsBoundaryElement> BridgeMarkers(LayoutConnectionPlan route) =>
        route.BridgeMarkers.Select(m => new GdsBoundaryElement(Spec(_plan.BridgeLayer), new[]
        {
            new GdsLayoutPoint(m.AppX - m.HalfSizeMicrometers, -m.AppY - m.HalfSizeMicrometers),
            new GdsLayoutPoint(m.AppX + m.HalfSizeMicrometers, -m.AppY - m.HalfSizeMicrometers),
            new GdsLayoutPoint(m.AppX + m.HalfSizeMicrometers, -m.AppY + m.HalfSizeMicrometers),
            new GdsLayoutPoint(m.AppX - m.HalfSizeMicrometers, -m.AppY + m.HalfSizeMicrometers),
        }));

    /// <summary>Layer and width of an optical core on the backend-default cross-section or the stamped one.</summary>
    public (GdsLayerSpec Layer, double Width) OpticalCore(LayoutCrossSection crossSection, double fallbackWidth)
    {
        var layer = crossSection.GdsLayer is int l ? new LayoutLayer(l, 0)
            : _plan.DefaultCoreLayer ?? new LayoutLayer(NativeGdsLayers.DefaultWaveguide.Layer, NativeGdsLayers.DefaultWaveguide.DataType);
        return (Spec(layer), crossSection.WidthMicrometers ?? fallbackWidth);
    }

    private (GdsLayerSpec Layer, double Width) Core(LayoutConnectionPlan route)
    {
        if (route.IsMetal)
            return (Spec(route.SourceLayer ?? _plan.MetalLayer), _plan.MetalWidthMicrometers);
        var (layer, width) = OpticalCore(route.CrossSection, _plan.DefaultCoreWidthMicrometers);
        return (route.SourceLayer is { } source ? Spec(source) : layer, width);
    }

    private IEnumerable<GdsBoundaryElement> Routed(LayoutConnectionPlan route, IReadOnlyList<PathSegment> segments)
    {
        var (layer, width) = Core(route);
        foreach (var (bandLayer, bandWidth) in Bands(route, layer, width))
        {
            if (bandWidth <= 0 || !double.IsFinite(bandWidth))
                continue;
            foreach (var segment in segments)
            {
                foreach (var ring in WaveguidePolygonizer.Polygonize(segment, bandWidth, _tolerance))
                    yield return new GdsBoundaryElement(bandLayer, ring);
            }
        }
    }

    private IEnumerable<GdsBoundaryElement> Styled(LayoutConnectionPlan route)
    {
        var spine = StyledCurveSpine.Sample(route.Styled!, _tolerance);
        var (layer, _) = Core(route);
        var width = Math.Round(route.Styled!.WidthMicrometers, StyledWidthDecimals, MidpointRounding.AwayFromZero);
        foreach (var (bandLayer, bandWidth) in Bands(route, layer, width))
        {
            foreach (var ring in StyledCurveSpine.Rings(spine, bandWidth))
                yield return new GdsBoundaryElement(bandLayer, ring);
        }
    }

    private IEnumerable<GdsBoundaryElement> Fallback(LayoutConnectionPlan route)
    {
        if (!route.IsMetal)
            _warnings.Add($"{route.Description}: no route — drawn as a pin-to-pin straight.");
        return Routed(route with { DrawsCompanions = false }, PinToPin(route));
    }

    private static IEnumerable<(GdsLayerSpec Layer, double Width)> Bands(LayoutConnectionPlan route, GdsLayerSpec core, double width)
    {
        yield return (core, width);
        if (!route.DrawsCompanions)
            yield break;
        foreach (var band in route.CompanionBands)
            yield return (Spec(band.Layer), band.WidthAround(width));
    }

    private static PathSegment[] PinToPin(LayoutConnectionPlan route) =>
        new PathSegment[] { new StraightSegment(route.Start!.AppX, route.Start.AppY, route.End!.AppX, route.End.AppY, 0) };

    private static IEnumerable<GdsBoundaryElement> AsDrawn(LayoutConnectionPlan route) =>
        route.AsDrawn!.Polygons.Where(p => p.Points.Count >= 3).Select(p => new GdsBoundaryElement(
            new GdsLayerSpec(p.Layer, p.DataType), p.Points.Select(pt => new GdsLayoutPoint(pt.X, -pt.Y)).ToArray()));

    private static GdsLayoutPoint Nazca((double X, double Y) p) => new(p.X, -p.Y);

    private static GdsLayerSpec Spec(LayoutLayer layer) => new(layer.Layer, layer.DataType);
}
