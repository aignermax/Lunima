using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Routing.InterconnectRouting;
using CAP_Core.Routing.MetalRouting;
using CAP_Core.Routing.WaveguideCompanions;

namespace CAP_Core.Export.LayoutPlan;

/// <summary>
/// The live design objects the layout plan is built from. It holds references into the design,
/// so <see cref="LayoutExportPlanBuilder.Build"/> must run on the thread that owns the design
/// (the UI thread); the resulting <see cref="LayoutExportPlan"/> holds copies of the geometry.
/// </summary>
public sealed class LayoutPlanInput
{
    /// <summary>Top-level canvas components (groups are flattened by the builder).</summary>
    public required IReadOnlyList<Component> Components { get; init; }

    /// <summary>Live connections between pins, canvas order.</summary>
    public required IReadOnlyList<WaveguideConnection> Connections { get; init; }

    /// <summary>Pin-less frozen paths released onto the canvas by ungrouping.</summary>
    public IReadOnlyList<FrozenWaveguidePath> CanvasFrozenPaths { get; init; } = Array.Empty<FrozenWaveguidePath>();

    /// <summary>Global interconnect settings, with a single-PDK profile already applied.</summary>
    public InterconnectSettings Interconnect { get; init; } = new();

    /// <summary>Process metal cross-section and bridge policy.</summary>
    public MetalRoutingSpec Metal { get; init; } = MetalRoutingSpec.Default;

    /// <summary>Process companion bands of an optical waveguide between two pins; null draws the core only.</summary>
    public Func<PhysicalPin?, PhysicalPin?, WaveguideCompanionSpec>? CompanionProvider { get; init; }

    /// <summary>
    /// True when every route must use its endpoints' process cross-section even on a single-process
    /// canvas (a single-PDK profile whose layer the default cross-section does not have).
    /// </summary>
    public bool ForceProcessCrossSections { get; init; }

    /// <summary>True when the design is exported as a multi-die assembly.</summary>
    public bool IsAssembly { get; init; }

    /// <summary>Root dies of the assembly, canvas order.</summary>
    public IReadOnlyList<ComponentGroup> Dies { get; init; } = Array.Empty<ComponentGroup>();

    /// <summary>Exports only this die (its own file); null exports every die.</summary>
    public ComponentGroup? OnlyDie { get; init; }

    /// <summary>Real-GDS cell (file, cell) by component; components without an entry use the backend's cell.</summary>
    public IReadOnlyDictionary<Component, (string Path, string Cell)> GdsCellSources { get; init; } =
        new Dictionary<Component, (string Path, string Cell)>();

    /// <summary>Waveguide core layer of the active process model, or null when it declares none.</summary>
    public LayoutLayer? ProcessCoreLayer { get; init; }
}
