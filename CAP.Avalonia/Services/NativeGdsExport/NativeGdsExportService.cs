using CAP_Core.Export.NativeGds;
using CAP_Core.Export.NativeGds.Gdsii;
using CAP_DataAccess.Export.NativeGds;
using CAP_DataAccess.Import.Gds;

namespace CAP.Avalonia.Services.NativeGdsExport;

/// <summary>Outcome of one native GDS export.</summary>
/// <param name="Path">The written file.</param>
/// <param name="Report">What was written and what could not be carried.</param>
/// <param name="ByteCount">File size in bytes.</param>
public sealed record NativeGdsExportResult(string Path, NativeGdsExportReport Report, long ByteCount);

/// <summary>
/// Runs the native (Python-free) GDS export of a captured <see cref="NativeGdsSnapshot"/>:
/// reads the real GDS cells of imported components, builds the layout with
/// <see cref="NativeGdsLayoutBuilder"/> and writes the GDSII file. Everything here runs off
/// the UI thread; capture the snapshot on the UI thread first.
/// </summary>
public class NativeGdsExportService
{
    private readonly IGdsSourceReader _reader;

    /// <summary>Creates the service over the shared GDS source reader (also used by the GDS import).</summary>
    public NativeGdsExportService(IGdsSourceReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _reader = reader;
    }

    /// <summary>Builds the GDS bytes for <paramref name="snapshot"/>.</summary>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public async Task<(byte[] Bytes, NativeGdsExportReport Report)> BuildAsync(
        NativeGdsSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var report = new NativeGdsExportReport();
        var embedded = await LoadCellsAsync(snapshot.Design.CellSources, report, cancellationToken).ConfigureAwait(false);
        var library = NativeGdsLayoutBuilder.Build(snapshot.Design, embedded, report, cancellationToken);
        return (GdsLibraryWriter.ToBytes(library, cancellationToken), report);
    }

    /// <summary>
    /// Builds and writes the GDS file to <paramref name="path"/>. The bytes go to a temporary
    /// file in the same folder first and replace the target in one rename, so a failed or
    /// cancelled export never leaves a truncated file behind.
    /// </summary>
    /// <exception cref="OperationCanceledException">The token was cancelled; nothing is written.</exception>
    public virtual async Task<NativeGdsExportResult> ExportAsync(
        NativeGdsSnapshot snapshot, string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var (bytes, report) = await Task.Run(() => BuildAsync(snapshot, cancellationToken), cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var fullPath = System.IO.Path.GetFullPath(path);
        var directory = System.IO.Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        var temporary = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, bytes, CancellationToken.None).ConfigureAwait(false);
            File.Move(temporary, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
        return new NativeGdsExportResult(path, report, bytes.LongLength);
    }

    /// <summary>
    /// Loads every source once. A source that fails for any reason — missing file, broken GDS,
    /// a reader bug — falls back to a placeholder with a warning instead of failing the export.
    /// </summary>
    private async Task<Dictionary<GdsCellSource, EmbeddedGdsCell>> LoadCellsAsync(
        IEnumerable<GdsCellSource> sources, NativeGdsExportReport report, CancellationToken cancellationToken)
    {
        var embedder = new GdsCellEmbedder(_reader);
        var cells = new Dictionary<GdsCellSource, EmbeddedGdsCell>();
        foreach (var source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                cells[source] = await embedder.LoadAsync(source, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
            {
                report.Warnings.Add(
                    $"GDS cell '{source.CellName}' from '{source.GdsPath}' could not be read ({ex.Message}) — exported as a placeholder.");
            }
        }
        return cells;
    }
}
