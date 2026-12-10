namespace CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

/// <summary>
/// Logical gate order, independent of the optical solve. Gate B depends on gate A when light
/// leaving an output of A reaches an input or bias of B through wires and intermediate passive
/// components, without passing through a gate, a same-port reflection or crossing crosstalk
/// (a crossing carries a signal straight through, as the Boolean wiring tracer reads it).
/// Reflections and crosstalk are physical feedback that the field solver handles exactly;
/// they are not logic wiring.
/// A cycle in this dependency graph is a combinational (or register) loop and is rejected
/// regardless of how strongly the loop attenuates.
/// </summary>
internal static class PassiveNetworkLogicOrder
{
    /// <summary>Returns the gates in topological order, ties kept in capture order.</summary>
    /// <exception cref="NotSupportedException">The gates form a logical cycle.</exception>
    internal static List<PassiveNetworkSnapshot.Gate> Sort(IReadOnlyList<PassiveNetworkSnapshot.Gate> gates,
        IEnumerable<PassiveNetworkSnapshot.Edge> logicalEdges, CancellationToken token)
    {
        var adjacency = logicalEdges.GroupBy(edge => edge.From)
            .ToDictionary(group => group.Key, group => group.Select(edge => edge.To).ToList());
        var consumers = new Dictionary<Guid, int>();
        for (var index = 0; index < gates.Count; index++)
            foreach (var port in gates[index].Inputs.Values.Concat(gates[index].Biases.Values)) consumers[port] = index;
        var successors = gates.Select(gate => Reach(gate, adjacency, consumers, token)).ToArray();
        var incoming = new int[gates.Count];
        foreach (var next in successors.SelectMany(set => set)) incoming[next]++;
        var ready = new SortedSet<int>(Enumerable.Range(0, gates.Count).Where(index => incoming[index] == 0));
        var order = new List<PassiveNetworkSnapshot.Gate>(gates.Count);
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
        throw new NotSupportedException("Combinational cycles are unsupported in a passive network evaluation; " +
            $"gates in or behind the loop: {string.Join(", ", loop)}.");
    }

    private static HashSet<int> Reach(PassiveNetworkSnapshot.Gate gate, Dictionary<Guid, List<Guid>> adjacency,
        Dictionary<Guid, int> consumers, CancellationToken token)
    {
        var reached = new HashSet<int>();
        var seen = new HashSet<Guid>(gate.Outputs.Values);
        var pending = new Queue<Guid>(gate.Outputs.Values);
        while (pending.TryDequeue(out var node))
        {
            token.ThrowIfCancellationRequested();
            if (consumers.TryGetValue(node, out var consumer))
            {
                reached.Add(consumer);
                continue;
            }
            foreach (var next in adjacency.GetValueOrDefault(node) ?? [])
                if (seen.Add(next)) pending.Enqueue(next);
        }
        return reached;
    }
}
