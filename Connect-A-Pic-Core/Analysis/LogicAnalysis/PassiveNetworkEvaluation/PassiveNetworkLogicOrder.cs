using static CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation.PassiveNetworkSnapshot;

namespace CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

/// <summary>
/// Logical gate order, independent of the optical solve. Gate B depends on gate A when light
/// leaving an output of A reaches an input or bias of B along
/// <see cref="PassiveNetworkTransfers.LogicEdges"/> (wires, all splitter branches and declared crossing axes,
/// never gate internals, reflections or crossing crosstalk). Those are physical feedback that the field
/// solver handles exactly. A cycle here is a combinational loop and is rejected regardless of
/// how strongly it attenuates. A wired gate input that no gate output reaches at all is rejected
/// too: its far end is an open port (e.g. a grating coupler) that this API cannot launch into.
/// </summary>
internal static class PassiveNetworkLogicOrder
{
    /// <summary>Returns the gates in topological order, ties kept in capture order.</summary>
    /// <exception cref="NotSupportedException">The gates form a logical cycle.</exception>
    /// <exception cref="ArgumentException">A wired gate input is driven by no gate output.</exception>
    internal static List<Gate> Sort(IReadOnlyList<Gate> gates, PassiveNetworkTransfers network,
        IReadOnlyDictionary<Guid, (string Pin, string Neighbor)> wiredInputs, CancellationToken token)
    {
        var consumers = new Dictionary<Guid, int>();
        for (var index = 0; index < gates.Count; index++)
            foreach (var port in gates[index].Inputs.Values.Concat(gates[index].Biases.Values)) consumers[port] = index;
        RejectUndrivenInputs(gates, Adjacency(network.DrivingEdges), consumers, wiredInputs, token);
        var logic = Adjacency(network.LogicEdges);
        var successors = gates.Select(gate => Reach(gate, logic, consumers, token)
            .Select(port => consumers[port]).ToHashSet()).ToArray();
        return TopologicalOrder(gates, successors, token);
    }

    private static void RejectUndrivenInputs(IReadOnlyList<Gate> gates, Dictionary<Guid, List<Guid>> adjacency,
        Dictionary<Guid, int> consumers, IReadOnlyDictionary<Guid, (string Pin, string Neighbor)> wiredInputs,
        CancellationToken token)
    {
        var driven = gates.SelectMany(gate => Reach(gate, adjacency, consumers, token)).ToHashSet();
        foreach (var (port, description) in wiredInputs)
            if (!driven.Contains(port))
                throw new ArgumentException($"Gate input '{description.Pin}' is wired towards '{description.Neighbor}', "
                    + "but no gate output reaches it, so it would stay dark. Launching light into an open "
                    + "component port is not modelled: remove the wire to make it a primary input, or drive it from a gate.");
    }

    private static List<Gate> TopologicalOrder(IReadOnlyList<Gate> gates, HashSet<int>[] successors,
        CancellationToken token)
    {
        var incoming = new int[gates.Count];
        foreach (var next in successors.SelectMany(set => set)) incoming[next]++;
        var ready = new SortedSet<int>(Enumerable.Range(0, gates.Count).Where(index => incoming[index] == 0));
        var order = new List<Gate>(gates.Count);
        while (ready.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            var index = ready.Min;
            ready.Remove(index);
            order.Add(gates[index]);
            foreach (var next in successors[index]) if (--incoming[next] == 0) ready.Add(next);
        }
        if (order.Count == gates.Count) return order;
        var loop = Enumerable.Range(0, gates.Count).Where(index => incoming[index] > 0).Select(index => gates[index].Id);
        throw new NotSupportedException("Combinational cycles are unsupported in a passive network evaluation; "
            + $"gates in or behind the loop: {string.Join(", ", loop)}.");
    }

    private static Dictionary<Guid, List<Guid>> Adjacency(IEnumerable<Edge> edges) =>
        edges.GroupBy(edge => edge.From).ToDictionary(group => group.Key, group => group.Select(edge => edge.To).ToList());

    /// <summary>Gate input/bias ports reached from the outputs of <paramref name="gate"/>, stopping at gate boundaries.</summary>
    private static HashSet<Guid> Reach(Gate gate, Dictionary<Guid, List<Guid>> adjacency,
        Dictionary<Guid, int> consumers, CancellationToken token)
        => Reach(gate.Outputs.Values, adjacency, consumers, token);

    internal static Dictionary<LogicPinRef, LogicPinRef> Drivers(IReadOnlyList<Gate> gates,
        PassiveNetworkTransfers network, CancellationToken token)
    {
        var inputs = gates.SelectMany(g => g.Inputs.Select(p => (p.Value, Pin: new LogicPinRef(g.Id, p.Key))))
            .ToDictionary(p => p.Value, p => p.Pin);
        var consumers = inputs.Keys.ToDictionary(p => p, _ => 0);
        var adjacency = Adjacency(network.LogicEdges);
        var drivers = new Dictionary<LogicPinRef, LogicPinRef>();
        foreach (var gate in gates)
        foreach (var output in gate.Outputs)
        foreach (var input in Reach([output.Value], adjacency, consumers, token))
            if (!drivers.TryAdd(inputs[input], new(gate.Id, output.Key)))
                throw new NotSupportedException($"Multiple ideal drivers reach {inputs[input]}; no Boolean combining rule is defined.");
        return drivers;
    }

    private static HashSet<Guid> Reach(IEnumerable<Guid> outputs, Dictionary<Guid, List<Guid>> adjacency,
        Dictionary<Guid, int> consumers, CancellationToken token)
    {
        var reached = new HashSet<Guid>();
        var seen = new HashSet<Guid>(outputs);
        var pending = new Queue<Guid>(outputs);
        while (pending.TryDequeue(out var node))
        {
            token.ThrowIfCancellationRequested();
            if (consumers.ContainsKey(node))
            {
                reached.Add(node);
                continue;
            }
            foreach (var next in adjacency.GetValueOrDefault(node) ?? [])
                if (seen.Add(next)) pending.Enqueue(next);
        }
        return reached;
    }
}
