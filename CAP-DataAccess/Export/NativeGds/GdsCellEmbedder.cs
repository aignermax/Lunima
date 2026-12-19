using CAP_Core.Export.NativeGds;
using CAP_Core.Export.NativeGds.Gdsii;
using CAP_DataAccess.Import.Gds;

namespace CAP_DataAccess.Export.NativeGds;

/// <summary>
/// Reads a component's source .gds with the import path's own reader and copies one cell —
/// with every cell it references — into the native exporter's layout model, so the native
/// export can place the real geometry by SREF instead of a placeholder. Results are cached
/// per (file, cell) for the lifetime of the embedder: one export, one read per file.
/// </summary>
public sealed class GdsCellEmbedder
{
    private readonly IGdsSourceReader _reader;
    private readonly Dictionary<string, GdsLibrary> _libraries = new(StringComparer.Ordinal);
    private readonly Dictionary<GdsCellSource, EmbeddedGdsCell> _cells = new();

    /// <summary>Creates the embedder over the shared GDS source reader.</summary>
    public GdsCellEmbedder(IGdsSourceReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _reader = reader;
    }

    /// <summary>Loads the cell <paramref name="source"/> names; each file is read once per embedder.</summary>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="InvalidDataException">The file is not GDS, or the cell is missing or cyclic.</exception>
    public async Task<EmbeddedGdsCell> LoadAsync(GdsCellSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (_cells.TryGetValue(source, out var cached))
            return cached;
        if (!_libraries.TryGetValue(source.FileKey, out var library))
        {
            var bytes = await _reader.ReadBytesAsync(source.GdsPath, cancellationToken).ConfigureAwait(false);
            library = await _reader.ParseAsync(bytes, cancellationToken).ConfigureAwait(false);
            _libraries[source.FileKey] = library;
        }
        var embedded = Convert(library, source.CellName) with { FileKey = source.FileKey };
        _cells[source] = embedded;
        return embedded;
    }

    /// <summary>Converts <paramref name="cellName"/> and its descendants (children first).</summary>
    /// <exception cref="InvalidDataException">The cell is missing, a reference is undefined, or the hierarchy is cyclic.</exception>
    public static EmbeddedGdsCell Convert(GdsLibrary library, string cellName)
    {
        ArgumentNullException.ThrowIfNull(library);
        var ordered = new List<GdsLayoutCell>();
        Visit(library, cellName, new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal), ordered);
        var polygons = new GdsCellFlattener(library).Flatten(cellName).Polygons;
        var points = polygons.SelectMany(p => p.Points).ToList();
        return new EmbeddedGdsCell(
            cellName, ordered,
            points.Count == 0 ? 0 : points.Min(p => p.X),
            points.Count == 0 ? 0 : points.Min(p => p.Y));
    }

    private static void Visit(
        GdsLibrary library, string name, HashSet<string> done, HashSet<string> onStack, List<GdsLayoutCell> ordered)
    {
        if (done.Contains(name))
            return;
        if (!onStack.Add(name))
            throw new InvalidDataException($"GDS reference cycle through cell '{name}'.");
        if (!library.Cells.TryGetValue(name, out var source))
            throw new InvalidDataException($"GDS cell '{name}' is not defined in the file.");
        foreach (var reference in source.Elements.OfType<GdsReference>())
            Visit(library, reference.CellName, done, onStack, ordered);
        var cell = new GdsLayoutCell(name);
        foreach (var element in source.Elements)
        {
            if (ToLayout(element) is { } converted)
                cell.Elements.Add(converted);
        }
        ordered.Add(cell);
        onStack.Remove(name);
        done.Add(name);
    }

    private static GdsLayoutElement? ToLayout(GdsElement element) => element switch
    {
        GdsPolygon p when p.Points.Count >= 3 =>
            new GdsBoundaryElement(new GdsLayerSpec(p.Layer, p.DataType), Points(p.Points)),
        GdsPath p when p.Points.Count >= 2 =>
            new GdsPathElement(new GdsLayerSpec(p.Layer, p.DataType), p.WidthMicrometers, p.PathType, Points(p.Points)),
        GdsText t => new GdsTextElement(new GdsLayerSpec(t.Layer, t.TextType), t.Text, new GdsLayoutPoint(t.Position.X, t.Position.Y)),
        GdsReference r => ToReference(r),
        _ => null,
    };

    /// <summary>
    /// SREF/AREF with the reader's lattice convention (<see cref="GdsTransform.FromReference"/>):
    /// spacings rotate and mirror with the reference but are not magnified.
    /// </summary>
    private static GdsReferenceElement ToReference(GdsReference r)
    {
        var radians = r.AngleDegrees * Math.PI / 180.0;
        double cos = Math.Cos(radians), sin = Math.Sin(radians);
        var ySign = r.Reflected ? -1.0 : 1.0;
        return new GdsReferenceElement(r.CellName, new GdsLayoutPoint(r.Offset.X, r.Offset.Y), r.AngleDegrees, r.Reflected, r.Magnification)
        {
            Columns = r.Columns,
            Rows = r.Rows,
            ColumnStep = new GdsLayoutPoint(cos * r.ColumnSpacingMicrometers, sin * r.ColumnSpacingMicrometers),
            RowStep = new GdsLayoutPoint(-sin * ySign * r.RowSpacingMicrometers, cos * ySign * r.RowSpacingMicrometers),
        };
    }

    private static IReadOnlyList<GdsLayoutPoint> Points(IReadOnlyList<GdsPoint> points) =>
        points.Select(p => new GdsLayoutPoint(p.X, p.Y)).ToList();
}
