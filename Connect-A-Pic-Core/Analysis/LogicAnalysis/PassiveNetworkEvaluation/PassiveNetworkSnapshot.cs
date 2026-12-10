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
    internal sealed record Gate(string Id, PassiveGateSnapshot Physics,
        ImmutableDictionary<string, Guid> Inputs, ImmutableDictionary<string, Guid> Biases,
        ImmutableDictionary<string, Guid> Outputs);
    internal sealed record Edge(Guid From, Guid To, Complex Transfer);

    private readonly ImmutableArray<Gate> _gates;
    private readonly ImmutableArray<ComponentMatrixSnapshot> _components;
    private readonly ImmutableArray<Edge> _wires;
    private readonly ImmutableDictionary<LogicPinRef, Guid> _inputs, _biases, _outputs;
    private readonly ImmutableHashSet<(Guid, Guid)> _nonLogical;
    private readonly int _wavelength;

    internal PassiveNetworkSnapshot(int wavelength, IEnumerable<Gate> gates,
        IEnumerable<ComponentMatrixSnapshot> components, IEnumerable<Edge> wires, ISet<Guid> wired,
        IEnumerable<(Guid InFlow, Guid OutFlow)> nonLogicalTransfers)
    {
        _wavelength = wavelength;
        _nonLogical = nonLogicalTransfers.ToImmutableHashSet();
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

    private PassiveNetworkResult Solve(Dictionary<Guid, Complex> incident, CancellationToken token)
    {
        var transfers = new Dictionary<(Guid From, Guid To), Complex>();
        var logical = _wires.ToList();
        foreach (var wire in _wires) Add(transfers, wire);
        foreach (var component in _components)
        {
            token.ThrowIfCancellationRequested();
            var matrices = component.Rebuild();
            foreach (var matrix in matrices.Values)
            {
                PassiveGateValidation.ValidateLinear(matrix);
                matrix.EvaluateParameterOnlyConnections();
                matrix.NonLinearConnections.Clear();
                PassiveGateValidation.ValidateMatrix(matrix, token, requireFeedForward: false);
            }
            var sample = OpticalCircuitSnapshot.SampleComponents([matrices], _wavelength).Single();
            PassiveGateValidation.ValidateMatrix(sample, token, requireFeedForward: false);
            foreach (var edge in Edges(sample))
            {
                Add(transfers, edge);
                if (!_nonLogical.Contains((edge.From, edge.To))) logical.Add(edge);
            }
        }
        // Gate internals are solved exactly but never count as logic wiring between gates.
        foreach (var gate in _gates)
            foreach (var edge in Edges(gate.Physics.BuildValidatedMatrix(token, requireFeedForward: false)))
                Add(transfers, edge);
        // The logical order is validated before any field is solved or published.
        var order = PassiveNetworkLogicOrder.Sort(_gates, logical, token);
        var observable = incident.Keys.Concat(_outputs.Values).ToList();
        var fields = PassiveNetworkFieldSolver.Solve(transfers, incident, observable, _wavelength, token);
        var results = ImmutableArray.CreateBuilder<PassiveNetworkGateResult>();
        foreach (var gate in order)
        {
            token.ThrowIfCancellationRequested();
            results.Add(new(gate.Id, Measures(ReadFields(gate.Inputs, fields)),
                Measures(ReadFields(gate.Biases, fields)), Measures(ReadFields(gate.Outputs, fields))));
        }
        token.ThrowIfCancellationRequested();
        return new(_wavelength, results.ToImmutable(),
            _outputs.ToImmutableDictionary(pair => pair.Key, pair => Measure(fields.GetValueOrDefault(pair.Value))));
    }

    private static void Add(Dictionary<(Guid From, Guid To), Complex> transfers, Edge edge) =>
        transfers[(edge.From, edge.To)] = transfers.GetValueOrDefault((edge.From, edge.To)) + edge.Transfer;

    private static IEnumerable<Edge> Edges(SMatrix matrix)
    {
        var ids = matrix.PinReference.ToDictionary(pair => pair.Value, pair => pair.Key);
        foreach (var (row, column, value) in matrix.SMat.EnumerateIndexed(MathNet.Numerics.LinearAlgebra.Zeros.AllowSkip))
            if (value != Complex.Zero) yield return new(ids[column], ids[row], value);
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
