using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.RunPlanning;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.ComponentSettings;

/// <summary>
/// 2D/3D half of the FDTD recompute: the user picks the mode per run, sees the predicted
/// run time and memory before starting, watches the estimated progress and can cancel.
/// A run whose memory estimate exceeds the machine is not started.
/// </summary>
public partial class ComponentSettingsDialogViewModel
{
    private FdtdRunEstimate? _activeEstimate;
    private readonly FdtdMemoryBudget? _memoryBudget;

    /// <summary>True when the next local run simulates in 3D; false for the fast 2D approximation.</summary>
    [ObservableProperty]
    private bool _is3DMode;

    /// <summary>Predicted run time and memory of the next run, shown before it starts.</summary>
    [ObservableProperty]
    private string _runEstimateText = string.Empty;

    /// <summary>Mesh resolution of the next run and the accuracy it is expected to reach.</summary>
    [ObservableProperty]
    private string _runAccuracyText = string.Empty;

    /// <summary>Memory warning for the next run, empty when it comfortably fits.</summary>
    [ObservableProperty]
    private string _runEstimateWarning = string.Empty;

    /// <summary>True when the predicted memory exceeds the machine, so the run is not started.</summary>
    [ObservableProperty]
    private bool _isRunEstimateBlocking;

    /// <summary>Estimated progress of the running solve (0…1), from elapsed time over the estimate.</summary>
    [ObservableProperty]
    private double _runProgress;

    /// <summary>True while a run with an estimate is in progress (shows the progress bar).</summary>
    [ObservableProperty]
    private bool _hasRunProgress;

    /// <summary>Index of the mode selector: 0 = 2D, 1 = 3D.</summary>
    public int ModeIndex
    {
        get => Is3DMode ? 1 : 0;
        set => Is3DMode = value == 1;
    }

    /// <summary>
    /// Memory the run may use in bytes: Docker's memory limit once known (Windows, macOS),
    /// otherwise this machine's RAM. Replaceable so tests can simulate a small machine.
    /// </summary>
    public Func<long> AvailableMemoryBytes { get; set; } = FdtdMemoryBudget.HostMemoryBytes;

    /// <summary>The mode selector applies to the local Meep backend; the cloud backend always runs 3D.</summary>
    public bool ShowModeSelector => CanRecalculate && ActiveFdtdService is not IFdtdCostEstimator;

    /// <summary>Shows the fixed 3D mode for the cloud backend.</summary>
    public bool ShowFixed3DMode => CanRecalculate && ActiveFdtdService is IFdtdCostEstimator;

    /// <summary>True when a warning or blocking note belongs under the estimate.</summary>
    public bool HasRunEstimateWarning => !string.IsNullOrEmpty(RunEstimateWarning);

    private FdtdDimensionality SelectedDimensionality =>
        Is3DMode ? FdtdDimensionality.ThreeD : FdtdDimensionality.TwoD;

    partial void OnIs3DModeChanged(bool value)
    {
        OnPropertyChanged(nameof(ModeIndex));
        RefreshRunEstimate();
    }

    partial void OnRunEstimateWarningChanged(string value) => OnPropertyChanged(nameof(HasRunEstimateWarning));

    partial void OnIsRunEstimateBlockingChanged(bool value) => RecalculateSMatrixCommand.NotifyCanExecuteChanged();

    /// <summary>Cancels the running solve; the stored S-matrix stays as it was.</summary>
    [RelayCommand(CanExecute = nameof(IsComputing))]
    private void CancelRun() => _recalcCts?.Cancel();

    /// <summary>
    /// Re-estimates the next run from the component's footprint, before any geometry is
    /// rendered, so the estimate is visible as soon as the mode changes.
    /// </summary>
    public void RefreshRunEstimate()
    {
        FieldView.ClearPreview();
        PreviewSetupCommand.NotifyCanExecuteChanged();
        ReestimateRun();
    }

    private void ReestimateRun()
    {
        OnPropertyChanged(nameof(ShowModeSelector));
        OnPropertyChanged(nameof(ShowFixed3DMode));
        if ((_liveComponent == null && _definitionTarget == null) || !ShowModeSelector)
        {
            ClearRunEstimate();
            return;
        }
        var footprint = _definitionTarget?.GetFootprint();
        if (_definitionTarget != null && footprint == null)
        {
            ClearRunEstimate();
            return;
        }
        ShowRunEstimate(EstimateFor(new FdtdRunFootprint
        {
            WidthUm = footprint?.WidthUm ?? _liveComponent!.WidthMicrometers,
            HeightUm = footprint?.HeightUm ?? _liveComponent!.HeightMicrometers,
            PortCount = footprint?.PortCount ?? Math.Max(1, _liveComponent!.PhysicalPins.Count),
            Dimensionality = SelectedDimensionality,
            Resolution = FdtdResolutionPolicy.For(SelectedDimensionality),
            CapturesFieldVolume = Is3DMode,
        }));
    }

    /// <summary>
    /// Asks the container engine for its memory limit once, off the UI thread, and
    /// re-estimates with it; until it answers the estimate uses the host's RAM.
    /// </summary>
    private async Task RefreshMemoryBudgetAsync()
    {
        if (_memoryBudget == null || _memoryBudget.IsEngineLimit)
            return;
        await _memoryBudget.ResolveAsync().ConfigureAwait(true);
        ReestimateRun();
    }

    /// <summary>
    /// Applies the selected mode to a local request, re-estimates it from the rendered
    /// geometry and sizes its timeout. Returns null when the run must not start.
    /// </summary>
    private FdtdSMatrixRequest? PrepareLocalRun(FdtdSMatrixRequest request)
    {
        var moded = request.WithDimensionality(SelectedDimensionality);
        var estimate = EstimateFor(FdtdRunFootprint.FromRequest(moded));
        ShowRunEstimate(estimate);
        if (IsRunEstimateBlocking)
        {
            SolverStatus = RunEstimateWarning;
            return null;
        }
        _activeEstimate = estimate;
        UpdateRunProgress(TimeSpan.Zero);
        return moded.WithTimeout(estimate.Timeout(FdtdRankPlanner.DefaultSolveTimeout));
    }

    private static FdtdRunEstimate EstimateFor(FdtdRunFootprint footprint) =>
        FdtdRunEstimator.Estimate(footprint,
            FdtdRankPlanner.Resolve(footprint.Dimensionality == FdtdDimensionality.ThreeD, 0));

    private void ShowRunEstimate(FdtdRunEstimate estimate)
    {
        var available = AvailableMemoryBytes();
        var verdict = FdtdMemoryGuard.Judge(estimate, available);
        RunEstimateText = FdtdRunEstimateText.Describe(estimate);
        RunAccuracyText = FdtdRunEstimateText.Accuracy(estimate);
        RunEstimateWarning = FdtdRunEstimateText.Warning(estimate, verdict, available);
        IsRunEstimateBlocking = verdict == FdtdMemoryVerdict.Exceeds;
    }

    private void ClearRunEstimate()
    {
        RunEstimateText = string.Empty;
        RunAccuracyText = string.Empty;
        RunEstimateWarning = string.Empty;
        IsRunEstimateBlocking = false;
    }

    /// <summary>Updates the progress bar from the elapsed run time; called by the status heartbeat.</summary>
    private void UpdateRunProgress(TimeSpan elapsed)
    {
        if (_activeEstimate == null) return;
        HasRunProgress = true;
        RunProgress = _activeEstimate.ProgressAfter(elapsed);
    }

    private void EndRunProgress()
    {
        _activeEstimate = null;
        HasRunProgress = false;
        RunProgress = 0;
    }
}
