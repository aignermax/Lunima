using CAP_Core.Analysis.EyeDiagram;

namespace CAP_Core.Analysis.LinkAnalysis;

/// <summary>
/// Closed-form receiver sensitivity on the ideal on-off-keying noise budget of
/// <see cref="ReceiverNoiseBudget"/> (space level zero, no ISI): the mark power at which
/// Q = I₁/(σ₁+σ₀) reaches a target. With σ₀² = σ_th²+σ_dark², σ₁² = σ₀² + a·I₁ + r·I₁²
/// (a = 2qB shot, r = RIN·B), squaring Q(σ₁+σ₀) = I₁ gives
/// I₁ = (2Qσ₀ + Q²a)/(1 − Q²r) exactly. The coefficients are read from <see cref="NoiseModel"/>
/// itself, so the solve scales shot, thermal and RIN noise exactly as the BER estimate does.
/// </summary>
public static class RequiredReceivedPower
{
    private const double ReferencePowerWatts = 1.0;

    /// <summary>Mark power in W reaching <paramref name="targetQ"/>, or +∞ when RIN caps Q below the target.</summary>
    /// <param name="targetQ">Required Q factor, positive.</param>
    /// <param name="noise">Receiver noise model (detector, bandwidth, RIN).</param>
    public static double MarkPowerWatts(double targetQ, NoiseModel noise)
    {
        if (!double.IsFinite(targetQ) || targetQ <= 0) throw new ArgumentOutOfRangeException(nameof(targetQ));
        ArgumentNullException.ThrowIfNull(noise);
        double denominator = 1 - targetQ * targetQ * RinCoefficient(noise);
        if (denominator <= 0) return double.PositiveInfinity;
        double spaceSigma = noise.TotalSigmaOpticalPower(0) * noise.ResponsivityAPerW;
        double current = (2 * targetQ * spaceSigma + targetQ * targetQ * ShotCoefficient(noise)) / denominator;
        return current / noise.ResponsivityAPerW;
    }

    /// <summary>Highest Q the laser RIN allows at any power (1/√(RIN·B)); +∞ without RIN.</summary>
    public static double RinLimitedQ(NoiseModel noise)
    {
        double r = RinCoefficient(noise);
        return r > 0 ? 1 / Math.Sqrt(r) : double.PositiveInfinity;
    }

    /// <summary>a = σ_shot²/I = 2qB, in A.</summary>
    private static double ShotCoefficient(NoiseModel noise)
    {
        double sigma = noise.ShotNoiseSigmaAmpere(ReferencePowerWatts);
        return sigma * sigma / noise.PhotocurrentAmps(ReferencePowerWatts);
    }

    /// <summary>r = σ_RIN²/I² = 10^(RIN/10)·B, dimensionless.</summary>
    private static double RinCoefficient(NoiseModel noise)
    {
        double sigma = noise.RinNoiseSigmaAmpere(ReferencePowerWatts);
        double current = noise.PhotocurrentAmps(ReferencePowerWatts);
        return sigma * sigma / (current * current);
    }
}
