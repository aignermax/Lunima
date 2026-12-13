using System.Text.Json;

namespace CAP_Core.Solvers.Fdtd.FieldView.Volume;

/// <summary>
/// The <c>metadata</c> entry of a field volume's .npz export: a JSON string that tells an
/// analysis script what the arrays are, so nobody reads normalised float16 real parts as
/// absolute complex fields.
/// </summary>
public static class FdtdFieldNpzMetadata
{
    /// <summary>Version of the archive layout, raised when an entry changes meaning.</summary>
    public const int FormatVersion = 1;

    /// <summary>The metadata of <paramref name="volume"/> as compact ASCII JSON.</summary>
    public static string Json(FdtdFieldVolume volume, IReadOnlyList<string> axes)
    {
        ArgumentNullException.ThrowIfNull(volume);
        var metadata = new Dictionary<string, object>
        {
            ["format_version"] = FormatVersion,
            ["axes"] = axes,
            ["shape"] = new[] { volume.Nz, volume.Ny, volume.Nx },
            ["units"] = new Dictionary<string, string>
            {
                ["coordinates"] = "um",
                ["spacing"] = "um",
                ["origin"] = "um (centre of the first voxel)",
                ["wavelength"] = "um",
                ["fields"] = "dimensionless (normalised)",
            },
            ["normalization"] = "each array divided by its own maximum magnitude over the volume: "
                                + "intensities 0..1, components -1..1; no absolute field strength",
            ["values"] = "E_intensity = |E|^2, H_intensity = |H|^2; Ex..Hz are the real part of the "
                         + "complex DFT field at one phase (imaginary part not exported)",
            ["dtype"] = "float32 in the file",
            ["quantization"] = "values were stored as float16 (about 3 significant digits)",
            ["averaging"] = "box-averaged from the Meep grid to the voxels shown",
            ["wavelength_um"] = volume.WavelengthUm,
            ["source"] = "Lunima FDTD 3D field view (Meep)",
        };
        return JsonSerializer.Serialize(metadata);
    }
}
