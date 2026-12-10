using System.Numerics;
using CAP_Core.LightCalculation;

namespace CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

/// <summary>
/// Steady-state fields of the whole linear passive network, including optical feedback
/// (reflections between components, wires and gates). Uses the same exact LU solve of
/// (I − M)·x = b as the main simulation (<see cref="TransitiveSMatrixCalculator"/>), so
/// multiple reflections are summed to all orders instead of being truncated or dropped.
/// A lossless loop exactly on resonance has no steady state and fails explicitly.
/// </summary>
internal static class PassiveNetworkFieldSolver
{
    /// <summary>
    /// Solves for the field on every flow node. <paramref name="transfers"/> holds single-hop
    /// coefficients keyed (from, to); <paramref name="incident"/> the launched fields in sqrt(mW).
    /// Transfers between <paramref name="observable"/> nodes must not exceed unit magnitude.
    /// </summary>
    internal static Dictionary<Guid, Complex> Solve(IReadOnlyDictionary<(Guid From, Guid To), Complex> transfers,
        IReadOnlyDictionary<Guid, Complex> incident, IReadOnlyCollection<Guid> observable, int wavelength,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var fields = incident.ToDictionary(pair => pair.Key, pair => pair.Value);
        if (incident.Count == 0) return fields;
        var ids = transfers.Keys.SelectMany(pair => new[] { pair.From, pair.To })
            .Concat(incident.Keys).Distinct().OrderBy(id => id).ToList();
        var singleHop = new SMatrix(ids, new());
        singleHop.SetValues(transfers.ToDictionary(pair => (pair.Key.From, pair.Key.To), pair => pair.Value));
        var closure = TransitiveSMatrixCalculator.Compute(singleHop, new TransitiveClosureContext
        {
            SourcePinIds = incident.Keys.ToList(),
            ExternallyObservablePinIds = observable,
            WavelengthNm = wavelength,
        });
        token.ThrowIfCancellationRequested();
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
}
