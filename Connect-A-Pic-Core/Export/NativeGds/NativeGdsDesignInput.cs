using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Routing.InterconnectRouting;
using CAP_Core.Routing.MetalRouting;
using CAP_Core.Routing.WaveguideCompanions;

namespace CAP_Core.Export.NativeGds;

/// <summary>Fixed GDS layers of the native export, chosen to match the Nazca export.</summary>
public static class NativeGdsLayers
{
    /// <summary>Waveguide layer when neither the pins nor the interconnect settings name one (Nazca default xsection).</summary>
    public static readonly GdsLayerSpec DefaultWaveguide = new(1, 0);

    /// <summary>Pin/port labels: the gdsfactory port-label convention the Nazca export and the GDS re-import use.</summary>
    public static readonly GdsLayerSpec PortLabel = new(1, 10);

    /// <summary>Placeholder body of a component without GDS: demofab's black-box documentation layer (bb_body).</summary>
    public static readonly GdsLayerSpec PlaceholderBody = new(1003, 0);

    /// <summary>Die / chip outline frame (documentation layer, as in the Nazca die assembly export).</summary>
    public static readonly GdsLayerSpec DieFrame = new(999, 0);
}

/// <summary>
/// Real GDS geometry for one component: a cell hierarchy read from the component's source
/// .gds and the bounding box (polygons only, labels excluded — the box Nazca re-anchors by)
/// of <see cref="CellName"/>.
/// </summary>
/// <param name="CellName">Output name of the embedded top cell of the component.</param>
/// <param name="Cells">The embedded cell and everything it references, children first.</param>
/// <param name="MinX">Bounding-box minimum X of the embedded cell, µm.</param>
/// <param name="MinY">Bounding-box minimum Y of the embedded cell, µm.</param>
public sealed record EmbeddedGdsCell(string CellName, IReadOnlyList<GdsLayoutCell> Cells, double MinX, double MinY);

/// <summary>A rectangle in app coordinates (µm, Y down; X/Y is the top-left corner).</summary>
public readonly record struct NativeGdsRectangle(double X, double Y, double Width, double Height);

/// <summary>
/// A snapshot of everything the native GDS export reads. Built on the UI thread by the
/// presentation layer, then handed to <see cref="NativeGdsLayoutBuilder"/> on a worker thread.
/// </summary>
public sealed class NativeGdsDesignInput
{
    /// <summary>Top-level canvas components (groups are flattened by the builder).</summary>
    public required IReadOnlyList<Component> Components { get; init; }

    /// <summary>Live connections between pins.</summary>
    public required IReadOnlyList<WaveguideConnection> Connections { get; init; }

    /// <summary>Pin-less frozen paths released onto the canvas by ungrouping.</summary>
    public IReadOnlyList<FrozenWaveguidePath> CanvasFrozenPaths { get; init; } = Array.Empty<FrozenWaveguidePath>();

    /// <summary>Global interconnect defaults (waveguide width and optional GDS layer).</summary>
    public InterconnectSettings Interconnect { get; init; } = new();

    /// <summary>Process metal cross-section for electrical connections.</summary>
    public MetalRoutingSpec Metal { get; init; } = MetalRoutingSpec.Default;

    /// <summary>
    /// Process companion layers (cladding / trench / keep-out bands) of an optical waveguide
    /// between two pins — the canvas' own provider; null draws the core only.
    /// </summary>
    public Func<PhysicalPin?, PhysicalPin?, WaveguideCompanionSpec>? CompanionProvider { get; init; }

    /// <summary>Die or chip outlines drawn on <see cref="NativeGdsLayers.DieFrame"/>.</summary>
    public IReadOnlyList<NativeGdsRectangle> DieOutlines { get; init; } = Array.Empty<NativeGdsRectangle>();

    /// <summary>Real GDS cells by component; components without an entry export as placeholders.</summary>
    public IReadOnlyDictionary<Component, EmbeddedGdsCell> EmbeddedCells { get; init; } =
        new Dictionary<Component, EmbeddedGdsCell>();

    /// <summary>Maximum chord deviation of polygonized bends, µm.</summary>
    public double ArcToleranceMicrometers { get; init; } = WaveguidePolygonizer.DefaultArcToleranceMicrometers;

    /// <summary>Top cell name; matches the Nazca export so both files compare by cell name.</summary>
    public string TopCellName { get; init; } = "ConnectAPIC_Design";
}

/// <summary>What the native export wrote and what it could not carry.</summary>
public sealed class NativeGdsExportReport
{
    /// <summary>Component templates exported as a placeholder box + pin labels (no GDS available), unique, sorted.</summary>
    public SortedSet<string> PlaceholderComponents { get; } = new(StringComparer.Ordinal);

    /// <summary>Component templates whose real GDS cell was embedded, unique, sorted.</summary>
    public SortedSet<string> EmbeddedComponents { get; } = new(StringComparer.Ordinal);

    /// <summary>Connections left out because their route is a placeholder or invalid ("A.pin → B.pin").</summary>
    public List<string> SkippedConnections { get; } = new();

    /// <summary>Non-fatal notes (e.g. routeless connections drawn as straights, missing GDS sources).</summary>
    public List<string> Warnings { get; } = new();

    /// <summary>Number of cells written.</summary>
    public int CellCount { get; set; }

    /// <summary>Number of placed component instances.</summary>
    public int ComponentCount { get; set; }

    /// <summary>Number of waveguide/metal polygons written for routes.</summary>
    public int RoutePolygonCount { get; set; }
}
