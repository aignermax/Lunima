using System.Text;
using CAP.Avalonia.Services.LayoutPlan;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Export;
using CAP_Core.Export.LayoutPlan;
using CAP_Core.Routing.InterconnectRouting;
using CAP_Core.Routing.MetalRouting;

namespace CAP.Avalonia.Services.GdsFactoryExport;

/// <summary>
/// The connection-geometry half of <see cref="GdsFactoryExporter"/>. Which routes are drawn, skipped
/// or metal, their cross-section, bridge markers and unresolved crossings all come from the shared
/// <see cref="LayoutExportPlan"/> (the same decisions the Nazca and native GDS exports translate);
/// this file only writes them as gdsfactory calls. Every optical route uses its endpoints' own
/// process cross-section (<see cref="LayoutConnectionPlan.ResolvedCrossSection"/>).
/// </summary>
public partial class GdsFactoryExporter
{
    private static void AppendConnections(
        StringBuilder sb, DesignCanvasViewModel canvas, MetalRoutingSpec metalSpec,
        GdsFactoryExportOptions options, ref string? activePdk,
        List<string>? skippedConnections = null, List<string>? unresolvedCrossings = null)
    {
        // gdsfactory has no die hierarchy: an assembly is drawn flat, routes between dies included.
        var plan = LayoutExportPlanFactory.Build(canvas, new LayoutExportPlanFactory.Options(Metal: metalSpec, Assembly: false));
        sb.AppendLine("# Waveguide connections");
        var metalStyle = metalSpec.ToTraceStyle();
        foreach (var route in plan.Connections)
        {
            if (route.SkipDescription is { } skipped)
                skippedConnections?.Add(skipped);
            else if (!route.IsCentreLineExportable)
                // gdsfactory draws the centre line, not the as-drawn polygons, so an invalid route is left out.
                skippedConnections?.Add(route.Description);
            else
                AppendRoute(sb, route, options, metalStyle, ref activePdk);
        }

        AppendBridgeMarkers(sb, plan);
        unresolvedCrossings?.AddRange(plan.UnresolvedCrossings);
        sb.AppendLine();
    }

    /// <summary>
    /// Writes one planned route. A cross-chiplet facet link couples free space between two dies, so it
    /// is noted as a comment instead of a waveguide across the gap. gdsfactory has no as-drawn,
    /// outline or styled primitive, so those routes draw their routed centre line.
    /// </summary>
    private static void AppendRoute(
        StringBuilder sb, LayoutConnectionPlan route, GdsFactoryExportOptions options,
        MetalTraceStyle metalStyle, ref string? activePdk)
    {
        if (route.Kind == LayoutConnectionKind.FacetLink)
        {
            sb.AppendLine("# Cross-chiplet facet link (free-space edge coupling) - no waveguide exported");
            return;
        }
        if (!route.IsDrawn)
            return;
        var hasSegments = route.Segments.Count > 0;
        if (!hasSegments && (route.Start is null || route.End is null))
            return;

        var metal = route.IsMetal ? metalStyle : null;
        var crossSection = new ProcessCrossSection(
            route.ResolvedCrossSection.WidthMicrometers, route.ResolvedCrossSection.GdsLayer, route.GdsFactoryCrossSectionOwner);
        if (metal == null)
            SwitchRoutingPdk(sb, options, crossSection, ref activePdk);
        var kwarg = WaveguideKwargFor(crossSection);
        if (hasSegments)
            GdsFactorySegmentWriter.AppendSegments(sb, route.Segments, route.Start, route.End, kwarg, metal);
        else
            GdsFactorySegmentWriter.AppendPinToPinFallback(sb, route.Start!, route.End!, kwarg, metal);
    }

    /// <summary>Writes the planned bridge markers where metal traces cross optical paths (#682).</summary>
    private static void AppendBridgeMarkers(StringBuilder sb, LayoutExportPlan plan)
    {
        if (!plan.DrawsBridgeMarkers)
            return;
        sb.AppendLine();
        sb.AppendLine("# Electrical bridge markers (metal over waveguide)");
        foreach (var route in plan.Connections)
            GdsFactoryMetalTraceWriter.AppendBridges(sb, route.BridgeMarkers);
    }
}
