namespace CAP_Core.Components.Connections;

/// <summary>Gives each complete recalculation exclusive ownership of its manager's routing state.</summary>
internal sealed class RoutingRecalculationQueue
{
    private readonly SemaphoreSlim _turn = new(1, 1);

    internal Action<Task>? OnAdmissionRequested { get; set; }

    internal async Task<bool> RunAsync(Action action, CancellationToken cancellationToken)
    {
        if (!await EnterAsync(cancellationToken).ConfigureAwait(false)) return false;
        try
        {
            return await Task.Run(() =>
            {
                if (cancellationToken.IsCancellationRequested) return false;
                action();
                return !cancellationToken.IsCancellationRequested;
            }).ConfigureAwait(false);
        }
        finally { _turn.Release(); }
    }

    internal void Run(Action action, CancellationToken cancellationToken)
    {
        if (!EnterAsync(cancellationToken).GetAwaiter().GetResult()) return;
        try
        {
            if (!cancellationToken.IsCancellationRequested) action();
        }
        finally { _turn.Release(); }
    }

    private async Task<bool> EnterAsync(CancellationToken cancellationToken)
    {
        try
        {
            var admission = _turn.WaitAsync(cancellationToken);
            OnAdmissionRequested?.Invoke(admission);
            await admission.ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
