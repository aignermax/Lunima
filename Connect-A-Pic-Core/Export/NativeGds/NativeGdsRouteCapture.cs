using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Components.PinKinds;
using CAP_Core.Export.NativeGds.Gdsii;
using CAP_Core.Routing;
using CAP_Core.Routing.InterconnectRouting;

namespace CAP_Core.Export.NativeGds;

/// <summary>
/// Captures routed connections and frozen group paths as <see cref="CapturedRoute"/>s (segment
/// copies plus the bands to draw) and verbatim polygons. Reads live objects: UI thread only.
/// Mirrors the
/// Nazca export's dispatch: skipped placeholder/invalid routes, verbatim as-drawn imports,
/// metal traces for electrical-to-electrical connections, and optical waveguides on the
/// endpoint pins' process cross-section. Unlike the Nazca script (which leaves a bare
/// <c>nd.strt</c> on Nazca's default 1 µm xsection), optical segments always carry the
/// resolved width: pin stamp, then the connection's own width.
/// </summary>
internal sealed class NativeGdsRouteCapture
{
    private readonly NativeGdsDesignInput _input;

    /// <summary>Creates the capture over <paramref name="input"/>.</summary>
    public NativeGdsRouteCapture(NativeGdsDesignInput input) => _input = input;

    /// <summary>Routes to polygonize.</summary>
    public List<CapturedRoute> Routes { get; } = new();

    /// <summary>Polygons to write verbatim.</summary>
    public List<GdsBoundaryElement> Polygons { get; } = new();

    /// <summary>Connections left out.</summary>
    public List<string> SkippedConnections { get; } = new();

    /// <summary>Non-fatal notes.</summary>
    public List<string> Warnings { get; } = new();

    /// <summary>Layer and width an optical waveguide at <paramref name="pin"/> uses.</summary>
    public (GdsLayerSpec Layer, double Width) WaveguideStyle(PhysicalPin? pin, PhysicalPin? other = null, double? fallbackWidth = null)
    {
        var cross = ConnectionCrossSectionResolver.Resolve(pin, other);
        var layer = cross.GdsLayer ?? _input.Interconnect.GdsLayer;
        var spec = layer is int l ? new GdsLayerSpec(l, 0) : NativeGdsLayers.DefaultWaveguide;
        return (spec, cross.WidthMicrometers ?? fallbackWidth ?? _input.Interconnect.WidthMicrometers);
    }

    /// <summary>Captures every live connection, every group's frozen paths and the canvas frozen paths.</summary>
    public void CaptureAll(CancellationToken cancellationToken)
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
        if (ExportableConnections.TryRecordSkip(conn.RoutedPath, conn.StartPin, conn.EndPin, SkippedConnections))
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
            Polygons.Add(new GdsBoundaryElement(ringLayer, ring));
            return;
        }
        if (ExportableConnections.TryRecordSkip(path.Path, path.StartPin, path.EndPin, SkippedConnections))
            return;
        EmitSegments(path.Path?.Segments ?? (IReadOnlyList<PathSegment>)Array.Empty<PathSegment>(),
            path.StartPin, path.EndPin, sourceLayer, path.WidthMicrometers);
    }

    private void EmitSegments(
        IReadOnlyList<PathSegment> segments, PhysicalPin? start, PhysicalPin? end,
        GdsLayerSpec? sourceLayer, double connectionWidth)
    {
        var (layer, width) = ResolveStyle(start, end, sourceLayer, connectionWidth);
        var bands = new List<CapturedBand> { new(layer, width) };
        if (sourceLayer == null && !IsMetal(start, end))
            bands.AddRange(CompanionBands(start, end, width).Select(b => new CapturedBand(b.Layer, b.Width)));
        if (segments.Count == 0 || (segments.Count == 1 && segments[0] is StraightSegment && start != null && end != null))
        {
            if (start == null || end == null)
                return;
            if (segments.Count == 0)
                Warnings.Add($"{ExportableConnections.Describe(start, end)}: no route — drawn as a pin-to-pin straight.");
            // Pin-to-pin straight: hits both pins exactly even if a stored segment drifted.
            var (a, b) = (start.GetAbsolutePosition(), end.GetAbsolutePosition());
            Routes.Add(new CapturedRoute(new PathSegment[] { new StraightSegment(a.x, a.y, b.x, b.y, 0) }, bands));
            return;
        }
        Routes.Add(new CapturedRoute(segments.Select(Copy).ToArray(), bands));
    }

    /// <summary>A private copy of <paramref name="segment"/>: the live one may change while the worker runs.</summary>
    private static PathSegment Copy(PathSegment segment)
    {
        PathSegment copy = segment is BendSegment bend
            ? new BendSegment(bend.Center.X, bend.Center.Y, bend.RadiusMicrometers, bend.StartAngleDegrees, bend.SweepAngleDegrees)
            : new StraightSegment(segment.StartPoint.X, segment.StartPoint.Y, segment.EndPoint.X, segment.EndPoint.Y, segment.StartAngleDegrees);
        copy.StartPoint = segment.StartPoint;
        copy.EndPoint = segment.EndPoint;
        copy.StartAngleDegrees = segment.StartAngleDegrees;
        copy.EndAngleDegrees = segment.EndAngleDegrees;
        return copy;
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
            var points = polygon.Points.Select(p => new GdsLayoutPoint(p.X, -p.Y)).ToArray();
            Polygons.Add(new GdsBoundaryElement(new GdsLayerSpec(polygon.Layer, polygon.DataType), points));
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
