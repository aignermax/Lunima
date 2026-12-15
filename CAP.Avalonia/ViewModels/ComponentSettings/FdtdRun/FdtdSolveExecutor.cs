using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.Notifications;
using CAP.Avalonia.Services.Solvers;
using CAP_Core;
using CAP_Core.Solvers.Fdtd;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;

/// <summary>
/// Executes a prepared FDTD solve for a <see cref="FdtdRunViewModel"/> with a live status,
/// hands a successful result to the host and its field to the field keeper, and reports
/// failures, crashes and cancellations.
/// </summary>
internal sealed class FdtdSolveExecutor(
    FdtdRunViewModel run,
    ErrorConsoleService? errorConsole,
    INotificationService? notificationService,
    FdtdLiveStatusRunner liveStatus)
{
    private IFdtdRunHost Host => run.Host;

    /// <summary>
    /// Runs the solver and hands the result to the host — the shared tail of the local
    /// path and the confirmed cloud path.
    /// </summary>
    /// <param name="provenanceLabel">
    /// Backend label captured at estimate time for a confirmed cloud run; null uses the live label.
    /// </param>
    public async Task ExecuteAsync(IFdtdSMatrixService service, FdtdSMatrixRequest request,
        ComponentSettingsOperation operation, CancellationToken caller, string? provenanceLabel = null)
    {
        errorConsole?.LogInfo($"FDTD started for '{Host.DisplayName}'".ReplaceLineEndings(" "));
        var result = await SolveWithLiveStatusAsync(service, request, operation, caller);
        if (operation.IsContextCurrent) run.RunLogPath = result.RunLogPath;
        operation.ThrowIfObsolete(caller);
        if (result.RunLogPath != null)
            errorConsole?.LogInfo($"FDTD details: {result.RunLogPath}");
        if (result.RunLogError != null)
            errorConsole?.LogWarning($"Could not save FDTD details: {result.RunLogError.ReplaceLineEndings(" ")}");
        if (!result.Success)
        {
            ReportFailure(result, caller);
            run.SolverStatus = FdtdGeometryWarningText.Append(request, run.SolverStatus);
            return;
        }

        var committed = operation.TryCommit(caller, () =>
        {
            var note = string.Format(Translate("CompSettings.FdtdProvenance"),
                provenanceLabel ?? run.SolverLabel, result.Is3D ? "3D" : "2D");
            var data = FdtdSMatrixConverter.ToComponentSMatrixData(result, note);
            var outcome = Host.StoreResult(result, data, note);
            run.SolverStatus = FdtdGeometryWarningText.Append(request, outcome.SolverStatus);
            if (outcome.SuccessNotice != null)
                notificationService?.ShowSuccess(outcome.SuccessNotice);
        });
        if (committed)
        {
            errorConsole?.LogInfo($"FDTD completed for '{Host.DisplayName}'".ReplaceLineEndings(" "));
            await run.Field.ShowRunFieldAsync(result, Host.FieldScopeKey, Host.DisplayName);
        }
    }

    private async Task<FdtdSMatrixResult> SolveWithLiveStatusAsync(IFdtdSMatrixService service,
        FdtdSMatrixRequest request, ComponentSettingsOperation operation, CancellationToken caller)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(operation.Token, caller);
        var baseMessage = service is IFdtdCostEstimator
            ? string.Format(Translate("CompSettings.FdtdRunBaseMessageCloud"), run.SolverLabel)
            : Translate("CompSettings.FdtdRunBaseMessage");
        try
        {
            return await liveStatus.RunAsync(service, request, baseMessage,
                () => operation.CanPublish(caller), status => run.SolverStatus = status,
                run.Mode.UpdateProgress, cancellation.Token);
        }
        finally
        {
            run.Mode.EndProgress();
        }
    }

    private void ReportFailure(FdtdSMatrixResult result, CancellationToken caller)
    {
        // A user cancel (typically closing the window mid-run) comes back as a failed
        // result, not an OperationCanceledException. Closing a window is intentional,
        // not an error, so stay quiet — don't open the error console.
        if (caller.IsCancellationRequested)
        {
            run.SolverStatus = Translate("CompSettings.RecomputeCancelled");
            NotifyCancelled();
            return;
        }

        run.SolverStatus = result.MissingDependency != null
            ? string.Format(Translate("CompSettings.FdtdUnavailableDependency"), result.MissingDependency, result.Error)
            : string.Format(Translate("CompSettings.FdtdFailed"), result.Error);
        var message = $"FDTD recompute failed for '{Host.DisplayName}': {result.Error}".ReplaceLineEndings(" ");
        if (result.RunLogPath == null && result.RunLogError == null && !string.IsNullOrEmpty(result.RawStderr))
            message += $"\n{result.RawStderr}";
        errorConsole?.LogError(message);
    }

    /// <summary>Reports an unexpected exception of a run in the status and the error console.</summary>
    public void ReportCrash(Exception ex)
    {
        run.SolverStatus = string.Format(Translate("CompSettings.FdtdError"), ex.Message);
        errorConsole?.LogError($"FDTD recompute crashed for '{Host.DisplayName}'", ex);
    }

    /// <summary>
    /// Cancelling (usually by closing the window) is intentional, so surface it as a
    /// transient toast on the main window rather than in the error console.
    /// </summary>
    public void NotifyCancelled() =>
        notificationService?.ShowInfo(string.Format(Translate("CompSettings.NotifyRecomputeCancelled"), Host.DisplayName));

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);
}
