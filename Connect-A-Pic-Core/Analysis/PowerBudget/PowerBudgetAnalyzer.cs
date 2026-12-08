using System.Collections.Immutable;
using CAP_Core.Analysis.OnaAnalysis;
using CAP_Core.LightCalculation.AbsolutePower;
using CAP_Core.LightCalculation.Snapshots;

namespace CAP_Core.Analysis.PowerBudget;

/// <summary>Enumerates simple paths through detached S-matrix coefficients and connection losses.</summary>
public static class PowerBudgetAnalyzer
{
    /// <summary>Default receiver headroom in dB.</summary>
    public const double DefaultRequiredMarginDb = 3;
    /// <summary>Relative power floor, matching the simulation report's dark threshold.</summary>
    public const double DefaultMinimumTransmission = 1e-8;

    /// <summary>Analyzes every retained path; cancellation never returns a partial passing report.</summary>
    public static PowerBudgetReport Analyze(PowerBudgetInput input,
        double requiredMarginDb = DefaultRequiredMarginDb,
        double minimumTransmission = DefaultMinimumTransmission, CancellationToken cancellationToken = default)
    {
        if (!double.IsFinite(requiredMarginDb)) throw new ArgumentOutOfRangeException(nameof(requiredMarginDb));
        if (!double.IsFinite(minimumTransmission) || minimumTransmission <= 0 || minimumTransmission > 1)
            throw new ArgumentOutOfRangeException(nameof(minimumTransmission));
        cancellationToken.ThrowIfCancellationRequested();
        var paths = new List<PowerBudgetPath>();
        var warnings = new HashSet<string> { "Path budgets exclude interference and repeated round trips; use simulate for combined received power.",
            "Unqualified loss models are labelled generic; no separate fiber propagation model is present.",
            "Receiver sensitivity is conditional on its stated wavelength, bit rate and BER; single-port sinks use the resolved receiver assumptions." };
        var detectors = input.Detectors.ToDictionary(detector => detector.FlowId);
        foreach (var wavelength in input.Sources.Select(source => source.WavelengthNm).Distinct())
        {
            var graph = BuildGraph(input, wavelength, cancellationToken).ToLookup(edge => edge.From);
            foreach (var source in input.Sources.Where(source => source.WavelengthNm == wavelength))
            {
                if (input.Detectors.Any(detector => detector.Description.WavelengthNm != wavelength))
                    warnings.Add("A source wavelength differs from a receiver sensitivity's reference wavelength; that margin is an extrapolated assumption.");
                Trace(source, graph, input, detectors, paths, warnings, requiredMarginDb, minimumTransmission, cancellationToken);
            }
        }
        if (paths.Count == 0) warnings.Add("No source-to-receiver path above the transmission floor was found.");
        var links = input.Connections.SelectMany(pair => pair.Value.SelectMany(edge => edge.Losses)
            .Where(loss => loss.Kind == "chiplet_link").DistinctBy(loss => loss.ElementId)
            .Select(loss => new PowerBudgetLink(pair.Key, loss))).ToArray();
        return new(requiredMarginDb, minimumTransmission, paths, paths.MinBy(path => path.MarginDb), warnings.ToArray(), links);
    }

    private static List<BudgetEdge> BuildGraph(PowerBudgetInput input, int wavelength, CancellationToken token)
    {
        var edges = new List<BudgetEdge>(input.Connections[wavelength]);
        foreach (var component in input.Components)
        {
            token.ThrowIfCancellationRequested();
            var matrix = WavelengthInterpolator.GetMatrix(component.Matrix.Rebuild(), wavelength, out _);
            if (matrix.NonLinearConnections.Values.Any(connection => connection.IsInnerLoopFunction))
                throw new InvalidDataException($"'{component.Name}' has field-dependent transmission; a static power budget is unavailable.");
            foreach (var (pins, value) in matrix.CreateEvaluatedSnapshot().GetNonNullValues())
            {
                var magnitude = value.Magnitude;
                if (!double.IsFinite(magnitude)) throw new InvalidDataException($"Non-finite transmission in '{component.Name}'.");
                if (magnitude == 0) continue;
                edges.Add(new(pins.PinIdStart, pins.PinIdEnd, ImmutableArray.Create(new PowerBudgetLoss(
                    "component", component.Name, component.Id, -20 * Math.Log10(magnitude), "generic",
                    "Configured S-matrix coefficient; qualification not recorded."))));
            }
        }
        return edges;
    }

    private static void Trace(SimulationSourceInput source, ILookup<Guid, BudgetEdge> graph, PowerBudgetInput input,
        Dictionary<Guid, PowerBudgetDetector> detectors, List<PowerBudgetPath> paths, HashSet<string> warnings,
        double requiredMargin, double minimumTransmission, CancellationToken token)
    {
        var power = OpticalPower.FromMilliwatts(source.LaserOutputPowerMw * source.Field.Magnitude * source.Field.Magnitude);
        if (power.Milliwatts == 0) return;
        var pending = new Stack<Walk>();
        pending.Push(new(source.FlowId, ImmutableHashSet.Create(source.FlowId), ImmutableArray<PowerBudgetLoss>.Empty));
        var maxLoss = -10 * Math.Log10(minimumTransmission);
        var hasGain = graph.Any(group => group.Any(edge => edge.LossDb < 0));
        while (pending.TryPop(out var walk))
        {
            token.ThrowIfCancellationRequested();
            if (!hasGain && walk.Losses.Sum(line => line.LossDb) > maxLoss) continue;
            if (detectors.TryGetValue(walk.Pin, out var detector))
            {
                var loss = walk.Losses.Sum(line => line.LossDb);
                if (loss <= maxLoss) paths.Add(Result(paths.Count, source, input, detector, power.Dbm, loss, walk.Losses, requiredMargin));
                continue;
            }
            foreach (var edge in graph[walk.Pin])
            {
                if (walk.Visited.Contains(edge.To))
                {
                    warnings.Add("Cycles were encountered; repeated visits to a flow node are excluded.");
                    continue;
                }
                pending.Push(new(edge.To, walk.Visited.Add(edge.To), walk.Losses.AddRange(edge.Losses)));
            }
        }
    }

    private static PowerBudgetPath Result(int index, SimulationSourceInput source, PowerBudgetInput input,
        PowerBudgetDetector detector, double launch, double loss, ImmutableArray<PowerBudgetLoss> lines, double required)
    {
        var received = launch - loss;
        var margin = received - detector.Description.SensitivityDbm;
        return new($"path-{index + 1}", input.PinNames.GetValueOrDefault(source.FlowId, source.FlowId.ToString()),
            detector.Name, source.WavelengthNm, launch, loss, received, detector.Description,
            margin, margin >= required ? "pass" : "fail", lines);
    }

    private sealed record Walk(Guid Pin, ImmutableHashSet<Guid> Visited, ImmutableArray<PowerBudgetLoss> Losses);
}
