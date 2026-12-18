using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;
using CAP_Core.Export.LayoutPlan;
using CAP_Core.Routing.InterconnectRouting;
using CAP_Core.Routing.MetalRouting;

namespace CAP.Avalonia.Services.LayoutPlan;

/// <summary>
/// Builds the <see cref="LayoutExportPlan"/> of the canvas — the single place both the Nazca script
/// and the native GDS writer take their per-connection, per-component and per-die layout decisions
/// from. Call it on the UI thread: it reads the live design.
/// </summary>
internal static class LayoutExportPlanFactory
{
    /// <summary>What a layout plan is built for besides the canvas itself.</summary>
    /// <param name="Interconnect">Global interconnect settings (null: defaults).</param>
    /// <param name="Metal">Process metal routing (null: <see cref="MetalRoutingSpec.Default"/>).</param>
    /// <param name="Assembly">Export as a die assembly (null: when the canvas root is an assembly).</param>
    /// <param name="OnlyDie">Plan only this die of an assembly.</param>
    /// <param name="GdsCellSources">Real-GDS cells by component (native export).</param>
    /// <param name="ProcessCoreLayer">The active process' waveguide core layer, or null.</param>
    public sealed record Options(
        InterconnectSettings? Interconnect = null, MetalRoutingSpec? Metal = null, bool? Assembly = null,
        ComponentGroup? OnlyDie = null,
        IReadOnlyDictionary<Component, (string Path, string Cell)>? GdsCellSources = null,
        LayoutLayer? ProcessCoreLayer = null);

    /// <summary>
    /// Plans the canvas. A design built entirely from one single-PDK profile (SiEPIC EBeam) routes on
    /// that PDK's cross-section: its width/layer replace the interconnect defaults and every route
    /// uses its endpoints' stamps (except in an assembly, which keeps per-die defaults).
    /// </summary>
    public static LayoutExportPlan Build(DesignCanvasViewModel canvas, Options? options = null) =>
        BuildWithProfile(canvas, options).Plan;

    /// <summary>
    /// <see cref="Build"/>, also returning the resolved interconnect settings and the single-PDK
    /// profile (the Nazca script writes both into its header and SiEPIC post-processing).
    /// </summary>
    public static (LayoutExportPlan Plan, InterconnectSettings Interconnect, SiepicEBeamExportProfile? Profile) BuildWithProfile(
        DesignCanvasViewModel canvas, Options? options = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        options ??= new Options();
        var assembly = options.Assembly ?? canvas.Dies.IsAssemblyRoot;
        var interconnect = options.Interconnect?.Clone() ?? new InterconnectSettings();
        var profile = assembly ? null : SiepicEBeamExportProfile.Resolve(canvas);
        if (profile != null)
            interconnect = profile.ApplyTo(interconnect);
        var plan = LayoutExportPlanBuilder.Build(new LayoutPlanInput
        {
            Components = canvas.Components.Select(vm => vm.Component).ToList(),
            Connections = canvas.Connections.Select(vm => vm.Connection).ToList(),
            CanvasFrozenPaths = canvas.CanvasFrozenPaths.Select(vm => vm.Path).ToList(),
            Interconnect = interconnect,
            Metal = options.Metal ?? MetalRoutingSpec.Default,
            CompanionProvider = canvas.WaveguideCompanionSpecProvider,
            ForceProcessCrossSections = profile != null,
            IsAssembly = assembly,
            Dies = assembly ? canvas.Dies.RootDies : Array.Empty<ComponentGroup>(),
            OnlyDie = options.OnlyDie,
            GdsCellSources = options.GdsCellSources ?? new Dictionary<Component, (string Path, string Cell)>(),
            ProcessCoreLayer = options.ProcessCoreLayer,
        });
        return (plan, interconnect, profile);
    }
}
