using System.Collections.Immutable;
using System.Numerics;
using CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;

namespace CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;

/// <summary>Detached physics and ideal lookup inputs for a bounded weakest-point experiment.</summary>
public sealed class PassiveLogicReportSnapshot
{
    internal sealed record GateDefinition(TruthTableSnapshot Table, double Threshold,
        ImmutableDictionary<string, string> Signals);

    internal PassiveNetworkSnapshot Network { get; }
    internal ImmutableDictionary<string, GateDefinition> Gates { get; }

    private PassiveLogicReportSnapshot(PassiveNetworkSnapshot network,
        ImmutableDictionary<string, GateDefinition> gates)
    {
        Network = network;
        Gates = gates;
        PrimarySignals = network.PrimaryInputs.ToImmutableDictionary(pin => pin,
            pin => gates[pin.GateId].Signals.GetValueOrDefault(pin.PinName) ?? $"{pin.GateId}.{pin.PinName}");
    }

    /// <summary>Named signals share bits, but retain independently specified physical launches.</summary>
    public ImmutableDictionary<LogicPinRef, string> PrimarySignals { get; }

    /// <summary>Every physical bias port requires an explicit sourced field.</summary>
    public ImmutableArray<LogicPinRef> BiasInputs => Network.BiasInputs;

    /// <summary>Captures on the document owner without materializing or editing group pins.</summary>
    public static PassiveLogicReportSnapshot Capture(IReadOnlyList<Component> components,
        IReadOnlyList<WaveguideConnection> connections, int wavelengthNm, CancellationToken token = default)
    {
        var network = PassiveNetworkSnapshot.Capture(components, connections, wavelengthNm, token);
        var definitions = ImmutableDictionary.CreateBuilder<string, GateDefinition>();
        void Visit(Component component, string? parent)
        {
            token.ThrowIfCancellationRequested();
            if (component is not ComponentGroup group) return;
            var id = parent == null ? group.GroupName : $"{parent}/{group.GroupName}";
            if (group.TruthTablePinAssignment is not { } roles)
            {
                foreach (var child in group.ChildComponents) Visit(child, id);
                return;
            }
            var signals = (roles.InputSignalNames ?? new()).ToImmutableDictionary();
            if (signals.Any(p => string.IsNullOrWhiteSpace(p.Value) || !roles.InputPinNames.Contains(p.Key)))
                throw new ArgumentException($"Invalid primary signal names on '{id}'.");
            definitions.Add(id, new(TruthTableSnapshot.CaptureForClassification(group, roles.InputPinNames,
                roles.OutputPinNames, roles.BiasPinNames, roles.Threshold, wavelengthNm), roles.Threshold, signals));
        }
        foreach (var component in components) Visit(component, null);
        return new(network, definitions.ToImmutable());
    }

    /// <summary>Enumerates all named-signal combinations only when within the caller's explicit bound.</summary>
    public ImmutableArray<ImmutableDictionary<string, bool>> AllCombinations(int maximumCombinations)
    {
        var signals = PrimarySignals.Values.Distinct().OrderBy(s => s, StringComparer.Ordinal).ToArray();
        var count = BigInteger.One << signals.Length;
        if (maximumCombinations < 1 || count > maximumCombinations)
            throw new ArgumentOutOfRangeException(nameof(maximumCombinations), "Exhaustive coverage exceeds the explicit bound.");
        return Enumerable.Range(0, (int)count).Select(pattern => signals.Select((name, bit) =>
            KeyValuePair.Create(name, (pattern & (1 << bit)) != 0)).ToImmutableDictionary()).ToImmutableArray();
    }

    /// <summary>Copies and validates the bounded experiment before scheduling; exceptions never publish partial reports.</summary>
    public Task<PassiveLogicReport> EvaluateAsync(IReadOnlyList<ImmutableDictionary<string, bool>> combinations,
        IReadOnlyDictionary<LogicPinRef, PassiveLogicLaunch> launches,
        IReadOnlyDictionary<LogicPinRef, ReportValue<Complex>> biases,
        ReportValue<double> referencePowerMilliwatts, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(combinations);
        var vectors = combinations.ToImmutableArray();
        var inputs = launches.ToImmutableDictionary();
        var biasCopy = biases.ToImmutableDictionary();
        Validate(vectors, inputs, biasCopy, referencePowerMilliwatts);
        return Task.Run(() => new PassiveLogicReportEvaluator(this, inputs, biasCopy, referencePowerMilliwatts)
            .EvaluateAsync(vectors, token), token);
    }

    private void Validate(ImmutableArray<ImmutableDictionary<string, bool>> vectors,
        ImmutableDictionary<LogicPinRef, PassiveLogicLaunch> launches,
        ImmutableDictionary<LogicPinRef, ReportValue<Complex>> biases, ReportValue<double> reference)
    {
        CheckSource(reference);
        if (!double.IsFinite(reference.Value) || reference.Value <= 0)
            throw new ArgumentOutOfRangeException(nameof(reference));
        if (!launches.Keys.ToHashSet().SetEquals(PrimarySignals.Keys) || !biases.Keys.ToHashSet().SetEquals(BiasInputs))
            throw new ArgumentException("Supply exactly every primary launch and bias port.");
        foreach (var field in launches.Values.SelectMany(l => new[] { l.Zero, l.One }).Concat(biases.Values))
        {
            CheckSource(field);
            if (!double.IsFinite(field.Value.Magnitude * field.Value.Magnitude))
                throw new ArgumentException("Launch and bias powers must be finite.");
        }
        var names = PrimarySignals.Values.ToHashSet();
        if (vectors.IsEmpty || vectors.Any(v => v == null || !names.SetEquals(v.Keys)))
            throw new ArgumentException("Supply nonempty vectors with exactly the named primary signals.");
        var ordered = names.OrderBy(n => n, StringComparer.Ordinal).ToArray();
        if (vectors.Select(v => string.Concat(ordered.Select(n => v[n] ? '1' : '0'))).Distinct().Count() != vectors.Length)
            throw new ArgumentException("Duplicate input combinations are not coverage.");
    }

    private static void CheckSource<T>(ReportValue<T> value)
    {
        if (value == null || string.IsNullOrWhiteSpace(value.Assumption))
            throw new ArgumentException("Every experiment number requires a stated generic assumption.");
    }
}
