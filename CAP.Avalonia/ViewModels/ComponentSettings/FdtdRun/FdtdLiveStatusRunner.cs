using System.Diagnostics;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP_Core.Solvers.Fdtd;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;

/// <summary>
/// Runs a solve while keeping its status alive: a once-per-second elapsed-time heartbeat
/// (so the long image build / FDTD run never looks frozen) plus the latest progress line
/// streamed from the solver.
/// </summary>
internal sealed class FdtdLiveStatusRunner(IUiTicker ticker)
{
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(1);
    private const int MaxProgressLineLength = 80;

    /// <summary>Solves <paramref name="request"/>, reporting status and elapsed time while <paramref name="canPublish"/> holds.</summary>
    public async Task<FdtdSMatrixResult> RunAsync(IFdtdSMatrixService service, FdtdSMatrixRequest request,
        string baseMessage, Func<bool> canPublish, Action<string> report, Action<TimeSpan> elapsed,
        CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        var active = true;
        string? lastLine = null;

        void RefreshStatus()
        {
            if (!active || !canPublish() || ct.IsCancellationRequested) return;
            elapsed(stopwatch.Elapsed);
            report(FdtdGeometryWarningText.Append(request, lastLine == null
                ? string.Format(
                    LocalizationService.Instance.Translate("CompSettings.FdtdElapsed"),
                    baseMessage, stopwatch.Elapsed.ToString(@"m\:ss"))
                : string.Format(
                    LocalizationService.Instance.Translate("CompSettings.FdtdRunning"),
                    stopwatch.Elapsed.ToString(@"m\:ss"), lastLine)));
        }

        report(FdtdGeometryWarningText.Append(request, $"{baseMessage}…"));
        var heartbeat = ticker.Start(HeartbeatInterval, RefreshStatus);
        var progress = new Progress<string>(line =>
        {
            if (!active || !canPublish() || ct.IsCancellationRequested) return;
            lastLine = Shorten(line);
            RefreshStatus();
        });
        try
        {
            return await service.SolveAsync(request, progress, ct);
        }
        finally
        {
            active = false;
            heartbeat.Dispose();
        }
    }

    private static string Shorten(string s) =>
        s.Length <= MaxProgressLineLength ? s : s[..MaxProgressLineLength] + "…";
}
