using System.Numerics;

namespace CAP_Core.Solvers.Fdtd.FieldView;

/// <summary>
/// Outcome of comparing the field-derived port power with the S-matrix of the same run.
/// </summary>
/// <param name="FieldTransmission">Outgoing/incident fundamental-mode power ratio from the recorded field.</param>
/// <param name="SMatrixTransmission">|S_out,in|² of the same run at the same wavelength.</param>
/// <param name="Tolerance">Absolute tolerance the comparison used.</param>
/// <param name="WavelengthUm">Wavelength of the comparison in µm.</param>
/// <param name="InputPort">Excited port.</param>
/// <param name="OutputPort">Measured port.</param>
public sealed record FdtdFieldPowerCheckResult(
    double FieldTransmission, double SMatrixTransmission, double Tolerance, double WavelengthUm,
    string InputPort, string OutputPort)
{
    /// <summary>Absolute difference between field and S-matrix transmission.</summary>
    public double Deviation => Math.Abs(FieldTransmission - SMatrixTransmission);

    /// <summary>True when the two transmissions agree within <see cref="Tolerance"/>.</summary>
    public bool Agrees => Deviation <= Tolerance;

    /// <summary>
    /// All light through the output plane (flux) relative to the input, higher-order
    /// modes and radiation included; NaN when unknown.
    /// </summary>
    public double TotalTransmission { get; init; } = double.NaN;

    /// <summary>Share of the transmitted light that is not in the fundamental mode.</summary>
    public double NonFundamentalShare => double.IsNaN(TotalTransmission)
        ? double.NaN
        : Math.Max(0, TotalTransmission - FieldTransmission);

    /// <summary>
    /// True when noticeably more light reaches the port than the fundamental mode carries
    /// (multimode output guide or radiation crossing the port): |S21|² then understates
    /// what physically arrives and depends on where the monitor sits.
    /// </summary>
    public bool HasNonFundamentalPower => NonFundamentalShare > Tolerance;
}

/// <summary>
/// Physics check of a field view: the fundamental-mode power that leaves the output
/// port according to the recorded field must equal |S21|² of the same run, within
/// max(<see cref="AbsoluteTolerance"/>, <see cref="RelativeTolerance"/> · |S21|²). The two
/// numbers use the backend's recorded port evidence. Meep overlaps the output field
/// with the launched-mode profile; Tidy3D uses power-normalized modal amplitudes from
/// the same monitors as its S-matrix (a consistency check, not independent validation).
/// A failure means the field and
/// the S-matrix disagree about how much light the fundamental mode carries through. Separately, <see cref="HasNonFundamentalPower"/> flags
/// light that reaches the port outside the fundamental mode, which |S21|² ignores.
/// </summary>
public static class FdtdFieldPowerCheck
{
    /// <summary>Absolute floor of the tolerance (2 percentage points of transmission).</summary>
    public const double AbsoluteTolerance = 0.02;

    /// <summary>Relative tolerance on |S21|².</summary>
    public const double RelativeTolerance = 0.05;

    /// <summary>
    /// Compares the field's port power against the S-matrix entry of the same input/output
    /// pair at the nearest swept wavelength. Returns null when the field carries no port
    /// power or the result has no matching entry.
    /// </summary>
    public static FdtdFieldPowerCheckResult? Evaluate(FdtdFieldPortPower? power, FdtdSMatrixResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (power == null || double.IsNaN(power.Transmission) || result.Wavelengths.Count == 0)
            return null;

        var entry = result.Entries.FirstOrDefault(e => IsPair(e.Key, power.OutputPort, power.InputPort));
        if (entry == null)
            return null;

        var index = NearestIndex(result.Wavelengths, power.WavelengthUm);
        if (index >= entry.Values.Count)
            return null;

        return Evaluate(power, Complex.Abs(entry.Values[index]) * Complex.Abs(entry.Values[index]));
    }

    /// <summary>
    /// Repeats the check from a stored field whose port power carries the |S21|² of its
    /// run; null when the field has no port power or no stamped S-matrix value.
    /// </summary>
    public static FdtdFieldPowerCheckResult? EvaluateStored(FdtdFieldPortPower? power) =>
        power?.SMatrixTransmission is { } s21 && !double.IsNaN(power.Transmission) ? Evaluate(power, s21) : null;

    /// <summary>Compares the field's port power against a given |S21|².</summary>
    public static FdtdFieldPowerCheckResult Evaluate(FdtdFieldPortPower power, double sMatrixTransmission)
    {
        ArgumentNullException.ThrowIfNull(power);
        var tolerance = Math.Max(AbsoluteTolerance, RelativeTolerance * sMatrixTransmission);
        return new FdtdFieldPowerCheckResult(power.Transmission, sMatrixTransmission, tolerance,
            power.WavelengthUm, power.InputPort, power.OutputPort)
        {
            TotalTransmission = power.TotalTransmission,
        };
    }

    private static bool IsPair(string key, string outPort, string inPort)
    {
        var parts = key.Split(',');
        return parts.Length == 2
               && parts[0].Split('@')[0] == outPort
               && parts[1].Split('@')[0] == inPort;
    }

    private static int NearestIndex(IReadOnlyList<double> values, double target)
    {
        int best = 0;
        for (int i = 1; i < values.Count; i++)
            if (Math.Abs(values[i] - target) < Math.Abs(values[best] - target))
                best = i;
        return best;
    }
}
