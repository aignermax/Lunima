using System.Collections.Immutable;
using System.Numerics;
using CAP_Core.Analysis.LogicAnalysis.PassiveGateEvaluation;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation.BendLoss;
using CAP_Core.LightCalculation.Snapshots;
using static CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation.PassiveNetworkSnapshot;

namespace CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

/// <summary>
/// One-shot capture of a passive logic network on the design's owning thread. Walks the
/// component tree (groups with persisted logic roles become gates, other leaves become
/// intermediate components), freezes model definitions and wire coefficients at the requested
/// wavelength, and rejects unsupported topology up front. Never materializes pins, reroutes or
/// edits matrices; the resulting <see cref="Topology"/> owns only private copies.
/// </summary>
internal sealed class PassiveNetworkCapture(int wavelength, CancellationToken token)
{
    private readonly List<Gate> _gates = new();
    private readonly List<Intermediate> _components = new();
    private readonly List<Owner> _owners = new();
    private readonly List<Edge> _wires = new();
    private readonly List<FrozenWaveguidePath> _paths = new();
    private readonly Dictionary<PhysicalPin, PhysicalPin> _aliases = new();
    private readonly HashSet<Guid> _flows = new(), _biases = new(), _wired = new();
    private readonly HashSet<Guid> _connectedPins = new();
    private readonly HashSet<(Guid, Guid)> _reflections = new();
    private readonly Dictionary<Guid, string> _neighbors = new();

    internal PassiveNetworkSnapshot Capture(IReadOnlyList<Component> components,
        IReadOnlyList<WaveguideConnection> connections)
    {
        ArgumentNullException.ThrowIfNull(components);
        ArgumentNullException.ThrowIfNull(connections);
        token.ThrowIfCancellationRequested();
        if (wavelength <= 0) throw new ArgumentOutOfRangeException(nameof(wavelength));
        foreach (var component in components) Visit(component, null);
        if (_gates.Count == 0) throw new ArgumentException("No group has persisted logic pin roles.");
        if (_gates.Select(gate => gate.Id).Distinct().Count() != _gates.Count)
            throw new ArgumentException("Logic gate paths must be unique.");
        foreach (var wire in connections) CaptureConnection(wire);
        foreach (var path in _paths) CapturePath(path);
        token.ThrowIfCancellationRequested();
        return new(new Topology(wavelength, _gates.ToImmutableArray(), _components.ToImmutableArray(),
            _owners.ToImmutableArray(), _wires.ToImmutableArray(), _wired.ToImmutableHashSet(),
            _reflections.ToImmutableHashSet(), _neighbors.ToImmutableDictionary()));
    }

    private void CaptureConnection(WaveguideConnection wire)
    {
        token.ThrowIfCancellationRequested();
        if (wire.IsElectrical || wire.HasImportedEndpointMismatch)
            throw new NotSupportedException("Electrical and mismatched-endpoint connections are unsupported.");
        var loss = ConnectionLossCalculator.Compute(wire.RoutedPath, wire.BendLoss,
            wire.DispersionModel?.LossDbPerCmAt(wavelength) ?? wire.PropagationLossDbPerCm,
            wire.ExcessBendLossDbPer90Deg);
        AddWire(wire.StartPin, wire.EndPin, OpticalConnectionSnapshot.Capture(wire, coherent: true), loss);
    }

    private void CapturePath(FrozenWaveguidePath path)
    {
        token.ThrowIfCancellationRequested();
        var dispersion = path.DispersionModel ?? path.StartPin?.ParentComponent?.WaveguideDispersion
            ?? path.EndPin?.ParentComponent?.WaveguideDispersion;
        var loss = ConnectionLossCalculator.Compute(path.Path, path.ResolveBendLoss(),
            dispersion?.LossDbPerCmAt(wavelength) ?? path.PropagationLossDbPerCm, path.ExcessBendLossDbPer90Deg);
        AddWire(path.StartPin, path.EndPin, OpticalConnectionSnapshot.Capture(path, coherent: true), loss);
    }

    private void Visit(Component component, string? parent)
    {
        token.ThrowIfCancellationRequested();
        if (component is not ComponentGroup group)
        {
            VisitComponent(component);
            return;
        }
        var id = parent == null ? group.GroupName : $"{parent}/{group.GroupName}";
        foreach (var pin in group.PhysicalPins)
            if (group.ExternalPins.SingleOrDefault(external => external.Name == pin.Name)?.InternalPin is { } target)
                _aliases.Add(pin, target);
        if (group.TruthTablePinAssignment is { } roles)
        {
            VisitGate(group, id, roles);
            return;
        }
        _paths.AddRange(group.InternalPaths);
        foreach (var child in group.ChildComponents) Visit(child, id);
    }

    private void VisitGate(ComponentGroup group, string id, TruthTablePinAssignment roles)
    {
        RegisterInternalWires(group);
        var physics = PassiveGateSnapshot.CaptureWithMatchedUnusedPorts(group, roles.InputPinNames,
            roles.OutputPinNames, roles.BiasPinNames, wavelength, token);
        var biases = Ports(group, roles.BiasPinNames, output: false);
        _gates.Add(new(id, group.Id, physics, Ports(group, roles.InputPinNames, output: false), biases,
            Ports(group, roles.OutputPinNames, output: true)));
        var names = roles.InputPinNames.Concat(roles.BiasPinNames).Concat(roles.OutputPinNames).ToArray();
        foreach (var flow in Ports(group, names, output: false).Values.Concat(Ports(group, names, output: true).Values))
            if (!_flows.Add(flow)) throw new ArgumentException("Gate boundaries alias an optical port.");
        _biases.UnionWith(biases.Values);
    }

    private void VisitComponent(Component component)
    {
        if (component.SimulationModelStatus == "geometry-only" || component.WaveLengthToSMatrixMap.Count == 0)
            throw new InvalidDataException($"Component '{component.Name}' needs a passive simulation model.");
        foreach (var matrix in component.WaveLengthToSMatrixMap.Values) PassiveGateValidation.ValidateLinear(matrix);
        foreach (var pin in component.PhysicalPins)
        {
            if (pin.LogicalPin is not { MatterType: MatterType.Light } logical)
                throw new NotSupportedException("Only optical component ports are supported.");
            foreach (var matrix in component.WaveLengthToSMatrixMap.Values)
                if (!matrix.PinReference.ContainsKey(logical.IDInFlow) || !matrix.PinReference.ContainsKey(logical.IDOutFlow))
                    throw new InvalidDataException("Component ports are missing from its simulation matrix.");
            if (!_flows.Add(logical.IDInFlow) || !_flows.Add(logical.IDOutFlow))
                throw new ArgumentException("Components share optical flow identities.");
            // A same-port reflection is physics, never a logic signal path.
            _reflections.Add((logical.IDInFlow, logical.IDOutFlow));
        }
        _components.Add(new(ComponentMatrixSnapshot.Capture(component), PassiveComponentSignalPaths.Capture(component)));
        _owners.Add(new(component.Identifier, component.Id));
    }

    private static ImmutableDictionary<string, Guid> Ports(ComponentGroup group, IEnumerable<string> names, bool output) =>
        names.ToImmutableDictionary(name => name, name =>
        {
            var pin = group.ExternalPins.Single(pin => pin.Name == name).InternalPin!.LogicalPin!;
            return output ? pin.IDOutFlow : pin.IDInFlow;
        });

    private PhysicalPin Resolve(PhysicalPin? pin)
    {
        if (pin == null) throw new ArgumentException("A network wire has a missing endpoint.");
        var seen = new HashSet<PhysicalPin>();
        while (_aliases.TryGetValue(pin, out var target))
        {
            if (!seen.Add(pin)) throw new ArgumentException("Cyclic group pin aliases.");
            pin = target;
        }
        return pin;
    }

    private void RegisterInternalWires(ComponentGroup group)
    {
        foreach (var path in group.InternalPaths)
        {
            token.ThrowIfCancellationRequested();
            RegisterConnectedPin(path.StartPin);
            RegisterConnectedPin(path.EndPin);
        }
        foreach (var nested in group.ChildComponents.OfType<ComponentGroup>()) RegisterInternalWires(nested);
    }

    private void RegisterConnectedPin(PhysicalPin? pin)
    {
        if (pin?.LogicalPin == null) throw new ArgumentException("A network wire has a missing endpoint.");
        if (!_connectedPins.Add(pin.LogicalPin.IDInFlow))
            throw new NotSupportedException("Direct fan-out/multiple wires on one pin are unsupported; use a real splitter.");
    }

    private void AddWire(PhysicalPin? startPin, PhysicalPin? endPin,
        OpticalConnectionSnapshot? snapshot, ConnectionLossBreakdown loss)
    {
        var startPort = Resolve(startPin);
        var endPort = Resolve(endPin);
        var start = startPort.LogicalPin!;
        var end = endPort.LogicalPin!;
        if (snapshot == null || start == null || end == null)
            throw new ArgumentException("A network wire has no optical endpoints.");
        RegisterConnectedPin(startPort);
        RegisterConnectedPin(endPort);
        if (_biases.Contains(start.IDInFlow) || _biases.Contains(end.IDInFlow))
            throw new NotSupportedException("Bias pins must be explicitly driven, not wired.");
        var transfers = new Dictionary<(Guid, Guid), Complex>();
        var amplitude = snapshot.Facet == null ? loss.AmplitudeTransmission : Complex.One;
        (snapshot with { Amplitude = amplitude }).AddTransfers(transfers, wavelength);
        var transfer = transfers[(snapshot.ForwardFrom, snapshot.ForwardTo)];
        if (!double.IsFinite(transfer.Magnitude) || transfer.Magnitude > 1)
            throw new InvalidDataException("Non-finite or active wire transfer.");
        var kind = snapshot.Facet == null ? "wire loss" : "chiplet link loss";
        var lossDb = -20 * Math.Log10(snapshot.Facet?.FieldFactor(wavelength) ?? amplitude.Magnitude);
        var description = $"{LogicPinTracer.DescribePin(startPort)} -> {LogicPinTracer.DescribePin(endPort)}";
        var forward = AddDirection(start.IDOutFlow, end.IDInFlow, transfer, kind, lossDb, description);
        var reverse = AddDirection(end.IDOutFlow, start.IDInFlow, transfer, kind, lossDb, description);
        if (!forward || !reverse)
            throw new ArgumentException("Wire does not connect supported output/input ports of this network.");
        _neighbors[end.IDInFlow] = LogicPinTracer.DescribePin(startPort);
        _neighbors[start.IDInFlow] = LogicPinTracer.DescribePin(endPort);
    }

    private bool AddDirection(Guid from, Guid to, Complex transfer, string kind, double lossDb, string description)
    {
        if (!_flows.Contains(from) || !_flows.Contains(to)) return false;
        _wires.Add(new(from, to, transfer, kind, lossDb, description));
        _wired.Add(from);
        _wired.Add(to);
        return true;
    }
}
