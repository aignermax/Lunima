using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Export.InterconnectRouting;
using CAP_Core.Routing;

namespace CAP_Core.Export.LayoutPlan;

/// <summary>Where a planned route comes from.</summary>
public enum LayoutConnectionOrigin
{
    /// <summary>A live canvas connection.</summary>
    Connection,

    /// <summary>A frozen path inside a component group (or a die wire frozen into its die).</summary>
    GroupFrozenPath,

    /// <summary>A pin-less frozen path released onto the canvas by ungrouping.</summary>
    CanvasFrozenPath,
}

/// <summary>What a backend draws for one planned route.</summary>
public enum LayoutConnectionKind
{
    /// <summary>Touches an analysis tool: no fabrication geometry, nothing is drawn or reported.</summary>
    AnalysisTool,

    /// <summary>Cross-chiplet free-space facet link: no waveguide is drawn.</summary>
    FacetLink,

    /// <summary>Placeholder or invalid route: left out and reported (<see cref="LayoutConnectionPlan.SkipDescription"/>).</summary>
    Skipped,

    /// <summary>Untouched import: its source polygons are written verbatim (<see cref="LayoutConnectionPlan.AsDrawn"/>).</summary>
    AsDrawn,

    /// <summary>Pin-less imported outline traced as a ring: written as one polygon on its source layer.</summary>
    OutlineRing,

    /// <summary>Point-to-point styled optical connection drawn as one curve (<see cref="LayoutConnectionPlan.Styled"/>).</summary>
    Styled,

    /// <summary>Routed segments (<see cref="LayoutConnectionPlan.Segments"/>).</summary>
    Routed,

    /// <summary>No route: a pin-to-pin fallback between both endpoints (nothing when an endpoint is missing).</summary>
    PinToPin,
}

/// <summary>
/// Every layout decision for one connection or frozen path, made once by
/// <see cref="LayoutExportPlanBuilder"/>: whether and how it is drawn, metal or optical, the layer
/// and width, companion bands and the bend style. Backends only translate it into their output.
/// Holds private copies of the route segments, so later edits of the design cannot change it.
/// </summary>
public sealed record LayoutConnectionPlan
{
    /// <summary>Where the route comes from.</summary>
    public required LayoutConnectionOrigin Origin { get; init; }

    /// <summary>What is drawn.</summary>
    public required LayoutConnectionKind Kind { get; init; }

    /// <summary>"Start.Pin → End.Pin" for reports.</summary>
    public required string Description { get; init; }

    /// <summary>Report line when the route is left out (<see cref="LayoutConnectionKind.Skipped"/>), else null.</summary>
    public string? SkipDescription { get; init; }

    /// <summary>Start endpoint, or null when the route has no start pin.</summary>
    public LayoutEndpoint? Start { get; init; }

    /// <summary>End endpoint, or null when the route has no end pin.</summary>
    public LayoutEndpoint? End { get; init; }

    /// <summary>True when both pins are electrical: a metal trace on the process metal layer, never a waveguide.</summary>
    public bool IsMetal { get; init; }

    /// <summary>The (layer, datatype) the geometry was imported from; wins over process defaults.</summary>
    public LayoutLayer? SourceLayer { get; init; }

    /// <summary>The endpoint pins' process cross-section, always resolved (what gdsfactory routes on).</summary>
    public LayoutCrossSection ResolvedCrossSection { get; init; }

    /// <summary>
    /// The endpoint component naming a gdsfactory routing cross-section (start pin wins), or null.
    /// Identity only: gdsfactory routes on its cross-section and activates its PDK.
    /// </summary>
    public Component? GdsFactoryCrossSectionOwner { get; init; }

    /// <summary>
    /// The cross-section the layout uses: <see cref="ResolvedCrossSection"/> on a multi-process
    /// canvas (or a forced single-PDK profile), the backend default on a single-process canvas.
    /// </summary>
    public LayoutCrossSection CrossSection { get; init; }

    /// <summary>The connection's own waveguide width, µm (the core width when the cross-section names none).</summary>
    public double WidthMicrometers { get; init; }

    /// <summary>The connection's bend radius, µm.</summary>
    public double BendRadiusMicrometers { get; init; }

    /// <summary>Companion bands of the endpoints' process (empty for metal or missing pins), drawn or not.</summary>
    public IReadOnlyList<LayoutCompanionBand> CompanionBands { get; init; } = Array.Empty<LayoutCompanionBand>();

    /// <summary>True when <see cref="CompanionBands"/> are drawn along this route (optical, untagged, routed or styled).</summary>
    public bool DrawsCompanions { get; init; }

    /// <summary>
    /// Private copies of the route's segments, app coordinates: the drawn geometry of a
    /// <see cref="LayoutConnectionKind.Routed"/> route, the routed centre line of an as-drawn, outline
    /// or styled route (for backends without a matching primitive), empty otherwise.
    /// </summary>
    public IReadOnlyList<PathSegment> Segments { get; init; } = Array.Empty<PathSegment>();

    /// <summary>
    /// False when <see cref="Segments"/> of an <see cref="LayoutConnectionKind.AsDrawn"/> or
    /// <see cref="LayoutConnectionKind.OutlineRing"/> frozen path are a placeholder or invalid route.
    /// Their polygons are still drawn verbatim; a backend that draws the centre line instead must
    /// leave the route out and report it (<see cref="Description"/>).
    /// </summary>
    public bool IsCentreLineExportable { get; init; } = true;

    /// <summary>True when a single straight is drawn straight between both pins (exact even if the stored segment drifted).</summary>
    public bool UsesPinToPinStraight { get; init; }

    /// <summary>The sinebend / cobra curve of a styled connection, else null.</summary>
    public StyledConnectionPrimitive? Styled { get; init; }

    /// <summary>Verbatim import polygons of an <see cref="LayoutConnectionKind.AsDrawn"/> route.</summary>
    public AsDrawnGeometry? AsDrawn { get; init; }

    /// <summary>Ring vertices (app coordinates, no closing repeat) of an <see cref="LayoutConnectionKind.OutlineRing"/> route.</summary>
    public IReadOnlyList<(double X, double Y)> OutlineRing { get; init; } = Array.Empty<(double, double)>();

    /// <summary>True when the router flagged a sibling crossing it could not avoid.</summary>
    public bool IsBlockedFallback { get; init; }

    /// <summary>Bridge markers where this metal trace crosses optical geometry (only with a bridge-requiring process).</summary>
    public IReadOnlyList<LayoutBridgeMarker> BridgeMarkers { get; init; } = Array.Empty<LayoutBridgeMarker>();

    /// <summary>True for routes a backend draws geometry for.</summary>
    public bool IsDrawn => Kind is LayoutConnectionKind.AsDrawn or LayoutConnectionKind.OutlineRing
        or LayoutConnectionKind.Styled or LayoutConnectionKind.Routed or LayoutConnectionKind.PinToPin;
}
