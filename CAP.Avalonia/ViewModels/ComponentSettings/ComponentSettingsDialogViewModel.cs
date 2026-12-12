using System.Collections.ObjectModel;
using CAP_Core;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation;
using CAP_DataAccess.Import;
using CAP_DataAccess.Persistence.PIR;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.Lifetime;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP_Core.Export;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.RunPlanning;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.ComponentSettings;

/// <summary>
/// Edit Component window for a placed instance or a template: shows, imports, exports and
/// deletes its S-matrices and hosts the shared FDTD run surface (<see cref="FdtdRun"/>)
/// for the live component.
/// </summary>
public partial class ComponentSettingsDialogViewModel : ObservableObject, IAsyncDisposable, IFdtdRunHost
{
    /// <summary>Retires dialog work before its live-component or template owner is released.</summary>
    public Task StopAsync() => _retirement ??= RetireAsync();
    /// <inheritdoc />
    public ValueTask DisposeAsync() => new(StopAsync());
    private readonly ShellWorkScope _work = new();
    private Task? _retirement;

    private async Task RetireAsync()
    {
        var work = _work.StopAsync();
        var run = FdtdRun.StopAsync();
        FdtdRun.PropertyChanged -= OnFdtdRunChanged;
        try { await Task.WhenAll(work, run); }
        finally
        {
            _onChanged = null;
            _propagateToTemplate = null;
            _storedSMatrices = null;
            _liveComponent = null;
            _isComponentPresent = null;
        }
    }
    private CAP_Core.Documents.DocumentSession? _document;
    private CAP_Core.Documents.DocumentIdentity? _documentIdentity;
    private Func<Component, bool>? _isComponentPresent;

    private bool HasCurrentConfiguration => !_work.IsStopping
        && (_document == null || _documentIdentity is { } identity && _document.IsCurrentIdentity(identity))
        && (_liveComponent == null || _isComponentPresent?.Invoke(_liveComponent) != false);
    private readonly IFileDialogService? _fileDialogService;
    private readonly ErrorConsoleService? _errorConsole;
    private readonly ISParameterImportCatalog _importCatalog;
    private readonly ISMatrixFileWriter? _matrixWriter;
    private readonly IPortMappingDialogService? _portMappingDialog;
    private readonly Func<Component, CancellationToken, Task<FdtdSMatrixRequest?>>? _fdtdRequestFactory;

    private Dictionary<string, ComponentSMatrixData>? _storedSMatrices;
    private Component? _liveComponent;
    private string _smatrixKey = string.Empty;
    private string _displayName = string.Empty;
    private Action? _onChanged;
    private bool _isUserGlobalScope;
    private Dictionary<int, SMatrix>? _effectiveSMatrices;
    private IReadOnlyList<Pin>? _effectivePins;
    private IReadOnlyList<string>? _availablePinNames;
    private Func<ComponentSMatrixData, bool>? _propagateToTemplate;
    private readonly Func<Task<Library.ComponentTemplate?>>? _resetToPdkOriginal;
    private string? _draftSourceNote;
    private string? _draftDimensionality;

    [ObservableProperty]
    private string _title = LocalizationService.Instance.Translate("CompSettings.DefaultTitle");

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private bool _isImporting;

    [ObservableProperty]
    private bool _hasSMatrices;

    [ObservableProperty]
    private bool _hasEffectiveEntries;

    public ObservableCollection<SMatrixEntryViewModel> SMatrixEntries { get; } = new();

    public ObservableCollection<EffectiveSMatrixEntryViewModel> EffectiveEntries { get; } = new();

    /// <summary>
    /// Creates the dialog VM. All service parameters are optional so tests/legacy
    /// wiring can construct a file-import-only dialog.
    /// </summary>
    /// <param name="createFdtdRun">
    /// Builds the FDTD run surface for this dialog as its host; null gives a surface
    /// without solver, which hides the recompute controls.
    /// </param>
    /// <param name="fdtdRequestFactory">Renders the live component's geometry into a solver request.</param>
    public ComponentSettingsDialogViewModel(
        ISParameterImportCatalog importCatalog,
        IFileDialogService? fileDialogService,
        ErrorConsoleService? errorConsole = null,
        IPortMappingDialogService? portMappingDialog = null,
        Func<IFdtdRunHost, FdtdRunViewModel>? createFdtdRun = null,
        Func<Component, CancellationToken, Task<FdtdSMatrixRequest?>>? fdtdRequestFactory = null,
        Func<Task<Library.ComponentTemplate?>>? resetToPdkOriginal = null,
        ApplicationWorkCoordinator? applicationWork = null,
        ISMatrixFileWriter? matrixWriter = null)
    {
        _importCatalog = importCatalog ?? throw new ArgumentNullException(nameof(importCatalog));
        _fileDialogService = fileDialogService;
        _errorConsole = errorConsole;
        _portMappingDialog = portMappingDialog;
        _fdtdRequestFactory = fdtdRequestFactory;
        _resetToPdkOriginal = resetToPdkOriginal;
        _matrixWriter = matrixWriter;
        _work.RegisterWith(applicationWork, StopAsync);
        FdtdRun = createFdtdRun?.Invoke(this) ?? new FdtdRunViewModel(this);
        FdtdRun.FieldView.VolumeView.FileDialogService = fileDialogService;
        FdtdRun.PropertyChanged += OnFdtdRunChanged;
    }

    /// <summary>FDTD recompute, mode, cloud confirmation and light field for the configured component.</summary>
    public FdtdRunViewModel FdtdRun { get; }

    public void Configure(
        string entityKey,
        string smatrixKey,
        string displayName,
        Dictionary<string, ComponentSMatrixData> storedSMatrices,
        Component? liveComponent = null,
        Action? onChanged = null,
        bool isUserGlobalScope = false,
        Dictionary<int, SMatrix>? effectiveSMatrices = null,
        IReadOnlyList<Pin>? effectivePins = null,
        IReadOnlyList<string>? availablePinNames = null,
        Func<string>? smatrixKeyResolver = null,
        Func<ComponentSMatrixData, bool>? propagateToTemplate = null,
        Library.ComponentTemplate? template = null,
        CAP_Core.Documents.DocumentSession? document = null,
        Func<Component, bool>? isComponentPresent = null)
    {
        if (_work.IsStopping) return;
        if (FdtdRun.IsBusy || IsImporting || ExportSMatrixCommand.IsRunning)
            throw new InvalidOperationException("A component operation must finish before replacing its target.");
        var identity = document?.CaptureIdentity();
        _document = document;
        _documentIdentity = identity;
        _isComponentPresent = isComponentPresent;
        _smatrixKey = smatrixKey;
        _propagateToTemplate = propagateToTemplate;
        _displayName = displayName;
        _storedSMatrices = storedSMatrices;
        _liveComponent = liveComponent;
        _onChanged = onChanged;
        _isUserGlobalScope = isUserGlobalScope;
        _effectiveSMatrices = effectiveSMatrices;
        _effectivePins = effectivePins;
        _availablePinNames = availablePinNames;
        _draftSourceNote = template?.SourceDraft?.SMatrix?.SourceNote;
        _draftDimensionality = template?.SourceDraft?.SMatrix?.Dimensionality;
        Title = isUserGlobalScope
            ? string.Format(LocalizationService.Instance.Translate("CompSettings.TitleGlobal"), displayName)
            : string.Format(LocalizationService.Instance.Translate("CompSettings.TitleScoped"), displayName);
        StatusText = string.Empty;
        RefreshEntries(notifyChanged: false);
        RefreshEffectiveEntries();
        FdtdRun.OnHostConfigured();
    }

    // Importing while a cloud run awaits cost confirmation would replace the stored
    // matrix underneath the pending submit — gate the button like the recompute one.
    private bool CanRunLoadFromFile => HasCurrentConfiguration && _fileDialogService != null && !FdtdRun.IsBusy && !IsImporting;

    [RelayCommand(CanExecute = nameof(CanRunLoadFromFile))]
    private Task LoadFromFile() => _work.RunAsync(LoadFromFileCoreAsync);

    private async Task LoadFromFileCoreAsync(CancellationToken stop)
    {
        if (_storedSMatrices == null || _fileDialogService == null || !CanRunLoadFromFile)
            return;
        ComponentSettingsOperation? operation = null;
        IsImporting = true;
        string? path = null;
        try
        {
            operation = new ComponentSettingsOperation(_work, _document, _documentIdentity, stop);
            // Native pickers/importers do not expose cancellation. Keep ownership until
            // their real task finishes, then reject obsolete results before the next step.
            path = await _fileDialogService.ShowOpenFileDialogAsync(
                LocalizationService.Instance.Translate("CompSettings.SelectSParamFileTitle"),
                "S-Parameter Files|*.smatrix;*.sparam;*.dat;*.txt;*.s1p;*.s2p;*.s3p;*.s4p;*.sNp|All Files|*.*");
            operation.ThrowIfObsolete(stop);
            if (path == null) return;
            var importer = await _importCatalog.FindAsync(path,
                SParameterImportDetection.VerifyAmbiguousText, stop);
            operation.ThrowIfObsolete(stop);
            if (importer == null)
            {
                StatusText = string.Format(
                    LocalizationService.Instance.Translate("CompSettings.UnsupportedFileType"), Path.GetExtension(path));
                return;
            }
            StatusText = LocalizationService.Instance.Translate("CompSettings.Importing");
            var imported = await importer.ImportAsync(path);
            operation.ThrowIfObsolete(stop);
            imported = imported.Copy();
            var resolved = await ReconcilePortNamesAsync(imported, operation, stop);
            operation.ThrowIfObsolete(stop);
            if (resolved == null)
                return;

            var smatrixData = SParameterConverter.ToComponentSMatrixData(resolved);
            var committed = operation.TryCommit(stop, () =>
            {
                _storedSMatrices[_smatrixKey] = smatrixData;
                ApplyResult? applyResult = null;
                if (_liveComponent != null)
                    applyResult = SMatrixOverrideApplicator.Apply(_liveComponent, smatrixData, _errorConsole);
                StatusText = BuildImportStatus(path, resolved, applyResult);
                RefreshEntries(notifyChanged: true);
            });
            if (committed)
                await FdtdRun.DiscardFieldAsync();
        }
        catch (OperationCanceledException) when (operation?.CanPublish(stop) != true) { }
        catch (Exception ex)
        {
            if (operation?.CanPublish(stop) != true) return;
            _errorConsole?.LogError($"S-parameter import failed for '{path}'", ex);
            StatusText = string.Format(LocalizationService.Instance.Translate("CompSettings.ImportFailed"), ex.Message)
                + (_errorConsole != null ? LocalizationService.Instance.Translate("CompSettings.SeeErrorConsoleSuffix") : "");
        }
        finally
        {
            operation?.Dispose();
            IsImporting = false;
        }
    }

    partial void OnIsImportingChanged(bool value)
    {
        FdtdRun.RefreshCommandStates();
        LoadFromFileCommand.NotifyCanExecuteChanged();
    }

    private void OnFdtdRunChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FdtdRunViewModel.IsBusy)) LoadFromFileCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void DeleteEntry(SMatrixEntryViewModel entry)
    {
        if (!HasCurrentConfiguration || FdtdRun.IsBusy || IsImporting) return;
        if (_storedSMatrices == null || !_storedSMatrices.TryGetValue(_smatrixKey, out var data))
            return;

        data.Wavelengths.Remove(entry.WavelengthKey);
        if (data.Wavelengths.Count == 0)
        {
            _storedSMatrices.Remove(_smatrixKey);
            _ = _work.RunAsync(_ => FdtdRun.DiscardFieldAsync());
        }

        if (_liveComponent != null && int.TryParse(entry.WavelengthKey, out int wavelengthNm))
            _liveComponent.WaveLengthToSMatrixMap.Remove(wavelengthNm);

        StatusText = string.Format(
            LocalizationService.Instance.Translate("CompSettings.RemovedWavelength"), entry.WavelengthKey);
        RefreshEntries(notifyChanged: true);
    }

    string IFdtdRunHost.DisplayName => _displayName;
    string IFdtdRunHost.FieldScopeKey => _smatrixKey;
    CAP_Core.Documents.DocumentSession? IFdtdRunHost.Document => _document;
    CAP_Core.Documents.DocumentIdentity? IFdtdRunHost.DocumentIdentity => _documentIdentity;
    bool IFdtdRunHost.IsCurrent => HasCurrentConfiguration;
    bool IFdtdRunHost.HasRunTarget => _fdtdRequestFactory != null && _liveComponent != null && _storedSMatrices != null;
    bool IFdtdRunHost.IsHostBusy => IsImporting;

    FdtdRunFootprint? IFdtdRunHost.GetFootprint() => _liveComponent is not { } live ? null : new FdtdRunFootprint
    {
        WidthUm = live.WidthMicrometers,
        HeightUm = live.HeightMicrometers,
        PortCount = Math.Max(1, live.PhysicalPins.Count),
    };

    Task<FdtdSMatrixRequest?> IFdtdRunHost.BuildRequestAsync(CancellationToken ct) =>
        _fdtdRequestFactory!(_liveComponent!, ct);

    /// <summary>
    /// Stores the result as this scope's override and applies it to the live component. When the
    /// instance geometry matches the template draft, the caller-provided sink promotes the result
    /// to the template-scoped override so every instance of the type inherits it.
    /// </summary>
    FdtdRunCommit IFdtdRunHost.StoreResult(FdtdSMatrixResult result, ComponentSMatrixData data, string note)
    {
        _storedSMatrices![_smatrixKey] = data;
        var applyResult = SMatrixOverrideApplicator.Apply(_liveComponent!, data, _errorConsole);
        var staleNm = InstanceFdtdRunReport.FindStaleWavelengths(_liveComponent!, data);
        if (staleNm.Count > 0)
        {
            _errorConsole?.LogWarning(
                $"FDTD recompute for '{_displayName}' did not cover {staleNm.Count} previously defined " +
                $"wavelength(s): {InstanceFdtdRunReport.FormatNm(staleNm)} — those entries keep their old (PDK-default) values.");
        }
        var propagated = _propagateToTemplate?.Invoke(data) == true;
        var solverStatus = InstanceFdtdRunReport.SolverStatus(result, applyResult, propagated, staleNm);
        StatusText = string.Format(LocalizationService.Instance.Translate(
            propagated ? "CompSettings.RecomputedPropagated" : "CompSettings.Recomputed"), note);
        var notice = string.Format(LocalizationService.Instance.Translate(
            propagated ? "CompSettings.NotifyRecomputedPropagated" : "CompSettings.NotifyRecomputed"), _displayName, note);
        RefreshEntries(notifyChanged: true);
        return new FdtdRunCommit(solverStatus, notice);
    }
}
