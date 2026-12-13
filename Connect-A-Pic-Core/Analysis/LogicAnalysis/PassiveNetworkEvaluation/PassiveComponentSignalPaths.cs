using System.Collections.Immutable;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation.Snapshots;
using CAP_Core.Routing.CrossingInsertion;
using static CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation.PassiveNetworkSnapshot;

namespace CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

/// <summary>Separates declared crossing axes from conservative splitter/coupler dependencies.</summary>
internal static class PassiveComponentSignalPaths
{
    private const double HalfTurnDegrees = 180;
    private const double FullTurnDegrees = 360;

    internal static ImmutableHashSet<(Guid, Guid)>? Capture(Component component)
    {
        if (!CrossingComponentCatalog.IsCrossing(component) && component.TemplateName != "Waveguide Crossing")
            return null;
        var pins = component.PhysicalPins;
        var paths = ImmutableHashSet.CreateBuilder<(Guid, Guid)>();
        if (pins.Count != 4) throw Ambiguous(component.Identifier);
        foreach (var pin in pins)
        {
            var opposite = pins.Where(other => other != pin
                && Math.Abs((other.AngleDegrees - pin.AngleDegrees) % FullTurnDegrees) == HalfTurnDegrees).ToArray();
            if (opposite.Length != 1) throw Ambiguous(component.Identifier);
            paths.Add((pin.LogicalPin.IDInFlow, opposite[0].LogicalPin.IDOutFlow));
        }
        return paths.ToImmutable();
    }

    internal static IEnumerable<Edge> Select(ComponentMatrixSnapshot component, List<Edge> carrying,
        ImmutableHashSet<(Guid, Guid)>? crossingPaths, string name)
    {
        if (crossingPaths != null)
            return carrying.Where(edge => crossingPaths.Contains((edge.From, edge.To)));
        ValidateTwoSided(component, carrying, name);
        return carrying;
    }

    // Without declared crossing axes, every transfer between two port banks must order gates.
    // Odd port cycles cannot distinguish intentional taps from parasitic coupling safely.
    private static void ValidateTwoSided(ComponentMatrixSnapshot component, List<Edge> edges, string name)
    {
        var inputs = component.Pins.ToDictionary(pin => pin.In);
        var outputs = component.Pins.ToDictionary(pin => pin.Out, pin => pin.In);
        var neighbors = component.Pins.ToDictionary(pin => pin.In, _ => new HashSet<Guid>());
        foreach (var edge in edges)
        {
            if (!inputs.ContainsKey(edge.From) || !outputs.TryGetValue(edge.To, out var target))
                throw Ambiguous(name);
            neighbors[edge.From].Add(target);
            neighbors[target].Add(edge.From);
        }
        var banks = new Dictionary<Guid, bool>();
        foreach (var start in neighbors.Keys)
        {
            if (!banks.TryAdd(start, false)) continue;
            var pending = new Queue<Guid>();
            pending.Enqueue(start);
            while (pending.TryDequeue(out var port))
                foreach (var next in neighbors[port])
                    if (banks.TryAdd(next, !banks[port])) pending.Enqueue(next);
                    else if (banks[next] == banks[port]) throw Ambiguous(name);
        }
    }

    private static NotSupportedException Ambiguous(string name) => new(
        $"Ambiguous signal paths in component '{name}': expected two-sided passive transfers "
        + "or a declared Waveguide Crossing with unique opposite ports; cannot infer logic wiring from coefficient strength.");
}
