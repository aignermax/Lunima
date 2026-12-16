namespace CAP_Core.Analysis.LinkAnalysis;

/// <summary>
/// Electrical energy per transmitted bit of one link, with its contributions:
/// E_bit = (P_launch/η_wp + E_mod·B + P_rx)/B. Every term is an explicit assumption
/// (<see cref="LinkAssumptions"/>) except the optical launch power, which comes from the source.
/// </summary>
/// <param name="LaserJoulesPerBit">Laser electrical power (launch / wall-plug efficiency) divided by the bit rate.</param>
/// <param name="ModulatorJoulesPerBit">Modulator drive energy per bit.</param>
/// <param name="ReceiverJoulesPerBit">Receiver chain power divided by the bit rate.</param>
/// <param name="Source">Source label of the energy assumptions.</param>
public sealed record LinkEnergyBudget(double LaserJoulesPerBit, double ModulatorJoulesPerBit,
    double ReceiverJoulesPerBit, string Source)
{
    /// <summary>Joules per picojoule, for display in pJ/bit.</summary>
    public const double JoulesPerPicojoule = 1e-12;

    /// <summary>Total electrical energy per bit, in J.</summary>
    public double TotalJoulesPerBit => LaserJoulesPerBit + ModulatorJoulesPerBit + ReceiverJoulesPerBit;

    /// <summary>Total electrical energy per bit, in pJ/bit.</summary>
    public double TotalPicojoulesPerBit => TotalJoulesPerBit / JoulesPerPicojoule;

    /// <summary>Energy per bit of a link launching <paramref name="launchPowerWatts"/> optical power.</summary>
    /// <param name="launchPowerWatts">Optical power the laser emits into the link, in W.</param>
    /// <param name="assumptions">Bit rate, wall-plug efficiency, modulator and receiver assumptions.</param>
    public static LinkEnergyBudget Calculate(double launchPowerWatts, LinkAssumptions assumptions)
    {
        ArgumentNullException.ThrowIfNull(assumptions);
        if (!double.IsFinite(launchPowerWatts) || launchPowerWatts < 0)
            throw new ArgumentOutOfRangeException(nameof(launchPowerWatts));
        double laserElectricalWatts = launchPowerWatts / assumptions.LaserWallPlugEfficiency;
        return new LinkEnergyBudget(
            laserElectricalWatts / assumptions.BitRateHz,
            assumptions.ModulatorDriveEnergyPerBitJoules,
            assumptions.ReceiverPowerWatts / assumptions.BitRateHz,
            assumptions.EnergySource);
    }
}
