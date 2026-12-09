using System.Numerics;
using System.Collections.Immutable;
using CAP_Core.LightCalculation.AbsolutePower;

namespace CAP_Core.LightCalculation.Snapshots;

/// <summary>Received-power response in mW to a laser's fractional intensity fluctuation.</summary>
public sealed record SourceIntensityResponse(string SourceId, double RinDbPerHz,
    IReadOnlyDictionary<Guid, double> ResponseMilliwatts);

internal sealed class SourceIntensityAccumulator
{
    private readonly Dictionary<string, (double Rin, Dictionary<Guid, double> Response)> _sources = new();

    internal void AddWavelength(SMatrix matrix, IReadOnlyList<SimulationSourceInput> sources,
        IReadOnlyDictionary<Guid, Complex> totalFields, CancellationToken cancellationToken)
    {
        foreach (var laser in sources.Where(s => s.NoiseSourceId != null).GroupBy(s => s.NoiseSourceId!))
        {
            var input = MathNet.Numerics.LinearAlgebra.Vector<Complex>.Build.Dense(matrix.SMat.RowCount);
            foreach (var source in laser)
                if (matrix.PinReference.TryGetValue(source.FlowId, out var index))
                    input[index] = source.Field * AbsoluteFieldScaling.AmplitudeScale(source.LaserOutputPowerMw);
            var fields = FrozenMatrixPropagator.Propagate(matrix, input, cancellationToken);
            if (!_sources.TryGetValue(laser.Key, out var entry))
                _sources[laser.Key] = entry = (laser.First().RinDbPerHz, new());
            foreach (var (pin, field) in fields)
            {
                // d|E|²/d(relative laser intensity) = Re(conj(E) * E_laser).
                // Sum spectral samples before squaring: they belong to the same noisy laser.
                var response = (Complex.Conjugate(totalFields.GetValueOrDefault(pin)) * field).Real;
                entry.Response[pin] = entry.Response.GetValueOrDefault(pin) + response;
            }
        }
    }

    internal IReadOnlyList<SourceIntensityResponse> Build() => _sources.Select(s =>
        new SourceIntensityResponse(s.Key, s.Value.Rin, s.Value.Response.ToImmutableDictionary())).ToArray();
}
