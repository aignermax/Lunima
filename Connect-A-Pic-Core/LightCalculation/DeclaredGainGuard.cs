using System.Globalization;
using System.Numerics;

namespace CAP_Core.LightCalculation;

/// <summary>
/// Energy and stability rules for circuits with declared gain elements
/// (<see cref="TransitiveClosureContext.DeclaredFieldGainByInstance"/>). Created only when
/// some instance declares a field gain above 1; passive circuits never pay for it.
/// <list type="bullet">
/// <item>Lasing: a feedback loop that contains a declared amplifier must have spectral
/// radius ≤ 1, else Σ Mᵏ diverges and a linear steady state does not exist.</item>
/// <item>Per-transfer bound: a transfer between ports may reach the product of the gains of
/// every declared amplifier that is downstream of its input and upstream of its output
/// (reachability over the amplifier's pins as a whole). That set can include amplifiers no
/// single path passes through, so the bound may be generous but is never too strict.
/// Transfers with no declared amplifier between input and output keep bound 1, so
/// tolerated measurement noise in passive blocks is still caught. A transfer through a loop that contains an amplifier (proven below
/// threshold) is unbounded: the resonant enhancement G/(1 − loop gain) is legitimate.</item>
/// </list>
/// </summary>
internal sealed class DeclaredGainGuard
{
    private readonly LoopGainEstimator _graph;
    private readonly IReadOnlyDictionary<Guid, int> _pinIndex;
    private readonly List<Declared> _declared = new();
    private readonly TransitiveClosureContext _context;

    private sealed record Declared(double Gain, HashSet<int> Pins, HashSet<int> Upstream, HashSet<int> Downstream)
    {
        internal bool InAmplifierLoop { get; set; }
    }

    private DeclaredGainGuard(SMatrix matrix, TransitiveClosureContext context,
        IReadOnlyDictionary<Guid, double> declared, IReadOnlyDictionary<Guid, Guid> instances)
    {
        _context = context;
        _pinIndex = matrix.PinReference;
        _graph = new LoopGainEstimator(matrix.PinReference.Count,
            matrix.SMat.EnumerateIndexed(MathNet.Numerics.LinearAlgebra.Zeros.AllowSkip));
        foreach (var group in instances.GroupBy(kv => kv.Value))
        {
            if (!declared.TryGetValue(group.Key, out var gain) || gain <= 1.0) continue;
            var pins = group.Select(kv => kv.Key).Where(_pinIndex.ContainsKey).Select(id => _pinIndex[id]).ToHashSet();
            if (pins.Count == 0) continue;
            _declared.Add(new Declared(gain, pins, _graph.Reachable(pins, forward: false), _graph.Reachable(pins, forward: true)));
        }
    }

    /// <summary>
    /// Null when no instance in the matrix declares a field gain above 1. Otherwise checks
    /// every amplifier loop for lasing before returning, so <see cref="BoundFor"/> knows them.
    /// </summary>
    /// <exception cref="NonConvergentCircuitException">An amplifier loop is above the lasing threshold.</exception>
    internal static DeclaredGainGuard? Create(SMatrix matrix, TransitiveClosureContext? context)
    {
        if (context?.DeclaredFieldGainByInstance is not { Count: > 0 } declared
            || context.PinOwnerInstanceIds is not { } instances
            || !declared.Values.Any(g => g > 1.0))
            return null;
        var guard = new DeclaredGainGuard(matrix, context, declared, instances);
        if (guard._declared.Count == 0) return null;
        guard.ThrowIfLasing();
        return guard;
    }

    /// <summary>Rejects any feedback loop containing a declared amplifier whose spectral radius exceeds 1.</summary>
    private void ThrowIfLasing()
    {
        foreach (var loop in _graph.Loops())
        {
            var members = loop.ToHashSet();
            var inside = _declared.Where(d => d.Pins.Overlaps(members)).ToList();
            if (inside.Count == 0) continue; // passive loops are bounded by the passivity check
            double radius = _graph.SpectralRadius(loop, out bool exact);
            if (radius > 1.0 + TransitiveSMatrixCalculator.EnergyTolerance && exact)
                throw Lasing(loop, radius, undecided: false);
            if (!exact && radius > 1.0 - LoopGainEstimator.SparseUncertainty)
                throw Lasing(loop, radius, undecided: radius <= 1.0 + LoopGainEstimator.SparseUncertainty);
            foreach (var d in inside) d.InAmplifierLoop = true;
        }
    }

    /// <summary>
    /// Largest allowed |H| from <paramref name="inPin"/> to <paramref name="outPin"/>: the
    /// product of the gains of the declared amplifiers between them (a generous bound, see the
    /// class remarks); +∞ through an amplifier loop proven below threshold; 1 otherwise.
    /// </summary>
    internal double BoundFor(Guid inPin, Guid outPin)
    {
        if (!_pinIndex.TryGetValue(inPin, out var from) || !_pinIndex.TryGetValue(outPin, out var to))
            return 1.0;
        double bound = 1.0;
        foreach (var d in _declared)
        {
            if (!d.Upstream.Contains(from) || !d.Downstream.Contains(to)) continue;
            if (d.InAmplifierLoop) return double.PositiveInfinity;
            bound *= d.Gain;
        }
        return bound;
    }

    private NonConvergentCircuitException Lasing(IReadOnlyCollection<int> loop, double radius, bool undecided)
    {
        var reverse = _pinIndex.ToDictionary(kv => kv.Value, kv => kv.Key);
        var names = _context.PinOwnerNames is { } owners
            ? loop.Select(i => owners.TryGetValue(reverse[i], out var name) ? name : null)
                .Where(name => name != null).Distinct().ToList()
            : new List<string?>();
        string where = names.Count > 0 ? $" through '{string.Join("' ↔ '", names)}'" : "";
        string wavelength = _context.WavelengthNm is int nm ? $" at {nm.ToString(CultureInfo.InvariantCulture)} nm" : "";
        string verdict = undecided
            ? $"is within {LoopGainEstimator.SparseUncertainty.ToString(CultureInfo.InvariantCulture)} of the lasing threshold{wavelength}: " +
              $"its estimated spectral radius (per-hop growth of a circulating field) is {radius.ToString("F6", CultureInfo.InvariantCulture)}, " +
              $"too close to 1 to decide for a loop of {loop.Count} nodes (> {LoopGainEstimator.DenseLimit}), so it is treated as lasing. "
            : $"is above the lasing threshold{wavelength}: " +
              $"its spectral radius (per-hop growth of a circulating field) is {radius.ToString("F6", CultureInfo.InvariantCulture)} > 1, " +
              "so the field grows without bound and no linear steady state exists. ";
        return new NonConvergentCircuitException(
            $"The feedback loop{where} contains a declared amplifier and {verdict}" +
            "Lower the amplifier gain or add loss to the loop.",
            NonConvergentCircuitKind.ResonantLoop,
            wavelengthNm: _context.WavelengthNm,
            excessPercent: (radius - 1.0) * 100.0);
    }
}
