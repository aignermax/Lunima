using System.Collections.Immutable;
using System.Numerics;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation;
using CAP_Core.LightCalculation.Snapshots;

namespace CAP_Core.Analysis.LogicAnalysis.PassiveGateEvaluation;

/// <summary>
/// Detached, isolated linear passive gate with matched external terminations. All fields share
/// one coherent phase reference; |field| squared is power in mW. Internal route phase is retained.
/// Capture on the design's owning thread. Solves use only private data on the thread pool.
/// Passing outputs to another snapshot is valid only for a matched feed-forward control,
/// not a solution of a reflective network. No bits or unit-powered biases are inferred.
/// </summary>
public sealed class PassiveGateSnapshot
{
    private readonly record struct Port(string Name, Guid In, Guid Out);
    private readonly string _name;
    private readonly int _wavelength;
    private readonly ImmutableArray<Port> _inputs, _biases, _outputs;
    private readonly OpticalCircuitSnapshot _circuit;
    private readonly ImmutableArray<Guid> _inactiveFlows;

    private PassiveGateSnapshot(ComponentGroup group, int wavelength, ImmutableArray<Port> inputs,
        ImmutableArray<Port> biases, ImmutableArray<Port> outputs, OpticalCircuitSnapshot circuit)
    {
        _name = group.GroupName;
        _wavelength = wavelength;
        _inputs = inputs;
        _biases = biases;
        _outputs = outputs;
        _circuit = circuit;
        _inactiveFlows = group.GetAllComponentsRecursive().Where(child => child is not ComponentGroup)
            .SelectMany(child => child.PhysicalPins).Where(pin => pin.LogicalPin!.MatterType == MatterType.Electricity)
            .SelectMany(pin => new[] { pin.LogicalPin!.IDInFlow, pin.LogicalPin.IDOutFlow }).ToImmutableArray();
    }

    /// <summary>
    /// Captures without materializing group pins or changing live matrices. Every exposed pin
    /// must have exactly one role; other unexposed ports have zero incident field (matched loads).
    /// Field-dependent models, registers, malformed boundaries and paths are unsupported.
    /// </summary>
    public static PassiveGateSnapshot Capture(ComponentGroup group, IReadOnlyList<string> inputs,
        IReadOnlyList<string> outputs, IReadOnlyList<string> biases, int wavelengthNm,
        CancellationToken cancellationToken = default) =>
        CaptureCore(group, inputs, outputs, biases, wavelengthNm, true, cancellationToken);

    internal static PassiveGateSnapshot CaptureWithMatchedUnusedPorts(ComponentGroup group,
        IReadOnlyList<string> inputs, IReadOnlyList<string> outputs, IReadOnlyList<string> biases,
        int wavelengthNm, CancellationToken token) =>
        CaptureCore(group, inputs, outputs, biases, wavelengthNm, false, token);

    private static PassiveGateSnapshot CaptureCore(ComponentGroup group, IReadOnlyList<string> inputs,
        IReadOnlyList<string> outputs, IReadOnlyList<string> biases, int wavelengthNm,
        bool requireEveryPort, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(outputs);
        ArgumentNullException.ThrowIfNull(biases);
        cancellationToken.ThrowIfCancellationRequested();
        if (wavelengthNm <= 0) throw new ArgumentOutOfRangeException(nameof(wavelengthNm));
        var names = inputs.Concat(outputs).Concat(biases).ToArray();
        if (inputs.Count == 0 || outputs.Count == 0 || names.Any(string.IsNullOrWhiteSpace)
            || names.Distinct(StringComparer.Ordinal).Count() != names.Length
            || names.Except(group.ExternalPins.Select(pin => pin.Name), StringComparer.Ordinal).Any()
            || (requireEveryPort && names.Length != group.ExternalPins.Count))
            throw new ArgumentException("Assign every external pin exactly once, with at least one input and output.");
        PassiveGateValidation.ValidateGroup(group, cancellationToken);
        var inputPorts = Resolve(group, inputs);
        var biasPorts = Resolve(group, biases);
        var outputPorts = Resolve(group, outputs);
        var ports = Resolve(group, group.ExternalPins.Select(pin => pin.Name).ToArray());
        if (ports.SelectMany(port => new[] { port.In, port.Out }).Distinct().Count() != ports.Length * 2)
            throw new ArgumentException("External pins must refer to distinct optical ports.");
        var circuit = OpticalCircuitSnapshot.CaptureIsolatedGroup(group,
            inputPorts.Concat(biasPorts).Select(port => port.In).ToImmutableArray(), coherent: true);
        cancellationToken.ThrowIfCancellationRequested();
        return new(group, wavelengthNm, inputPorts, biasPorts, outputPorts, circuit);
    }

    /// <summary>Evaluates explicit finite inputs and biases in sqrt(mW), preserving phase and raw power.</summary>
    public Task<PassiveGateResult> EvaluateAsync(IReadOnlyDictionary<string, Complex> inputFields,
        IReadOnlyDictionary<string, Complex> biasFields, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var inputs = CopyFields(inputFields, _inputs);
        var biases = CopyFields(biasFields, _biases);
        return Task.Run(() => SolveAsync(inputs, biases, cancellationToken), cancellationToken);
    }

    private async Task<PassiveGateResult> SolveAsync(ImmutableArray<Complex> inputs,
        ImmutableArray<Complex> biases, CancellationToken token)
    {
        var system = BuildValidatedMatrix(token);
        var incident = MathNet.Numerics.LinearAlgebra.Vector<Complex>.Build.Dense(system.SMat.RowCount);
        Drive(_inputs, inputs, system, incident);
        Drive(_biases, biases, system, incident);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        // Acyclic flow graphs terminate after at most N edges. Zero epsilon avoids truncating low fields.
        var fields = await system.CalcFieldAtPinsAfterStepsAsync(incident, system.SMat.RowCount + 1,
            stop, convergenceEpsilon: 0).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var result = _outputs.ToImmutableDictionary(port => port.Name, port =>
        {
            var field = fields[port.Out];
            var power = field.Magnitude * field.Magnitude;
            if (!double.IsFinite(power)) throw new InvalidOperationException("Non-finite output power.");
            return new PassiveGateOutput(field, power);
        });
        token.ThrowIfCancellationRequested();
        return new(_name, _wavelength, result);
    }

    internal SMatrix BuildValidatedMatrix(CancellationToken token, bool requireFeedForward = true)
    {
        var components = _circuit.RebuildComponents(token);
        foreach (var matrix in components.SelectMany(component => component.Values))
        {
            token.ThrowIfCancellationRequested();
            PassiveGateValidation.ValidateLinear(matrix);
            PassiveGateValidation.ValidateInactivePorts(matrix, _inactiveFlows);
            matrix.EvaluateParameterOnlyConnections();
            matrix.NonLinearConnections.Clear();
            // Interpolation normalizes gain, so validate the evaluated wavelength stops first.
            PassiveGateValidation.ValidateMatrix(matrix, token, requireFeedForward);
        }
        var system = _circuit.BuildMatrix(components, _wavelength);
        PassiveGateValidation.ValidateInactivePorts(system, _inactiveFlows);
        PassiveGateValidation.ValidateMatrix(system, token, requireFeedForward);
        foreach (var port in _inputs.Concat(_biases))
            if (!system.PinReference.TryGetValue(port.In, out var index)
                || system.SMat.Row(index).Any(value => value != Complex.Zero))
                throw new ArgumentException($"Input '{port.Name}' is not an isolated external port.");
        foreach (var port in _outputs)
            if (!system.PinReference.TryGetValue(port.Out, out var index)
                || system.SMat.Column(index).Any(value => value != Complex.Zero))
                throw new ArgumentException($"Output '{port.Name}' is not an isolated external port.");
        return system;
    }

    private static void Drive(ImmutableArray<Port> ports, ImmutableArray<Complex> fields, SMatrix matrix,
        MathNet.Numerics.LinearAlgebra.Vector<Complex> incident)
    {
        for (var i = 0; i < ports.Length; i++)
        {
            incident[matrix.PinReference[ports[i].In]] = fields[i];
        }
    }

    private static ImmutableArray<Complex> CopyFields(IReadOnlyDictionary<string, Complex> fields,
        ImmutableArray<Port> ports)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (fields.Count != ports.Length || fields.Keys.Except(ports.Select(port => port.Name), StringComparer.Ordinal).Any())
            throw new ArgumentException("Supply exactly the declared fields, including every bias.");
        return ports.Select(port =>
        {
            if (!fields.TryGetValue(port.Name, out var field) || !double.IsFinite(field.Real)
                || !double.IsFinite(field.Imaginary) || !double.IsFinite(field.Magnitude * field.Magnitude))
                throw new ArgumentException($"Missing or non-finite field/power for '{port.Name}'.");
            return field;
        }).ToImmutableArray();
    }

    private static ImmutableArray<Port> Resolve(ComponentGroup group, IReadOnlyList<string> names) =>
        names.Select(name =>
        {
            var pin = group.ExternalPins.Single(pin => pin.Name == name).InternalPin?.LogicalPin
                ?? throw new ArgumentException($"External pin '{name}' has no optical endpoint.");
            return new Port(name, pin.IDInFlow, pin.IDOutFlow);
        }).ToImmutableArray();
}
