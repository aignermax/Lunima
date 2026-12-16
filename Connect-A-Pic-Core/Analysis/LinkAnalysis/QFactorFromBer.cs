using CAP_Core.Analysis.EyeDiagram;

namespace CAP_Core.Analysis.LinkAnalysis;

/// <summary>
/// Inverts the Gaussian-noise relation BER = ½·erfc(Q/√2) used by <see cref="BerEstimator"/>,
/// so a target BER maps to the Q factor a receiver must reach (BER 1e-12 → Q ≈ 7.03).
/// </summary>
public static class QFactorFromBer
{
    /// <summary>Upper search bound; BER at Q = 38 is below 1e-300.</summary>
    private const double MaxQ = 38;

    private const int BisectionSteps = 200;
    private const double SqrtTwo = 1.4142135623730951;

    /// <summary>Q factor whose BER equals <paramref name="ber"/>.</summary>
    /// <param name="ber">Bit error ratio in (0, 0.5).</param>
    public static double Solve(double ber)
    {
        if (!double.IsFinite(ber) || ber <= 0 || ber >= 0.5)
            throw new ArgumentOutOfRangeException(nameof(ber), "BER must lie in (0, 0.5).");
        // erfc is strictly decreasing, so bisection on the same erfc the BER estimate uses
        // keeps the inverse consistent with every BER the analysis reports.
        double low = 0, high = MaxQ;
        for (int step = 0; step < BisectionSteps && high - low > double.Epsilon; step++)
        {
            double mid = 0.5 * (low + high);
            if (BerAt(mid) > ber) low = mid;
            else high = mid;
        }
        return 0.5 * (low + high);
    }

    /// <summary>BER = ½·erfc(Q/√2) of a Gaussian decision with Q factor <paramref name="q"/>.</summary>
    public static double BerAt(double q) => 0.5 * BerEstimator.Erfc(q / SqrtTwo);
}
