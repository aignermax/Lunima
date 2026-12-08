using System.Numerics;

namespace CAP_Core.LightCalculation.TimeDomainSimulation;

/// <summary>Propagates independent laser intensity noise through the same impulse responses as the signal.</summary>
internal static class TransientReceiverRin
{
    internal static IReadOnlyDictionary<Guid, double> Calculate(IReadOnlyList<ImpulseResponse> responses,
        Dictionary<Guid, double[]> inputs, TimeSignalDefinition time, TransientExcitationSnapshot excitation,
        Dictionary<Guid, double[]> powers, CancellationToken cancellationToken)
    {
        var phase = excitation.CreatePhaseNoise();
        var coherent = phase.HasAnyNoise;
        var factors = coherent ? phase.BuildPhaseFactors(time.TimeStepSeconds, time.NSamples) : null;
        var sources = excitation.Sources.ToDictionary(s => s.FlowId);
        var result = new Dictionary<Guid, double>();
        foreach (var (pin, power) in powers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fields = responses.Where(r => r.OutputPinId == pin && inputs.ContainsKey(r.InputPinId))
                .Select(r => (Source: sources[r.InputPinId], Field: Convolve(r, inputs[r.InputPinId], factors)))
                .ToArray();
            var groups = fields.GroupBy(f => f.Source.LaserId ?? f.Source.FlowId).ToArray();
            double variance = 0, squaredPower = 0;
            for (int n = 0; n < power.Length; n++)
            {
                if ((n & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                var total = coherent ? fields.Aggregate(Complex.Zero, (sum, f) => sum + At(f.Field, n)) : Complex.Zero;
                squaredPower += power[n] * power[n];
                foreach (var group in groups)
                {
                    // d|E|²/d(relative laser intensity) includes interference with the other lasers.
                    var response = coherent
                        ? (Complex.Conjugate(total) * group.Aggregate(Complex.Zero, (sum, f) => sum + At(f.Field, n))).Real
                        : group.Sum(f => { var field = At(f.Field, n); return field.Real * field.Real + field.Imaginary * field.Imaginary; });
                    var rin = group.First().Source.RinDbPerHz ?? excitation.RinDbPerHz;
                    variance += Math.Pow(10, rin / 10) * response * response;
                }
            }
            result[pin] = squaredPower > 0 && variance > 0
                ? 10 * Math.Log10(variance / squaredPower) : double.NegativeInfinity;
        }
        return result;
    }

    private static Complex[] Convolve(ImpulseResponse response, double[] input,
        Dictionary<Guid, Complex[]>? factors)
    {
        var phase = factors?.GetValueOrDefault(response.InputPinId);
        var field = input.Select((value, n) => value * (phase != null ? phase[n] : Complex.One)).ToArray();
        return TimeDomainConvolver.Convolve(field, response.Samples);
    }

    private static Complex At(Complex[] field, int n) => n < field.Length ? field[n] : Complex.Zero;
}
