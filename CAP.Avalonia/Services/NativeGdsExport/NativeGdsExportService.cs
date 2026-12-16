using CAP_Core.Components.Core;
using CAP_Core.Export.NativeGds;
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
public sealed class NativeGdsExportService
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
        var embedded = await LoadCellsAsync(snapshot.CellSources, report, cancellationToken).ConfigureAwait(false);
        var input = WithEmbedded(snapshot.Input, embedded);
        var library = NativeGdsLayoutBuilder.Build(input, report, cancellationToken);
        return (GdsLibraryWriter.ToBytes(library, cancellationToken), report);
    }

    /// <summary>Builds and writes the GDS file to <paramref name="path"/>.</summary>
    /// <exception cref="OperationCanceledException">The token was cancelled; nothing is written.</exception>
    public async Task<NativeGdsExportResult> ExportAsync(
        NativeGdsSnapshot snapshot, string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var (bytes, report) = await Task.Run(() => BuildAsync(snapshot, cancellationToken), cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var directory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        await File.WriteAllBytesAsync(path, bytes, CancellationToken.None).ConfigureAwait(false);
        return new NativeGdsExportResult(path, report, bytes.LongLength);
    }

    private async Task<Dictionary<Component, EmbeddedGdsCell>> LoadCellsAsync(
        IReadOnlyDictionary<Component, NativeGdsCellSource> sources, NativeGdsExportReport report,
        CancellationToken cancellationToken)
    {
        var embedder = new GdsCellEmbedder(_reader);
        var failed = new HashSet<NativeGdsCellSource>();
        var cells = new Dictionary<Component, EmbeddedGdsCell>();
        foreach (var (component, source) in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (failed.Contains(source))
                continue;
            try
            {
                cells[component] = await embedder.LoadAsync(source.GdsPath, source.CellName, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                failed.Add(source);
                report.Warnings.Add(
                    $"GDS cell '{source.CellName}' from '{source.GdsPath}' could not be read ({ex.Message}) — exported as a placeholder.");
            }
        }
        return cells;
    }

    private static NativeGdsDesignInput WithEmbedded(NativeGdsDesignInput input, IReadOnlyDictionary<Component, EmbeddedGdsCell> embedded) => new()
    {
        Components = input.Components,
        Connections = input.Connections,
        CanvasFrozenPaths = input.CanvasFrozenPaths,
        Interconnect = input.Interconnect,
        Metal = input.Metal,
        DieOutlines = input.DieOutlines,
        CompanionProvider = input.CompanionProvider,
        EmbeddedCells = embedded,
        ArcToleranceMicrometers = input.ArcToleranceMicrometers,
        TopCellName = input.TopCellName,
    };
}
