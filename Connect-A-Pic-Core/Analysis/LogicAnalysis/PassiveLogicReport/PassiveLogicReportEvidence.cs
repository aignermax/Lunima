using System.Collections.Immutable;
using System.Numerics;
using CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

namespace CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;

internal static class PassiveLogicReportEvidence
{
    internal static Dictionary<string, Dictionary<LogicPinRef, double>> Controls(
        PassiveNetworkSnapshot.PreparedEvaluation prepared, PassiveNetworkResult raw, Dictionary<LogicPinRef, bool> expected,
        Dictionary<LogicPinRef, Complex> fields, Dictionary<LogicPinRef, Complex> biases,
        ImmutableDictionary<string, bool> vector, ImmutableDictionary<LogicPinRef, string> signals,
        Func<LogicPinRef, double> threshold, CancellationToken token)
    {
        var controls = new Dictionary<string, Dictionary<LogicPinRef, double>>();
        var failures = raw.Gates.SelectMany(g => g.Outputs.Select(p =>
            (Pin: new LogicPinRef(g.GateId, p.Key), Power: p.Value.PowerMilliwatts)))
            .Where(p => expected[p.Pin] ? p.Power < threshold(p.Pin) : p.Power >= threshold(p.Pin)).ToArray();
        if (failures.Length == 0) return controls;
        if (failures.Any(f => !expected[f.Pin]) && fields.Any(p => !vector[signals[p.Key]] && p.Value != Complex.Zero))
        {
            var dark = fields.ToDictionary(p => p.Key, p => vector[signals[p.Key]] ? p.Value : Complex.Zero);
            controls.Add("zero-level creep", Powers(prepared.Evaluate(dark, biases, token)));
        }
        return controls;
    }

    internal static string Cause(LogicPinRef pin, bool one, double threshold,
        Dictionary<string, Dictionary<LogicPinRef, double>> controls)
        => !one && controls.TryGetValue("zero-level creep", out var dark) && dark[pin] < threshold
            ? "zero-level creep" : "unknown/mixed";

    private static Dictionary<LogicPinRef, double> Powers(PassiveNetworkResult result) =>
        result.Gates.SelectMany(g => g.Outputs.Select(p => KeyValuePair.Create(
            new LogicPinRef(g.GateId, p.Key), p.Value.PowerMilliwatts))).ToDictionary();

    internal static ImmutableArray<PassiveLogicContribution> Contributions(PassiveNetworkSnapshot.Topology topology,
        PassiveNetworkTransfers transfers)
    {
        var contributions = ImmutableArray.CreateBuilder<PassiveLogicContribution>();
        foreach (var wire in topology.Wires)
            contributions.Add(new(wire.From.ToString(), wire.To.ToString(), wire.LossKind!,
                new(wire.LossDb, wire.LossKind == "chiplet link loss"
                    ? "Existing ChipletEdgeCouplerCoupling Gaussian overlap, captured facet geometry and medium; -20 log10(field factor)."
                    : "ConnectionLossCalculator at the requested wavelength; -20 log10(amplitude transmission)."), wire.Description!));
        var wires = topology.Wires.Select(w => (w.From, w.To)).ToHashSet();
        foreach (var branch in transfers.LogicEdges.Where(e => !wires.Contains((e.From, e.To)))
                     .GroupBy(e => e.From).Where(g => g.Count() > 1).SelectMany(g => g))
            contributions.Add(new(branch.From.ToString(), branch.To.ToString(), "splitter fan-out",
                new(-20 * Math.Log10(branch.Transfer.Magnitude), "Configured branch S-matrix coefficient; includes insertion loss. Not summed across coherent paths."),
                transfers.OwnerNames.GetValueOrDefault(branch.From, "intermediate component")));
        return contributions.ToImmutable();
    }
}
