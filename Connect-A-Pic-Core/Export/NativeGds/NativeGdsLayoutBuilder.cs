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
/// <item>Routes: polygonized straights and bends (<see cref="WaveguidePolygonizer"/>).</item>
/// <item>External ports (fiber couplers): top-cell labels "Identifier_Pin" like the Nazca export.</item>
/// <item>Die/chip outlines on <see cref="NativeGdsLayers.DieFrame"/>.</item>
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
        report.SkippedConnections.AddRange(design.SkippedConnections);
        report.Warnings.AddRange(design.Warnings);
        var library = new GdsLayoutLibrary(LibraryName);
        var namer = new GdsCellNamer();
        namer.Reserve(design.TopCellName);
        var top = new GdsLayoutCell(design.TopCellName);
        var cells = new NativeGdsComponentCells(library, namer, report);

        foreach (var component in design.Components)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EmbeddedGdsCell? cell = null;
            if (component.Source is { } source)
                embedded?.TryGetValue(source, out cell);
            top.Elements.Add(cells.Place(component, cell));
            top.Elements.AddRange(component.TopLabels);
            report.ComponentCount++;
        }
        AddRoutes(top, design, report, cancellationToken);
        top.Elements.AddRange(design.Polygons);
        report.RoutePolygonCount += design.Polygons.Count(p => p.Layer != NativeGdsLayers.DieFrame);

        library.Cells.Add(top);
        GdsLayoutSanitizer.Sanitize(library, report.Warnings);
        report.CellCount = library.Cells.Count;
        return library;
    }

    private static void AddRoutes(GdsLayoutCell top, NativeGdsCapturedDesign design, NativeGdsExportReport report, CancellationToken cancellationToken)
    {
        foreach (var route in design.Routes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var polygons =
                from segment in route.Segments
                from band in route.Bands
                where band.Width > 0 && double.IsFinite(band.Width)
                from ring in WaveguidePolygonizer.Polygonize(segment, band.Width, design.ArcToleranceMicrometers)
                select new GdsBoundaryElement(band.Layer, ring);
            foreach (var polygon in polygons)
            {
                top.Elements.Add(polygon);
                report.RoutePolygonCount++;
            }
        }
    }
}
