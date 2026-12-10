using System.Security.Cryptography;
using System.Text;
namespace CAP_Core.Solvers.Fdtd.FieldView;

/// <summary>
/// Per-user store of computed fields, one budget-checked file per component S-matrix
/// scope, kept next to (not inside) the design: saving a design never carries the
/// field along, so designs do not grow. A newer run of the same scope replaces the file;
/// the store as a whole stays under <see cref="MaxTotalBytes"/> by evicting the least
/// recently used fields.
/// </summary>
public sealed class FdtdFieldStore
{
    /// <summary>Default cap on all stored fields together (about 25 components at the 2 MB budget).</summary>
    public const long DefaultMaxTotalBytes = 50L * 1024 * 1024;

    private readonly string _directory;

    /// <summary>Store under <paramref name="directory"/> (created on first save).</summary>
    public FdtdFieldStore(string directory, long maxTotalBytes = DefaultMaxTotalBytes)
    {
        _directory = directory ?? throw new ArgumentNullException(nameof(directory));
        if (maxTotalBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxTotalBytes));
        MaxTotalBytes = maxTotalBytes;
    }

    /// <summary>Size all stored fields may take together before the oldest are evicted.</summary>
    public long MaxTotalBytes { get; }

    /// <summary>
    /// Fits the field into <see cref="FdtdFieldBudget.MaxEncodedBytes"/>, writes it and
    /// evicts least recently used fields beyond <see cref="MaxTotalBytes"/>.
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
        EvictBeyondCap(keep: path);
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
            var field = FdtdFieldCodec.Decode(File.ReadAllBytes(path));
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            return field;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            error = $"Stored FDTD field '{path}' could not be read: {ex.Message}";
            return null;
        }
    }

    /// <summary>Removes the field of <paramref name="scopeKey"/>; true when one existed.</summary>
    public bool Delete(string scopeKey)
    {
        var path = PathFor(scopeKey);
        if (!File.Exists(path))
            return false;
        File.Delete(path);
        return true;
    }

    /// <summary>File that holds the field of <paramref name="scopeKey"/>.</summary>
    public string PathFor(string scopeKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(scopeKey);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(scopeKey)));
        return Path.Combine(_directory, hash[..32].ToLowerInvariant() + FdtdFieldCodec.FileExtension);
    }

    /// <summary>Deletes the least recently used fields (save or load) until the total fits.</summary>
    private void EvictBeyondCap(string keep)
    {
        var files = new DirectoryInfo(_directory).GetFiles("*" + FdtdFieldCodec.FileExtension)
            .OrderBy(file => file.LastWriteTimeUtc).ToList();
        var total = files.Sum(file => file.Length);
        foreach (var file in files)
        {
            if (total <= MaxTotalBytes)
                return;
            if (string.Equals(file.FullName, Path.GetFullPath(keep), StringComparison.OrdinalIgnoreCase))
                continue;
            total -= file.Length;
            file.Delete();
        }
    }
}
