using CAP_Core.Components;
using CAP_Core.Components.Core;
using CAP_Core.Export.NativeGds.Gdsii;

namespace CAP_Core.Export.NativeGds;

/// <summary>
/// Copies everything the native export needs out of the live design into an immutable
/// <see cref="NativeGdsCapturedDesign"/>: component placements and cell content, route segment
/// copies with their resolved layers, widths and companion bands, verbatim polygons and die
/// frames. Run it on the thread that owns the design (the UI thread); it is cheap — no
/// polygonization of routes — and everything after it runs on a worker.
/// </summary>
public static class NativeGdsDesignCapture
{
    /// <summary>Captures <paramref name="input"/>. Reads live objects: call on the UI thread.</summary>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static NativeGdsCapturedDesign Capture(NativeGdsDesignInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var routes = new NativeGdsRouteCapture(input);
        var metalLayer = new GdsLayerSpec(input.Metal.MetalGdsLayer, input.Metal.MetalGdsDatatype);
        var components = new List<CapturedComponent>();
        foreach (var component in LeafComponents(input.Components))
        {
            cancellationToken.ThrowIfCancellationRequested();
            input.CellSources.TryGetValue(component, out var source);
            components.Add(NativeGdsComponentCapture.Capture(component, source, pin => routes.WaveguideStyle(pin), metalLayer));
        }
        routes.CaptureAll(cancellationToken);
        var polygons = routes.Polygons
            .Concat(input.DieOutlines.Select(o => new GdsBoundaryElement(NativeGdsLayers.DieFrame, Rectangle(o))))
            .ToList();
        return new NativeGdsCapturedDesign
        {
            TopCellName = input.TopCellName,
            ArcToleranceMicrometers = input.ArcToleranceMicrometers,
            Components = components,
            Routes = routes.Routes,
            Polygons = polygons,
            SkippedConnections = routes.SkippedConnections,
            Warnings = routes.Warnings,
        };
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

    /// <summary>An app-space rectangle (top-left, Y down) as a Nazca-space ring.</summary>
    private static GdsLayoutPoint[] Rectangle(NativeGdsRectangle r) => new[]
    {
        new GdsLayoutPoint(r.X, -(r.Y + r.Height)), new GdsLayoutPoint(r.X + r.Width, -(r.Y + r.Height)),
        new GdsLayoutPoint(r.X + r.Width, -r.Y), new GdsLayoutPoint(r.X, -r.Y),
    };
}
