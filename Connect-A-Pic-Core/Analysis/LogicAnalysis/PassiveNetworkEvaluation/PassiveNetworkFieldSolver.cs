using System.Numerics;
using CAP_Core.LightCalculation;

namespace CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

/// <summary>
/// Steady-state fields of the whole linear passive network, including optical feedback
/// (reflections between components, wires and gates). Uses the same exact LU solve of
/// (I − M)·x = b as the main simulation (<see cref="TransitiveSMatrixCalculator"/>), so
/// multiple reflections are summed to all orders instead of being truncated or dropped.
/// A lossless loop exactly on resonance has no steady state and fails explicitly, naming
/// the components and gates of the loop.
/// </summary>
internal static class PassiveNetworkFieldSolver
{
    /// <summary>
    /// Solves for the field on every flow node. <paramref name="incident"/> holds the launched
    /// fields in sqrt(mW). Transfers between <paramref name="observable"/> nodes must not exceed
    /// unit magnitude.
    /// </summary>
    internal static Dictionary<Guid, Complex> Solve(PassiveNetworkTransfers network,
        IReadOnlyDictionary<Guid, Complex> incident, IReadOnlyCollection<Guid> observable, int wavelength,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return incident.Count == 0 ? new()
            : Apply(Prepare(network, incident, observable, wavelength, token), incident, token);
    }

    internal static SMatrix Prepare(PassiveNetworkTransfers network, IReadOnlyDictionary<Guid, Complex> incident,
        IReadOnlyCollection<Guid> observable, int wavelength, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var closure = TransitiveSMatrixCalculator.Compute(SingleHop(network, incident), new TransitiveClosureContext
        {
            SourcePinIds = incident.Keys.ToList(),
            ExternallyObservablePinIds = observable,
            PinOwnerNames = network.OwnerNames,
            PinOwnerInstanceIds = network.OwnerInstances,
            WavelengthNm = wavelength,
        });
        token.ThrowIfCancellationRequested();
        return closure;
    }

    internal static Dictionary<Guid, Complex> Apply(SMatrix closure,
        IReadOnlyDictionary<Guid, Complex> incident, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var fields = incident.ToDictionary(pair => pair.Key, pair => pair.Value);
        foreach (var (source, field) in incident)
        {
            var column = closure.PinReference[source];
            foreach (var (target, row) in closure.PinReference)
            {
                var transfer = closure.SMat[row, column];
                if (transfer != Complex.Zero) fields[target] = fields.GetValueOrDefault(target) + transfer * field;
            }
        }
        token.ThrowIfCancellationRequested();
        return fields;
    }

    private static SMatrix SingleHop(PassiveNetworkTransfers network, IReadOnlyDictionary<Guid, Complex> incident)
    {
        var ids = network.Transfers.Keys.SelectMany(pair => new[] { pair.From, pair.To })
            .Concat(incident.Keys).Distinct().OrderBy(id => id).ToList();
        var singleHop = new SMatrix(ids, new());
        singleHop.SetValues(network.Transfers.ToDictionary(pair => (pair.Key.From, pair.Key.To), pair => pair.Value));
        return singleHop;
    }
}
