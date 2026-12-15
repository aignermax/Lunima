using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.Solvers;
using CAP_Core;
using CAP_Core.Solvers.Fdtd;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;

/// <summary>
/// Orchestrates one FDTD recompute for a <see cref="FdtdRunViewModel"/>: backend readiness,
/// geometry export, then cost confirmation or the local mode before the solve. Status and
/// busy state are published on the view model.
/// </summary>
internal sealed class FdtdRunWorkflow(
    FdtdRunViewModel run,
    IDockerSetupDialogService? dockerSetupDialog,
    ErrorConsoleService? errorConsole,
    FdtdSolveExecutor solver)
{
    private IFdtdRunHost Host => run.Host;

    /// <summary>Runs the recompute started by the user, up to the cost confirmation for cloud backends.</summary>
    public async Task RecalculateAsync(CancellationToken stop)
    {
        if (!run.IsCurrent || run.IsBusy) return;
        var service = run.ActiveFdtdService;
        if (service == null || !run.CanRecalculate)
        {
            // Trips only when the host was never configured — never fail silently.
            run.SolverStatus = Translate("CompSettings.FdtdNotAvailable");
            return;
        }

        run.IsComputing = true;
        run.RunLogPath = null;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(stop);
        run.TrackRun(cancellation);
        ComponentSettingsOperation? operation = null;
        try
        {
            operation = run.BeginOperation(stop, cancellation.Token);
            await RecalculateCoreAsync(service, operation, cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            if (operation?.IsContextCurrent != true) return;
            run.SolverStatus = Translate("CompSettings.RecomputeCancelled");
            solver.NotifyCancelled();
        }
        catch (Exception ex)
        {
            if (operation?.CanPublish(cancellation.Token) != true) return;
            solver.ReportCrash(ex);
        }
        finally
        {
            run.IsComputing = false;
            if (!run.Cloud.Owns(operation)) operation?.Dispose();
            run.ReleaseRun(cancellation);
        }
    }

    /// <summary>Submits the cloud run the user confirmed after seeing its estimated cost.</summary>
    public async Task SubmitConfirmedAsync(CancellationToken stop)
    {
        var pending = run.Cloud.Take();
        using var operation = pending?.Operation;
        if (pending == null || operation == null || !Host.HasRunTarget)
            return;

        run.IsComputing = true;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(stop);
        run.TrackRun(cancellation);
        try
        {
            operation.ThrowIfObsolete(cancellation.Token);
            await solver.ExecuteAsync(pending.Service, pending.Request, operation, cancellation.Token, pending.SolverLabel);
        }
        catch (OperationCanceledException)
        {
            if (!operation.IsContextCurrent) return;
            // A cancelled CLOUD wait can leave a submitted job running and billing —
            // say so instead of claiming nothing happened.
            run.SolverStatus = Translate(pending.Service is IFdtdCostEstimator
                ? "CompSettings.RecomputeCancelledCloud"
                : "CompSettings.RecomputeCancelled");
            solver.NotifyCancelled();
        }
        catch (Exception ex)
        {
            if (!operation.CanPublish(cancellation.Token)) return;
            solver.ReportCrash(ex);
        }
        finally
        {
            run.IsComputing = false;
            run.ReleaseRun(cancellation);
        }
    }

    private async Task RecalculateCoreAsync(
        IFdtdSMatrixService service, ComponentSettingsOperation operation, CancellationToken caller)
    {
        if (!await EnsureBackendReadyAsync(service, operation, caller))
            return;

        run.SolverStatus = Translate("CompSettings.PreparingGeometry");
        var request = await BuildRequestAsync(operation, caller);
        if (request == null)
            return;

        var diagnostics = request.PinDiagnostics;
        if (diagnostics.Any(d => d.IsError))
        {
            run.SolverStatus = string.Join("\n", diagnostics.Select(Services.PinGeometry.PinDiagnosticText.Format));
            errorConsole?.LogError(run.SolverStatus);
            return;
        }

        foreach (var warning in request.GeometryWarnings)
            errorConsole?.LogWarning(FdtdGeometryWarningText.Format(warning));
        foreach (var warning in diagnostics)
            errorConsole?.LogWarning(Services.PinGeometry.PinDiagnosticText.Format(warning));
        run.SolverStatus = FdtdGeometryWarningText.Append(request, run.SolverStatus);

        // Cloud backends cost credits: estimate first and wait for an explicit
        // confirmation. The solve continues via the confirmation's submit command.
        if (service is IFdtdCostEstimator estimator)
        {
            run.SolverStatus = FdtdGeometryWarningText.Append(request,
                string.Format(Translate("CompSettings.EstimatingCloudCost"), run.SolverLabel));
            await run.Cloud.AwaitConfirmationAsync(estimator, request, operation, run.SolverLabel, caller);
            run.SolverStatus = FdtdGeometryWarningText.Append(request,
                string.Format(Translate("CompSettings.CloudConfirmPrompt"), run.SolverLabel));
            return;
        }

        var prepared = run.Mode.PrepareLocalRun(request);
        if (prepared == null)
        {
            run.SolverStatus = FdtdGeometryWarningText.Append(request, run.Mode.RunEstimateWarning);
            return;
        }
        await solver.ExecuteAsync(service, prepared, operation, caller);
    }

    /// <summary>
    /// Fails fast with an actionable message if the backend isn't ready, before exporting
    /// geometry, building images or contacting the cloud.
    /// </summary>
    private async Task<bool> EnsureBackendReadyAsync(
        IFdtdSMatrixService service, ComponentSettingsOperation operation, CancellationToken caller)
    {
        run.SolverStatus = string.Format(Translate("CompSettings.CheckingFdtd"), run.SolverLabel);
        var availability = run.BackendSelection != null
            ? await run.BackendSelection.CheckAvailabilityAsync(operation.Token)
            : await service.CheckAvailabilityAsync(operation.Token);
        operation.ThrowIfObsolete(caller);
        if (availability.IsAvailable)
            return true;

        run.SolverStatus = availability.Message;
        // Cloud backends have no local guided setup — the amber hint under the button
        // row (and its settings link) tells the user what to fix. Headless consumers
        // without the setup dialog keep the plain error string.
        if (service is IFdtdCostEstimator || dockerSetupDialog == null)
            return false;
        var ready = await dockerSetupDialog.ShowAsync(availability, ct => service.CheckAvailabilityAsync(ct));
        operation.ThrowIfObsolete(caller);
        if (!ready)
            return false;
        // The guided dialog's re-check proved readiness — clear the failed probe
        // state so the run button doesn't stay disabled.
        run.BackendSelection?.ClearAvailabilityState();
        run.SolverStatus = Translate("CompSettings.DockerReady");
        return true;
    }

    private async Task<FdtdSMatrixRequest?> BuildRequestAsync(ComponentSettingsOperation operation, CancellationToken caller)
    {
        FdtdSMatrixRequest? request;
        try
        {
            request = await Host.BuildRequestAsync(operation.Token);
            operation.ThrowIfObsolete(caller);
        }
        catch (InvalidOperationException ex)
        {
            operation.ThrowIfObsolete(caller);
            // The host already built an actionable message — show it, not a generic status.
            run.SolverStatus = ex.Message;
            errorConsole?.LogError($"FDTD geometry export failed for '{Host.DisplayName}': {ex.Message}");
            return null;
        }
        if (request == null)
            run.SolverStatus = Translate("CompSettings.CouldNotExportGeometry");
        return request;
    }

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);
}
