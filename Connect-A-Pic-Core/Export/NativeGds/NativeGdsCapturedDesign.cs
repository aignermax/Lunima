using CAP_Core.Export.NativeGds.Gdsii;
using CAP_Core.Routing;

namespace CAP_Core.Export.NativeGds;

/// <summary>
/// Where a component's real GDS cell lives. Equality uses the full path — case-insensitive on
/// Windows only, where the file system is — so components loading the same cell share one copy.
/// </summary>
public sealed record GdsCellSource
{
    /// <summary>Creates a source; <paramref name="gdsPath"/> is normalized to a full path.</summary>
    public GdsCellSource(string gdsPath, string cellName)
    {
        ArgumentException.ThrowIfNullOrEmpty(gdsPath);
        ArgumentException.ThrowIfNullOrEmpty(cellName);
        GdsPath = Path.GetFullPath(gdsPath);
        CellName = cellName;
    }

    /// <summary>Absolute path of the .gds file.</summary>
    public string GdsPath { get; }

    /// <summary>Cell inside that file.</summary>
    public string CellName { get; }

    /// <summary>The path compared the way the platform's file system compares it.</summary>
    public string FileKey => OperatingSystem.IsWindows() ? GdsPath.ToUpperInvariant() : GdsPath;

    /// <inheritdoc/>
    public bool Equals(GdsCellSource? other) =>
        other is not null && FileKey == other.FileKey && CellName == other.CellName;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(FileKey, CellName);
}

/// <summary>A waveguide band drawn along a route: the core itself or a process companion layer.</summary>
/// <param name="Layer">GDS layer.</param>
/// <param name="Width">Full width, µm.</param>
public readonly record struct CapturedBand(GdsLayerSpec Layer, double Width);

/// <summary>One route to polygonize: private copies of its segments and every band to draw along them.</summary>
/// <param name="Segments">Segment copies in app coordinates (never shared with the live design).</param>
/// <param name="Bands">Core first, then companion bands.</param>
public sealed record CapturedRoute(IReadOnlyList<PathSegment> Segments, IReadOnlyList<CapturedBand> Bands);

/// <summary>Where a component's SREF goes (Nazca space).</summary>
/// <param name="Origin">Cell origin, µm.</param>
/// <param name="RotationDegrees">Counter-clockwise rotation, degrees.</param>
/// <param name="Flip">Reflection about the cell's X axis before rotating.</param>
public readonly record struct CapturedPlacement(GdsLayoutPoint Origin, double RotationDegrees, bool Flip);

/// <summary>
/// One placed component, fully resolved on the UI thread: where its SREF goes, the content of
/// its placeholder cell, and the labels of the wrapper used when its real GDS can be embedded.
/// </summary>
/// <param name="Kind">Template kind for cell names and the report.</param>
/// <param name="GeometryKey">Everything the cell content depends on; equal keys share one cell.</param>
/// <param name="Placement">SREF origin, rotation and flip (Nazca space).</param>
/// <param name="Source">Real GDS cell to embed, or null for a placeholder.</param>
/// <param name="PlaceholderElements">Body, optional straight core and pin labels of the placeholder cell.</param>
/// <param name="WrapperLabels">Optical pin labels of the embedded-cell wrapper.</param>
/// <param name="TopLabels">External-port labels written into the top cell.</param>
public sealed record CapturedComponent(
    string Kind, string GeometryKey, CapturedPlacement Placement, GdsCellSource? Source,
    IReadOnlyList<GdsLayoutElement> PlaceholderElements, IReadOnlyList<GdsTextElement> WrapperLabels,
    IReadOnlyList<GdsTextElement> TopLabels);

/// <summary>
/// An immutable copy of everything the native export needs, taken on the UI thread by
/// <see cref="NativeGdsDesignCapture"/>. Building from it touches no live design object, so
/// editing the design while an export runs cannot change or break the output.
/// </summary>
public sealed record NativeGdsCapturedDesign
{
    /// <summary>Top cell name.</summary>
    public required string TopCellName { get; init; }

    /// <summary>Maximum chord deviation of polygonized bends, µm.</summary>
    public required double ArcToleranceMicrometers { get; init; }

    /// <summary>Placed components in canvas order.</summary>
    public required IReadOnlyList<CapturedComponent> Components { get; init; }

    /// <summary>Routes to polygonize.</summary>
    public required IReadOnlyList<CapturedRoute> Routes { get; init; }

    /// <summary>Polygons written verbatim into the top cell (as-drawn imports, traced outlines, die frames).</summary>
    public required IReadOnlyList<GdsBoundaryElement> Polygons { get; init; }

    /// <summary>Connections left out ("A.pin → B.pin: reason").</summary>
    public required IReadOnlyList<string> SkippedConnections { get; init; }

    /// <summary>Non-fatal notes found while capturing.</summary>
    public required IReadOnlyList<string> Warnings { get; init; }

    /// <summary>Distinct real-GDS sources the components need.</summary>
    public IEnumerable<GdsCellSource> CellSources =>
        Components.Select(c => c.Source).OfType<GdsCellSource>().Distinct();
}
