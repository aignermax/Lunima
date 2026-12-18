using CAP_Core.Components.Connections;
using CAP_Core.Routing;
using Shouldly;

namespace UnitTests.Routing.ConcurrentRecalculation;

internal sealed class PausedRecalculation : IAsyncDisposable
{
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private readonly WaveguideConnectionManager _manager;
    private readonly ManualResetEventSlim _release = new();
    private readonly TaskCompletionSource _paused = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<Task> _contenders = new();
    private int _repairPasses;
    private readonly WaveguideRouter? _repairRouter;
    private int _pausedInsideRepair;
    internal int RepairPasses => _repairPasses;
    internal Task<bool> First { get; }
    internal TaskCompletionSource<Task> Admission { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal PausedRecalculation(WaveguideConnectionManager manager, CancellationToken token = default,
        bool synchronous = false, WaveguideRouter? pauseInsideRepair = null)
    {
        _manager = manager;
        _repairRouter = pauseInsideRepair;
        if (_repairRouter != null)
            _repairRouter.OnRouteCoarseExpansionsRecorded = _ =>
            {
                if (_repairPasses == 1 && Interlocked.Exchange(ref _pausedInsideRepair, 1) == 0) Pause();
            };
        manager.OnRoutingPhaseChanged = phase =>
        {
            if (phase == RoutingPhase.Initial && _paused.Task.IsCompleted)
                Admission.TrySetResult(Task.CompletedTask);
            if (phase != RoutingPhase.ContentionRepair || Interlocked.Increment(ref _repairPasses) != 1) return;
            if (_repairRouter == null) Pause();
        };
        First = synchronous
            ? Task.Run(() => { manager.RecalculateAllTransmissions(cancellationToken: token); return !token.IsCancellationRequested; })
            : manager.RecalculateAllTransmissionsAsync(cancellationToken: token);
    }

    internal async Task WaitUntilPaused()
    {
        await _paused.Task.WaitAsync(Timeout);
        _manager.RecalculationQueue.OnAdmissionRequested = task => Admission.TrySetResult(task);
    }

    internal T Track<T>(T task) where T : Task
    {
        _contenders.Add(task);
        return task;
    }

    internal async Task AssertContenderQueued()
    {
        var admission = await Admission.Task.WaitAsync(Timeout);
        admission.IsCompleted.ShouldBeFalse("the first pass still owns the router and contention-repair state");
    }

    internal void Release() => _release.Set();

    private void Pause()
    {
        _paused.SetResult();
        if (!_release.Wait(Timeout)) throw new TimeoutException("The test did not release the repair pass.");
    }

    /// <summary>Releases the held pass and observes every submitted operation before detaching callbacks.</summary>
    public async ValueTask DisposeAsync()
    {
        Release();
        try { await Task.WhenAll(_contenders.Append(First)).WaitAsync(Timeout); }
        finally
        {
            _manager.OnRoutingPhaseChanged = null;
            _manager.RecalculationQueue.OnAdmissionRequested = null;
            if (_repairRouter != null) _repairRouter.OnRouteCoarseExpansionsRecorded = null;
            _release.Dispose();
        }
    }
}
