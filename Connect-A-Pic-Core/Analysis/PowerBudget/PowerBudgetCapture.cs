using System.Collections.Immutable;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation.BendLoss;
using CAP_Core.LightCalculation.Snapshots;

namespace CAP_Core.Analysis.PowerBudget;

/// <summary>Detached input for the power budget worker.</summary>
public sealed class PowerBudgetInput
{
    internal List<(string Name, Guid Id, ComponentMatrixSnapshot Matrix)> Components { get; } = new();
    internal Dictionary<int, List<BudgetEdge>> Connections { get; } = new();
    internal ImmutableArray<SimulationSourceInput> Sources { get; init; }
    internal ImmutableArray<PowerBudgetDetector> Detectors { get; init; }
    internal Dictionary<Guid, string> PinNames { get; } = new();
}

internal sealed record BudgetEdge(Guid From, Guid To, ImmutableArray<PowerBudgetLoss> Losses)
{
    internal double LossDb => Losses.Sum(loss => loss.LossDb);
}

/// <summary>Copies models and evaluates connection losses under the document owner's read boundary.</summary>
public static class PowerBudgetCapture
{
    /// <summary>Captures leaf components, nested frozen paths and explicit receiver assumptions without modifying the design.</summary>
    public static PowerBudgetInput Capture(IEnumerable<Component> components,
        IEnumerable<WaveguideConnection> connections, IEnumerable<SimulationSourceInput> sources,
        IEnumerable<PowerBudgetDetector> detectors)
    {
        var input = new PowerBudgetInput { Sources = sources.ToImmutableArray(), Detectors = detectors.ToImmutableArray() };
        var frozen = new List<FrozenWaveguidePath>();
        foreach (var component in components) Visit(component, input, frozen);
        var wires = connections.Where(wire => !wire.IsElectrical).ToArray();
        foreach (var wavelength in input.Sources.Select(source => source.WavelengthNm).Distinct())
        {
            var edges = new List<BudgetEdge>();
            foreach (var wire in wires) AddWire(edges, wire, wavelength);
            foreach (var path in frozen)
            {
                var dispersion = path.DispersionModel ?? path.StartPin?.ParentComponent?.WaveguideDispersion
                    ?? path.EndPin?.ParentComponent?.WaveguideDispersion;
                var loss = ConnectionLossCalculator.Compute(path.Path, path.ResolveBendLoss(),
                    dispersion?.LossDbPerCmAt(wavelength) ?? path.PropagationLossDbPerCm, path.ExcessBendLossDbPer90Deg);
                AddRoute(edges, path.StartPin, path.EndPin, path.PathId, loss, path.ResolveBendLoss(), path.ExcessBendLossDbPer90Deg);
            }
            input.Connections.Add(wavelength, edges);
        }
        return input;
    }

    private static void Visit(Component component, PowerBudgetInput input, List<FrozenWaveguidePath> paths)
    {
        if (component is ComponentGroup group)
        {
            paths.AddRange(group.InternalPaths);
            foreach (var child in group.ChildComponents) Visit(child, input, paths);
            return;
        }
        foreach (var pin in component.PhysicalPins.Where(pin => pin.LogicalPin?.MatterType == MatterType.Light))
            input.PinNames[pin.LogicalPin.IDInFlow] = component.Name + "." + pin.Name;
        if (component.PhysicalPins.Count == 0) return;
        if (component.SimulationModelStatus == "geometry-only" || component.WaveLengthToSMatrixMap.Count == 0)
            throw new InvalidDataException($"Component '{component.Name}' needs a simulation model.");
        input.Components.Add((component.Name, component.Id, ComponentMatrixSnapshot.Capture(component)));
    }

    private static void AddWire(List<BudgetEdge> edges, WaveguideConnection wire, int wavelength)
    {
        if (wire.HasImportedEndpointMismatch) return;
        if (wire.IsCrossChipletFacetLink)
        {
            var factor = ChipletEdgeCouplerCoupling.FieldFactor(wire, wavelength);
            if (factor == 0) return;
            Add(edges, wire.StartPin, wire.EndPin, ImmutableArray.Create(new PowerBudgetLoss(
                "chiplet_link", Label(wire.StartPin, wire.EndPin), wire.Id, -20 * Math.Log10(factor),
                "generic", "Gaussian facet overlap: gap, lateral offset, mode mismatch and gap medium.")));
            return;
        }
        var loss = ConnectionLossCalculator.Compute(wire.RoutedPath, wire.BendLoss,
            wire.DispersionModel?.LossDbPerCmAt(wavelength) ?? wire.PropagationLossDbPerCm,
            wire.ExcessBendLossDbPer90Deg);
        AddRoute(edges, wire.StartPin, wire.EndPin, wire.Id, loss, wire.BendLoss, wire.ExcessBendLossDbPer90Deg);
    }

    private static void AddRoute(List<BudgetEdge> edges, PhysicalPin? start, PhysicalPin? end,
        Guid id, ConnectionLossBreakdown loss, BendLossModel bendModel, double excessBendLoss)
    {
        // Preserve the model's total cap while keeping the reported contributions additive.
        var propagation = Math.Min(loss.PropagationLossDb, loss.TotalLossDb);
        var bends = Math.Min(loss.BendLossDb, loss.TotalLossDb - propagation);
        var label = Label(start, end);
        var bendLabel = bendModel.Family is not (WaveguideFamily.Generic or WaveguideFamily.None or WaveguideFamily.Custom)
            && bendModel == BendLossPresets.ForFamily(bendModel.Family) ? "literature" : "generic";
        Add(edges, start, end, ImmutableArray.Create(
            new PowerBudgetLoss("waveguide_propagation", label, id, propagation, "generic",
                "Configured propagation model; qualification not recorded."),
            new PowerBudgetLoss("waveguide_bends", label, id, bends, excessBendLoss == 0 ? bendLabel : "generic",
                excessBendLoss == 0 ? bendModel.Source : bendModel.Source + "; includes unqualified configured excess bend loss."),
            new PowerBudgetLoss("waveguide_junctions", label, id, loss.TotalLossDb - propagation - bends,
                bendLabel, bendModel.Source)));
    }

    private static string Label(PhysicalPin? start, PhysicalPin? end) =>
        $"{start?.ParentComponent?.Name}.{start?.Name} -> {end?.ParentComponent?.Name}.{end?.Name}";

    private static void Add(List<BudgetEdge> edges, PhysicalPin? start, PhysicalPin? end,
        ImmutableArray<PowerBudgetLoss> losses)
    {
        if (start?.LogicalPin?.MatterType != MatterType.Light || end?.LogicalPin?.MatterType != MatterType.Light) return;
        edges.Add(new(start.LogicalPin.IDOutFlow, end.LogicalPin.IDInFlow, losses));
        edges.Add(new(end.LogicalPin.IDOutFlow, start.LogicalPin.IDInFlow, losses));
    }
}
