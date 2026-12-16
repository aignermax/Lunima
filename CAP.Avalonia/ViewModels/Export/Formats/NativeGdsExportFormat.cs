using System.ComponentModel;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Export.NativeGds;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Export.Formats;

/// <summary>
/// Export menu entry for the experimental native GDS export (no Python). While an export
/// runs, the entry relabels itself to "cancel" and a click cancels the run.
/// </summary>
public sealed class NativeGdsExportFormat : ObservableObject, IExportFormat
{
    private readonly NativeGdsExportViewModel _viewModel;

    /// <summary>Wraps the native GDS export view-model.</summary>
    public NativeGdsExportFormat(NativeGdsExportViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _viewModel.PropertyChanged += OnViewModelChanged;
    }

    /// <summary>The view-model behind the entry (status, last result, cancel).</summary>
    public NativeGdsExportViewModel ViewModel => _viewModel;

    /// <inheritdoc/>
    public string Name => LocalizationService.Instance.Translate(
        _viewModel.IsExporting ? "Export.NativeGds.CancelName" : "Export.NativeGds.Name");

    /// <inheritdoc/>
    public string Icon => "⚡";

    /// <inheritdoc/>
    public string Description => LocalizationService.Instance.Translate("Export.NativeGds.Description");

    /// <inheritdoc/>
    public string Background => "#4d4d3d";

    /// <inheritdoc/>
    public IAsyncRelayCommand ExportCommand => _viewModel.ExportOrCancelCommand;

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NativeGdsExportViewModel.IsExporting))
            OnPropertyChanged(nameof(Name));
    }
}
