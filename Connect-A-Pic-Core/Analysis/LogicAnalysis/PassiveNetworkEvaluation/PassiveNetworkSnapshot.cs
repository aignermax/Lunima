using System.Collections.Immutable;
using System.Numerics;
using CAP_Core.Analysis.LogicAnalysis.PassiveGateEvaluation;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation;
using CAP_Core.LightCalculation.Snapshots;

namespace CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

/// <summary>
/// Detached passive network. Capture synchronously on the document owner, then evaluate off-thread.
/// Primary fields are per physical gate pin, even when Boolean signal names coincide.
/// Unused intermediate component ports are matched loads; gate biases are always explicit.
/// </summary>
public sealed class PassiveNetworkSnapshot
{
    internal sealed record Gate(string Id, Guid Node, PassiveGateSnapshot Physics,
        ImmutableDictionary<string, Guid> Inputs, ImmutableDictionary<string, Guid> Biases,
        ImmutableDictionary<string, Guid> Outputs);
    internal sealed record Edge(Guid From, Guid To, Complex Transfer);

    private readonly ImmutableArray<Gate> _gates;
    private readonly ImmutableArray<ComponentMatrixSnapshot> _components;
    private readonly ImmutableArray<Edge> _wires;
    private readonly ImmutableDictionary<LogicPinRef, Guid> _inputs, _biases, _outputs;
    private readonly int _wavelength;

    internal PassiveNetworkSnapshot(int wavelength, IEnumerable<Gate> gates,
        IEnumerable<ComponentMatrixSnapshot> components, IEnumerable<Edge> wires, ISet<Guid> wired)
    {
        _wavelength = wavelength;
        _gates = gates.ToImmutableArray();
        _components = components.ToImmutableArray();
        _wires = wires.ToImmutableArray();
        _inputs = Ports(gate => gate.Inputs).Where(pair => !wired.Contains(pair.Value)).ToImmutableDictionary();
        _biases = Ports(gate => gate.Biases).ToImmutableDictionary();
        _outputs = Ports(gate => gate.Outputs).Where(pair => !wired.Contains(pair.Value)).ToImmutableDictionary();
    }

    /// <summary>Independent launch ports; signal names never implicitly split or duplicate power.</summary>
    public ImmutableArray<LogicPinRef> PrimaryInputs => _inputs.Keys.OrderBy(pin => pin.GateId)
        .ThenBy(pin => pin.PinName).ToImmutableArray();

    /// <summary>Every bias must be supplied, including intentionally dark biases.</summary>
    public ImmutableArray<LogicPinRef> BiasInputs => _biases.Keys.OrderBy(pin => pin.GateId)
        .ThenBy(pin => pin.PinName).ToImmutableArray();

    /// <summary>Captures persisted gate roles, actual passive components and connection physics without editing them.</summary>
    public static PassiveNetworkSnapshot Capture(IReadOnlyList<Component> components,
        IReadOnlyList<WaveguideConnection> connections, int wavelengthNm,
        CancellationToken cancellationToken = default) =>
        new PassiveNetworkCapture(wavelengthNm, cancellationToken).Capture(components, connections);

    /// <summary>Copies explicit finite fields before scheduling; cancellation never returns a partial result.</summary>
    public Task<PassiveNetworkResult> EvaluateAsync(IReadOnlyDictionary<LogicPinRef, Complex> primaryFields,
        IReadOnlyDictionary<LogicPinRef, Complex> biasFields, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var fields = CopyFields(primaryFields, _inputs);
        foreach (var pair in CopyFields(biasFields, _biases)) fields.Add(pair.Key, pair.Value);
        return Task.Run(() => Solve(fields, cancellationToken), cancellationToken);
    }

    private PassiveNetworkResult Solve(Dictionary<Guid, Complex> fields, CancellationToken token)
    {
        var edges = _wires.ToList();
        var nodes = new HashSet<Guid>();
        foreach (var component in _components)
        {
            token.ThrowIfCancellationRequested();
            var matrices = component.Rebuild();
            foreach (var matrix in matrices.Values)
            {
                PassiveGateValidation.ValidateLinear(matrix);
                matrix.EvaluateParameterOnlyConnections();
                matrix.NonLinearConnections.Clear();
                PassiveGateValidation.ValidateMatrix(matrix, token);
            }
            var sample = OpticalCircuitSnapshot.SampleComponents([matrices], _wavelength).Single();
            PassiveGateValidation.ValidateMatrix(sample, token);
            AddTransfers(sample, nodes, edges);
        }
        foreach (var gate in _gates)
        {
            AddTransfers(gate.Physics.BuildValidatedMatrix(token), nodes, edges);
            nodes.Add(gate.Node);
            // Logical dependencies remain ordered even when an optical transfer is zero.
            edges.AddRange(gate.Inputs.Values.Concat(gate.Biases.Values).Select(id => new Edge(id, gate.Node, 0)));
            edges.AddRange(gate.Outputs.Values.Select(id => new Edge(gate.Node, id, 0)));
        }
        nodes.UnionWith(edges.SelectMany(edge => new[] { edge.From, edge.To }));
        var outgoing = nodes.ToDictionary(id => id, _ => new List<Edge>());
        var incoming = nodes.ToDictionary(id => id, _ => 0);
        foreach (var edge in edges) { outgoing[edge.From].Add(edge); incoming[edge.To]++; }
        var order = TopologicalOrder(outgoing, incoming, token);
        var gates = _gates.ToDictionary(gate => gate.Node);
        foreach (var node in order)
        {
            token.ThrowIfCancellationRequested();
            foreach (var edge in outgoing[node])
                fields[edge.To] = fields.GetValueOrDefault(edge.To) + fields.GetValueOrDefault(node) * edge.Transfer;
        }
        var results = ImmutableArray.CreateBuilder<PassiveNetworkGateResult>();
        foreach (var node in order.Where(gates.ContainsKey))
        {
            token.ThrowIfCancellationRequested();
            var gate = gates[node];
            results.Add(new(gate.Id, Measures(ReadFields(gate.Inputs, fields)),
                Measures(ReadFields(gate.Biases, fields)), Measures(ReadFields(gate.Outputs, fields))));
        }
        token.ThrowIfCancellationRequested();
        return new(_wavelength, results.ToImmutable(),
            _outputs.ToImmutableDictionary(pair => pair.Key, pair => Measure(fields.GetValueOrDefault(pair.Value))));
    }

    private static void AddTransfers(SMatrix matrix, HashSet<Guid> nodes, List<Edge> edges)
    {
        var ids = matrix.PinReference.ToDictionary(pair => pair.Value, pair => pair.Key);
        nodes.UnionWith(ids.Values);
        foreach (var (row, column, value) in matrix.SMat.EnumerateIndexed(MathNet.Numerics.LinearAlgebra.Zeros.AllowSkip))
            if (value != Complex.Zero) edges.Add(new(ids[column], ids[row], value));
    }

    private static List<Guid> TopologicalOrder(Dictionary<Guid, List<Edge>> outgoing,
        Dictionary<Guid, int> incoming, CancellationToken token)
    {
        var ready = new Queue<Guid>(incoming.Where(pair => pair.Value == 0).Select(pair => pair.Key));
        var order = new List<Guid>(incoming.Count);
        while (ready.TryDequeue(out var node))
        {
            token.ThrowIfCancellationRequested();
            order.Add(node);
            foreach (var edge in outgoing[node]) if (--incoming[edge.To] == 0) ready.Enqueue(edge.To);
        }
        if (order.Count != incoming.Count)
            throw new NotSupportedException("Combinational cycles/optical feedback are unsupported; use a feed-forward network.");
        return order;
    }

    private IEnumerable<KeyValuePair<LogicPinRef, Guid>> Ports(Func<Gate, ImmutableDictionary<string, Guid>> select) =>
        _gates.SelectMany(gate => select(gate).Select(pin => new KeyValuePair<LogicPinRef, Guid>(new(gate.Id, pin.Key), pin.Value)));

    private static Dictionary<Guid, Complex> CopyFields(IReadOnlyDictionary<LogicPinRef, Complex> fields,
        ImmutableDictionary<LogicPinRef, Guid> ports)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (fields.Count != ports.Count || fields.Keys.Except(ports.Keys).Any())
            throw new ArgumentException("Supply exactly the declared primary fields and every explicit bias, by gate/pin.");
        return ports.ToDictionary(pair => pair.Value, pair => Measure(fields[pair.Key]).Field);
    }

    private static Dictionary<string, Complex> ReadFields(ImmutableDictionary<string, Guid> ports,
        Dictionary<Guid, Complex> fields) => ports.ToDictionary(pair => pair.Key, pair => fields.GetValueOrDefault(pair.Value));

    private static ImmutableDictionary<string, PassiveGateOutput> Measures(Dictionary<string, Complex> fields) =>
        fields.ToImmutableDictionary(pair => pair.Key, pair => Measure(pair.Value));

    private static PassiveGateOutput Measure(Complex field)
    {
        var power = field.Magnitude * field.Magnitude;
        if (!double.IsFinite(power)) throw new ArgumentException("Non-finite field or power in passive network.");
        return new(field, power);
    }
}
