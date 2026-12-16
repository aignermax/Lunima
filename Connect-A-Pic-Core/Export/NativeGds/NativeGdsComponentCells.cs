using System.Globalization;
using System.Text;
using CAP_Core.Components;
using CAP_Core.Components.Core;

namespace CAP_Core.Export.NativeGds;

/// <summary>
/// Creates one cell per distinct component kind and places instances with SREFs, following
/// the placement contract of <see cref="NazcaCoordinateMapper"/>: the cell's unrotated
/// geometry spans [−ox, oy − H] … [W − ox, oy] around its origin, where (ox, oy) is
/// <see cref="NazcaCoordinateMapper.GetStubAnchor"/>, and the instance is put at
/// <see cref="NazcaCoordinateMapper.GetCellPlacement"/> (rotation, flip). Pins inside the
/// cell sit at (offsetX − ox, oy − offsetY) of their unrotated offsets, so every pin lands on
/// the plain Y negation of its app position — exactly where the Nazca export puts it.
/// </summary>
internal sealed class NativeGdsComponentCells
{
    private readonly GdsLayoutLibrary _library;
    private readonly GdsCellNamer _namer;
    private readonly NativeGdsExportReport _report;
    private readonly Func<PhysicalPin, (GdsLayerSpec Layer, double Width)> _waveguideStyle;
    private readonly GdsLayerSpec _metalLayer;
    private readonly Dictionary<string, string> _cellByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<EmbeddedGdsCell, string> _embeddedTopNames = new(ReferenceEqualityComparer.Instance);

    /// <summary>Creates the factory writing new cells into <paramref name="library"/>.</summary>
    public NativeGdsComponentCells(
        GdsLayoutLibrary library, GdsCellNamer namer, NativeGdsExportReport report,
        Func<PhysicalPin, (GdsLayerSpec Layer, double Width)> waveguideStyle, GdsLayerSpec metalLayer)
    {
        _library = library;
        _namer = namer;
        _report = report;
        _waveguideStyle = waveguideStyle;
        _metalLayer = metalLayer;
    }

    /// <summary>Returns the SREF placing <paramref name="comp"/>, creating its cell on first use.</summary>
    public GdsReferenceElement Place(Component comp, EmbeddedGdsCell? embedded)
    {
        var cellName = embedded != null ? EnsureEmbeddedWrapper(comp, embedded) : EnsurePlaceholder(comp);
        var placement = NazcaCoordinateMapper.GetCellPlacement(comp, rawOverrideAnchor: null);
        return new GdsReferenceElement(
            cellName, new GdsLayoutPoint(placement.X, placement.Y), placement.RotationDegrees, placement.Flip);
    }

    private string EnsurePlaceholder(Component comp)
    {
        var kind = KindName(comp);
        _report.PlaceholderComponents.Add(kind);
        return EnsureCell("placeholder|" + GeometryKey(comp), kind, cell =>
        {
            var (anchorX, anchorY) = NazcaCoordinateMapper.GetStubAnchor(comp);
            var (w0, h0) = UnrotatedSize(comp);
            var isMetal = comp.PhysicalPins.Count > 0 && comp.PhysicalPins.All(p => p.MatterType == MatterType.Electricity);
            cell.Elements.Add(new GdsBoundaryElement(isMetal ? _metalLayer : NativeGdsLayers.PlaceholderBody, new[]
            {
                new GdsLayoutPoint(-anchorX, anchorY - h0), new GdsLayoutPoint(w0 - anchorX, anchorY - h0),
                new GdsLayoutPoint(w0 - anchorX, anchorY), new GdsLayoutPoint(-anchorX, anchorY),
            }));
            if (NazcaCoordinateMapper.IsParametricStraight(comp.NazcaFunctionName ?? "", comp.NazcaFunctionParameters ?? ""))
                AddStraightCore(cell, comp, anchorX, anchorY);
            AddPinLabels(cell, comp, anchorX, anchorY, opticalOnly: false);
        });
    }

    private string EnsureEmbeddedWrapper(Component comp, EmbeddedGdsCell embedded)
    {
        _report.EmbeddedComponents.Add(KindName(comp));
        var topName = AddEmbeddedHierarchy(embedded);
        return EnsureCell("embedded|" + topName + "|" + GeometryKey(comp), KindName(comp) + "_wrapper", cell =>
        {
            // Same re-anchoring as the Nazca raw-code wrapper: the loaded cell's bbox
            // bottom-left becomes the wrapper origin.
            cell.Elements.Add(new GdsReferenceElement(topName, new GdsLayoutPoint(-embedded.MinX, -embedded.MinY)));
            var (anchorX, anchorY) = NazcaCoordinateMapper.GetStubAnchor(comp);
            AddPinLabels(cell, comp, anchorX, anchorY, opticalOnly: true);
        });
    }

    /// <summary>Copies the embedded hierarchy once, renaming cells to stay unique in this library.</summary>
    private string AddEmbeddedHierarchy(EmbeddedGdsCell embedded)
    {
        if (_embeddedTopNames.TryGetValue(embedded, out var existing))
            return existing;
        var renamed = embedded.Cells.ToDictionary(c => c.Name, c => _namer.Unique(c.Name), StringComparer.Ordinal);
        foreach (var source in embedded.Cells)
        {
            var copy = new GdsLayoutCell(renamed[source.Name]);
            foreach (var element in source.Elements)
            {
                copy.Elements.Add(element is GdsReferenceElement r && renamed.TryGetValue(r.CellName, out var target)
                    ? r with { CellName = target }
                    : element);
            }
            _library.Cells.Add(copy);
        }
        var top = renamed[embedded.CellName];
        _embeddedTopNames[embedded] = top;
        return top;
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

    private void AddStraightCore(GdsLayoutCell cell, Component comp, double anchorX, double anchorY)
    {
        var pins = comp.PhysicalPins.Where(p => p.MatterType == MatterType.Light).Take(2).ToList();
        if (pins.Count < 2)
            return;
        var (layer, width) = _waveguideStyle(pins[0]);
        var a = LocalPin(comp, pins[0], anchorX, anchorY);
        var b = LocalPin(comp, pins[1], anchorX, anchorY);
        // Polygonizer takes app coordinates (Y down) — hand it the negated local Y.
        foreach (var ring in WaveguidePolygonizer.Straight((a.X, -a.Y), (b.X, -b.Y), width))
            cell.Elements.Add(new GdsBoundaryElement(layer, ring));
    }

    private static void AddPinLabels(GdsLayoutCell cell, Component comp, double anchorX, double anchorY, bool opticalOnly)
    {
        foreach (var pin in comp.PhysicalPins)
        {
            if (opticalOnly && pin.MatterType != MatterType.Light)
                continue;
            cell.Elements.Add(new GdsTextElement(NativeGdsLayers.PortLabel, AsciiLabel(pin.Name), LocalPin(comp, pin, anchorX, anchorY)));
        }
    }

    /// <summary>
    /// Cell-local pin position. A mirrored component's live offsets already include the
    /// mirror, but its SREF reflects the cell again — so the cell holds the un-mirrored
    /// offset (H − y) and the reference's reflection puts the pin back where the app has it.
    /// </summary>
    private static GdsLayoutPoint LocalPin(Component comp, PhysicalPin pin, double anchorX, double anchorY)
    {
        var (ox, oy) = NazcaCoordinateMapper.GetUnrotatedPinOffset(comp, pin);
        if (comp.IsMirroredHorizontally)
            oy = UnrotatedSize(comp).Height - oy;
        return new GdsLayoutPoint(ox - anchorX, anchorY - oy);
    }

    /// <summary>Unrotated cell size: Width/Height hold the rotation-swapped values.</summary>
    internal static (double Width, double Height) UnrotatedSize(Component comp) =>
        comp.RotationDegrees % 180 == 0
            ? (comp.WidthMicrometers, comp.HeightMicrometers)
            : (comp.HeightMicrometers, comp.WidthMicrometers);

    /// <summary>Human-readable kind used for cell names and the report.</summary>
    internal static string KindName(Component comp) =>
        !string.IsNullOrEmpty(comp.NazcaFunctionName) ? comp.NazcaFunctionName
        : !string.IsNullOrEmpty(comp.TemplateName) ? comp.TemplateName!
        : comp.Name;

    /// <summary>Everything the cell content depends on, so identical kinds share one cell.</summary>
    private static string GeometryKey(Component comp)
    {
        var ci = CultureInfo.InvariantCulture;
        var (w0, h0) = UnrotatedSize(comp);
        var (ax, ay) = NazcaCoordinateMapper.GetStubAnchor(comp);
        var sb = new StringBuilder();
        sb.Append(KindName(comp)).Append('|').Append(comp.NazcaFunctionParameters).Append('|')
          .Append(w0.ToString("R", ci)).Append('|').Append(h0.ToString("R", ci)).Append('|')
          .Append(ax.ToString("R", ci)).Append('|').Append(ay.ToString("R", ci)).Append('|')
          .Append(comp.IsMirroredHorizontally);
        foreach (var pin in comp.PhysicalPins)
        {
            var (ox, oy) = NazcaCoordinateMapper.GetUnrotatedPinOffset(comp, pin);
            sb.Append('|').Append(pin.Name).Append('@').Append(ox.ToString("R", ci)).Append(',')
              .Append(oy.ToString("R", ci)).Append(pin.MatterType);
        }
        return sb.ToString();
    }

    /// <summary>GDS strings are printable ASCII; anything else becomes '?'.</summary>
    internal static string AsciiLabel(string? text)
    {
        var chars = (text ?? string.Empty).Select(c => c is >= ' ' and <= '~' ? c : '?').ToArray();
        var label = chars.Length == 0 ? "?" : new string(chars);
        return label.Length <= GdsLibraryWriter.MaxTextLength ? label : label[..GdsLibraryWriter.MaxTextLength];
    }
}
