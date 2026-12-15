using System.Text.Json;

namespace UnitTests.Regression;

/// <summary>
/// Pinned reference of one shipped example: the expected transmission spectrum
/// per output pin. Generated once with
/// <c>LUNIMA_UPDATE_GOLDEN=1</c> and reviewed in the PR.
/// </summary>
public sealed class GoldenReference
{
    /// <summary>Sweep wavelengths (nm) this reference was generated with.</summary>
    public double[] WavelengthsNm { get; set; } = Array.Empty<double>();

    /// <summary>Expected linear transmission per output pin reference, one value per wavelength.</summary>
    public Dictionary<string, double[]> Transmission { get; set; } = new();

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    /// <summary>Reads a golden file.</summary>
    /// <param name="path">Absolute path.</param>
    /// <returns>Parsed reference.</returns>
    public static GoldenReference Read(string path)
    {
        var reference = JsonSerializer.Deserialize<GoldenReference>(
            File.ReadAllText(path), Options);
        return reference ?? new GoldenReference();
    }

    /// <summary>Writes a golden file (update mode). Creates the directory if needed.</summary>
    /// <param name="path">Absolute path.</param>
    /// <param name="reference">Reference to serialize.</param>
    public static void Write(string path, GoldenReference reference)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(reference, Options));
    }
}
