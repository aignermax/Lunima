namespace CAP_Core.Solvers.Fdtd.FieldView.Volume;

/// <summary>
/// The steady-state light field of a 3D run at one wavelength on a downsampled voxel grid:
/// |E|², |H|² and the real part of each field component. Every array is indexed
/// <c>(k * Ny + j) * Nx + i</c> (x fastest), voxel centres spread evenly over the extent.
/// Intensities are normalised to 0…1 and components to −1…1, each by its own maximum over
/// the whole volume, so one colour scale holds for every slice.
/// </summary>
public sealed record FdtdFieldVolume
{
    /// <summary>|E|² (0…1).</summary>
    public const string ElectricIntensity = "|E|²";

    /// <summary>|H|² (0…1).</summary>
    public const string MagneticIntensity = "|H|²";

    /// <summary>Components in display order: intensities first, then the six field components.</summary>
    public static IReadOnlyList<string> ComponentOrder { get; } =
        new[] { ElectricIntensity, MagneticIntensity, "Ex", "Ey", "Ez", "Hx", "Hy", "Hz" };

    /// <summary>Voxels along x.</summary>
    public int Nx { get; init; }

    /// <summary>Voxels along y.</summary>
    public int Ny { get; init; }

    /// <summary>Voxels along z.</summary>
    public int Nz { get; init; }

    /// <summary>Lower x edge in component µm.</summary>
    public double MinX { get; init; }

    /// <summary>Upper x edge in component µm.</summary>
    public double MaxX { get; init; }

    /// <summary>Lower y edge in component µm.</summary>
    public double MinY { get; init; }

    /// <summary>Upper y edge in component µm.</summary>
    public double MaxY { get; init; }

    /// <summary>Lower z edge in µm (z = 0 is the core mid-plane).</summary>
    public double MinZ { get; init; }

    /// <summary>Upper z edge in µm.</summary>
    public double MaxZ { get; init; }

    /// <summary>Bottom of the waveguide core in µm.</summary>
    public double CoreMinZ { get; init; }

    /// <summary>Top of the waveguide core in µm.</summary>
    public double CoreMaxZ { get; init; }

    /// <summary>Wavelength of the field in µm.</summary>
    public double WavelengthUm { get; init; }

    /// <summary>Arrays by component name (see <see cref="ComponentOrder"/>).</summary>
    public IReadOnlyDictionary<string, float[]> Components { get; init; } = new Dictionary<string, float[]>();

    /// <summary>Number of voxels.</summary>
    public int VoxelCount => Nx * Ny * Nz;

    /// <summary>Components present, in display order.</summary>
    public IReadOnlyList<string> AvailableComponents =>
        ComponentOrder.Where(Components.ContainsKey).Concat(Components.Keys.Except(ComponentOrder)).ToList();

    /// <summary>True for an intensity (0…1), false for a signed component (−1…1).</summary>
    public static bool IsIntensity(string component) =>
        component is ElectricIntensity or MagneticIntensity;

    /// <summary>Array index of voxel (i, j, k).</summary>
    public int Index(int i, int j, int k) => (k * Ny + j) * Nx + i;

    /// <summary>Extent along <paramref name="axis"/> as (min, max, voxel count).</summary>
    public (double Min, double Max, int Count) Extent(FdtdVolumeAxis axis) => axis switch
    {
        FdtdVolumeAxis.X => (MinX, MaxX, Nx),
        FdtdVolumeAxis.Y => (MinY, MaxY, Ny),
        _ => (MinZ, MaxZ, Nz),
    };

    /// <summary>Centre coordinate of voxel <paramref name="index"/> along <paramref name="axis"/>.</summary>
    public double Coordinate(FdtdVolumeAxis axis, int index)
    {
        var (min, max, count) = Extent(axis);
        return min + (index + 0.5) * (max - min) / count;
    }

    /// <summary>Throws when the grid, extent or arrays are inconsistent.</summary>
    public void Validate()
    {
        if (Nx <= 0 || Ny <= 0 || Nz <= 0)
            throw new InvalidDataException($"Volume grid must be positive, got {Nx}×{Ny}×{Nz}.");
        if (!(MaxX > MinX) || !(MaxY > MinY) || !(MaxZ > MinZ))
            throw new InvalidDataException("Volume extent is empty.");
        if (Components.Count == 0)
            throw new InvalidDataException("Volume has no field components.");
        foreach (var (name, values) in Components)
            if (values.Length != VoxelCount)
                throw new InvalidDataException($"Volume component {name} has {values.Length} voxels, grid needs {VoxelCount}.");
    }
}

/// <summary>Axis a slice is taken across.</summary>
public enum FdtdVolumeAxis
{
    /// <summary>Slices are y–z planes at fixed x.</summary>
    X,

    /// <summary>Slices are x–z planes at fixed y.</summary>
    Y,

    /// <summary>Slices are x–y planes at fixed z (the chip plane).</summary>
    Z,
}
