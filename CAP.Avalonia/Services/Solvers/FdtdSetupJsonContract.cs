using System.Text.Json;
using CAP_Core.Solvers.Fdtd.Setup;

namespace CAP.Avalonia.Services.Solvers;

/// <summary>Shared setup JSON emitted by the Meep and Tidy3D bridges.</summary>
public static class FdtdSetupJsonContract
{
    /// <summary>Reads optional geometry; invalid setup never discards a successful S-matrix.</summary>
    public static FdtdSetup? TryRead(JsonElement root, out string? error)
    {
        error = root.TryGetProperty("setup_error", out var diagnostic) && diagnostic.ValueKind == JsonValueKind.String
            ? diagnostic.GetString() : null;
        if (!root.TryGetProperty("setup", out var setup) || setup.ValueKind == JsonValueKind.Null)
            return null;
        try
        {
            var result = new FdtdSetup(Vector(setup.GetProperty("cell_min")),
                Vector(setup.GetProperty("cell_max")),
                setup.GetProperty("pml").EnumerateArray().Select(Vector).ToArray(),
                Planes(setup.GetProperty("sources")), Planes(setup.GetProperty("monitors")),
                setup.GetProperty("wavelength").GetDouble(), setup.GetProperty("is_3d").GetBoolean());
            result.Validate();
            return result;
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException
                                      or KeyNotFoundException or FormatException)
        {
            error = $"Malformed setup: {ex.Message}";
            return null;
        }
    }

    private static double[] Vector(JsonElement value) => value.EnumerateArray().Select(v => v.GetDouble()).ToArray();

    private static FdtdSetupPlane[] Planes(JsonElement array) => array.EnumerateArray().Select(p =>
        new FdtdSetupPlane(Vector(p.GetProperty("center")), Vector(p.GetProperty("size")),
            p.GetProperty("port").GetString() ?? string.Empty, Vector(p.GetProperty("direction")))).ToArray();
}
