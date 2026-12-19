using CAP_Core.Components.Connections;
using CAP_Core.Routing;
using CAP_Core.Routing.MetalRouting;

namespace CAP_Core.Export.LayoutPlan;

/// <summary>
/// Plans the metal-over-waveguide bridge markers and the crossings no marker resolves. A marker is
/// placed wherever a drawn metal trace crosses drawn optical geometry, but only when the process
/// requires bridges; a router-flagged optical crossing is unresolved unless such a marker covers it.
/// An untouched imported (as-drawn) connection is written back exactly as it was read, so it gets
/// no markers of its own and is never reported unresolved; its optical geometry is still a crossing
/// target for other metal traces. This is what the Nazca export did before the plan existed.
/// </summary>
internal static class LayoutBridgePlanner
{
    /// <summary>Edge length of a bridge marker as a multiple of the metal trace width.</summary>
    private const double BridgeSizeFactor = 2.0;

    /// <summary>The planned connections with their markers, whether markers are drawn, and the unresolved crossings.</summary>
    public sealed record Result(
        IReadOnlyList<LayoutConnectionPlan> Connections, bool DrawsMarkers, IReadOnlyList<string> UnresolvedCrossings);

    /// <summary>
    /// Adds bridge markers to the metal entries of <paramref name="planned"/>; its first entries are
    /// the live connections of <paramref name="input"/> in the same order.
    /// </summary>
    public static Result Plan(LayoutPlanInput input, IReadOnlyList<LayoutConnectionPlan> planned)
    {
        var bridges = input.Metal.CrossingPolicy == ElectricalCrossingPolicy.BridgeRequired;
        var connections = input.Connections;
        var metal = Enumerable.Range(0, connections.Count)
            .Where(i => IsDrawnRoute(planned[i]) && planned[i].IsMetal).ToList();
        var result = planned.ToList();
        if (bridges && metal.Count > 0)
        {
            var optical = OpticalPaths(input);
            var half = input.Metal.TraceWidthMicrometers * BridgeSizeFactor / 2.0;
            foreach (var i in metal)
            {
                var segments = connections[i].GetPathSegments();
                if (segments.Count == 0)
                    continue;
                var markers = WaveguideCrossingDetector.FindCrossings(segments, optical)
                    .Select(p => new LayoutBridgeMarker(p.X, p.Y, half)).ToList();
                result[i] = result[i] with { BridgeMarkers = markers };
            }
        }
        var unresolved = Enumerable.Range(0, connections.Count)
            .Where(i => IsDrawnRoute(planned[i]) && !planned[i].IsMetal && planned[i].IsBlockedFallback)
            .Where(i => !(bridges && IsBridged(connections[i], metal.Select(m => connections[m]))))
            .Select(i => planned[i].Description)
            .ToList();
        return new Result(result, bridges && metal.Count > 0, unresolved);
    }

    private static bool IsDrawnRoute(LayoutConnectionPlan plan) =>
        plan.Kind is LayoutConnectionKind.Styled or LayoutConnectionKind.Routed or LayoutConnectionKind.PinToPin;

    private static bool IsBridged(WaveguideConnection candidate, IEnumerable<WaveguideConnection> metal) =>
        candidate.RoutedPath != null
        && metal.Any(m => m.RoutedPath != null && PathIntersectionDetector.Crosses(candidate.RoutedPath, m.RoutedPath));

    /// <summary>
    /// The routed segments a metal trace can cross: exported optical connections (facet links and
    /// placeholder routes are not drawn) and every exportable optical frozen path. A frozen metal
    /// trace is metal too: metal over metal needs no bridge.
    /// </summary>
    private static List<IReadOnlyList<PathSegment>> OpticalPaths(LayoutPlanInput input)
    {
        var paths = new List<IReadOnlyList<PathSegment>>();
        foreach (var connection in input.Connections)
        {
            if (LayoutCrossSectionPolicy.IsMetal(connection.StartPin, connection.EndPin)
                || LayoutCrossSectionPolicy.TouchesAnalysisTool(connection.StartPin, connection.EndPin)
                || !connection.IsExportable() || connection.IsCrossChipletFacetLink)
                continue;
            var segments = connection.GetPathSegments();
            if (segments.Count > 0)
                paths.Add(segments);
        }
        foreach (var path in LayoutCrossSectionPolicy.AllFrozenPaths(input))
        {
            if (path.Path?.Segments?.Count > 0 && path.Path.IsExportable()
                && !LayoutCrossSectionPolicy.IsMetal(path.StartPin, path.EndPin))
                paths.Add(path.Path.Segments);
        }
        return paths;
    }
}
