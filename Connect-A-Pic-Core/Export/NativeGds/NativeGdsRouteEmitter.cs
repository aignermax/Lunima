using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Components.PinKinds;
using CAP_Core.Routing;
using CAP_Core.Routing.InterconnectRouting;

namespace CAP_Core.Export.NativeGds;

/// <summary>
/// Emits routed connections and frozen group paths as polygons into the top cell. Mirrors the
/// Nazca export's dispatch: skipped placeholder/invalid routes, verbatim as-drawn imports,
/// metal traces for electrical-to-electrical connections, and optical waveguides on the
/// endpoint pins' process cross-section. Unlike the Nazca script (which leaves a bare
/// <c>nd.strt</c> on Nazca's default 1 µm xsection), optical segments always carry the
/// resolved width: pin stamp, then the connection's own width.
/// </summary>
internal sealed class NativeGdsRouteEmitter
{
    private readonly NativeGdsDesignInput _input;
    private readonly GdsLayoutCell _top;
    private readonly NativeGdsExportReport _report;

    /// <summary>Creates the emitter writing into <paramref name="top"/>.</summary>
    public NativeGdsRouteEmitter(NativeGdsDesignInput input, GdsLayoutCell top, NativeGdsExportReport report)
    {
        _input = input;
        _top = top;
        _report = report;
    }

    /// <summary>Layer and width an optical waveguide at <paramref name="pin"/> uses.</summary>
    public (GdsLayerSpec Layer, double Width) WaveguideStyle(PhysicalPin? pin, PhysicalPin? other = null, double? fallbackWidth = null)
    {
        var cross = ConnectionCrossSectionResolver.Resolve(pin, other);
        var layer = cross.GdsLayer ?? _input.Interconnect.GdsLayer;
        var spec = layer is int l ? new GdsLayerSpec(l, 0) : NativeGdsLayers.DefaultWaveguide;
        return (spec, cross.WidthMicrometers ?? fallbackWidth ?? _input.Interconnect.WidthMicrometers);
    }

    /// <summary>Emits every live connection, every group's frozen paths and the canvas frozen paths.</summary>
    public void EmitAll(CancellationToken cancellationToken)
    {
        foreach (var connection in _input.Connections)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EmitConnection(connection);
        }
        foreach (var group in _input.Components.OfType<ComponentGroup>())
            EmitGroupPaths(group, cancellationToken);
        foreach (var path in _input.CanvasFrozenPaths)
            EmitFrozenPath(path);
    }

    private void EmitConnection(WaveguideConnection conn)
    {
        if (conn.StartPin?.ParentComponent?.IsAnalysisTool == true || conn.EndPin?.ParentComponent?.IsAnalysisTool == true)
            return;
        if (conn.IsCrossChipletFacetLink)
            return;
        if (ExportableConnections.TryRecordSkip(conn.RoutedPath, conn.StartPin, conn.EndPin, _report.SkippedConnections))
            return;
        if (conn.AsDrawnGeometry is { } asDrawn)
        {
            EmitAsDrawn(asDrawn);
            return;
        }
        var sourceLayer = conn.SourceGdsLayer is int sl && conn.SourceGdsDataType is int sd ? new GdsLayerSpec(sl, sd) : (GdsLayerSpec?)null;
        EmitSegments(conn.GetPathSegments(), conn.StartPin, conn.EndPin, sourceLayer, conn.WidthMicrometers);
    }

    private void EmitGroupPaths(ComponentGroup group, CancellationToken cancellationToken)
    {
        foreach (var path in group.InternalPaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EmitFrozenPath(path);
        }
        foreach (var nested in group.ChildComponents.OfType<ComponentGroup>())
            EmitGroupPaths(nested, cancellationToken);
    }

    private void EmitFrozenPath(FrozenWaveguidePath? path)
    {
        if (path == null)
            return;
        if (path.AsDrawnGeometry is { } asDrawn)
        {
            EmitAsDrawn(asDrawn);
            return;
        }
        var sourceLayer = path.Layer is int l && path.DataType is int d ? new GdsLayerSpec(l, d) : (GdsLayerSpec?)null;
        // A pin-less tagged path is an imported polygon outline traced as a ring, not a centre line.
        if (path.StartPin is null && sourceLayer is { } ringLayer && TryRing(path.Path?.Segments) is { } ring)
        {
            _top.Elements.Add(new GdsBoundaryElement(ringLayer, ring));
            _report.RoutePolygonCount++;
            return;
        }
        if (ExportableConnections.TryRecordSkip(path.Path, path.StartPin, path.EndPin, _report.SkippedConnections))
            return;
        EmitSegments(path.Path?.Segments ?? (IReadOnlyList<PathSegment>)Array.Empty<PathSegment>(),
            path.StartPin, path.EndPin, sourceLayer, path.WidthMicrometers);
    }

    private void EmitSegments(
        IReadOnlyList<PathSegment> segments, PhysicalPin? start, PhysicalPin? end,
        GdsLayerSpec? sourceLayer, double connectionWidth)
    {
        var (layer, width) = ResolveStyle(start, end, sourceLayer, connectionWidth);
        var bands = sourceLayer == null && !IsMetal(start, end) ? CompanionBands(start, end, width) : NoBands;
        if (segments.Count == 0 || (segments.Count == 1 && segments[0] is StraightSegment && start != null && end != null))
        {
            if (start == null || end == null)
                return;
            if (segments.Count == 0)
                _report.Warnings.Add($"{ExportableConnections.Describe(start, end)}: no route — drawn as a pin-to-pin straight.");
            // Pin-to-pin straight: hits both pins exactly even if a stored segment drifted.
            var (a, b) = (start.GetAbsolutePosition(), end.GetAbsolutePosition());
            AddRings(WaveguidePolygonizer.Straight(a, b, width), layer);
            foreach (var (bandLayer, bandWidth) in bands)
                AddRings(WaveguidePolygonizer.Straight(a, b, bandWidth), bandLayer);
            return;
        }
        foreach (var segment in segments)
        {
            AddRings(WaveguidePolygonizer.Polygonize(segment, width, _input.ArcToleranceMicrometers), layer);
            foreach (var (bandLayer, bandWidth) in bands)
                AddRings(WaveguidePolygonizer.Polygonize(segment, bandWidth, _input.ArcToleranceMicrometers), bandLayer);
        }
    }

    private static readonly (GdsLayerSpec Layer, double Width)[] NoBands = Array.Empty<(GdsLayerSpec, double)>();

    /// <summary>Companion bands (layer, full width) drawn along an optical core of <paramref name="coreWidth"/>.</summary>
    private IReadOnlyList<(GdsLayerSpec Layer, double Width)> CompanionBands(PhysicalPin? start, PhysicalPin? end, double coreWidth)
    {
        var spec = _input.CompanionProvider?.Invoke(start, end);
        if (spec == null || spec.IsEmpty)
            return NoBands;
        return spec.Layers
            .Select(l => (new GdsLayerSpec(l.GdsLayer, l.GdsDataType), coreWidth + 2 * l.OffsetFor(coreWidth)))
            .Where(b => b.Item2 > 0)
            .ToList();
    }

    private static bool IsMetal(PhysicalPin? start, PhysicalPin? end) =>
        PinKindHelper.IsElectrical(start) && PinKindHelper.IsElectrical(end);

    private (GdsLayerSpec Layer, double Width) ResolveStyle(
        PhysicalPin? start, PhysicalPin? end, GdsLayerSpec? sourceLayer, double connectionWidth)
    {
        if (IsMetal(start, end))
        {
            var metal = _input.Metal;
            return (sourceLayer ?? new GdsLayerSpec(metal.MetalGdsLayer, metal.MetalGdsDatatype), metal.TraceWidthMicrometers);
        }
        var (layer, width) = WaveguideStyle(start, end, connectionWidth);
        return (sourceLayer ?? layer, width);
    }

    private void EmitAsDrawn(AsDrawnGeometry asDrawn)
    {
        foreach (var polygon in asDrawn.Polygons)
        {
            if (polygon.Points.Count < 3)
                continue;
            var points = polygon.Points.Select(p => new GdsLayoutPoint(p.X, -p.Y)).ToList();
            _top.Elements.Add(new GdsBoundaryElement(new GdsLayerSpec(polygon.Layer, polygon.DataType), points));
            _report.RoutePolygonCount++;
        }
    }

    private void AddRings(IReadOnlyList<IReadOnlyList<GdsLayoutPoint>> rings, GdsLayerSpec layer)
    {
        foreach (var ring in rings)
        {
            _top.Elements.Add(new GdsBoundaryElement(layer, ring));
            _report.RoutePolygonCount++;
        }
    }

    /// <summary>Chains a closed ring of straight segments into polygon vertices (Y negated), or null.</summary>
    private static List<GdsLayoutPoint>? TryRing(IReadOnlyList<PathSegment>? segments)
    {
        if (segments is null || segments.Count < 3 || segments.Any(s => s is not StraightSegment))
            return null;
        var ring = new List<(double X, double Y)> { segments[0].StartPoint };
        foreach (var segment in segments)
        {
            if (segment.StartPoint != ring[^1])
                return null;
            if (segment.EndPoint != ring[^1])
                ring.Add(segment.EndPoint);
        }
        if (ring[^1] != ring[0] || ring.Count < 4)
            return null;
        return ring.Select(p => new GdsLayoutPoint(p.X, -p.Y)).ToList();
    }
}
