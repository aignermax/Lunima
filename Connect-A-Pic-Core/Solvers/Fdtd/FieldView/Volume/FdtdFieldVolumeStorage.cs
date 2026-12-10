namespace CAP_Core.Solvers.Fdtd.FieldView.Volume;

/// <summary>
/// JSON header of a stored field volume. The component arrays follow the 2D maps of the
/// field file as float16 in <see cref="Components"/> order. Files without it (2D runs and
/// fields stored before 3D) read as fields without a volume.
/// </summary>
internal sealed class FdtdFieldVolumeHeader
{
    public int Nx { get; set; }
    public int Ny { get; set; }
    public int Nz { get; set; }
    public double MinX { get; set; }
    public double MaxX { get; set; }
    public double MinY { get; set; }
    public double MaxY { get; set; }
    public double MinZ { get; set; }
    public double MaxZ { get; set; }
    public double CoreMinZ { get; set; }
    public double CoreMaxZ { get; set; }
    public double WavelengthUm { get; set; }
    public string[] Components { get; set; } = Array.Empty<string>();

    /// <summary>Largest voxel count a stored volume may claim; real volumes stay far below.</summary>
    public const long MaxVoxels = 512L * 512 * 512;

    public static FdtdFieldVolumeHeader From(FdtdFieldVolume volume) => new()
    {
        Nx = volume.Nx, Ny = volume.Ny, Nz = volume.Nz,
        MinX = volume.MinX, MaxX = volume.MaxX, MinY = volume.MinY, MaxY = volume.MaxY,
        MinZ = volume.MinZ, MaxZ = volume.MaxZ, CoreMinZ = volume.CoreMinZ, CoreMaxZ = volume.CoreMaxZ,
        WavelengthUm = volume.WavelengthUm,
        Components = volume.AvailableComponents.ToArray(),
    };

    /// <summary>Rejects a damaged header before any array is allocated.</summary>
    public void EnsureComplete()
    {
        if (Components == null || Components.Length == 0 || Components.Any(c => c == null))
            throw new InvalidDataException("Field volume header is incomplete.");
        if (Nx <= 0 || Ny <= 0 || Nz <= 0 || (long)Nx * Ny * Nz > MaxVoxels)
            throw new InvalidDataException($"Field volume grid {Nx}x{Ny}x{Nz} is out of range.");
    }

    public FdtdFieldVolume ToVolume(IReadOnlyList<float[]> arrays) => new()
    {
        Nx = Nx, Ny = Ny, Nz = Nz,
        MinX = MinX, MaxX = MaxX, MinY = MinY, MaxY = MaxY, MinZ = MinZ, MaxZ = MaxZ,
        CoreMinZ = CoreMinZ, CoreMaxZ = CoreMaxZ, WavelengthUm = WavelengthUm,
        Components = Components.Zip(arrays).ToDictionary(pair => pair.First, pair => pair.Second),
    };
}

/// <summary>Halves a field volume's grid so a stored field fits its size budget.</summary>
public static class FdtdFieldVolumeResampler
{
    /// <summary>Smallest side the budget halves a volume axis to; coarser, the waveguide core blurs away.</summary>
    public const int MinSide = 24;

    /// <summary>True when the volume can still be halved.</summary>
    public static bool CanHalve(FdtdFieldVolume volume) =>
        Math.Max(volume.Nx, Math.Max(volume.Ny, volume.Nz)) / 2 >= MinSide;

    /// <summary>
    /// Averages 2×2×2 voxel blocks along every axis longer than <see cref="MinSide"/> and
    /// renormalises each component to its new maximum, so the fixed colour scale still spans it.
    /// An odd axis ends in a partial block; its extent grows to whole blocks so voxel centres
    /// stay where the averaged samples are.
    /// </summary>
    public static FdtdFieldVolume Halve(FdtdFieldVolume volume)
    {
        ArgumentNullException.ThrowIfNull(volume);
        var fx = volume.Nx / 2 >= MinSide ? 2 : 1;
        var fy = volume.Ny / 2 >= MinSide ? 2 : 1;
        var fz = volume.Nz / 2 >= MinSide ? 2 : 1;
        var (nx, ny, nz) = ((volume.Nx + fx - 1) / fx, (volume.Ny + fy - 1) / fy, (volume.Nz + fz - 1) / fz);
        var components = volume.Components.ToDictionary(pair => pair.Key,
            pair => Normalise(Average(volume, pair.Value, fx, fy, fz, nx, ny, nz)));
        return volume with
        {
            Nx = nx, Ny = ny, Nz = nz, Components = components,
            MaxX = WholeBlocksMax(volume.MinX, volume.MaxX, volume.Nx, fx, nx),
            MaxY = WholeBlocksMax(volume.MinY, volume.MaxY, volume.Ny, fy, ny),
            MaxZ = WholeBlocksMax(volume.MinZ, volume.MaxZ, volume.Nz, fz, nz),
        };
    }

    private static double WholeBlocksMax(double min, double max, int count, int factor, int blocks) =>
        min + blocks * factor * (max - min) / count;

    private static float[] Average(FdtdFieldVolume v, float[] data, int fx, int fy, int fz, int nx, int ny, int nz)
    {
        var result = new float[nx * ny * nz];
        for (int k = 0; k < nz; k++)
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                    result[(k * ny + j) * nx + i] = BlockMean(v, data, i * fx, j * fy, k * fz, fx, fy, fz);
        return result;
    }

    private static float BlockMean(FdtdFieldVolume v, float[] data, int i0, int j0, int k0, int fx, int fy, int fz)
    {
        double sum = 0;
        int count = 0;
        for (int k = k0; k < Math.Min(k0 + fz, v.Nz); k++)
            for (int j = j0; j < Math.Min(j0 + fy, v.Ny); j++)
                for (int i = i0; i < Math.Min(i0 + fx, v.Nx); i++)
                {
                    sum += data[v.Index(i, j, k)];
                    count++;
                }
        return (float)(sum / count);
    }

    private static float[] Normalise(float[] data)
    {
        var peak = data.Length == 0 ? 0 : data.Max(Math.Abs);
        return peak > 0 ? data.Select(x => x / peak).ToArray() : data;
    }
}
