using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.Solvers;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.RunPlanning;
using CAP_DataAccess.Persistence.PIR;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Components.AddCustomComponent;

public partial class NewComponentViewModel
{
    /// <summary>The same run model used by instance settings, targeting this unsaved definition.</summary>
    public ComponentSettingsDialogViewModel FdtdRun { get; private set; } = null!;
    private FdtdRunFootprint? _definitionFootprint;
    private readonly Dictionary<string, ComponentSMatrixData> _definitionMatrices = new();
    private const string DraftMatrixKey = "definition-draft";

    public FdtdBackendSelectionViewModel? BackendSelection => FdtdRun.BackendSelection;
    public bool HasBackendSelection => FdtdRun.HasBackendSelection;
    public bool IsAwaitingCloudConfirmation => FdtdRun?.IsAwaitingCloudConfirmation == true;
    /// <summary>Editor feedback is shown separately only when it differs from the shared run status.</summary>
    public bool ShowEditorStatus => !string.IsNullOrEmpty(StatusText) && StatusText != FdtdRun?.SolverStatus;
    partial void OnStatusTextChanged(string value) => OnPropertyChanged(nameof(ShowEditorStatus));
    public string CloudCostText => FdtdRun.CloudCostText;
    public string ComputeButtonLabel => FdtdRun.RecalculateButtonLabel;
    public IAsyncRelayCommand ComputeSMatrixCommand => FdtdRun.RecalculateSMatrixCommand;
    public IAsyncRelayCommand ConfirmCloudSubmitCommand => FdtdRun.ConfirmCloudSubmitCommand;
    public IRelayCommand CancelCloudSubmitCommand => FdtdRun.CancelCloudSubmitCommand;

    private void InitFdtdBackendSelection(FdtdBackendRegistry? registry, IUrlLauncher? urlLauncher,
        Services.Lifetime.ApplicationWorkCoordinator? applicationWork, FdtdMemoryBudget? memoryBudget)
    {
        var selection = registry == null ? null : new FdtdBackendSelectionViewModel(registry, urlLauncher, applicationWork);
        FdtdRun = new ComponentSettingsDialogViewModel(_sMatrixImporters, null, _errorConsole,
            fdtdService: _fdtd, backendSelection: selection, memoryBudget: memoryBudget,
            definitionTarget: new FdtdDefinitionTarget(BuildDefinitionRequestAsync,
                () => _definitionFootprint, StoreDefinitionResult, () => !IsBusy));
        FdtdRun.Configure(DraftMatrixKey, DraftMatrixKey, ComponentName, _definitionMatrices,
            isUserGlobalScope: true);
        FdtdRun.PropertyChanged += OnFdtdRunChanged;
    }

    private async Task<FdtdSMatrixRequest?> BuildDefinitionRequestAsync(CancellationToken ct)
    {
        if (SelectedProcess == null)
            throw new InvalidOperationException(LocalizationService.Instance.Translate("NewComp.SelectPdkBeforeCompute"));
        if (!await EnsurePreviewAsync(ct) || _lastPreview is not { Success: true } preview)
            throw new InvalidOperationException(StatusText);
        return ComponentFdtdRequestFactory.BuildFromPreview(preview.Raw, preview.Pins.Select(p => p.Name).ToList());
    }

    private void StoreDefinitionResult(ComponentSMatrixData data)
    {
        _computedModel = data;
        RefreshSMatrixEntries();
        StatusText = string.Format(LocalizationService.Instance.Translate("NewComp.SMatrixComputed"),
            data.Wavelengths.Count, SaveButtonLabel);
        FdtdRun.StatusText = StatusText;
    }

    private void OnFdtdRunChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FdtdRun.IsComputing)) IsBusy = FdtdRun.IsComputing;
        if (e.PropertyName == nameof(FdtdRun.SolverStatus))
        {
            StatusText = FdtdRun.SolverStatus;
            OnPropertyChanged(nameof(ShowEditorStatus));
        }
        if (e.PropertyName == nameof(FdtdRun.IsAwaitingCloudConfirmation))
        {
            OnPropertyChanged(nameof(IsAwaitingCloudConfirmation));
            SaveCommand.NotifyCanExecuteChanged();
        }
        if (e.PropertyName == nameof(FdtdRun.CloudCostText)) OnPropertyChanged(nameof(CloudCostText));
        if (e.PropertyName == nameof(FdtdRun.RecalculateButtonLabel)) OnPropertyChanged(nameof(ComputeButtonLabel));
    }

    private void InvalidateFdtdDefinition()
    {
        if (FdtdRun == null) return;
        CancelCompute();
        if (IsAwaitingCloudConfirmation) CancelCloudSubmitCommand.Execute(null);
        _definitionFootprint = null;
        _definitionMatrices.Clear();
        FdtdRun.RefreshRunEstimate();
        _ = FdtdRun.FieldView.ShowAsync(null, null);
    }

    /// <summary>Cancels the shared solver, preserving the previous completed matrix.</summary>
    public void CancelCompute() => FdtdRun.CancelRecalculate();

    /// <summary>Retires the editor's owned work.</summary>
    public void Dispose() => _ = StopAsync();

    /// <summary>Probes the selected backend before the first run.</summary>
    public Task RefreshBackendAvailabilityAsync(CancellationToken ct = default) => FdtdRun.RefreshBackendAvailabilityAsync(ct);
}
