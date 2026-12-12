using System.Text.Json;
using CAP_Core.Solvers.Fdtd.FieldView.Volume;

namespace CAP.Avalonia.Services.Solvers;

/// <summary>
/// Reads the optional <c>"volume"</c> object inside the bridge's field (written by
/// <c>scripts/fdtd_field_volume.py</c> for 3D runs): voxel grid, µm extent, the core's z range
/// and one base64 float16 array per component, x fastest.
/// </summary>
public static class FdtdFieldVolumeJsonContract
{
    /// <summary>
    /// Parses the volume of <paramref name="field"/>, or null when there is none. A malformed
    /// volume is reported in <paramref name="error"/> and dropped, so the 2D maps of the same
    /// run still show.
    /// </summary>
    public static FdtdFieldVolume? TryRead(JsonElement field, out string? error)
    {
        error = field.TryGetProperty("volume_error", out var ve) && ve.ValueKind == JsonValueKind.String
            ? ve.GetString()
            : null;
        if (!field.TryGetProperty("volume", out var v) || v.ValueKind != JsonValueKind.Object)
            return null;
        try
        {
            var volume = Read(v);
            volume.Validate();
            return volume;
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException or KeyNotFoundException
                                       or InvalidOperationException)
        {
            error = $"Malformed field volume: {ex.Message}";
            return null;
        }
    }

    private static FdtdFieldVolume Read(JsonElement v)
    {
        var names = v.GetProperty("components").EnumerateArray().Select(c => c.GetString() ?? string.Empty).ToList();
        var arrays = v.GetProperty("data_f16").EnumerateArray()
            .Select(a => FdtdFieldJsonContract.DecodeHalfs(a.GetString() ?? string.Empty)).ToList();
        if (names.Count != arrays.Count)
            throw new InvalidDataException($"Volume lists {names.Count} components but carries {arrays.Count} arrays.");
        return new FdtdFieldVolume
        {
            Nx = v.GetProperty("nx").GetInt32(),
            Ny = v.GetProperty("ny").GetInt32(),
            Nz = v.GetProperty("nz").GetInt32(),
            MinX = v.GetProperty("x_min").GetDouble(),
            MaxX = v.GetProperty("x_max").GetDouble(),
            MinY = v.GetProperty("y_min").GetDouble(),
            MaxY = v.GetProperty("y_max").GetDouble(),
            MinZ = v.GetProperty("z_min").GetDouble(),
            MaxZ = v.GetProperty("z_max").GetDouble(),
            CoreMinZ = v.GetProperty("core_z_min").GetDouble(),
            CoreMaxZ = v.GetProperty("core_z_max").GetDouble(),
            WavelengthUm = v.GetProperty("wavelength").GetDouble(),
            Components = names.Zip(arrays).ToDictionary(p => p.First, p => p.Second),
        };
    }
}
