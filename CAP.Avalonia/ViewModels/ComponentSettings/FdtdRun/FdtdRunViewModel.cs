using System.ComponentModel;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Lifetime;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.Notifications;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using CAP.Avalonia.ViewModels.Solvers;
using CAP_Core;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.FieldView;
using CAP_Core.Solvers.Fdtd.RunPlanning;
using CAP_Core.Solvers.Fdtd.Setup;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;

/// <summary>
/// The FDTD run surface shared by the instance settings dialog and the definition editor:
/// backend choice, 2D/3D mode and estimate, recompute and cancel, cloud cost confirmation,
/// setup preview and the light field of the last run. Its <see cref="IFdtdRunHost"/>
/// supplies the geometry and stores the result.
/// </summary>
public partial class FdtdRunViewModel : ObservableObject, IAsyncDisposable
{
    private readonly IFdtdSMatrixService? _fdtdService;
    private readonly ShellWorkScope _work = new();
    private readonly FdtdRunWorkflow _workflow;
    private readonly FdtdSetupPreviewFlow _setupPreview;
    private CancellationTokenSource? _recalcCts;
    private Task? _retirement;
    private readonly IUrlLauncher? _urlLauncher;

    /// <summary>Creates the run surface for <paramref name="host"/>; every solver capability is optional.</summary>
    /// <param name="backendSelection">
    /// Shared backend picker. The CALLER owns its disposal; this view model only reads it
    /// and unsubscribes its own handler when stopped.
    /// </param>
    public FdtdRunViewModel(
        IFdtdRunHost host,
        IFdtdSMatrixService? fdtdService = null,
        FdtdBackendSelectionViewModel? backendSelection = null,
        IDockerSetupDialogService? dockerSetupDialog = null,
        FdtdFieldStore? fieldStore = null,
        FdtdMemoryBudget? memoryBudget = null,
        ErrorConsoleService? errorConsole = null,
        INotificationService? notificationService = null,
        IUiTicker? ticker = null,
        IUrlLauncher? urlLauncher = null)
    {
        Host = host ?? throw new ArgumentNullException(nameof(host));
        _urlLauncher = urlLauncher;
        _fdtdService = fdtdService;
        Mode = new FdtdRunModeViewModel(memoryBudget);
        Mode.PropertyChanged += OnModeChanged;
        Cloud = new FdtdCloudConfirmationViewModel(
            () => _work.RunAsync(stop => _workflow!.SubmitConfirmedAsync(stop)), DismissCloudRun);
        Cloud.PropertyChanged += OnCloudChanged;
        Field = new FdtdRunFieldKeeper(FieldView, fieldStore, errorConsole);
        var solver = new FdtdSolveExecutor(this, errorConsole, notificationService,
            new FdtdLiveStatusRunner(ticker ?? new DispatcherUiTicker()));
        _workflow = new FdtdRunWorkflow(this, dockerSetupDialog, errorConsole, solver);
        _setupPreview = new FdtdSetupPreviewFlow(this);
        BackendSelection = backendSelection;
        if (backendSelection != null)
            backendSelection.PropertyChanged += OnBackendSelectionChanged;
    }

    /// <summary>The window this run computes for.</summary>
    internal IFdtdRunHost Host { get; }

    /// <summary>Owns the light field shown by <see cref="FieldView"/>.</summary>
    internal FdtdRunFieldKeeper Field { get; }

    /// <summary>
    /// Backend picker shared with other FDTD flows. Null when created with a single fixed
    /// service (tests / legacy wiring) — the picker UI hides itself in that case.
    /// </summary>
    public FdtdBackendSelectionViewModel? BackendSelection { get; }

    /// <summary>2D/3D mode, run estimate and progress.</summary>
    public FdtdRunModeViewModel Mode { get; }

    /// <summary>Cost confirmation of runs on credit-based cloud backends.</summary>
    public FdtdCloudConfirmationViewModel Cloud { get; }

    /// <summary>Heat map, animation and physics check of the component's light field.</summary>
    public FdtdFieldViewModel FieldView { get; } = new();

    /// <summary>True while an FDTD recompute or setup preview is running.</summary>
    [ObservableProperty]
    private bool _isComputing;

    /// <summary>
    /// Live solver status (provisioning, running, energy-conservation summary, or the
    /// error/setup hint on failure).
    /// </summary>
    [ObservableProperty]
    private string _solverStatus = string.Empty;

    /// <summary>Raw output of the last run, opened by the status Details action.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenRunDetailsCommand))]
    private string? _runLogPath;

    private bool HasRunLog => _urlLauncher != null && !string.IsNullOrEmpty(RunLogPath);

    [RelayCommand(CanExecute = nameof(HasRunLog))]
    private void OpenRunDetails()
    {
        if (RunLogPath != null) _urlLauncher?.OpenFileOrDirectory(RunLogPath);
    }

    /// <summary>True while a run is computing or awaits its cloud cost confirmation; hosts block conflicting edits.</summary>
    public bool IsBusy => IsComputing || Cloud.IsAwaitingCloudConfirmation;

    /// <summary>True when a solver and a geometry source are wired up for this host.</summary>
    public bool CanRecalculate => ActiveFdtdService != null && Host.HasRunTarget;

    /// <summary>True when a backend picker is wired (drives the split-button ▼ part).</summary>
    public bool HasBackendSelection => BackendSelection != null;

    /// <summary>Caption of the recompute button, naming the selected backend.</summary>
    public string RecalculateButtonLabel => string.Format(
        LocalizationService.Instance.Translate("CompSettings.RecalculateWithBackend"), SolverLabel);

    /// <summary>The mode selector applies to the local Meep backend; the cloud backend always runs 3D.</summary>
    public bool ShowModeSelector => CanRecalculate && ActiveFdtdService is not IFdtdCostEstimator;

    /// <summary>Shows the fixed 3D mode for the cloud backend.</summary>
    public bool ShowFixed3DMode => CanRecalculate && ActiveFdtdService is IFdtdCostEstimator;

    /// <summary>The solver behind the current backend selection (or the fixed fallback service).</summary>
    internal IFdtdSMatrixService? ActiveFdtdService => BackendSelection?.CurrentService ?? _fdtdService;

    /// <summary>Short backend label ("Meep", "Tidy3D Cloud") used in status texts and notes.</summary>
    public string SolverLabel => BackendSelection?.CurrentSolverLabel
        ?? FdtdBackendRegistry.SolverLabel(FdtdBackendType.MeepDocker);

    /// <summary>True while this surface is not retired and its host target is still current.</summary>
    internal bool IsCurrent => !_work.IsStopping && Host.IsCurrent;

    private bool CanStart => IsCurrent && CanRecalculate && !IsComputing && !Host.IsHostBusy
        && !Cloud.IsAwaitingCloudConfirmation;

    private bool CanRunRecalculate => CanStart
        && BackendSelection?.IsCurrentBackendUnavailable != true && !Mode.IsRunEstimateBlocking;

    internal bool CanPreviewSetup => CanStart && ActiveFdtdService is IFdtdSetupService;

    /// <summary>
    /// Recomputes the S-matrix from the host's geometry via the selected backend. Backends that
    /// cost credits pause for an explicit cost confirmation before submitting. Surfaces the raw
    /// solver error on failure — no silent fallback.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRunRecalculate))]
    private Task RecalculateSMatrix() => _work.RunAsync(_workflow.RecalculateAsync);

    /// <summary>Cancels the running solve; the stored S-matrix stays as it was.</summary>
    [RelayCommand(CanExecute = nameof(IsComputing))]
    private void CancelRun() => CancelRecalculate();

    /// <summary>Builds the selected backend's setup without running a simulation.</summary>
    [RelayCommand(CanExecute = nameof(CanPreviewSetup))]
    private Task PreviewSetup() => _work.RunAsync(_setupPreview.RunAsync);

    /// <summary>Cancels a running recompute, e.g. when the hosting window closes.</summary>
    public void CancelRecalculate() => _recalcCts?.Cancel();

    /// <summary>Retires running work and the pending cloud job before the host releases its target.</summary>
    public Task StopAsync() => _retirement ??= RetireAsync();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => new(StopAsync());

    /// <summary>
    /// Reloads host-dependent state after the host (re)configured its target: clears the
    /// status, shows the stored field, re-estimates and resolves the memory budget.
    /// </summary>
    public void OnHostConfigured()
    {
        SolverStatus = string.Empty;
        _ = _work.RunAsync(_ => Field.LoadStoredAsync(Host.FieldScopeKey));
        OnPropertyChanged(nameof(CanRecalculate));
        RefreshRunEstimate();
        _ = RefreshMemoryBudgetAsync();
        RecalculateSMatrixCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Re-evaluates the run and preview buttons after the host's busy or target state changed.</summary>
    public void RefreshCommandStates()
    {
        RecalculateSMatrixCommand.NotifyCanExecuteChanged();
        PreviewSetupCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Re-estimates the next run from the host's footprint, before any geometry is
    /// rendered, so the estimate is visible as soon as the mode or geometry changes.
    /// </summary>
    public void RefreshRunEstimate()
    {
        FieldView.ClearPreview();
        PreviewSetupCommand.NotifyCanExecuteChanged();
        ReestimateRun();
    }

    /// <summary>Forgets the stored and shown field once the host replaced the S-matrix it explained.</summary>
    public Task DiscardFieldAsync() => Field.DiscardAsync(Host.FieldScopeKey, Host.DisplayName);

    /// <summary>
    /// Probes the selected backend so a known-bad state (Docker down, no API key)
    /// disables the run button and shows the hint before the user clicks.
    /// </summary>
    public Task RefreshBackendAvailabilityAsync(CancellationToken ct = default) => _work.RunAsync(async stop =>
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(ct, stop);
        try
        {
            if (BackendSelection != null) await BackendSelection.CheckAvailabilityAsync(cancellation.Token);
        }
        catch (OperationCanceledException) when (_work.IsStopping && !ct.IsCancellationRequested) { }
    });

    /// <summary>Opens a publication scope bound to the host's document and this surface's lifetime.</summary>
    internal ComponentSettingsOperation BeginOperation(CancellationToken stop, CancellationToken caller) =>
        new(_work, Host.Document, Host.DocumentIdentity, stop, caller);

    /// <summary>Registers the cancellation of the run that just started.</summary>
    internal void TrackRun(CancellationTokenSource cancellation) => _recalcCts = cancellation;

    /// <summary>Forgets a finished run's cancellation unless a newer run replaced it.</summary>
    internal void ReleaseRun(CancellationTokenSource cancellation)
    {
        if (ReferenceEquals(_recalcCts, cancellation)) _recalcCts = null;
    }

    private void ReestimateRun()
    {
        OnPropertyChanged(nameof(ShowModeSelector));
        OnPropertyChanged(nameof(ShowFixed3DMode));
        Mode.Estimate(ShowModeSelector ? Host.GetFootprint() : null);
    }

    private async Task RefreshMemoryBudgetAsync()
    {
        if (await Mode.ResolveMemoryBudgetAsync())
            ReestimateRun();
    }

    private void DismissCloudRun()
    {
        if (_work.IsStopping) return;
        Cloud.Clear();
        SolverStatus = LocalizationService.Instance.Translate("CompSettings.CloudSubmitCancelled");
    }

    partial void OnIsComputingChanged(bool value)
    {
        RefreshCommandStates();
        CancelRunCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(IsBusy));
    }

    private void OnModeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FdtdRunModeViewModel.Is3DMode)) RefreshRunEstimate();
        if (e.PropertyName is nameof(FdtdRunModeViewModel.IsRunEstimateBlocking))
            RecalculateSMatrixCommand.NotifyCanExecuteChanged();
    }

    private void OnCloudChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not nameof(FdtdCloudConfirmationViewModel.IsAwaitingCloudConfirmation)) return;
        RefreshCommandStates();
        OnPropertyChanged(nameof(IsBusy));
    }

    private void OnBackendSelectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FdtdBackendSelectionViewModel.IsCurrentBackendUnavailable))
            RefreshCommandStates();
        if (e.PropertyName is nameof(FdtdBackendSelectionViewModel.CurrentSolverLabel))
        {
            OnPropertyChanged(nameof(RecalculateButtonLabel));
            OnPropertyChanged(nameof(SolverLabel));
            RefreshRunEstimate();
        }
    }

    private async Task RetireAsync()
    {
        var work = _work.StopAsync();
        Cloud.Clear();
        if (BackendSelection != null) BackendSelection.PropertyChanged -= OnBackendSelectionChanged;
        RecalculateSMatrixCommand.NotifyCanExecuteChanged();
        await work;
    }
}
