using System.Globalization;
using System.Text;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.MetalRouting;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;
using CAP_Core.Export;
using CAP_Core.Export.InterconnectRouting;
using CAP_Core.Export.LayoutPlan;
using CAP_Core.Routing.MetalRouting;
using static CAP.Avalonia.Services.NazcaExport.NazcaConnectionFallbackWriter;
using static CAP.Avalonia.Services.NazcaExport.NazcaSegmentStyle;
using static CAP.Avalonia.Services.NazcaExport.NazcaSegmentWriter;

namespace CAP.Avalonia.Services.NazcaExport;

/// <summary>
/// Writes the planned routes (<see cref="LayoutConnectionPlan"/>) as Nazca calls. Every decision —
/// skip, as-drawn, metal or optical, layer, width, companion bands, bend style — comes from the
/// layout plan; this class only formats it.
/// </summary>
internal static class NazcaConnectionWriter
{
    /// <summary>Appends the "Waveguide Connections" section: every planned route, then the bridge markers.</summary>
    internal static void AppendConnections(
        StringBuilder sb,
        DesignCanvasViewModel canvas,
        LayoutExportPlan layout,
        Dictionary<Component, string> componentNames,
        MetalRoutingSpec metalSpec,
        NazcaProcessInterconnectPlan interconnectPlan,
        SiepicWaveguideCellWriter? waveguideCells = null)
    {
        var hasFrozenPaths = canvas.Components.Any(vm => vm.Component is ComponentGroup)
            || canvas.CanvasFrozenPaths.Count > 0;
        if (canvas.Connections.Count == 0 && !hasFrozenPaths)
            return;

        sb.AppendLine("        # Waveguide Connections");
        var metalStyle = metalSpec.ToTraceStyle();
        foreach (var route in layout.Connections)
            AppendRoute(sb, route, layout, metalStyle, componentNames, interconnectPlan, waveguideCells);

        if (layout.DrawsBridgeMarkers)
        {
            sb.AppendLine();
            sb.AppendLine("        # Electrical bridge markers (metal over waveguide)");
            foreach (var route in layout.Connections)
                NazcaMetalTraceWriter.AppendBridges(sb, route.BridgeMarkers.Select(m => (m.AppX, m.AppY)).ToList(), metalSpec);
        }
        sb.AppendLine();
    }

    /// <summary>Appends one planned route.</summary>
    internal static void AppendRoute(
        StringBuilder sb, LayoutConnectionPlan route, LayoutExportPlan layout, MetalTraceStyle metalStyle,
        Dictionary<Component, string> componentNames, NazcaProcessInterconnectPlan interconnectPlan,
        SiepicWaveguideCellWriter? waveguideCells = null)
    {
        var metal = route.IsMetal ? metalStyle : null;
        var sourceLayer = route.SourceLayer is { } s ? (s.Layer, s.DataType) : ((int Layer, int DataType)?)null;
        var companionXs = interconnectPlan.Companions.XsectionFor(route);
        switch (route.Kind)
        {
            case LayoutConnectionKind.FacetLink:
                // A free-space edge coupling between dies: drawing it would put a waveguide across the gap.
                sb.AppendLine("        # Cross-chiplet facet link (free-space edge coupling) - no waveguide exported");
                break;
            case LayoutConnectionKind.AsDrawn:
                AsDrawnNazcaWriter.Append(sb, route.AsDrawn!);
                break;
            case LayoutConnectionKind.OutlineRing:
                AppendOutlineRing(sb, route.OutlineRing, route.SourceLayer!.Value);
                break;
            case LayoutConnectionKind.Styled:
                sb.AppendLine(NazcaConnectionStyleWriter.Format(route.Styled!, route.CrossSection.GdsLayer ?? layout.InterconnectGdsLayer, sourceLayer));
                if (companionXs != null)
                    sb.AppendLine(NazcaConnectionStyleWriter.Format(route.Styled!, xsectionName: companionXs));
                break;
            case LayoutConnectionKind.Routed when metal == null && waveguideCells != null:
                // A single-PDK (EBeam) export wraps each optical route in its own SiEPIC waveguide cell.
                var cellContent = new StringBuilder();
                AppendSegmentExport(cellContent, route.Segments, route.Start, route.End, metal, sourceLayer, route.CrossSection, companionXs);
                waveguideCells.AppendWaveguideCell(sb, cellContent, route.Segments, route.Start, route.End);
                break;
            case LayoutConnectionKind.Routed:
                AppendSegmentExport(sb, route.Segments, route.Start, route.End, metal, sourceLayer, route.CrossSection, companionXs);
                break;
            case LayoutConnectionKind.PinToPin:
                AppendFallbackExport(sb, route.Start, route.End, componentNames, metal, sourceLayer, interconnectPlan.InterconnectFor(route));
                break;
        }
    }

    /// <summary>
    /// Emits an imported outline ring verbatim as <c>nd.Polygon(points=…, layer=(L, D))</c> on its
    /// source layer — the polygon the import read, not waveguides along its edges.
    /// </summary>
    private static void AppendOutlineRing(StringBuilder sb, IReadOnlyList<(double X, double Y)> ring, LayoutLayer layer)
    {
        var ci = CultureInfo.InvariantCulture;
        var points = ring.Select(p =>
        {
            var (nx, ny) = NazcaCoordinateMapper.ToNazca(p.X, p.Y);
            return $"({NazcaCoordinateMapper.NormalizeZero(nx).ToString("F2", ci)},{NazcaCoordinateMapper.NormalizeZero(ny).ToString("F2", ci)})";
        });
        sb.AppendLine($"        nd.Polygon(points=[{string.Join(",", points)}], layer={LayerTupleLiteral((layer.Layer, layer.DataType))}).put(0, 0)");
    }
}
