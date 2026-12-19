using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.NativeGdsExport;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core;
using CAP_Core.Routing.InterconnectRouting;
using CAP_Core.Routing.MetalRouting;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Export.NativeGds;

/// <summary>
/// Drives the experimental native (Python-free) GDS export from the Export menu: asks for a
/// file, captures the design on the UI thread, builds and writes the GDSII off the UI thread,
/// and reports placeholders and warnings to the status bar and error console. Invoking the
/// command again while an export runs cancels it.
/// </summary>
public partial class NativeGdsExportViewModel : ObservableObject
{
    private readonly NativeGdsExportService _service;
    private readonly DesignCanvasViewModel _canvas;
    private readonly ErrorConsoleService? _errorConsole;
    private CancellationTokenSource? _cancellation;
    private bool _isChoosingFile;

    /// <summary>True while an export runs; the menu entry then offers cancel.</summary>
    [ObservableProperty]
    private bool _isExporting;

    /// <summary>Last status line (also pushed through <see cref="UpdateStatus"/>).</summary>
    [ObservableProperty]
    private string _statusText = string.Empty;

    /// <summary>Result of the last successful export, or null.</summary>
    [ObservableProperty]
    private NativeGdsExportResult? _lastResult;

    /// <summary>Creates the view-model.</summary>
    public NativeGdsExportViewModel(NativeGdsExportService service, DesignCanvasViewModel canvas, ErrorConsoleService? errorConsole = null)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _canvas = canvas ?? throw new ArgumentNullException(nameof(canvas));
        _errorConsole = errorConsole;
    }

    /// <summary>Supplies the save-file dialog (desktop picker or the web app's download bridge).</summary>
    public Func<IFileDialogService?>? FileDialogsProvider { get; set; }

    /// <summary>Supplies the loaded component templates, used to find imported GDS cells.</summary>
    public Func<IEnumerable<ComponentTemplate>>? TemplateLibraryProvider { get; set; }

    /// <summary>Supplies the global interconnect settings (waveguide width/layer).</summary>
    public Func<InterconnectSettings>? InterconnectProvider { get; set; }

    /// <summary>Supplies the active process metal routing spec.</summary>
    public Func<MetalRoutingSpec>? MetalSpecProvider { get; set; }

    /// <summary>The active process' waveguide core layer (default core layer of unstamped routes).</summary>
    public Func<(int Layer, int DataType)?>? CoreLayerProvider { get; set; }

    /// <summary>Status-bar sink.</summary>
    public Action<string>? UpdateStatus { get; set; }

    /// <summary>Wires the shell's file dialogs, templates, interconnect, metal spec, status bar and process core layer in one call.</summary>
    public void Connect(
        Func<IFileDialogService?> fileDialogs, Func<IEnumerable<ComponentTemplate>> templates,
        Func<InterconnectSettings> interconnect, Func<MetalRoutingSpec> metalSpec, Action<string> updateStatus,
        Func<(int Layer, int DataType)?>? coreLayer = null)
    {
        CoreLayerProvider = coreLayer;
        FileDialogsProvider = fileDialogs;
        TemplateLibraryProvider = templates;
        InterconnectProvider = interconnect;
        MetalSpecProvider = metalSpec;
        UpdateStatus = updateStatus;
    }

    /// <summary>
    /// Export entry point of the menu. Concurrent invocations are allowed on purpose: the
    /// second click while an export runs cancels it instead of being swallowed.
    /// </summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ExportOrCancelAsync()
    {
        if (IsExporting)
        {
            Cancel();
            return;
        }
        if (_isChoosingFile)
            return;
        if (FileDialogsProvider?.Invoke() is not { } dialogs)
        {
            SetStatus(Translate("Export.NotAvailable"));
            return;
        }
        if (_canvas.Components.Count == 0)
        {
            SetStatus(Translate("Export.NativeGds.NothingToExport"));
            return;
        }
        string? path;
        _isChoosingFile = true;
        try
        {
            path = await dialogs.ShowSaveFileDialogAsync(Translate("Export.NativeGds.DialogTitle"), "gds", "GDSII Files|*.gds|All Files|*.*");
        }
        finally
        {
            _isChoosingFile = false;
        }
        if (path != null)
            await ExportToAsync(path);
    }

    /// <summary>Cancels a running export.</summary>
    [RelayCommand]
    public void Cancel() => _cancellation?.Cancel();

    /// <summary>
    /// Exports the current design to <paramref name="path"/> without a dialog. Captures the
    /// design on the calling (UI) thread; the build and the file write run on a worker.
    /// </summary>
    /// <returns>The result, or null when the export was cancelled or failed.</returns>
    public async Task<NativeGdsExportResult?> ExportToAsync(string path)
    {
        if (IsExporting)
            return null;
        using var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        IsExporting = true;
        SetStatus(Translate("Export.NativeGds.Exporting"));
        try
        {
            var snapshot = NativeGdsSnapshotFactory.Capture(
                _canvas, TemplateLibraryProvider?.Invoke(), InterconnectProvider?.Invoke(), MetalSpecProvider?.Invoke(),
                CoreLayerProvider?.Invoke());
            var result = await _service.ExportAsync(snapshot, path, cancellation.Token);
            LastResult = result;
            ReportToConsole(result);
            SetStatus(string.Format(Translate("Export.NativeGds.Exported"), Path.GetFileName(path),
                result.Report.ComponentCount, result.Report.PlaceholderComponents.Count));
            return result;
        }
        catch (OperationCanceledException)
        {
            SetStatus(Translate("Export.NativeGds.Cancelled"));
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // An export must never take the app down: anything else is reported, not rethrown.
            _errorConsole?.LogError($"Native GDS export failed: {ex.Message}", ex);
            SetStatus(string.Format(Translate("Export.NativeGds.Failed"), ex.Message));
            return null;
        }
        finally
        {
            _cancellation = null;
            IsExporting = false;
        }
    }

    private void ReportToConsole(NativeGdsExportResult result)
    {
        if (_errorConsole == null)
            return;
        var report = result.Report;
        _errorConsole.LogInfo(
            $"Native GDS export: {result.Path} ({result.ByteCount} bytes, {report.CellCount} cells, " +
            $"{report.ComponentCount} components, {report.RoutePolygonCount} route polygons).");
        if (report.PlaceholderComponents.Count > 0)
            _errorConsole.LogWarning(
                "Native GDS export: no GDS available, exported as placeholder box + pin labels: " +
                string.Join(", ", report.PlaceholderComponents));
        foreach (var skipped in report.SkippedConnections)
            _errorConsole.LogWarning($"Native GDS export skipped a placeholder/invalid route: {skipped}");
        foreach (var warning in report.Warnings)
            _errorConsole.LogWarning($"Native GDS export: {warning}");
    }

    private void SetStatus(string text)
    {
        StatusText = text;
        UpdateStatus?.Invoke(text);
    }

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);
}
