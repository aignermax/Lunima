using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP.Avalonia.ViewModels.Solvers;
using CAP_Core.Documents;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.RunPlanning;
using CAP_DataAccess.Persistence.PIR;

namespace CAP.Avalonia.ViewModels.Components.AddCustomComponent;

public partial class NewComponentViewModel : IFdtdRunHost
{
    /// <summary>The same run surface used by instance settings, targeting this unsaved definition.</summary>
    public FdtdRunViewModel FdtdRun { get; private set; } = null!;
    private FdtdRunFootprint? _definitionFootprint;

    private bool IsAwaitingCloudConfirmation => FdtdRun?.Cloud.IsAwaitingCloudConfirmation == true;
    /// <summary>Editor feedback is shown separately only when it differs from the shared run status.</summary>
    public bool ShowEditorStatus => !string.IsNullOrEmpty(StatusText) && StatusText != FdtdRun?.SolverStatus;
    partial void OnStatusTextChanged(string value) => OnPropertyChanged(nameof(ShowEditorStatus));

    private void InitFdtdRun(FdtdBackendRegistry? registry, Services.IUrlLauncher? urlLauncher,
        Services.Lifetime.ApplicationWorkCoordinator? applicationWork, FdtdMemoryBudget? memoryBudget)
    {
        var selection = registry == null ? null : new FdtdBackendSelectionViewModel(registry, urlLauncher, applicationWork);
        FdtdRun = new FdtdRunViewModel(this, _fdtd, selection, memoryBudget: memoryBudget,
            errorConsole: _errorConsole, urlLauncher: urlLauncher);
        FdtdRun.OnHostConfigured();
        FdtdRun.PropertyChanged += OnFdtdRunChanged;
    }

    string IFdtdRunHost.DisplayName => ComponentName;
    string IFdtdRunHost.FieldScopeKey => string.Empty;
    DocumentSession? IFdtdRunHost.Document => null;
    DocumentIdentity? IFdtdRunHost.DocumentIdentity => null;
    bool IFdtdRunHost.IsCurrent => true;
    bool IFdtdRunHost.HasRunTarget => true;
    bool IFdtdRunHost.IsHostBusy => IsBusy;
    FdtdRunFootprint? IFdtdRunHost.GetFootprint() => _definitionFootprint;

    async Task<FdtdSMatrixRequest?> IFdtdRunHost.BuildRequestAsync(CancellationToken ct)
    {
        if (SelectedProcess == null)
            throw new InvalidOperationException(LocalizationService.Instance.Translate("NewComp.SelectPdkBeforeCompute"));
        if (!await EnsurePreviewAsync(ct) || _lastPreview is not { Success: true } preview)
            throw new InvalidOperationException(StatusText);
        return await Task.Run(() => ComponentFdtdRequestFactory.BuildFromPreview(
            preview.Raw, preview.Pins.Select(p => p.Name).ToList()), ct);
    }

    /// <summary>Keeps the computed matrix as the draft's model until "Save" writes it to the PDK.</summary>
    FdtdRunCommit IFdtdRunHost.StoreResult(FdtdSMatrixResult result, ComponentSMatrixData data, string note)
    {
        _computedModel = data;
        RefreshSMatrixEntries();
        StatusText = string.Format(LocalizationService.Instance.Translate("NewComp.SMatrixComputed"),
            data.Wavelengths.Count, SaveButtonLabel);
        return new FdtdRunCommit(StatusText);
    }

    private void OnFdtdRunChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FdtdRunViewModel.IsComputing)) IsBusy = FdtdRun.IsComputing;
        if (e.PropertyName == nameof(FdtdRunViewModel.SolverStatus))
        {
            StatusText = FdtdRun.SolverStatus;
            OnPropertyChanged(nameof(ShowEditorStatus));
        }
        if (e.PropertyName == nameof(FdtdRunViewModel.IsBusy)) SaveCommand.NotifyCanExecuteChanged();
    }

    private void InvalidateFdtdDefinition()
    {
        if (FdtdRun == null) return;
        FdtdRun.CancelRecalculate();
        if (IsAwaitingCloudConfirmation) FdtdRun.Cloud.CancelCloudSubmitCommand.Execute(null);
        _definitionFootprint = null;
        FdtdRun.RefreshRunEstimate();
        _ = FdtdRun.FieldView.ShowAsync(null, null);
    }

    /// <summary>Retires the editor's owned work.</summary>
    public void Dispose() => _ = StopAsync();
}
