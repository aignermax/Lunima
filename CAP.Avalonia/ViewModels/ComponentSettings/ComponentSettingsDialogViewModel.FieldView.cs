using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using CAP.Avalonia.Services.Localization;
using CAP_Core.Solvers.Fdtd.Setup;
using CommunityToolkit.Mvvm.Input;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.FieldView;

namespace CAP.Avalonia.ViewModels.ComponentSettings;

/// <summary>
/// Field-view half of the dialog: keeps the light field of the last FDTD run next to
/// its S-matrix. A run's field is budget-checked and stored per user (never inside the
/// design); reopening the dialog shows the stored field of this S-matrix scope again.
/// </summary>
public partial class ComponentSettingsDialogViewModel
{
    private readonly FdtdFieldStore? _fieldStore;

    /// <summary>Heat map, animation and physics check of the component's light field.</summary>
    public FdtdFieldViewModel FieldView { get; } = new();

    private bool CanPreviewSetup => HasCurrentConfiguration && CanRecalculate
        && !IsComputing && !IsImporting && !IsAwaitingCloudConfirmation
        && ActiveFdtdService is IFdtdSetupService && _definitionTarget?.CanRun() != false;

    /// <summary>Builds the selected backend's setup without running a simulation.</summary>
    [RelayCommand(CanExecute = nameof(CanPreviewSetup))]
    private Task PreviewSetup() => _work.RunAsync(PreviewSetupCoreAsync);

    private async Task PreviewSetupCoreAsync(CancellationToken stop)
    {
        if (!CanPreviewSetup || ActiveFdtdService is not IFdtdSetupService service) return;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(stop);
        using var operation = new ComponentSettingsOperation(_work, _document, _documentIdentity, stop, cancellation.Token);
        _recalcCts = cancellation;
        IsComputing = true;
        var label = SolverLabel;
        SolverStatus = LocalizationService.Instance.Translate("FdtdSetup.Building");
        try
        {
            await Task.Yield();
            var request = _definitionTarget != null
                ? await _definitionTarget.BuildRequest(operation.Token)
                : await _fdtdRequestFactory!(_liveComponent!, operation.Token);
            operation.ThrowIfObsolete(cancellation.Token);
            if (request == null) throw new InvalidOperationException(LocalizationService.Instance.Translate("CompSettings.FdtdNotAvailable"));
            // The definition editor re-renders stale geometry while building the request, which
            // refreshes the estimate; only changes after this point make the preview obsolete.
            var revision = FieldView.PreviewRevision;
            if (service is not IFdtdCostEstimator) request = request.WithDimensionality(SelectedDimensionality);
            var result = await Task.Run(() => service.PreviewSetupAsync(request, operation.Token), operation.Token);
            operation.ThrowIfObsolete(cancellation.Token);
            if (revision != FieldView.PreviewRevision || !ReferenceEquals(service, ActiveFdtdService))
                throw new OperationCanceledException();
            if (!result.Success || result.Setup == null)
                throw new InvalidOperationException(result.Error ?? result.SetupError ?? LocalizationService.Instance.Translate("FdtdSetup.Unavailable"));
            FieldView.ShowPreview(result.Setup, request.Polygons, label);
            SolverStatus = LocalizationService.Instance.Translate("FdtdSetup.Ready");
        }
        catch (OperationCanceledException)
        {
            if (operation.IsContextCurrent) SolverStatus = LocalizationService.Instance.Translate("CompSettings.RecomputeCancelled");
        }
        catch (Exception ex)
        {
            if (operation.CanPublish(cancellation.Token))
                SolverStatus = string.Format(LocalizationService.Instance.Translate("CompSettings.FdtdError"), ex.Message);
        }
        finally
        {
            IsComputing = false;
            if (ReferenceEquals(_recalcCts, cancellation)) _recalcCts = null;
        }
    }

    /// <summary>Shows the field stored for the configured S-matrix scope, if any.</summary>
    private Task LoadStoredFieldAsync()
    {
        if (_fieldStore == null || string.IsNullOrEmpty(_smatrixKey))
            return FieldView.ShowAsync(null, null);

        var field = _fieldStore.TryLoad(_smatrixKey, out var error);
        if (error != null)
            _errorConsole?.LogWarning(error);
        return FieldView.ShowAsync(field, FdtdFieldPowerCheck.EvaluateStored(field?.PortPower));
    }

    /// <summary>
    /// Stamps the run's |S21|² onto the field, stores it within the size budget and shows
    /// it. A field that cannot be stored is still shown for this session, never dropped silently.
    /// </summary>
    private async Task ShowRunFieldAsync(FdtdSMatrixResult result)
    {
        if (result.SetupError != null)
            _errorConsole?.LogWarning($"FDTD setup for '{_displayName}' failed: {result.SetupError}");
        if (result.FieldError != null)
            _errorConsole?.LogWarning($"FDTD field capture for '{_displayName}' failed: {result.FieldError}");
        if (result.Field is not { } field)
        {
            await DiscardFieldAsync();
            FieldView.IsUnavailable = result.FieldError != null;
            return;
        }

        var check = FdtdFieldPowerCheck.Evaluate(field.PortPower, result);
        var stamped = StampSMatrix(field, check);
        int? bytes = null;
        if (_fieldStore != null && !string.IsNullOrEmpty(_smatrixKey))
        {
            try
            {
                (stamped, var size) = await Task.Run(() => _fieldStore.Save(_smatrixKey, stamped));
                bytes = size;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                _errorConsole?.LogWarning($"FDTD field for '{_displayName}' was not stored: {ex.Message}");
            }
        }
        await FieldView.ShowAsync(stamped, check, bytes);
    }

    /// <summary>
    /// Forgets the shown and stored field once the S-matrix it explained is replaced
    /// (a run without field, an imported file, all entries deleted): an old field with an
    /// "agrees" check next to a different S-matrix would be misleading.
    /// </summary>
    private async Task DiscardFieldAsync()
    {
        if (_fieldStore != null && !string.IsNullOrEmpty(_smatrixKey))
        {
            try
            {
                await Task.Run(() => _fieldStore.Delete(_smatrixKey));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _errorConsole?.LogWarning($"Outdated FDTD field for '{_displayName}' could not be removed: {ex.Message}");
            }
        }
        await FieldView.ShowAsync(null, null);
    }

    private static FdtdFieldData StampSMatrix(FdtdFieldData field, FdtdFieldPowerCheckResult? check)
    {
        if (check == null || field.PortPower == null)
            return field;
        return field with { PortPower = field.PortPower with { SMatrixTransmission = check.SMatrixTransmission } };
    }
}
