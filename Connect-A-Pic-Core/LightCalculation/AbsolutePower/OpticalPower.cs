using System.Globalization;

namespace CAP_Core.LightCalculation.AbsolutePower;

/// <summary>
/// An absolute optical power. The S-matrix simulation works in normalized, dimensionless
/// powers (a laser emits "1"); this type carries the physical value so milliwatts and dBm can
/// never be confused with a normalized number. dBm is referenced to 1 mW:
/// P[dBm] = 10·log10(P / 1 mW).
/// </summary>
public readonly record struct OpticalPower
{
    /// <summary>The dBm reference power in mW: 0 dBm = 1 mW.</summary>
    public const double ReferenceMilliwatts = 1.0;

    /// <summary>Output power of a laser nobody configured: 1 mW, i.e. 0 dBm.</summary>
    public const double DefaultLaserMilliwatts = 1.0;

    private const double DecibelsPerDecade = 10.0;
    private const double MilliwattsPerWatt = 1000;

    private OpticalPower(double milliwatts) => Milliwatts = milliwatts;

    /// <summary>The power in milliwatts (never negative).</summary>
    public double Milliwatts { get; }

    /// <summary>The power in watts for physical receiver and noise models.</summary>
    public double Watts => Milliwatts / MilliwattsPerWatt;

    /// <summary>The power in dBm; negative infinity for zero power.</summary>
    public double Dbm => DecibelsPerDecade * Math.Log10(Milliwatts / ReferenceMilliwatts);

    /// <summary>Creates a power from milliwatts.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Negative, NaN or infinite.</exception>
    public static OpticalPower FromMilliwatts(double milliwatts)
    {
        if (!IsValidMilliwatts(milliwatts))
            throw new ArgumentOutOfRangeException(nameof(milliwatts), milliwatts,
                "An optical power must be a finite, non-negative number of milliwatts.");
        return new OpticalPower(milliwatts);
    }

    /// <summary>Creates a power from dBm; negative infinity gives zero power.</summary>
    /// <exception cref="ArgumentOutOfRangeException">NaN or positive infinity.</exception>
    public static OpticalPower FromDbm(double dbm)
    {
        if (double.IsNaN(dbm) || double.IsPositiveInfinity(dbm))
            throw new ArgumentOutOfRangeException(nameof(dbm), dbm, "A power level in dBm must be finite.");
        return FromMilliwatts(ReferenceMilliwatts * Math.Pow(10, dbm / DecibelsPerDecade));
    }

    /// <summary>True when <paramref name="milliwatts"/> is a finite, non-negative power.</summary>
    public static bool IsValidMilliwatts(double milliwatts) => double.IsFinite(milliwatts) && milliwatts >= 0;

    /// <summary>Formats as e.g. "0.501 mW (-3.00 dBm)", culture-invariant.</summary>
    public override string ToString() => string.Format(CultureInfo.InvariantCulture,
        "{0:0.###} mW ({1:F2} dBm)", Milliwatts, Dbm);
}
