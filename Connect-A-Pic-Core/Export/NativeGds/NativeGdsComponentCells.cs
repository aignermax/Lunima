using CAP_Core.Export.NativeGds.Gdsii;

namespace CAP_Core.Export.NativeGds;

/// <summary>
/// Creates one cell per distinct captured component kind and places instances with SREFs.
/// A component whose real GDS was loaded gets a wrapper cell referencing the embedded
/// hierarchy (re-anchored like the Nazca raw-code wrapper); every other component gets its
/// captured placeholder content. Works only on captured data — safe on a worker thread.
/// </summary>
internal sealed class NativeGdsComponentCells
{
    private readonly GdsLayoutLibrary _library;
    private readonly GdsCellNamer _namer;
    private readonly NativeGdsExportReport _report;
    private readonly Dictionary<string, string> _cellByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<(string FileKey, string CellName), string> _embeddedNames = new();
    private readonly Dictionary<EmbeddedGdsCell, string> _anonymousFiles = new(ReferenceEqualityComparer.Instance);

    /// <summary>Creates the factory writing new cells into <paramref name="library"/>.</summary>
    public NativeGdsComponentCells(GdsLayoutLibrary library, GdsCellNamer namer, NativeGdsExportReport report)
    {
        _library = library;
        _namer = namer;
        _report = report;
    }

    /// <summary>Returns the SREF placing <paramref name="component"/>, creating its cell on first use.</summary>
    public GdsReferenceElement Place(CapturedComponent component, EmbeddedGdsCell? embedded)
    {
        var cellName = embedded != null ? EnsureEmbeddedWrapper(component, embedded) : EnsurePlaceholder(component);
        var placement = component.Placement;
        return new GdsReferenceElement(cellName, placement.Origin, placement.RotationDegrees, placement.Flip);
    }

    private string EnsurePlaceholder(CapturedComponent component)
    {
        _report.PlaceholderComponents.Add(component.Kind);
        return EnsureCell("placeholder|" + component.GeometryKey, component.Kind,
            cell => cell.Elements.AddRange(component.PlaceholderElements));
    }

    private string EnsureEmbeddedWrapper(CapturedComponent component, EmbeddedGdsCell embedded)
    {
        _report.EmbeddedComponents.Add(component.Kind);
        var topName = AddEmbeddedHierarchy(embedded);
        return EnsureCell("embedded|" + topName + "|" + component.GeometryKey, component.Kind + "_wrapper", cell =>
        {
            // Same re-anchoring as the Nazca raw-code wrapper: the loaded cell's bbox
            // bottom-left becomes the wrapper origin.
            cell.Elements.Add(new GdsReferenceElement(topName, new GdsLayoutPoint(-embedded.MinX, -embedded.MinY)));
            cell.Elements.AddRange(component.WrapperLabels);
        });
    }

    /// <summary>
    /// Copies the embedded hierarchy, renaming cells to stay unique in this library. A cell of
    /// a file already copied for another embedded top cell (a shared child) is reused, not
    /// copied twice.
    /// </summary>
    private string AddEmbeddedHierarchy(EmbeddedGdsCell embedded)
    {
        var fileKey = FileKeyOf(embedded);
        var fresh = new List<GdsLayoutCell>();
        foreach (var source in embedded.Cells)
        {
            var key = (fileKey, source.Name);
            if (_embeddedNames.ContainsKey(key))
                continue;
            _embeddedNames[key] = _namer.Unique(source.Name);
            fresh.Add(source);
        }
        foreach (var source in fresh)
        {
            var copy = new GdsLayoutCell(_embeddedNames[(fileKey, source.Name)]);
            foreach (var element in source.Elements)
            {
                copy.Elements.Add(element is GdsReferenceElement r && _embeddedNames.TryGetValue((fileKey, r.CellName), out var target)
                    ? r with { CellName = target }
                    : element);
            }
            _library.Cells.Add(copy);
        }
        return _embeddedNames[(fileKey, embedded.CellName)];
    }

    /// <summary>The source file's key; an embedded cell without one counts as its own file.</summary>
    private string FileKeyOf(EmbeddedGdsCell embedded)
    {
        if (embedded.FileKey.Length > 0)
            return embedded.FileKey;
        if (!_anonymousFiles.TryGetValue(embedded, out var key))
            _anonymousFiles[embedded] = key = "\0anonymous-" + _anonymousFiles.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return key;
    }

    private string EnsureCell(string key, string desiredName, Action<GdsLayoutCell> build)
    {
        if (_cellByKey.TryGetValue(key, out var name))
            return name;
        var cell = new GdsLayoutCell(_namer.Unique(desiredName));
        build(cell);
        _library.Cells.Add(cell);
        _cellByKey[key] = cell.Name;
        return cell.Name;
    }
}
