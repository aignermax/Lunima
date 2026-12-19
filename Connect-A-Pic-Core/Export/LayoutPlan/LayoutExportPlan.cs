using CAP_Core.Routing.MetalRouting;
using CAP_Core.Components.Core;
using CAP_Core.Routing.InterconnectRouting;

namespace CAP_Core.Export.LayoutPlan;

/// <summary>Where a component's cell geometry comes from.</summary>
public enum LayoutCellSourceKind
{
    /// <summary>The backend's own cell for the component (PDK cell, raw code, or a placeholder stub).</summary>
    Backend,

    /// <summary>A cell read from a GDS file (<see cref="LayoutComponentPlan.GdsPath"/>, <see cref="LayoutComponentPlan.GdsCellName"/>).</summary>
    GdsFile,
}

/// <summary>
/// One placed physical component: its cell source and its Nazca-space placement
/// (<see cref="NazcaCoordinateMapper.GetCellPlacement"/>). <see cref="Component"/> is the identity
/// key for backend-specific cell lookups (Nazca function names, placeholder content).
/// </summary>
/// <param name="Component">The placed leaf component (identity key).</param>
/// <param name="Identifier">Component identifier.</param>
/// <param name="OriginX">Cell origin X (Nazca), µm.</param>
/// <param name="OriginY">Cell origin Y (Nazca), µm.</param>
/// <param name="RotationDegrees">Counter-clockwise rotation, degrees.</param>
/// <param name="Flip">Reflection about the cell's X axis before rotating.</param>
/// <param name="SourceKind">Where the cell geometry comes from.</param>
/// <param name="GdsPath">Absolute .gds path when <see cref="SourceKind"/> is <see cref="LayoutCellSourceKind.GdsFile"/>.</param>
/// <param name="GdsCellName">Cell name inside that file.</param>
/// <param name="IsGdsFactoryOnly">True for gdsfactory-native components without a Nazca cell.</param>
/// <param name="DieIndex">Index into <see cref="LayoutExportPlan.Dies"/>, or null outside any die.</param>
public sealed record LayoutComponentPlan(
    Component Component, string Identifier, double OriginX, double OriginY, double RotationDegrees, bool Flip,
    LayoutCellSourceKind SourceKind, string? GdsPath, string? GdsCellName, bool IsGdsFactoryOnly, int? DieIndex);

/// <summary>
/// One fabrication die of an assembly: exported as its own cell (named <see cref="CellName"/>, origin
/// at the die's lower-left corner) holding a content cell with the die's components and routes.
/// </summary>
/// <param name="Die">The die group (identity key).</param>
/// <param name="Index">Position among the exported dies.</param>
/// <param name="CellName">Cell name of the die.</param>
/// <param name="Outline">Die outline, app coordinates.</param>
/// <param name="Connections">The die's frozen group paths, then its die wires, in export order.</param>
public sealed record LayoutDiePlan(
    ComponentGroup Die, int Index, string CellName, LayoutRectangle Outline,
    IReadOnlyList<LayoutConnectionPlan> Connections)
{
    /// <summary>Name of the content cell inside the die cell.</summary>
    public string ContentCellName => CellName + "_content";
}

/// <summary>
/// The backend-neutral layout export plan: every per-connection, per-component and per-die layout
/// decision, made once by <see cref="LayoutExportPlanBuilder"/> from the design. The Nazca and
/// native GDS writers only translate it, so both draw the same routes on the same layers.
/// </summary>
public sealed record LayoutExportPlan
{
    /// <summary>Placed physical components, canvas order, groups flattened.</summary>
    public required IReadOnlyList<LayoutComponentPlan> Components { get; init; }

    /// <summary>
    /// Every live connection, then group frozen paths, then canvas frozen paths — in export order.
    /// A single-die design draws these; an assembly draws <see cref="Dies"/> instead.
    /// </summary>
    public required IReadOnlyList<LayoutConnectionPlan> Connections { get; init; }

    /// <summary>True when the design is a multi-die assembly: one cell per die, no routes between dies.</summary>
    public bool IsAssembly { get; init; }

    /// <summary>Exported dies of an assembly (empty for a single-die design).</summary>
    public IReadOnlyList<LayoutDiePlan> Dies { get; init; } = Array.Empty<LayoutDiePlan>();

    /// <summary>
    /// True on a multi-process canvas (at least two distinct stamped width/layer stacks): only then
    /// do routes carry their own process cross-section; otherwise they use the backend default.
    /// </summary>
    public bool UsesPerProcessCrossSections { get; init; }

    /// <summary>Global interconnect GDS layer (user setting or single-PDK profile), or null.</summary>
    public int? InterconnectGdsLayer { get; init; }

    /// <summary>
    /// Core layer of the backend-default cross-section for writers that must name one (native GDS):
    /// the interconnect layer, else the active process' waveguide core layer, else null.
    /// </summary>
    public LayoutLayer? DefaultCoreLayer { get; init; }

    /// <summary>Global interconnect waveguide width, µm (the core width where neither pin nor route names one).</summary>
    public double DefaultCoreWidthMicrometers { get; init; } = InterconnectSettings.DefaultWidthMicrometers;

    /// <summary>Metal trace width, µm.</summary>
    public required double MetalWidthMicrometers { get; init; }

    /// <summary>Process metal layer.</summary>
    public required LayoutLayer MetalLayer { get; init; }

    /// <summary>Layer bridge markers are drawn on.</summary>
    public required LayoutLayer BridgeLayer { get; init; }

    /// <summary>True when the process requires bridges and at least one metal trace is drawn.</summary>
    public bool DrawsBridgeMarkers { get; init; }

    /// <summary>Connections left out, in export order ("A.pin → B.pin" plus reason for routes between dies).</summary>
    public required IReadOnlyList<string> SkippedConnections { get; init; }

    /// <summary>Drawn optical connections the router flagged as crossing and no bridge marker resolves.</summary>
    public required IReadOnlyList<string> UnresolvedCrossings { get; init; }

    /// <summary>Routes a backend draws for the top level (single-die) design.</summary>
    public IEnumerable<LayoutConnectionPlan> DrawnConnections => Connections.Where(c => c.IsDrawn);

    /// <summary>A plan with nothing in it (default metal and bridge layers).</summary>
    public static LayoutExportPlan Empty { get; } = new()
    {
        Components = Array.Empty<LayoutComponentPlan>(),
        Connections = Array.Empty<LayoutConnectionPlan>(),
        MetalWidthMicrometers = MetalRoutingSpec.Default.TraceWidthMicrometers,
        MetalLayer = new LayoutLayer(MetalRoutingSpec.Default.MetalGdsLayer, MetalRoutingSpec.Default.MetalGdsDatatype),
        BridgeLayer = new LayoutLayer(MetalRoutingSpec.Default.BridgeGdsLayer, 0),
        SkippedConnections = Array.Empty<string>(),
        UnresolvedCrossings = Array.Empty<string>(),
    };
}
