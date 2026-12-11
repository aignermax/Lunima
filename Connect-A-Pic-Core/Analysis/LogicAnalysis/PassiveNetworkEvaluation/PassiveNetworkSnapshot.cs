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
/// Optical feedback is solved exactly; the logic between gates must be feed-forward.
/// </summary>
public sealed class PassiveNetworkSnapshot
{
    internal sealed record Gate(string Id, Guid Instance, PassiveGateSnapshot Physics,
        ImmutableDictionary<string, Guid> Inputs, ImmutableDictionary<string, Guid> Biases,
        ImmutableDictionary<string, Guid> Outputs);
    internal sealed record Edge(Guid From, Guid To, Complex Transfer,
        string? LossKind = null, double LossDb = 0, string? Description = null);
    internal sealed record Owner(string Name, Guid Instance);
    internal sealed record Intermediate(ComponentMatrixSnapshot Physics, ImmutableHashSet<(Guid, Guid)>? CrossingPaths);

    /// <summary>Everything captured on the owning thread; immutable and safe to share across solves.</summary>
    internal sealed record Topology(int Wavelength, ImmutableArray<Gate> Gates,
        ImmutableArray<Intermediate> Components, ImmutableArray<Owner> ComponentOwners,
        ImmutableArray<Edge> Wires, ImmutableHashSet<Guid> Wired, ImmutableHashSet<(Guid, Guid)> Reflections,
        ImmutableDictionary<Guid, string> WireNeighbors);

    private readonly Topology _topology;
    internal Topology CapturedTopology => _topology;
    private readonly ImmutableDictionary<LogicPinRef, Guid> _inputs, _biases, _outputs;

    internal PassiveNetworkSnapshot(Topology topology)
    {
        _topology = topology;
        _inputs = Ports(gate => gate.Inputs).Where(pair => !topology.Wired.Contains(pair.Value)).ToImmutableDictionary();
        _biases = Ports(gate => gate.Biases).ToImmutableDictionary();
        _outputs = Ports(gate => gate.Outputs).Where(pair => !topology.Wired.Contains(pair.Value)).ToImmutableDictionary();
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

    private PassiveNetworkResult Solve(Dictionary<Guid, Complex> incident, CancellationToken token)
    {
        var network = PassiveNetworkTransfers.Build(_topology, token);
        // The logical order is validated before any field is solved or published.
        var order = PassiveNetworkLogicOrder.Sort(_topology.Gates, network, WiredInputs(), token);
        var observable = incident.Keys.Concat(_outputs.Values).ToList();
        var fields = PassiveNetworkFieldSolver.Solve(network, incident, observable, _topology.Wavelength, token);
        return Publish(order, fields, token);
    }

    internal PreparedEvaluation Prepare(CancellationToken token)
    {
        var network = PassiveNetworkTransfers.Build(_topology, token);
        var order = PassiveNetworkLogicOrder.Sort(_topology.Gates, network, WiredInputs(), token);
        var sources = _inputs.Values.Concat(_biases.Values).ToDictionary(id => id, _ => Complex.Zero);
        var observable = sources.Keys.Concat(_outputs.Values).ToArray();
        var closure = PassiveNetworkFieldSolver.Prepare(network, sources, observable, _topology.Wavelength, token);
        return new(this, order, closure);
    }

    /// <summary>One private exact closure reused across explicit launches of the same captured network.</summary>
    internal sealed class PreparedEvaluation(PassiveNetworkSnapshot owner, IReadOnlyList<Gate> order, SMatrix closure)
    {
        internal PassiveNetworkResult Evaluate(IReadOnlyDictionary<LogicPinRef, Complex> primaryFields,
            IReadOnlyDictionary<LogicPinRef, Complex> biasFields, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var incident = CopyFields(primaryFields, owner._inputs);
            foreach (var pair in CopyFields(biasFields, owner._biases)) incident.Add(pair.Key, pair.Value);
            return owner.Publish(order, PassiveNetworkFieldSolver.Apply(closure, incident, token), token);
        }
    }

    private PassiveNetworkResult Publish(IEnumerable<Gate> order, Dictionary<Guid, Complex> fields,
        CancellationToken token)
    {
        var results = ImmutableArray.CreateBuilder<PassiveNetworkGateResult>();
        foreach (var gate in order)
        {
            token.ThrowIfCancellationRequested();
            results.Add(new(gate.Id, Measures(ReadFields(gate.Inputs, fields)),
                Measures(ReadFields(gate.Biases, fields)), Measures(ReadFields(gate.Outputs, fields))));
        }
        token.ThrowIfCancellationRequested();
        return new(_topology.Wavelength, results.ToImmutable(),
            _outputs.ToImmutableDictionary(pair => pair.Key, pair => Measure(fields.GetValueOrDefault(pair.Value))));
    }

    /// <summary>Wired gate inputs, keyed by in-flow, described as "gate.pin" and the pin the wire reaches.</summary>
    private Dictionary<Guid, (string Pin, string Neighbor)> WiredInputs() =>
        Ports(gate => gate.Inputs).Where(pair => _topology.Wired.Contains(pair.Value)).ToDictionary(
            pair => pair.Value,
            pair => ($"{pair.Key.GateId}.{pair.Key.PinName}", _topology.WireNeighbors.GetValueOrDefault(pair.Value, "?")));

    private IEnumerable<KeyValuePair<LogicPinRef, Guid>> Ports(Func<Gate, ImmutableDictionary<string, Guid>> select) =>
        _topology.Gates.SelectMany(gate => select(gate)
            .Select(pin => new KeyValuePair<LogicPinRef, Guid>(new(gate.Id, pin.Key), pin.Value)));

    private static Dictionary<Guid, Complex> CopyFields(IReadOnlyDictionary<LogicPinRef, Complex> fields,
        ImmutableDictionary<LogicPinRef, Guid> ports)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (fields.Count != ports.Count || fields.Keys.Except(ports.Keys).Any())
            throw new ArgumentException("Supply exactly the declared primary fields and every explicit bias, by gate/pin.");
        return ports.ToDictionary(pair => pair.Value, pair => Measure(fields[pair.Key]).Field);
    }

    private static Dictionary<string, Complex> ReadFields(ImmutableDictionary<string, Guid> ports,
        Dictionary<Guid, Complex> fields) =>
        ports.ToDictionary(pair => pair.Key, pair => fields.GetValueOrDefault(pair.Value));

    private static ImmutableDictionary<string, PassiveGateOutput> Measures(Dictionary<string, Complex> fields) =>
        fields.ToImmutableDictionary(pair => pair.Key, pair => Measure(pair.Value));

    private static PassiveGateOutput Measure(Complex field)
    {
        var power = field.Magnitude * field.Magnitude;
        if (!double.IsFinite(power)) throw new ArgumentException("Non-finite field or power in passive network.");
        return new(field, power);
    }
}
