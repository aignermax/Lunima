using System.Globalization;
using System.Text;
using CAP_Core.Components;
using CAP_Core.Components.ComponentHelpers;
using CAP_Core.Components.Core;
using CAP_Core.Export.NativeGds.Gdsii;

namespace CAP_Core.Export.NativeGds;

/// <summary>
/// Resolves one live component into a <see cref="CapturedComponent"/>, following the placement
/// contract of <see cref="NazcaCoordinateMapper"/>: the cell's unrotated geometry spans
/// [−ox, oy − H] … [W − ox, oy] around its origin, where (ox, oy) is
/// <see cref="NazcaCoordinateMapper.GetStubAnchor"/>, and the instance is put at
/// <see cref="NazcaCoordinateMapper.GetCellPlacement"/>. Pins inside the cell sit at
/// (offsetX − ox, oy − offsetY) of their unrotated offsets, so every pin lands on the plain
/// Y negation of its app position — exactly where the Nazca export puts it.
/// </summary>
internal static class NativeGdsComponentCapture
{
    /// <summary>Captures <paramref name="comp"/>. Reads live objects: UI thread only.</summary>
    public static CapturedComponent Capture(
        Component comp, GdsCellSource? source,
        Func<PhysicalPin, (GdsLayerSpec Layer, double Width)> waveguideStyle, GdsLayerSpec metalLayer)
    {
        var placement = NazcaCoordinateMapper.GetCellPlacement(comp, rawOverrideAnchor: null);
        var (anchorX, anchorY) = NazcaCoordinateMapper.GetStubAnchor(comp);
        return new CapturedComponent(
            KindName(comp), GeometryKey(comp),
            new CapturedPlacement(new GdsLayoutPoint(placement.X, placement.Y), placement.RotationDegrees, placement.Flip),
            source,
            PlaceholderElements(comp, anchorX, anchorY, waveguideStyle, metalLayer),
            PinLabels(comp, anchorX, anchorY, opticalOnly: true),
            ExternalPortLabels(comp));
    }

    private static List<GdsLayoutElement> PlaceholderElements(
        Component comp, double anchorX, double anchorY,
        Func<PhysicalPin, (GdsLayerSpec Layer, double Width)> waveguideStyle, GdsLayerSpec metalLayer)
    {
        var (w0, h0) = UnrotatedSize(comp);
        var isMetal = comp.PhysicalPins.Count > 0 && comp.PhysicalPins.All(p => p.MatterType == MatterType.Electricity);
        var elements = new List<GdsLayoutElement>
        {
            new GdsBoundaryElement(isMetal ? metalLayer : NativeGdsLayers.PlaceholderBody, new[]
            {
                new GdsLayoutPoint(-anchorX, anchorY - h0), new GdsLayoutPoint(w0 - anchorX, anchorY - h0),
                new GdsLayoutPoint(w0 - anchorX, anchorY), new GdsLayoutPoint(-anchorX, anchorY),
            }),
        };
        if (NazcaCoordinateMapper.IsParametricStraight(comp.NazcaFunctionName ?? "", comp.NazcaFunctionParameters ?? ""))
            elements.AddRange(StraightCore(comp, anchorX, anchorY, waveguideStyle));
        elements.AddRange(PinLabels(comp, anchorX, anchorY, opticalOnly: false));
        return elements;
    }

    private static IEnumerable<GdsLayoutElement> StraightCore(
        Component comp, double anchorX, double anchorY, Func<PhysicalPin, (GdsLayerSpec Layer, double Width)> waveguideStyle)
    {
        var pins = comp.PhysicalPins.Where(p => p.MatterType == MatterType.Light).Take(2).ToList();
        if (pins.Count < 2)
            return Array.Empty<GdsLayoutElement>();
        var (layer, width) = waveguideStyle(pins[0]);
        var a = LocalPin(comp, pins[0], anchorX, anchorY);
        var b = LocalPin(comp, pins[1], anchorX, anchorY);
        // Polygonizer takes app coordinates (Y down) — hand it the negated local Y.
        return WaveguidePolygonizer.Straight((a.X, -a.Y), (b.X, -b.Y), width)
            .Select(ring => (GdsLayoutElement)new GdsBoundaryElement(layer, ring.ToArray()));
    }

    private static List<GdsTextElement> PinLabels(Component comp, double anchorX, double anchorY, bool opticalOnly) =>
        comp.PhysicalPins
            .Where(pin => !opticalOnly || pin.MatterType == MatterType.Light)
            .Select(pin => new GdsTextElement(NativeGdsLayers.PortLabel, AsciiLabel(pin.Name), LocalPin(comp, pin, anchorX, anchorY)))
            .ToList();

    /// <summary>Top-cell labels "Identifier_Pin" at the optical pins of fiber couplers — the design's external ports.</summary>
    private static List<GdsTextElement> ExternalPortLabels(Component comp)
    {
        if (!LightSourceClassifier.IsLightInjectingCoupler(comp))
            return new List<GdsTextElement>();
        return comp.PhysicalPins.Where(p => p.MatterType == MatterType.Light).Select(pin =>
        {
            var (x, y) = NazcaCoordinateMapper.GetPinNazcaPosition(pin);
            return new GdsTextElement(NativeGdsLayers.PortLabel, AsciiLabel($"{comp.Identifier}_{pin.Name}"), new GdsLayoutPoint(x, y));
        }).ToList();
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

    /// <summary>
    /// Unrotated cell size: Width/Height hold the rotation-swapped values. The quarter-turn
    /// count is rounded, as <see cref="NazcaCoordinateMapper.GetUnrotatedPinOffset"/> does, so
    /// float noise such as 89.9999999° still counts as a quarter turn.
    /// </summary>
    internal static (double Width, double Height) UnrotatedSize(Component comp)
    {
        var quarterTurns = ((int)Math.Round(comp.RotationDegrees / 90.0) % 4 + 4) % 4;
        return quarterTurns % 2 == 0
            ? (comp.WidthMicrometers, comp.HeightMicrometers)
            : (comp.HeightMicrometers, comp.WidthMicrometers);
    }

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
