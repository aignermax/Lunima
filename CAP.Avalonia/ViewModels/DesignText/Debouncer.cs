namespace CAP.Avalonia.ViewModels.DesignText;

/// <summary>
/// Runs the latest scheduled work once the requests have paused for the given delay; every new
/// request cancels the pending one (and the token of a running one). Continuations resume on the
/// caller's synchronization context, so work scheduled from the UI thread starts there.
/// </summary>
internal sealed class Debouncer : IDisposable
{
    private CancellationTokenSource? _pending;

    /// <summary>Schedules <paramref name="work"/> after <paramref name="delay"/>, replacing any pending work.</summary>
    /// <returns>A task that completes when this request ran or was superseded.</returns>
    public Task Schedule(TimeSpan delay, Func<CancellationToken, Task> work)
    {
        Cancel();
        var source = new CancellationTokenSource();
        _pending = source;
        return RunAsync(delay, work, source.Token);
    }

    /// <summary>Cancels the pending or running work.</summary>
    public void Cancel()
    {
        _pending?.Cancel();
        _pending?.Dispose();
        _pending = null;
    }

    /// <inheritdoc/>
    public void Dispose() => Cancel();

    private static async Task RunAsync(TimeSpan delay, Func<CancellationToken, Task> work, CancellationToken token)
    {
        try
        {
            if (delay > TimeSpan.Zero)
                await Task.Delay(delay, token);
            token.ThrowIfCancellationRequested();
            await work(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Superseded by a newer request.
        }
    }
}
