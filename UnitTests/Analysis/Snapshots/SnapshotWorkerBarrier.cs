namespace UnitTests.Analysis.Snapshots;

/// <summary>
/// Holds a snapshot worker after it started so a test can mutate the live design while the
/// captured snapshot is being solved, then lets the worker finish.
/// </summary>
internal sealed class SnapshotWorkerBarrier
{
    internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Called by the worker: signals the start and waits for the release.</summary>
    internal async Task WaitAsync()
    {
        Started.TrySetResult();
        await Release.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    /// <summary>Applies <paramref name="mutate"/> while the worker is held, then releases it.</summary>
    internal async Task<T> MutateThenFinishAsync<T>(Task<T> running, Action mutate)
    {
        try
        {
            await Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            mutate();
        }
        finally
        {
            Release.TrySetResult();
            await running.WaitAsync(TimeSpan.FromSeconds(10));
        }
        return await running;
    }
}
