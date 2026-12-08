namespace CAP_Core.Analysis.EyeDiagram;

/// <summary>Independent RMS current contributions, in amperes.</summary>
public sealed record NoiseContributions(double ShotAmpere, double ThermalAmpere,
    double DarkCurrentAmpere, double RinAmpere, double TotalAmpere);

/// <summary>Ideal OOK receiver estimate: supplied mark power, zero space power, no ISI.</summary>
public sealed record ReceiverNoiseBudget(double MarkPowerWatts, double Snr, double QFactor, double Ber,
    NoiseContributions Mark, NoiseContributions Space)
{
    /// <summary>Computes linear mark SNR = I1²/σ1² and Q = (I1-I0)/(σ1+σ0).</summary>
    public static ReceiverNoiseBudget Calculate(double markPowerWatts, NoiseModel noise)
    {
        if (!double.IsFinite(markPowerWatts) || markPowerWatts < 0)
            throw new ArgumentOutOfRangeException(nameof(markPowerWatts));
        ArgumentNullException.ThrowIfNull(noise);
        var mark = Contributions(markPowerWatts, noise);
        var space = Contributions(0, noise);
        double signal = noise.PhotocurrentAmps(markPowerWatts);
        double q = signal == 0 ? 0 : signal / (mark.TotalAmpere + space.TotalAmpere);
        double snr = signal == 0 ? 0 : Math.Pow(signal / mark.TotalAmpere, 2);
        return new(markPowerWatts, snr, q, q == 0 ? 0.5 : 0.5 * BerEstimator.Erfc(q / Math.Sqrt(2)), mark, space);
    }

    private static NoiseContributions Contributions(double watts, NoiseModel noise)
        => new(noise.ShotNoiseSigmaAmpere(watts), noise.ThermalNoiseSigmaAmpere(),
            noise.DarkCurrentNoiseSigmaAmpere(), noise.RinNoiseSigmaAmpere(watts),
            noise.TotalSigmaOpticalPower(watts) * noise.ResponsivityAPerW);
}
