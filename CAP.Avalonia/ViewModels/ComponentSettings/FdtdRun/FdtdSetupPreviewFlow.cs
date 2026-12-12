using CAP.Avalonia.Services.Localization;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.Setup;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;

/// <summary>
/// Builds the selected backend's simulation setup for the host's geometry without running
/// a simulation, and shows it in the run surface's field view.
/// </summary>
internal sealed class FdtdSetupPreviewFlow(FdtdRunViewModel run)
{
    /// <summary>Previews the setup; a geometry or mode change while it builds makes the result obsolete.</summary>
    public async Task RunAsync(CancellationToken stop)
    {
        if (!run.CanPreviewSetup || run.ActiveFdtdService is not IFdtdSetupService service) return;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(stop);
        using var operation = run.BeginOperation(stop, cancellation.Token);
        run.TrackRun(cancellation);
        run.IsComputing = true;
        var label = run.SolverLabel;
        run.SolverStatus = Translate("FdtdSetup.Building");
        try
        {
            await Task.Yield();
            var request = await run.Host.BuildRequestAsync(operation.Token);
            operation.ThrowIfObsolete(cancellation.Token);
            if (request == null) throw new InvalidOperationException(Translate("CompSettings.FdtdNotAvailable"));
            // The definition editor re-renders stale geometry while building the request, which
            // refreshes the estimate; only changes after this point make the preview obsolete.
            var revision = run.FieldView.PreviewRevision;
            if (service is not IFdtdCostEstimator) request = request.WithDimensionality(run.Mode.SelectedDimensionality);
            var result = await Task.Run(() => service.PreviewSetupAsync(request, operation.Token), operation.Token);
            operation.ThrowIfObsolete(cancellation.Token);
            if (revision != run.FieldView.PreviewRevision || !ReferenceEquals(service, run.ActiveFdtdService))
                throw new OperationCanceledException();
            if (!result.Success || result.Setup == null)
                throw new InvalidOperationException(result.Error ?? result.SetupError ?? Translate("FdtdSetup.Unavailable"));
            run.FieldView.ShowPreview(result.Setup, request.Polygons, label);
            run.SolverStatus = Translate("FdtdSetup.Ready");
        }
        catch (OperationCanceledException)
        {
            if (operation.IsContextCurrent) run.SolverStatus = Translate("CompSettings.RecomputeCancelled");
        }
        catch (Exception ex)
        {
            if (operation.CanPublish(cancellation.Token))
                run.SolverStatus = string.Format(Translate("CompSettings.FdtdError"), ex.Message);
        }
        finally
        {
            run.IsComputing = false;
            run.ReleaseRun(cancellation);
        }
    }

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);
}
