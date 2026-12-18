using CAP_Core.Export.LayoutPlan;
using CAP_Core.Export.NativeGds.Gdsii;

namespace CAP_Core.Export.NativeGds;

/// <summary>
/// Builds a GDSII library directly from Lunima's design model — no Python, Nazca or
/// gdsfactory. Coordinates follow the Nazca export exactly (µm user unit, 1 nm database
/// unit, Nazca Y = −app Y), so a native file and a Nazca file of the same design overlay.
/// <list type="bullet">
/// <item>Components: one cell per kind, placed by SREF (<see cref="NativeGdsComponentCells"/>);
/// real GDS when its cell was loaded, otherwise a placeholder box on
/// <see cref="NativeGdsLayers.PlaceholderBody"/> plus pin labels.</item>
/// <item>Routes: exactly what the shared <see cref="LayoutExportPlan"/> decides (<see cref="NativeGdsRouteEmitter"/>):
/// polygonized straights and bends, sinebend/cobra curves, companion bands, metal traces and
/// bridge markers.</item>
/// <item>External ports (fiber couplers): labels "Identifier_Pin" next to the instance, like the Nazca export.</item>
/// <item>Assemblies: one cell per die (origin at its lower-left corner, outline on
/// <see cref="NativeGdsLayers.DieFrame"/>) holding a content cell, as the Nazca export writes them;
/// a single-die design gets its chip outline in the top cell.</item>
/// </list>
/// The build works on a <see cref="NativeGdsCapturedDesign"/> only, so it may run on any thread.
/// The result is sanitized (<see cref="GdsLayoutSanitizer"/>): an element GDSII cannot hold is
/// fixed or dropped with a warning instead of aborting the export.
/// </summary>
public static class NativeGdsLayoutBuilder
{
    /// <summary>Library name written to LIBNAME.</summary>
    public const string LibraryName = "LUNIMA_NATIVE";

    /// <summary>Captures <paramref name="input"/> and builds it in one go (callers on the UI thread, tests).</summary>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static GdsLayoutLibrary Build(
        NativeGdsDesignInput input, NativeGdsExportReport report,
        IReadOnlyDictionary<GdsCellSource, EmbeddedGdsCell>? embedded = null, CancellationToken cancellationToken = default) =>
        Build(NativeGdsDesignCapture.Capture(input, cancellationToken), embedded, report, cancellationToken);

    /// <summary>Builds the library for <paramref name="design"/> and fills <paramref name="report"/>.</summary>
    /// <param name="design">The captured design.</param>
    /// <param name="embedded">Loaded real-GDS cells by source; components whose source is missing become placeholders.</param>
    /// <param name="report">Receives what was written and what was left out.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static GdsLayoutLibrary Build(
        NativeGdsCapturedDesign design, IReadOnlyDictionary<GdsCellSource, EmbeddedGdsCell>? embedded,
        NativeGdsExportReport report, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(report);
        var layout = design.Layout;
        report.SkippedConnections.AddRange(layout.SkippedConnections);
        report.Warnings.AddRange(design.Warnings);
        report.Warnings.AddRange(layout.UnresolvedCrossings.Select(c => $"{c}: crosses another route; no bridge resolves it."));
        var library = new GdsLayoutLibrary(LibraryName);
        var namer = new GdsCellNamer();
        namer.Reserve(design.TopCellName);
        var top = new GdsLayoutCell(design.TopCellName);
        var cells = new NativeGdsComponentCells(library, namer, report);
        var emitter = new NativeGdsRouteEmitter(layout, design.ArcToleranceMicrometers, report.Warnings);

        if (layout.IsAssembly)
            NativeGdsDieCells.Add(library, top, namer, design, layout, (cell, die) =>
                Fill(cell, design, die, layout.Dies[die].Connections, cells, embedded, emitter, report, cancellationToken));
        else
            Fill(top, design, dieIndex: null, layout.Connections, cells, embedded, emitter, report, cancellationToken);
        if (layout.IsAssembly && design.Components.Any(c => c.DieIndex == null))
            report.Warnings.Add("Components outside every die are not exported: an assembly exports its dies only.");
        top.Elements.AddRange(design.Polygons);

        library.Cells.Add(top);
        GdsLayoutSanitizer.Sanitize(library, report.Warnings);
        report.CellCount = library.Cells.Count;
        return library;
    }

    /// <summary>Places the components of one die (or of the whole single-die design) and draws its routes.</summary>
    private static void Fill(
        GdsLayoutCell cell, NativeGdsCapturedDesign design, int? dieIndex, IReadOnlyList<LayoutConnectionPlan> routes,
        NativeGdsComponentCells cells, IReadOnlyDictionary<GdsCellSource, EmbeddedGdsCell>? embedded,
        NativeGdsRouteEmitter emitter, NativeGdsExportReport report, CancellationToken cancellationToken)
    {
        foreach (var component in design.Components.Where(c => c.DieIndex == dieIndex))
        {
            cancellationToken.ThrowIfCancellationRequested();
            EmbeddedGdsCell? embeddedCell = null;
            if (component.Source is { } source)
                embedded?.TryGetValue(source, out embeddedCell);
            cell.Elements.Add(cells.Place(component, embeddedCell));
            cell.Elements.AddRange(component.TopLabels);
            report.ComponentCount++;
        }
        foreach (var route in routes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var polygon in emitter.Emit(route))
            {
                cell.Elements.Add(polygon);
                report.RoutePolygonCount++;
            }
        }
        if (dieIndex == null && design.Layout.DrawsBridgeMarkers)
            cell.Elements.AddRange(routes.SelectMany(emitter.BridgeMarkers));
    }
}
