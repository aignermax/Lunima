using System.Numerics;
using CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

namespace CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;

/// <summary>Loss attribution only for a single scalar path, never a coherent sum or feedback loop.</summary>
internal sealed class PassiveLogicPathEvidence
{
    private const double RelativePowerIdentityTolerance = 1e-10;
    private readonly Dictionary<Guid, List<(Guid From, Complex Transfer)>> _incoming;
    private readonly Dictionary<(Guid, Guid), string> _kinds;
    private readonly Dictionary<LogicPinRef, Guid> _outputs;
    private readonly Dictionary<Guid, LogicPinRef> _inputs;

    internal PassiveLogicPathEvidence(PassiveNetworkSnapshot.Topology topology, PassiveNetworkTransfers transfers)
    {
        _incoming = transfers.Transfers.Where(p => p.Value != Complex.Zero).GroupBy(p => p.Key.To)
            .ToDictionary(g => g.Key, g => g.Select(p => (p.Key.From, p.Value)).ToList());
        _kinds = topology.Wires.ToDictionary(w => (w.From, w.To), w => w.LossKind!);
        foreach (var branch in transfers.LogicEdges.Where(e => !_kinds.ContainsKey((e.From, e.To)))
                     .GroupBy(e => e.From).Where(g => g.Count() > 1).SelectMany(g => g))
            _kinds[(branch.From, branch.To)] = "splitter fan-out";
        _outputs = topology.Gates.SelectMany(g => g.Outputs.Select(p => KeyValuePair.Create(new LogicPinRef(g.Id, p.Key), p.Value))).ToDictionary();
        _inputs = topology.Gates.SelectMany(g => g.Inputs.Select(p => KeyValuePair.Create(p.Value, new LogicPinRef(g.Id, p.Key)))).ToDictionary();
    }

    internal Dictionary<string, double> Losses(LogicPinRef output,
        IReadOnlyDictionary<LogicPinRef, Complex> primaryFields, double actualPower, double threshold)
    {
        var losses = new Dictionary<string, double>();
        var seen = new HashSet<Guid>();
        var node = _outputs[output];
        var transmission = Complex.One;
        while (seen.Add(node))
        {
            if (_inputs.TryGetValue(node, out var input) && primaryFields.TryGetValue(input, out var launch))
            {
                if (_incoming.ContainsKey(node) || launch.Magnitude * launch.Magnitude < threshold) return new();
                var predicted = Complex.Abs(launch * transmission);
                predicted *= predicted;
                // This tolerance checks the analytic identity, never whether a logic level passes.
                return Math.Abs(predicted - actualPower) <= Math.Max(predicted, actualPower) * RelativePowerIdentityTolerance ? losses : new();
            }
            if (!_incoming.TryGetValue(node, out var edges) || edges.Count != 1) return new();
            var edge = edges[0];
            var kind = _kinds.GetValueOrDefault((edge.From, node), "other model attenuation");
            var loss = -20 * Math.Log10(edge.Transfer.Magnitude);
            if (loss < 0 || !double.IsFinite(loss)) return new();
            losses[kind] = losses.GetValueOrDefault(kind) + loss;
            transmission *= edge.Transfer;
            node = edge.From;
        }
        return new();
    }

    internal static string Dominant(Dictionary<string, double> losses)
    {
        var ranked = losses.Where(p => p.Value > 0).OrderByDescending(p => p.Value).ToArray();
        if (ranked.Length == 0 || ranked[0].Key == "other model attenuation"
            || (ranked.Length > 1 && ranked[0].Value == ranked[1].Value)) return "unknown/mixed";
        return ranked[0].Key;
    }
}
