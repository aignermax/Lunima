using CAP_Core.Components.Connections;
using CAP_Core.Components.Connections.Ownership;
using CAP_Core.Components.Core;
using CAP_Core.Components.Dies;

namespace CAP_Core.Export.LayoutPlan;

/// <summary>
/// Builds the <see cref="LayoutExportPlan"/> of a design once. Reads live design objects, so call it
/// on the thread that owns the design (the UI thread); the plan it returns holds copies of every
/// value a backend draws (endpoints, segments, layers, markers). The design objects it still names
/// (<see cref="LayoutComponentPlan.Component"/>, <see cref="LayoutEndpoint.Owner"/>, die groups,
/// the gdsfactory cross-section owner) are identity keys for lookups made on the UI thread; a worker
/// must never read them.
/// </summary>
public static class LayoutExportPlanBuilder
{
    /// <summary>Plans <paramref name="input"/>.</summary>
    public static LayoutExportPlan Build(LayoutPlanInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var policy = LayoutCrossSectionPolicy.For(input);
        var planner = new LayoutConnectionPlanner(policy);
        var connections = input.Connections.Select(planner.Plan).ToList();
        foreach (var group in input.Components.OfType<ComponentGroup>())
            connections.AddRange(LayoutCrossSectionPolicy.GroupFrozenPaths(group).Select(p => planner.Plan(p, LayoutConnectionOrigin.GroupFrozenPath)));
        connections.AddRange(input.CanvasFrozenPaths.OfType<FrozenWaveguidePath>().Select(p => planner.Plan(p, LayoutConnectionOrigin.CanvasFrozenPath)));

        var bridges = LayoutBridgePlanner.Plan(input, connections);
        var dies = input.IsAssembly ? PlanDies(input, planner) : Array.Empty<LayoutDiePlan>();
        return new LayoutExportPlan
        {
            Components = PlanComponents(input, dies),
            Connections = bridges.Connections,
            IsAssembly = input.IsAssembly,
            Dies = dies,
            UsesPerProcessCrossSections = policy.UsesPerProcessCrossSections,
            InterconnectGdsLayer = input.Interconnect.GdsLayer,
            DefaultCoreLayer = input.Interconnect.GdsLayer is int layer ? new LayoutLayer(layer, 0) : input.ProcessCoreLayer,
            DefaultCoreWidthMicrometers = input.Interconnect.WidthMicrometers,
            MetalWidthMicrometers = input.Metal.TraceWidthMicrometers,
            MetalLayer = new LayoutLayer(input.Metal.MetalGdsLayer, input.Metal.MetalGdsDatatype),
            BridgeLayer = new LayoutLayer(input.Metal.BridgeGdsLayer, 0),
            DrawsBridgeMarkers = !input.IsAssembly && bridges.DrawsMarkers,
            SkippedConnections = input.IsAssembly ? AssemblySkips(input, dies) : Skips(bridges.Connections),
            UnresolvedCrossings = input.IsAssembly ? Array.Empty<string>() : bridges.UnresolvedCrossings,
        };
    }

    /// <summary>
    /// Placed physical components: analysis tools skipped, groups flattened to their leaf children
    /// (a group node is not a physical cell). Canvas order, depth first.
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

    /// <summary>Python- and GDS-safe cell name of a die ("Die 2" → "Die_2").</summary>
    public static string DieCellName(ComponentGroup die)
    {
        var name = new string(die.GroupName.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray()).Trim('_');
        return string.IsNullOrEmpty(name) ? "Die" : name;
    }

    /// <summary>
    /// Placements of the leaf components only (backend cells, no dies), without planning any route:
    /// for exports that draw components but leave the routes to another backend.
    /// </summary>
    public static List<LayoutComponentPlan> PlanComponents(IEnumerable<Component> topLevel) =>
        LeafComponents(topLevel).Select(c => PlanComponent(c, null, null)).ToList();

    private static List<LayoutComponentPlan> PlanComponents(LayoutPlanInput input, IReadOnlyList<LayoutDiePlan> dies)
    {
        var members = dies.Select(d => new HashSet<Component>(d.Die.GetAllComponentsRecursive())).ToList();
        return LeafComponents(input.Components).Select(component =>
        {
            var source = input.GdsCellSources.TryGetValue(component, out var found) ? found : ((string, string)?)null;
            var dieIndex = members.FindIndex(m => m.Contains(component));
            return PlanComponent(component, source, dieIndex < 0 ? null : dies[dieIndex].Index);
        }).ToList();
    }

    private static LayoutComponentPlan PlanComponent(Component component, (string Path, string Cell)? source, int? dieIndex)
    {
        var placement = NazcaCoordinateMapper.GetCellPlacement(component, rawOverrideAnchor: null);
        return new LayoutComponentPlan(
            component, component.Identifier, placement.X, placement.Y, placement.RotationDegrees, placement.Flip,
            source is null ? LayoutCellSourceKind.Backend : LayoutCellSourceKind.GdsFile,
            source?.Path, source?.Cell, !string.IsNullOrEmpty(component.GdsFactoryFunction), dieIndex);
    }

    private static LayoutDiePlan[] PlanDies(LayoutPlanInput input, LayoutConnectionPlanner planner)
    {
        var dies = input.OnlyDie != null ? new[] { input.OnlyDie } : input.Dies.ToArray();
        return dies.Select((die, index) =>
        {
            var routes = LayoutCrossSectionPolicy.GroupFrozenPaths(die)
                .Select(p => planner.Plan(p, LayoutConnectionOrigin.GroupFrozenPath))
                .Concat(input.Connections
                    .Where(c => ConnectionOwnership.IsOnOneDie(c) && ReferenceEquals(ConnectionOwnership.DieOf(c.StartPin), die))
                    .Select(c => planner.Plan(GroupWireHoming.Freeze(c, die), LayoutConnectionOrigin.GroupFrozenPath)))
                .ToList();
            var outline = DieAssembly.OutlineOf(die);
            return new LayoutDiePlan(die, index, DieCellName(die),
                new LayoutRectangle(outline.X, outline.Y, outline.Width, outline.Height), routes);
        }).ToArray();
    }

    private static List<string> Skips(IEnumerable<LayoutConnectionPlan> connections) =>
        connections.Select(c => c.SkipDescription).OfType<string>().ToList();

    private static List<string> AssemblySkips(LayoutPlanInput input, IReadOnlyList<LayoutDiePlan> dies)
    {
        var skipped = Skips(dies.SelectMany(d => d.Connections));
        if (input.OnlyDie != null)
            return skipped;
        foreach (var connection in input.Connections)
        {
            if (connection.IsCrossChipletFacetLink || ConnectionOwnership.IsOnOneDie(connection))
                continue;
            skipped.Add($"{connection.StartPin.ParentComponent.Identifier}.{connection.StartPin.Name} → " +
                $"{connection.EndPin.ParentComponent.Identifier}.{connection.EndPin.Name} (waveguide between dies)");
        }
        return skipped;
    }
}
