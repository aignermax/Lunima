using CAP_Core.Solvers.Fdtd.FieldView;
using CAP_Core.Solvers.Fdtd.FieldView.Volume;

namespace UnitTests.Solvers.Fdtd.FieldView.Volume;

/// <summary>
/// Deterministic stand-in for the 3D field of the synthetic 90° bend: the mode is a Gaussian
/// around the bend's centre line in the chip plane and around the core mid-plane (z = 0) in
/// height, with a 220 nm core and the stack of the 3D recipe (cell 4.22 µm high).
/// Ey and Hz carry the travelling wave; Ex, Ez, Hx, Hy are weaker.
/// </summary>
internal static class SyntheticFieldVolumeFactory
{
    public const double CoreHalfHeight = 0.11;
    public const double CellHalfHeight = 2.11;
    private const double ModeWidthSquared = 0.05;
    private const double ModeHeightSquared = 0.03;
    private const double WaveNumber = 2 * Math.PI * 2.4 / 1.55;

    /// <summary>Volume of <paramref name="nx"/>×<paramref name="ny"/>×<paramref name="nz"/> voxels.</summary>
    public static FdtdFieldVolume Bend(int nx = 40, int ny = 40, int nz = 24)
    {
        var volume = new FdtdFieldVolume
        {
            Nx = nx, Ny = ny, Nz = nz,
            MinX = SyntheticFieldFactory.MinX, MaxX = SyntheticFieldFactory.MaxX,
            MinY = SyntheticFieldFactory.MinY, MaxY = SyntheticFieldFactory.MaxY,
            MinZ = -CellHalfHeight, MaxZ = CellHalfHeight,
            CoreMinZ = -CoreHalfHeight, CoreMaxZ = CoreHalfHeight,
            WavelengthUm = 1.55,
        };
        var mode = Fill(volume, (s, d, z) => Gauss(d, z));
        var wave = Fill(volume, (s, d, z) => Gauss(d, z) * Math.Cos(WaveNumber * s));
        var weak = Fill(volume, (s, d, z) => 0.2 * Gauss(d, z) * Math.Sin(WaveNumber * s));
        var intensity = Normalise(mode.Select(m => m * m).ToArray());
        (wave, weak) = (Normalise(wave), Normalise(weak));
        return volume with
        {
            Components = new Dictionary<string, float[]>
            {
                [FdtdFieldVolume.ElectricIntensity] = intensity,
                [FdtdFieldVolume.MagneticIntensity] = intensity.ToArray(),
                ["Ex"] = weak, ["Ey"] = wave, ["Ez"] = weak,
                ["Hx"] = weak, ["Hy"] = weak, ["Hz"] = wave,
            },
        };
    }

    /// <summary>The synthetic 2D bend field carrying this volume, as a 3D run would deliver it.</summary>
    public static FdtdFieldData FieldWithVolume() =>
        SyntheticFieldFactory.Bend() with { Is3D = true, SnapshotComponent = "Hz", SourceLabel = "Meep 3D", Volume = Bend() };

    private static float[] Normalise(float[] data)
    {
        var peak = data.Max(Math.Abs);
        return data.Select(v => v / peak).ToArray();
    }

    private static double Gauss(double distance, double z) =>
        Math.Exp(-distance * distance / ModeWidthSquared - z * z / ModeHeightSquared);

    private static float[] Fill(FdtdFieldVolume volume, Func<double, double, double, double> valueAt)
    {
        var data = new float[volume.VoxelCount];
        for (int k = 0; k < volume.Nz; k++)
            for (int j = 0; j < volume.Ny; j++)
                for (int i = 0; i < volume.Nx; i++)
                {
                    var (s, d) = SyntheticFieldFactory.ToBendCoordinates(
                        volume.Coordinate(FdtdVolumeAxis.X, i), volume.Coordinate(FdtdVolumeAxis.Y, j));
                    data[volume.Index(i, j, k)] = (float)valueAt(s, d, volume.Coordinate(FdtdVolumeAxis.Z, k));
                }
        return data;
    }
}
