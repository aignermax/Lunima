using CAP_Core.Components;
using CAP_Core.Components.ComponentHelpers;
using CAP_Core.Components.Core;

namespace CAP_Core.Export.NativeGds;

/// <summary>
/// Builds a GDSII library directly from Lunima's design model — no Python, Nazca or
/// gdsfactory. Coordinates follow the Nazca export exactly (µm user unit, 1 nm database
/// unit, Nazca Y = −app Y), so a native file and a Nazca file of the same design overlay.
/// <list type="bullet">
/// <item>Components: one cell per kind, placed by SREF (<see cref="NativeGdsComponentCells"/>);
/// real GDS when the input carries an <see cref="EmbeddedGdsCell"/>, otherwise a placeholder
/// box on <see cref="NativeGdsLayers.PlaceholderBody"/> plus pin labels.</item>
/// <item>Routes: polygonized straights and bends (<see cref="NativeGdsRouteEmitter"/>).</item>
/// <item>External ports (fiber couplers): top-cell labels "Identifier_Pin" like the Nazca export.</item>
/// <item>Die/chip outlines on <see cref="NativeGdsLayers.DieFrame"/>.</item>
/// </list>
/// </summary>
public static class NativeGdsLayoutBuilder
{
    /// <summary>Library name written to LIBNAME.</summary>
    public const string LibraryName = "LUNIMA_NATIVE";

    /// <summary>Builds the library for <paramref name="input"/> and fills <paramref name="report"/>.</summary>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static GdsLayoutLibrary Build(
        NativeGdsDesignInput input, NativeGdsExportReport report, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(report);
        var library = new GdsLayoutLibrary(LibraryName);
        var namer = new GdsCellNamer();
        namer.Reserve(input.TopCellName);
        var top = new GdsLayoutCell(input.TopCellName);

        var routes = new NativeGdsRouteEmitter(input, top, report);
        var metalLayer = new GdsLayerSpec(input.Metal.MetalGdsLayer, input.Metal.MetalGdsDatatype);
        var cells = new NativeGdsComponentCells(library, namer, report, pin => routes.WaveguideStyle(pin), metalLayer);

        foreach (var component in LeafComponents(input.Components))
        {
            cancellationToken.ThrowIfCancellationRequested();
            input.EmbeddedCells.TryGetValue(component, out var embedded);
            top.Elements.Add(cells.Place(component, embedded));
            AddExternalPortLabels(top, component);
            report.ComponentCount++;
        }

        routes.EmitAll(cancellationToken);
        foreach (var outline in input.DieOutlines)
            top.Elements.Add(new GdsBoundaryElement(NativeGdsLayers.DieFrame, Rectangle(outline)));

        library.Cells.Add(top);
        report.CellCount = library.Cells.Count;
        return library;
    }

    /// <summary>
    /// Placed physical components: analysis tools skipped, groups flattened to their leaf
    /// children (a group node is not a physical cell). Canvas order, depth first.
    /// </summary>
    public static IEnumerable<Component> LeafComponents(IEnumerable<Component> topLevel)
    {
        foreach (var component in topLevel)
        {
            if (component.IsAnalysisTool)
                continue;
            if (component is not ComponentGroup group)
            {
                yield return component;
                continue;
            }
            foreach (var child in group.GetAllComponentsRecursive())
            {
                if (!child.IsAnalysisTool && child is not ComponentGroup)
                    yield return child;
            }
        }
    }

    /// <summary>Top-cell labels at the optical pins of fiber couplers — the design's external ports.</summary>
    private static void AddExternalPortLabels(GdsLayoutCell top, Component component)
    {
        if (!LightSourceClassifier.IsLightInjectingCoupler(component))
            return;
        foreach (var pin in component.PhysicalPins.Where(p => p.MatterType == MatterType.Light))
        {
            var (x, y) = NazcaCoordinateMapper.GetPinNazcaPosition(pin);
            var label = NativeGdsComponentCells.AsciiLabel($"{component.Identifier}_{pin.Name}");
            top.Elements.Add(new GdsTextElement(NativeGdsLayers.PortLabel, label, new GdsLayoutPoint(x, y)));
        }
    }

    /// <summary>An app-space rectangle (top-left, Y down) as a Nazca-space ring.</summary>
    private static GdsLayoutPoint[] Rectangle(NativeGdsRectangle r) => new[]
    {
        new GdsLayoutPoint(r.X, -(r.Y + r.Height)), new GdsLayoutPoint(r.X + r.Width, -(r.Y + r.Height)),
        new GdsLayoutPoint(r.X + r.Width, -r.Y), new GdsLayoutPoint(r.X, -r.Y),
    };
}
