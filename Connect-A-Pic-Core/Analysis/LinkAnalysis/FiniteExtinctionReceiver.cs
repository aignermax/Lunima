using CAP_Core.Analysis.EyeDiagram;

namespace CAP_Core.Analysis.LinkAnalysis;

/// <summary>
/// On-off-keying receiver with a finite extinction ratio: the space level is the mark divided
/// by ER, P₀ = P₁/ER. Q = (I₁ − I₀)/(σ₁ + σ₀), where each level carries its own shot and RIN
/// noise on top of the thermal and dark-current floor of <see cref="NoiseModel"/>. Q grows
/// monotonically with the mark power up to the RIN limit (1 − 1/ER)/((1 + 1/ER)·√(RIN·B)), so the
/// required mark power is found by a guarded bisection in log power on the same noise model.
/// An infinite ER reproduces the closed form of <see cref="RequiredReceivedPower"/>.
/// </summary>
public static class FiniteExtinctionReceiver
{
    /// <summary>Smallest BER reported; erfc underflows to zero far below it.</summary>
    public const double BerFloor = 1e-300;

    private const double DecibelsPerDecade = 10;
    private const double SearchStartWatts = 1e-18;
    private const double SearchExpansion = 10;
    private const int MaxExpansions = 60;
    private const int BisectionSteps = 200;

    /// <summary>Space-to-mark power ratio 1/ER; zero for an infinite extinction ratio.</summary>
    public static double SpaceFraction(double extinctionRatioDb) =>
        double.IsPositiveInfinity(extinctionRatioDb) ? 0 : Math.Pow(10, -extinctionRatioDb / DecibelsPerDecade);

    /// <summary>Q factor at mark power <paramref name="markWatts"/>; zero without light.</summary>
    public static double QFactor(double markWatts, NoiseModel noise, double extinctionRatioDb)
    {
        ArgumentNullException.ThrowIfNull(noise);
        if (!double.IsFinite(markWatts) || markWatts <= 0) return 0;
        double spaceWatts = markWatts * SpaceFraction(extinctionRatioDb);
        double signal = noise.PhotocurrentAmps(markWatts) - noise.PhotocurrentAmps(spaceWatts);
        return signal / (SigmaAmpere(markWatts, noise) + SigmaAmpere(spaceWatts, noise));
    }

    /// <summary>BER = ½·erfc(Q/√2), never below <see cref="BerFloor"/>; 0.5 without signal.</summary>
    public static double Ber(double qFactor) =>
        qFactor <= 0 ? 0.5 : Math.Max(BerFloor, QFactorFromBer.BerAt(qFactor));

    /// <summary>Highest Q reachable at any power: the ideal RIN limit scaled by (1 − 1/ER)/(1 + 1/ER).</summary>
    public static double RinLimitedQ(NoiseModel noise, double extinctionRatioDb)
    {
        double space = SpaceFraction(extinctionRatioDb);
        return RequiredReceivedPower.RinLimitedQ(noise) * (1 - space) / (1 + space);
    }

    /// <summary>Mark power in W reaching <paramref name="targetQ"/>, or +∞ when RIN caps Q below it.</summary>
    public static double MarkPowerWatts(double targetQ, NoiseModel noise, double extinctionRatioDb)
    {
        if (!double.IsFinite(targetQ) || targetQ <= 0) throw new ArgumentOutOfRangeException(nameof(targetQ));
        ArgumentNullException.ThrowIfNull(noise);
        if (targetQ >= RinLimitedQ(noise, extinctionRatioDb)) return double.PositiveInfinity;
        double high = SearchStartWatts;
        for (int i = 0; QFactor(high, noise, extinctionRatioDb) < targetQ; i++)
        {
            if (i == MaxExpansions) return double.PositiveInfinity;
            high *= SearchExpansion;
        }
        return Bisect(targetQ, noise, extinctionRatioDb, high / SearchExpansion, high);
    }

    private static double Bisect(double targetQ, NoiseModel noise, double extinctionRatioDb, double low, double high)
    {
        for (int i = 0; i < BisectionSteps; i++)
        {
            double middle = Math.Sqrt(low * high);
            if (QFactor(middle, noise, extinctionRatioDb) < targetQ) low = middle;
            else high = middle;
        }
        return high;
    }

    private static double SigmaAmpere(double watts, NoiseModel noise) =>
        noise.TotalSigmaOpticalPower(watts) * noise.ResponsivityAPerW;
}
