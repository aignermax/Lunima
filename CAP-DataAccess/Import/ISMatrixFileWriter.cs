using CAP_DataAccess.Persistence.PIR;

namespace CAP_DataAccess.Import;

/// <summary>Writes an effective numeric snapshot for lossless S-matrix exchange.</summary>
public interface ISMatrixFileWriter
{
    /// <summary>Native S-matrix exchange extension.</summary>
    public const string Extension = ".smatrix";

    /// <summary>Writes the snapshot to the selected file.</summary>
    Task SaveAsync(string path, ComponentSMatrixData data, CancellationToken token = default);
}
