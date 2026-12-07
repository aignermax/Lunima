using System.Numerics;

namespace CAP_Core.LightCalculation.AbsolutePower;

/// <summary>
/// Turns normalized simulation fields into absolute ones. One normalized power unit of a
/// source stands for its laser's output power in mW, so the source's field scales with the
/// square root of that power: absolute fields are in √mW and |E|² is in mW. Coherent sources
/// therefore superpose with amplitudes scaled by √P. The S-matrix itself never changes.
/// </summary>
public static class AbsoluteFieldScaling
{
    /// <summary>Field amplitude factor (√mW per normalized unit) of a laser emitting <paramref name="laserPowerMw"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Negative, NaN or infinite power.</exception>
    public static double AmplitudeScale(double laserPowerMw) =>
        Math.Sqrt(OpticalPower.FromMilliwatts(laserPowerMw).Milliwatts);

    /// <summary>
    /// The amplitude factor shared by every source when all lasers have the same power (the
    /// absolute result is then the normalized one times that factor), otherwise null: the
    /// absolute fields need their own propagation. No sources give the default laser's factor.
    /// </summary>
    public static double? UniformAmplitudeScale(IEnumerable<double> laserPowersMw)
    {
        var distinct = laserPowersMw.Distinct().Take(2).ToList();
        return distinct.Count switch
        {
            0 => AmplitudeScale(OpticalPower.DefaultLaserMilliwatts),
            1 => AmplitudeScale(distinct[0]),
            _ => null,
        };
    }

    /// <summary>Multiplies every field by <paramref name="amplitudeScale"/>.</summary>
    public static Dictionary<Guid, Complex> Scale(IReadOnlyDictionary<Guid, Complex> fields, double amplitudeScale) =>
        fields.ToDictionary(pair => pair.Key, pair => pair.Value * amplitudeScale);

    /// <summary>Absolute power carried at <paramref name="flowId"/>; zero when the flow is not in the result.</summary>
    /// <param name="absoluteFieldsSqrtMw">Absolute fields in √mW.</param>
    /// <param name="flowId">Pin flow id (in- or out-flow).</param>
    public static OpticalPower PowerAt(IReadOnlyDictionary<Guid, Complex> absoluteFieldsSqrtMw, Guid flowId)
    {
        var field = absoluteFieldsSqrtMw.TryGetValue(flowId, out var value) ? value : Complex.Zero;
        return OpticalPower.FromMilliwatts(field.Magnitude * field.Magnitude);
    }
}
