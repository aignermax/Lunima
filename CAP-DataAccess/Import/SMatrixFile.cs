using System.Globalization;
using System.Numerics;
using System.Text.Json;
using CAP_DataAccess.Persistence.PIR;

namespace CAP_DataAccess.Import;

/// <summary>Lossless, named-port JSON exchange using the native matrix representation.</summary>
public sealed class SMatrixFile : ISParameterImporter, ISMatrixFileWriter
{
    /// <summary>File extension for native S-matrix exchange.</summary>
    public const string Extension = ISMatrixFileWriter.Extension;

    /// <inheritdoc/>
    public IReadOnlyList<string> SupportedExtensions { get; } = [Extension];

    /// <summary>Writes a validated snapshot without rounding complex values or wavelengths.</summary>
    public async Task SaveAsync(string path, ComponentSMatrixData data, CancellationToken token = default)
    {
        ToImported(data, path);
        var json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, json, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    /// <inheritdoc/>
    public async Task<ImportedSParameters> ImportAsync(string filePath)
    {
        await using var stream = File.OpenRead(filePath);
        var data = await JsonSerializer.DeserializeAsync<ComponentSMatrixData>(stream).ConfigureAwait(false)
            ?? throw new SParameterImportException("Empty S-matrix file.");
        return ToImported(data, filePath);
    }

    private static ImportedSParameters ToImported(ComponentSMatrixData data, string path)
    {
        if (data.Wavelengths == null || data.Wavelengths.Count == 0)
            throw new SParameterImportException("No wavelengths in S-matrix file.");
        var result = new ImportedSParameters { SourceFormat = "Lunima S-matrix", SourceFilePath = path };
        result.Metadata[ImportedSParameters.SourceNoteMetadataKey] = data.SourceNote ?? "";
        result.Metadata[ImportedSParameters.DimensionalityMetadataKey] = data.Dimensionality ?? "";
        foreach (var (key, entry) in data.Wavelengths)
        {
            if (!int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var wavelength) || wavelength <= 0
                || entry == null || entry.Rows <= 0 || entry.Rows != entry.Cols
                || entry.Real == null || entry.Imag == null
                || entry.Real.Count != (long)entry.Rows * entry.Cols || entry.Imag.Count != entry.Real.Count
                || entry.PortNames == null || entry.PortNames.Count != entry.Rows
                || entry.PortNames.Any(string.IsNullOrWhiteSpace)
                || entry.PortNames.Distinct(StringComparer.Ordinal).Count() != entry.Rows
                || entry.Real.Any(v => !double.IsFinite(v)) || entry.Imag.Any(v => !double.IsFinite(v)))
                throw new SParameterImportException("Invalid S-matrix wavelength, dimensions, ports or values.");
            if (result.PortCount == 0)
            {
                result.PortCount = entry.Rows;
                result.PortNames = [.. entry.PortNames];
            }
            if (entry.Rows != result.PortCount || result.PortNames.Any(p => !entry.PortNames.Contains(p)))
                throw new SParameterImportException("Wavelengths must describe the same ports.");
            var indices = result.PortNames.Select(name => entry.PortNames.IndexOf(name)).ToArray();
            var matrix = new Complex[result.PortCount, result.PortCount];
            for (var row = 0; row < result.PortCount; row++)
                for (var col = 0; col < result.PortCount; col++)
                {
                    var index = indices[row] * entry.Cols + indices[col];
                    matrix[row, col] = new Complex(entry.Real[index], entry.Imag[index]);
                }
            if (!result.SMatricesByWavelengthNm.TryAdd(wavelength, matrix))
                throw new SParameterImportException("Duplicate wavelength in S-matrix file.");
        }
        return result;
    }
}
