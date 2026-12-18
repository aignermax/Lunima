using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Export.InterconnectRouting;
using CAP_Core.Routing;
using CAP_Core.Routing.InterconnectRouting;

namespace CAP_Core.Export.LayoutPlan;

/// <summary>
/// Plans one live connection or frozen path into a <see cref="LayoutConnectionPlan"/>. The order of
/// the checks is the export contract every backend shares: analysis tools and facet links draw
/// nothing, placeholder/invalid routes are skipped and reported, untouched imports keep their drawn
/// polygons, both-electrical routes are metal, point-to-point styles are one curve, everything else
/// draws its routed segments (or a pin-to-pin fallback without a route).
/// </summary>
internal sealed class LayoutConnectionPlanner
{
    private readonly LayoutCrossSectionPolicy _policy;

    /// <summary>Creates the planner over <paramref name="policy"/>.</summary>
    public LayoutConnectionPlanner(LayoutCrossSectionPolicy policy) => _policy = policy;

    /// <summary>Plans a live connection.</summary>
    public LayoutConnectionPlan Plan(WaveguideConnection connection)
    {
        var (start, end) = (connection.StartPin, connection.EndPin);
        var plan = Base(LayoutConnectionOrigin.Connection, start, end, connection.WidthMicrometers, connection.BendRadiusMicrometers)
            with { IsBlockedFallback = connection.IsBlockedFallback };
        if (LayoutCrossSectionPolicy.TouchesAnalysisTool(start, end))
            return plan with { Kind = LayoutConnectionKind.AnalysisTool };
        if (connection.IsCrossChipletFacetLink)
            return plan with { Kind = LayoutConnectionKind.FacetLink };
        if (!connection.RoutedPath.IsExportable())
            return plan with { Kind = LayoutConnectionKind.Skipped, SkipDescription = plan.Description };
        var segments = connection.GetPathSegments();
        if (connection.AsDrawnGeometry is { } asDrawn)
            return plan with { Kind = LayoutConnectionKind.AsDrawn, AsDrawn = asDrawn, Segments = CopyAll(segments) };

        plan = plan with { SourceLayer = SourceLayer(connection.SourceGdsLayer, connection.SourceGdsDataType) };
        if (!plan.IsMetal && NazcaConnectionStyleWriter.Describe(connection) is { } styled)
            return WithCompanions(plan with { Kind = LayoutConnectionKind.Styled, Styled = styled, Segments = CopyAll(segments) });
        return WithSegments(plan, segments);
    }

    /// <summary>Plans a frozen path (group-internal, die wire or canvas-level).</summary>
    public LayoutConnectionPlan Plan(FrozenWaveguidePath path, LayoutConnectionOrigin origin)
    {
        var (start, end) = (path.StartPin, path.EndPin);
        var plan = Base(origin, start, end, path.WidthMicrometers, path.BendRadiusMicrometers);
        var segments = path.Path?.Segments;
        // Verbatim polygons and outline rings do not depend on the route's validity, but a backend
        // that draws the centre line instead must not draw a placeholder or invalid one.
        var centreLineExportable = segments is not { Count: > 0 } || path.Path.IsExportable();
        if (path.AsDrawnGeometry is { } asDrawn)
            return plan with
            {
                Kind = LayoutConnectionKind.AsDrawn, AsDrawn = asDrawn, Segments = CopyAll(segments),
                IsCentreLineExportable = centreLineExportable,
            };

        var sourceLayer = SourceLayer(path.Layer, path.DataType);
        // A pin-less tagged path is an imported polygon outline traced as a ring, not a centre line.
        if (start is null && sourceLayer is { } && TryRing(segments) is { } ring)
            return plan with
            {
                Kind = LayoutConnectionKind.OutlineRing, SourceLayer = sourceLayer, OutlineRing = ring,
                Segments = CopyAll(segments), IsCentreLineExportable = centreLineExportable,
            };

        plan = plan with { SourceLayer = sourceLayer };
        if (segments == null || segments.Count == 0)
            return plan with { Kind = LayoutConnectionKind.PinToPin };
        if (!path.Path.IsExportable())
            return plan with { Kind = LayoutConnectionKind.Skipped, SkipDescription = plan.Description };
        return WithSegments(plan, segments);
    }

    private LayoutConnectionPlan Base(
        LayoutConnectionOrigin origin, PhysicalPin? start, PhysicalPin? end, double width, double radius) => new()
        {
            Origin = origin,
            Kind = LayoutConnectionKind.PinToPin,
            Description = ExportableConnections.Describe(start, end),
            Start = LayoutEndpoint.Of(start),
            End = LayoutEndpoint.Of(end),
            IsMetal = LayoutCrossSectionPolicy.IsMetal(start, end),
            ResolvedCrossSection = LayoutCrossSectionPolicy.Resolve(start, end),
            GdsFactoryCrossSectionOwner = ConnectionCrossSectionResolver.Resolve(start, end).GdsFactoryOwner,
            CrossSection = _policy.Effective(start, end),
            WidthMicrometers = width,
            BendRadiusMicrometers = radius,
            CompanionBands = _policy.CompanionBands(start, end, width),
        };

    private static LayoutConnectionPlan WithCompanions(LayoutConnectionPlan plan) =>
        plan with { DrawsCompanions = !plan.IsMetal && plan.SourceLayer == null && plan.CompanionBands.Count > 0 };

    private static LayoutConnectionPlan WithSegments(LayoutConnectionPlan plan, IReadOnlyList<PathSegment> segments)
    {
        if (segments.Count == 0)
            return plan with { Kind = LayoutConnectionKind.PinToPin };
        var pinToPin = segments.Count == 1 && segments[0] is StraightSegment && plan.Start != null && plan.End != null;
        return WithCompanions(plan with
        {
            Kind = LayoutConnectionKind.Routed,
            Segments = CopyAll(segments),
            UsesPinToPinStraight = pinToPin,
        });
    }

    private static LayoutLayer? SourceLayer(int? layer, int? dataType) =>
        layer is int l && dataType is int d ? new LayoutLayer(l, d) : null;

    private static PathSegment[] CopyAll(IReadOnlyList<PathSegment>? segments) =>
        segments is null ? Array.Empty<PathSegment>() : segments.Select(Copy).ToArray();

    /// <summary>A private copy of <paramref name="segment"/>: the live one may change after planning.</summary>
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

    /// <summary>
    /// The closed vertex ring (app coordinates, no closing repeat) of exactly one chained ring of
    /// straight segments, or null for anything else (a hand-frozen route, bends, a broken chain).
    /// </summary>
    private static IReadOnlyList<(double X, double Y)>? TryRing(IReadOnlyList<PathSegment>? segments)
    {
        if (segments is null || segments.Count < 3 || segments.Any(s => s is not StraightSegment))
            return null;
        var ring = new List<(double X, double Y)>(segments.Count) { segments[0].StartPoint };
        foreach (var segment in segments)
        {
            if (segment.StartPoint != ring[^1])
                return null;
            if (segment.EndPoint != ring[^1])
                ring.Add(segment.EndPoint);
        }
        if (ring[^1] != ring[0])
            return null;
        ring.RemoveAt(ring.Count - 1);
        return ring.Count >= 3 ? ring : null;
    }
}
