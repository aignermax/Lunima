using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.RunPlanning;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;

/// <summary>
/// 2D/3D choice of an FDTD run: the user picks the mode per run, sees the predicted run time
/// and memory before starting and watches the estimated progress. A run whose memory
/// estimate exceeds the machine is not started.
/// </summary>
public partial class FdtdRunModeViewModel : ObservableObject
{
    private readonly FdtdMemoryBudget? _memoryBudget;
    private FdtdRunEstimate? _activeEstimate;

    /// <summary>Creates the mode state; <paramref name="memoryBudget"/> supplies the container's memory limit once known.</summary>
    public FdtdRunModeViewModel(FdtdMemoryBudget? memoryBudget = null)
    {
        _memoryBudget = memoryBudget;
        if (memoryBudget != null)
            AvailableMemoryBytes = () => memoryBudget.AvailableBytes;
    }

    /// <summary>True when the next local run simulates in 3D; false for the fast 2D approximation.</summary>
    [ObservableProperty]
    private bool _is3DMode;

    /// <summary>Predicted run time and memory of the next run, shown before it starts.</summary>
    [ObservableProperty]
    private string _runEstimateText = string.Empty;

    /// <summary>Predicted run time of the next run, e.g. "~12 min"; empty without an estimate.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEstimate))]
    private string _runTimeText = string.Empty;

    /// <summary>Predicted peak memory of the next run, e.g. "~3.4 GB".</summary>
    [ObservableProperty]
    private string _memoryText = string.Empty;

    /// <summary>Mesh resolution and solver processes of the next run, e.g. "20 px/µm · 2 cores".</summary>
    [ObservableProperty]
    private string _resolutionText = string.Empty;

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

    /// <summary>True when the run metrics (time, memory, resolution) are known.</summary>
    public bool HasEstimate => RunTimeText.Length > 0;

    /// <summary>True when a warning or blocking note belongs under the estimate.</summary>
    public bool HasRunEstimateWarning => !string.IsNullOrEmpty(RunEstimateWarning);

    /// <summary>Dimensionality of the next run.</summary>
    public FdtdDimensionality SelectedDimensionality =>
        Is3DMode ? FdtdDimensionality.ThreeD : FdtdDimensionality.TwoD;

    partial void OnIs3DModeChanged(bool value) => OnPropertyChanged(nameof(ModeIndex));

    partial void OnRunEstimateWarningChanged(string value) => OnPropertyChanged(nameof(HasRunEstimateWarning));

    /// <summary>Estimates the next run from a geometry footprint in the selected mode; null clears the estimate.</summary>
    internal void Estimate(FdtdRunFootprint? footprint)
    {
        if (footprint == null)
        {
            Clear();
            return;
        }
        Show(EstimateFor(footprint with
        {
            Dimensionality = SelectedDimensionality,
            Resolution = FdtdResolutionPolicy.For(SelectedDimensionality),
            CapturesFieldVolume = Is3DMode,
        }));
    }

    /// <summary>Clears the estimate texts and the blocking verdict.</summary>
    internal void Clear()
    {
        RunEstimateText = string.Empty;
        RunTimeText = MemoryText = ResolutionText = string.Empty;
        RunAccuracyText = string.Empty;
        RunEstimateWarning = string.Empty;
        IsRunEstimateBlocking = false;
    }

    /// <summary>
    /// Asks the container engine for its memory limit once, off the UI thread. True when the
    /// answer arrived and the estimate should be refreshed with it.
    /// </summary>
    internal async Task<bool> ResolveMemoryBudgetAsync()
    {
        if (_memoryBudget == null || _memoryBudget.IsEngineLimit)
            return false;
        await _memoryBudget.ResolveAsync().ConfigureAwait(true);
        return true;
    }

    /// <summary>
    /// Applies the selected mode to a local request, re-estimates it from the rendered
    /// geometry and sizes its timeout. Returns null when the run must not start.
    /// </summary>
    internal FdtdSMatrixRequest? PrepareLocalRun(FdtdSMatrixRequest request)
    {
        var moded = request.WithDimensionality(SelectedDimensionality);
        var estimate = EstimateFor(FdtdRunFootprint.FromRequest(moded));
        Show(estimate);
        if (IsRunEstimateBlocking)
            return null;
        _activeEstimate = estimate;
        UpdateProgress(TimeSpan.Zero);
        return moded.WithTimeout(estimate.Timeout(FdtdRankPlanner.DefaultSolveTimeout));
    }

    /// <summary>Updates the progress bar from the elapsed run time.</summary>
    internal void UpdateProgress(TimeSpan elapsed)
    {
        if (_activeEstimate == null) return;
        HasRunProgress = true;
        RunProgress = _activeEstimate.ProgressAfter(elapsed);
    }

    /// <summary>Hides the progress bar once the run ended.</summary>
    internal void EndProgress()
    {
        _activeEstimate = null;
        HasRunProgress = false;
        RunProgress = 0;
    }

    private static FdtdRunEstimate EstimateFor(FdtdRunFootprint footprint) =>
        FdtdRunEstimator.Estimate(footprint,
            FdtdRankPlanner.Resolve(footprint.Dimensionality == FdtdDimensionality.ThreeD, 0));

    private void Show(FdtdRunEstimate estimate)
    {
        var available = AvailableMemoryBytes();
        var verdict = FdtdMemoryGuard.Judge(estimate, available);
        RunEstimateText = FdtdRunEstimateText.Describe(estimate);
        RunTimeText = FdtdRunEstimateText.FormatDuration(estimate.Duration);
        MemoryText = FdtdRunEstimateText.FormatBytes(estimate.MemoryBytes);
        ResolutionText = FdtdRunEstimateText.Resolution(estimate);
        RunAccuracyText = FdtdRunEstimateText.Accuracy(estimate);
        RunEstimateWarning = FdtdRunEstimateText.Warning(estimate, verdict, available);
        IsRunEstimateBlocking = verdict == FdtdMemoryVerdict.Exceeds;
    }
}
