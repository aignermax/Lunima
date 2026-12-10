using System.Collections.Immutable;
using System.Numerics;
using CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

namespace CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;

internal sealed class PassiveLogicReportEvaluator(PassiveLogicReportSnapshot snapshot,
    ImmutableDictionary<LogicPinRef, PassiveLogicLaunch> launches,
    ImmutableDictionary<LogicPinRef, ReportValue<Complex>> biases, ReportValue<double> reference)
{
    private const string Physics = "Exact coherent passive network solve; configured S-matrices, route and chiplet coupling models.";
    private const string Margin = "10 log10(P/T) for expected one; 10 log10(T/P) for expected zero. Exact zero retains infinity.";
    private readonly Dictionary<LogicPinRef, List<PassiveLogicSample>> _samples = new();
    private readonly Dictionary<string, int> _depths = new();

    internal async Task<PassiveLogicReport> EvaluateAsync(ImmutableArray<ImmutableDictionary<string, bool>> vectors,
        CancellationToken token)
    {
        var topology = snapshot.Network.CapturedTopology;
        var transfers = PassiveNetworkTransfers.Build(topology, token);
        var drivers = PassiveNetworkLogicOrder.Drivers(topology.Gates, transfers, token);
        var pathEvidence = new PassiveLogicPathEvidence(topology, transfers);
        var models = new Dictionary<string, LogicGateModel>();
        var cache = new Dictionary<string, LogicGateModel>();
        foreach (var (id, gate) in snapshot.Gates)
        {
            token.ThrowIfCancellationRequested();
            var identity = gate.Table.ClassificationIdentity(includePinNames: true);
            if (!cache.TryGetValue(identity, out var model))
                cache[identity] = model = LogicGateModel.FromTruthTable(await gate.Table.SolveAsync(token).ConfigureAwait(false));
            models.Add(id, model);
        }
        var prepared = snapshot.Network.Prepare(token);
        foreach (var vector in vectors)
        {
            var fields = launches.ToDictionary(p => p.Key,
                p => vector[snapshot.PrimarySignals[p.Key]] ? p.Value.One.Value : p.Value.Zero.Value);
            var biasFields = biases.ToDictionary(p => p.Key, p => p.Value.Value);
            var raw = prepared.Evaluate(fields, biasFields, token);
            var expected = Expected(raw, vector, models, drivers);
            var controls = PassiveLogicReportEvidence.Controls(prepared, raw, expected,
                fields, biasFields, vector, snapshot.PrimarySignals, Threshold, token);
            foreach (var gate in raw.Gates)
            foreach (var (name, level) in gate.Outputs)
            {
                var pin = new LogicPinRef(gate.GateId, name);
                var one = expected[pin];
                var threshold = Threshold(pin);
                var margin = (one ? 1 : -1) * 10 * (Math.Log10(level.PowerMilliwatts) - Math.Log10(threshold));
                var failed = one ? level.PowerMilliwatts < threshold : level.PowerMilliwatts >= threshold;
                var pathLosses = pathEvidence.Losses(pin, fields, level.PowerMilliwatts, threshold);
                var cause = failed ? PassiveLogicReportEvidence.Cause(pin, one, threshold, controls) : "none";
                if (failed && one && cause == "unknown/mixed") cause = PassiveLogicPathEvidence.Dominant(pathLosses);
                if (!_samples.TryGetValue(pin, out var samples)) _samples[pin] = samples = new();
                samples.Add(new(vector, one, new(level.Field, Physics), new(level.PowerMilliwatts, Physics),
                    new(margin, Margin), failed, cause,
                    controls.ToImmutableDictionary(c => c.Key, c => new ReportValue<double>(c.Value[pin],
                        "Controlled exact solve with all low primary launches set to zero; biases unchanged.")),
                    pathLosses.ToImmutableDictionary(p => p.Key, p => new ReportValue<double>(p.Value,
                        "Sum of coefficient losses along a unique scalar path from a primary launch; verified against the exact output power."))));
            }
        }
        token.ThrowIfCancellationRequested();
        var result = Build(vectors.Length, PassiveLogicReportEvidence.Contributions(topology, transfers));
        token.ThrowIfCancellationRequested();
        return result;
    }

    private Dictionary<LogicPinRef, bool> Expected(PassiveNetworkResult raw,
        ImmutableDictionary<string, bool> vector, Dictionary<string, LogicGateModel> models,
        Dictionary<LogicPinRef, LogicPinRef> drivers)
    {
        var expected = new Dictionary<LogicPinRef, bool>();
        foreach (var gate in raw.Gates)
        {
            var inputs = models[gate.GateId].InputPinNames.ToDictionary(name => name, name =>
            {
                var pin = new LogicPinRef(gate.GateId, name);
                return drivers.TryGetValue(pin, out var driver) ? expected[driver] : vector[snapshot.PrimarySignals[pin]];
            });
            _depths[gate.GateId] = 1 + drivers.Where(p => p.Key.GateId == gate.GateId)
                .Select(p => _depths[p.Value.GateId]).DefaultIfEmpty(0).Max();
            foreach (var (name, bit) in models[gate.GateId].Evaluate(inputs)) expected.Add(new(gate.GateId, name), bit);
        }
        return expected;
    }

    private double Threshold(LogicPinRef pin)
    {
        var threshold = snapshot.Gates[pin.GateId].Threshold * reference.Value;
        if (!double.IsFinite(threshold) || threshold <= 0)
            throw new ArgumentException("Converted threshold must be positive and finite.");
        return threshold;
    }

    private PassiveLogicReport Build(int count, ImmutableArray<PassiveLogicContribution> contributions)
    {
        var outputs = _samples.Select(p => new PassiveLogicOutput(p.Key,
            new(_depths[p.Key.GateId], "Longest logical gate path; primary gates have depth one; splitter/wire hops add no gate depth."),
            new(snapshot.Gates[p.Key.GateId].Threshold, "Persisted normalized truth-table classification threshold."),
            new(Threshold(p.Key), "Stored normalized threshold multiplied by the explicit reference power in mW."),
            p.Value.ToImmutableArray(), Level(p.Value, false), Level(p.Value, true), Dominant(p.Value))).ToImmutableArray();
        var weakest = outputs.OrderBy(o => o.Samples.Min(s => s.MarginDb.Value))
            .ThenBy(o => o.Pin.GateId, StringComparer.Ordinal).ThenBy(o => o.Pin.PinName, StringComparer.Ordinal).First();
        var firstFailure = outputs.Where(o => o.Samples.Any(s => s.Failed)).Select(o => o.Depth.Value).Cast<int?>().Min();
        var possible = BigInteger.One << snapshot.PrimarySignals.Values.Distinct().Count();
        return new(new(snapshot.Network.CapturedTopology.Wavelength, "Requested simulation wavelength in nm."),
            snapshot.PrimarySignals, new(count, "Distinct explicitly evaluated named-signal vectors."),
            new(possible, "Two Boolean values per distinct named primary signal."), possible == count,
            reference, launches, biases, outputs, weakest.Pin,
            new(weakest.Samples.Min(s => s.MarginDb.Value), Margin),
            firstFailure.HasValue ? new(firstFailure.Value, "First failing gate depth over evaluated vectors only.") : null,
            contributions);
    }

    private static PassiveLogicLevel? Level(List<PassiveLogicSample> samples, bool one)
    {
        var selected = samples.Where(s => s.ExpectedOne == one).ToArray();
        return selected.Length == 0 ? null : new(new(selected.Length, "Evaluated vectors in this expected-bit class."),
            new(selected.Min(s => s.PowerMilliwatts.Value), Physics), new(selected.Max(s => s.PowerMilliwatts.Value), Physics),
            new(selected.Min(s => s.MarginDb.Value), Margin));
    }

    private static string Dominant(List<PassiveLogicSample> samples)
    {
        var causes = samples.Where(s => s.Failed).Select(s => s.Cause).Distinct().ToArray();
        return causes.Length switch { 0 => "none", 1 => causes[0], _ => "unknown/mixed" };
    }
}
