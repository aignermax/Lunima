using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Components.PinKinds;
using CAP_Core.Routing.InterconnectRouting;

namespace CAP_Core.Export.LayoutPlan;

/// <summary>
/// Decides which cross-section and companion bands a route is drawn with. Per-process cross-sections
/// apply only on a genuinely multi-process canvas — at least two DISTINCT stamped width/layer stacks
/// among the optical connections and pinned frozen paths — or when forced by a single-PDK profile;
/// a single-process design keeps the backend default so its established exports stay unchanged.
/// </summary>
public sealed class LayoutCrossSectionPolicy
{
    private const int CompanionGrowDecimals = 4;

    private readonly LayoutPlanInput _input;

    private LayoutCrossSectionPolicy(LayoutPlanInput input, bool usesPerProcess)
    {
        _input = input;
        UsesPerProcessCrossSections = usesPerProcess;
    }

    /// <summary>True when the canvas carries at least two distinct stamped process stacks.</summary>
    public bool UsesPerProcessCrossSections { get; }

    /// <summary>Scans the design's optical routes for their stamped process stacks.</summary>
    public static LayoutCrossSectionPolicy For(LayoutPlanInput input)
    {
        var stacks = new HashSet<(double? Width, int? Layer)>();
        foreach (var connection in input.Connections)
        {
            if (TouchesAnalysisTool(connection.StartPin, connection.EndPin) || IsMetal(connection.StartPin, connection.EndPin))
                continue;
            AddStack(stacks, connection.StartPin, connection.EndPin);
        }
        foreach (var path in AllFrozenPaths(input))
        {
            if (path.StartPin == null || path.EndPin == null || IsMetal(path.StartPin, path.EndPin))
                continue;
            AddStack(stacks, path.StartPin, path.EndPin);
        }
        return new LayoutCrossSectionPolicy(input, stacks.Count > 1);
    }

    /// <summary>The endpoint pins' process cross-section (start pin wins), regardless of the canvas.</summary>
    public static LayoutCrossSection Resolve(PhysicalPin? start, PhysicalPin? end)
    {
        var resolved = ConnectionCrossSectionResolver.Resolve(start, end);
        return new LayoutCrossSection(resolved.WidthMicrometers, resolved.GdsLayer);
    }

    /// <summary>The cross-section the layout uses for a route between these pins.</summary>
    public LayoutCrossSection Effective(PhysicalPin? start, PhysicalPin? end) =>
        UsesPerProcessCrossSections || _input.ForceProcessCrossSections ? Resolve(start, end) : default;

    /// <summary>
    /// The companion bands of the endpoints' process around a core of <paramref name="coreWidth"/>:
    /// empty without both pins, for a metal trace, or when the process declares none.
    /// </summary>
    public IReadOnlyList<LayoutCompanionBand> CompanionBands(PhysicalPin? start, PhysicalPin? end, double coreWidth)
    {
        if (_input.CompanionProvider == null || start == null || end == null || IsMetal(start, end))
            return Array.Empty<LayoutCompanionBand>();
        return _input.CompanionProvider(start, end).Layers
            .Select(l => new LayoutCompanionBand(
                new LayoutLayer(l.GdsLayer, l.GdsDataType), Math.Round(l.OffsetFor(coreWidth), CompanionGrowDecimals)))
            .ToList();
    }

    /// <summary>True when both pins are electrical: the route is a metal trace.</summary>
    public static bool IsMetal(PhysicalPin? start, PhysicalPin? end) =>
        PinKindHelper.IsElectrical(start) && PinKindHelper.IsElectrical(end);

    /// <summary>True when either end sits on an analysis tool (no fabrication geometry).</summary>
    public static bool TouchesAnalysisTool(PhysicalPin? start, PhysicalPin? end) =>
        start?.ParentComponent?.IsAnalysisTool == true || end?.ParentComponent?.IsAnalysisTool == true;

    /// <summary>Every group-internal frozen path (canvas order, depth first), then the canvas frozen paths.</summary>
    public static IEnumerable<FrozenWaveguidePath> AllFrozenPaths(LayoutPlanInput input) =>
        input.Components.OfType<ComponentGroup>().SelectMany(GroupFrozenPaths)
            .Concat(input.CanvasFrozenPaths.OfType<FrozenWaveguidePath>());

    /// <summary>A group's frozen paths, then those of its nested groups, depth first.</summary>
    public static IEnumerable<FrozenWaveguidePath> GroupFrozenPaths(ComponentGroup group)
    {
        foreach (var path in group.InternalPaths.OfType<FrozenWaveguidePath>())
            yield return path;
        foreach (var nested in group.ChildComponents.OfType<ComponentGroup>())
        {
            foreach (var path in GroupFrozenPaths(nested))
                yield return path;
        }
    }

    private static void AddStack(HashSet<(double? Width, int? Layer)> stacks, PhysicalPin? start, PhysicalPin? end)
    {
        var cross = ConnectionCrossSectionResolver.Resolve(start, end);
        if (cross.HasOpticalStamps)
            stacks.Add((cross.WidthMicrometers, cross.GdsLayer));
    }
}
