using CAP_Core.Components.Core;
using CAP_Core.Components.Dies;
using CAP_Core.Export.LayoutPlan;
using CAP_Core.Export.NativeGds.Gdsii;

namespace CAP_Core.Export.NativeGds;

/// <summary>
/// Copies everything the native export needs out of the live design into an immutable
/// <see cref="NativeGdsCapturedDesign"/>: the shared <see cref="LayoutExportPlan"/> (route
/// decisions and segment copies, components, dies) plus each component's placeholder cell
/// content. Run it on the thread that owns the design (the UI thread); it is cheap — no
/// polygonization — and everything after it runs on a worker.
/// </summary>
public static class NativeGdsDesignCapture
{
    /// <summary>Captures <paramref name="input"/>. Reads live objects: call on the UI thread.</summary>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static NativeGdsCapturedDesign Capture(NativeGdsDesignInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var layout = input.Layout ?? Plan(input);
        var emitter = new NativeGdsRouteEmitter(layout, input.ArcToleranceMicrometers, new List<string>());
        var metalLayer = new GdsLayerSpec(layout.MetalLayer.Layer, layout.MetalLayer.DataType);
        var components = new List<CapturedComponent>();
        foreach (var placed in layout.Components)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = placed.GdsPath is { } path && placed.GdsCellName is { } cell ? new GdsCellSource(path, cell) : null;
            var captured = NativeGdsComponentCapture.Capture(placed.Component, source,
                pin => emitter.OpticalCore(PinCrossSection(layout, pin), layout.DefaultCoreWidthMicrometers), metalLayer);
            components.Add(captured with { DieIndex = placed.DieIndex });
        }
        var frames = layout.IsAssembly ? Array.Empty<NativeGdsRectangle>() : input.DieOutlines;
        return new NativeGdsCapturedDesign
        {
            TopCellName = input.TopCellName,
            ArcToleranceMicrometers = input.ArcToleranceMicrometers,
            Components = components,
            Layout = layout,
            Polygons = frames.Select(o => new GdsBoundaryElement(NativeGdsLayers.DieFrame, Rectangle(o))).ToList(),
            Warnings = Array.Empty<string>(),
        };
    }

    /// <summary>
    /// Placed physical components: analysis tools skipped, groups flattened to their leaf
    /// children (a group node is not a physical cell). Canvas order, depth first.
    /// </summary>
    public static IEnumerable<Component> LeafComponents(IEnumerable<Component> topLevel) =>
        LayoutExportPlanBuilder.LeafComponents(topLevel);

    /// <summary>An app-space rectangle (top-left, Y down) as a Nazca-space ring.</summary>
    internal static GdsLayoutPoint[] Rectangle(NativeGdsRectangle r) => new[]
    {
        new GdsLayoutPoint(r.X, -(r.Y + r.Height)), new GdsLayoutPoint(r.X + r.Width, -(r.Y + r.Height)),
        new GdsLayoutPoint(r.X + r.Width, -r.Y), new GdsLayoutPoint(r.X, -r.Y),
    };

    /// <summary>The pin's stamped cross-section where the plan routes per process, else the backend default.</summary>
    private static LayoutCrossSection PinCrossSection(LayoutExportPlan layout, PhysicalPin pin) =>
        layout.UsesPerProcessCrossSections ? LayoutCrossSectionPolicy.Resolve(pin, null) : new LayoutCrossSection(null, null);

    /// <summary>
    /// Plans the live fields the way the app's plan factory does: an assembly keeps per-die defaults,
    /// otherwise a single-PDK profile replaces the interconnect defaults and forces stamped routes.
    /// </summary>
    private static LayoutExportPlan Plan(NativeGdsDesignInput input)
    {
        var assembly = DieAssembly.IsAssembly(input.Components);
        var profile = assembly ? null : SinglePdkLayoutProfile.Resolve(input.Components);
        return LayoutExportPlanBuilder.Build(new LayoutPlanInput
        {
            Components = input.Components,
            Connections = input.Connections,
            CanvasFrozenPaths = input.CanvasFrozenPaths,
            Interconnect = profile?.ApplyTo(input.Interconnect) ?? input.Interconnect,
            Metal = input.Metal,
            CompanionProvider = input.CompanionProvider,
            ForceProcessCrossSections = profile != null,
            IsAssembly = assembly,
            Dies = assembly ? DieAssembly.DiesOf(input.Components) : Array.Empty<ComponentGroup>(),
            GdsCellSources = input.CellSources.ToDictionary(kv => kv.Key, kv => (kv.Value.GdsPath, kv.Value.CellName)),
            ProcessCoreLayer = input.ProcessCoreLayer,
        });
    }
}
