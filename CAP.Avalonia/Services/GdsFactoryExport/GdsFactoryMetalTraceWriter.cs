using System.Globalization;
using System.Text;
using CAP_Core.Export;
using CAP_Core.Export.LayoutPlan;
using CAP_Core.Routing.MetalRouting;

namespace CAP.Avalonia.Services.GdsFactoryExport;

/// <summary>
/// Writes the metal constants of the gdsfactory export header and the bridge markers the layout
/// plan places where metal traces cross waveguides (issue #682). The traces themselves are drawn by
/// <see cref="GdsFactorySegmentWriter"/>. Coordinate contract: Y-up, as the Nazca export.
/// </summary>
public static class GdsFactoryMetalTraceWriter
{
    /// <summary>Appends the culture-invariant metal constants to the script header.</summary>
    public static void AppendHeaderConstants(StringBuilder sb, MetalRoutingSpec spec)
    {
        var ci = CultureInfo.InvariantCulture;
        sb.AppendLine("# Electrical metal routing (process-derived)");
        sb.AppendLine($"METAL_WIDTH = {spec.TraceWidthMicrometers.ToString("F2", ci)}  # metal trace width in um");
        sb.AppendLine($"METAL_LAYER = ({spec.MetalGdsLayer.ToString(ci)}, {spec.MetalGdsDatatype.ToString(ci)})");
        sb.AppendLine($"BRIDGE_LAYER = ({spec.BridgeGdsLayer.ToString(ci)}, 0)");
        sb.AppendLine();
    }

    /// <summary>Appends a polygon on the bridge layer for every planned bridge marker.</summary>
    public static void AppendBridges(StringBuilder sb, IReadOnlyList<LayoutBridgeMarker> markers)
    {
        var ci = CultureInfo.InvariantCulture;
        foreach (var marker in markers)
        {
            var half = marker.HalfSizeMicrometers;
            var (cx, cy) = NazcaCoordinateMapper.ToNazca(marker.AppX, marker.AppY);
            var x0 = NazcaCoordinateMapper.NormalizeZero(cx - half).ToString("F2", ci);
            var x1 = NazcaCoordinateMapper.NormalizeZero(cx + half).ToString("F2", ci);
            var y0 = NazcaCoordinateMapper.NormalizeZero(cy - half).ToString("F2", ci);
            var y1 = NazcaCoordinateMapper.NormalizeZero(cy + half).ToString("F2", ci);
            sb.AppendLine($"# BRIDGE: metal crosses waveguide near ({NazcaCoordinateMapper.NormalizeZero(cx).ToString("F2", ci)}, {NazcaCoordinateMapper.NormalizeZero(cy).ToString("F2", ci)})");
            sb.AppendLine($"c.add_polygon([({x0}, {y0}), ({x1}, {y0}), ({x1}, {y1}), ({x0}, {y1})], layer=BRIDGE_LAYER)");
        }
    }
}
