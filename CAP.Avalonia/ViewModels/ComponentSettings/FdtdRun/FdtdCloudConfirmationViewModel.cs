using CAP.Avalonia.Services.Localization;
using CAP_Core.Solvers.Fdtd;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;

/// <summary>
/// Cloud-cost confirmation of an FDTD run: backends that cost credits (Tidy3D) pause after
/// the cost estimate and wait for an explicit confirmation before anything is submitted.
/// </summary>
public partial class FdtdCloudConfirmationViewModel : ObservableObject
{
    private readonly Func<Task> _submit;
    private readonly Action _dismiss;
    private PendingCloudRun? _pending;

    internal FdtdCloudConfirmationViewModel(Func<Task> submit, Action dismiss)
    {
        _submit = submit;
        _dismiss = dismiss;
    }

    /// <summary>
    /// True while the "this run costs credits — submit?" panel is shown.
    /// The recompute button stays disabled until confirmed or dismissed.
    /// </summary>
    [ObservableProperty]
    private bool _isAwaitingCloudConfirmation;

    /// <summary>
    /// Estimated cost text shown in the confirmation panel (or an honest
    /// "estimate unavailable" note — the estimate never blocks submission).
    /// </summary>
    [ObservableProperty]
    private string _cloudCostText = string.Empty;

    /// <summary>Submits the pending cloud job after the user confirmed the estimated cost.</summary>
    [RelayCommand]
    private Task ConfirmCloudSubmit() => _submit();

    /// <summary>Dismisses the cloud confirmation without submitting — no credits are used.</summary>
    [RelayCommand]
    private void CancelCloudSubmit() => _dismiss();

    /// <summary>
    /// Estimates the cloud cost of <paramref name="request"/> and waits for confirmation.
    /// Nothing is solved yet; the pending run keeps <paramref name="operation"/> alive.
    /// </summary>
    internal async Task AwaitConfirmationAsync(IFdtdCostEstimator estimator, FdtdSMatrixRequest request,
        ComponentSettingsOperation operation, string solverLabel, CancellationToken caller)
    {
        var estimate = await estimator.EstimateCostAsync(request, operation.Token);
        operation.ThrowIfObsolete(caller);
        CloudCostText = estimate.Success
            ? string.Format(
                LocalizationService.Instance.Translate("CompSettings.CloudCostEstimate"),
                estimate.EstimatedCredits, estimate.SimulationCount)
            : string.Format(
                LocalizationService.Instance.Translate("CompSettings.CloudCostUnavailable"), estimate.Error);
        _pending = new PendingCloudRun((IFdtdSMatrixService)estimator, request, solverLabel, operation);
        IsAwaitingCloudConfirmation = true;
    }

    /// <summary>True when <paramref name="operation"/> belongs to the run awaiting confirmation.</summary>
    internal bool Owns(ComponentSettingsOperation? operation) =>
        operation != null && ReferenceEquals(_pending?.Operation, operation);

    /// <summary>Hands the pending run to the caller, which then owns its operation, and closes the panel.</summary>
    internal PendingCloudRun? Take()
    {
        var pending = _pending;
        _pending = null;
        IsAwaitingCloudConfirmation = false;
        return pending;
    }

    /// <summary>Drops the pending run and its operation and closes the panel.</summary>
    internal void Clear()
    {
        _pending?.Operation.Dispose();
        _pending = null;
        IsAwaitingCloudConfirmation = false;
    }
}

/// <summary>A cloud run estimated and waiting for the user's cost confirmation.</summary>
/// <param name="SolverLabel">
/// Backend label captured at estimate time: a backend switch in another window between
/// estimate and confirm must not relabel the run.
/// </param>
internal sealed record PendingCloudRun(
    IFdtdSMatrixService Service, FdtdSMatrixRequest Request, string SolverLabel, ComponentSettingsOperation Operation);
