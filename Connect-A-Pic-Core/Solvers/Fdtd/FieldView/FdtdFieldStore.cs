using System.Security.Cryptography;
using System.Text;
namespace CAP_Core.Solvers.Fdtd.FieldView;

/// <summary>
/// Per-user store of computed fields, one budget-checked file per component S-matrix
/// scope, kept next to (not inside) the design: saving a design never carries the
/// field along, so designs do not grow. A newer run of the same scope replaces the file.
/// </summary>
public sealed class FdtdFieldStore
{
    private readonly string _directory;

    /// <summary>Store under <paramref name="directory"/> (created on first save).</summary>
    public FdtdFieldStore(string directory) =>
        _directory = directory ?? throw new ArgumentNullException(nameof(directory));

    /// <summary>
    /// Fits the field into <see cref="FdtdFieldBudget.MaxEncodedBytes"/> and writes it.
    /// Returns the stored (possibly reduced) field and its size on disk.
    /// </summary>
    public (FdtdFieldData Field, int Bytes) Save(string scopeKey, FdtdFieldData field)
    {
        var (fitted, bytes) = FdtdFieldBudget.Fit(field);
        Directory.CreateDirectory(_directory);
        var path = PathFor(scopeKey);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, overwrite: true);
        return (fitted, bytes.Length);
    }

    /// <summary>
    /// The stored field of <paramref name="scopeKey"/>, or null when there is none.
    /// A corrupt file is reported through <paramref name="error"/> instead of throwing.
    /// </summary>
    public FdtdFieldData? TryLoad(string scopeKey, out string? error)
    {
        error = null;
        var path = PathFor(scopeKey);
        if (!File.Exists(path))
            return null;
        try
        {
            return FdtdFieldCodec.Decode(File.ReadAllBytes(path));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            error = $"Stored FDTD field '{path}' could not be read: {ex.Message}";
            return null;
        }
    }

    /// <summary>File that holds the field of <paramref name="scopeKey"/>.</summary>
    public string PathFor(string scopeKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(scopeKey);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(scopeKey)));
        return Path.Combine(_directory, hash[..32].ToLowerInvariant() + FdtdFieldCodec.FileExtension);
    }
}
