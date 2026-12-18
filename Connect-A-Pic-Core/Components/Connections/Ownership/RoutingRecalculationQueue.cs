namespace CAP_Core.Components.Connections;

/// <summary>Serializes complete recalculation passes; direct connection and grid edits remain outside this gate.</summary>
internal sealed class RoutingRecalculationQueue
{
    private readonly SemaphoreSlim _turn = new(1, 1);

    private readonly object _pendingSync = new();
    private readonly Queue<Action> _pending = new();

    internal Action<Task>? OnAdmissionRequested { get; set; }

    internal async Task<bool> RunAsync(Action action, CancellationToken cancellationToken)
    {
        if (!await EnterAsync(cancellationToken).ConfigureAwait(false)) return false;
        await Task.Run(() => ExecuteAndDrain(action, cancellationToken)).ConfigureAwait(false);
        return !cancellationToken.IsCancellationRequested;
    }

    internal void Run(Action action, CancellationToken cancellationToken)
    {
        lock (_pendingSync)
        {
            if (cancellationToken.IsCancellationRequested) return;
            if (!_turn.Wait(0))
            {
                _pending.Enqueue(() => { if (!cancellationToken.IsCancellationRequested) action(); });
                return;
            }
        }
        ExecuteAndDrain(action, cancellationToken);
    }

    private void ExecuteAndDrain(Action action, CancellationToken cancellationToken)
    {
        var errors = new List<Exception>();
        Invoke(() => { if (!cancellationToken.IsCancellationRequested) action(); }, errors);
        while (true)
        {
            lock (_pendingSync)
            {
                if (!_pending.TryDequeue(out action!))
                {
                    _turn.Release();
                    break;
                }
            }
            Invoke(action, errors);
        }
        if (errors.Count == 1) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(errors[0]).Throw();
        if (errors.Count > 1) throw new AggregateException(errors);
    }

    private static void Invoke(Action action, List<Exception> errors)
    {
        try { action(); }
        catch (Exception error) { errors.Add(error); }
    }

    private async Task<bool> EnterAsync(CancellationToken cancellationToken)
    {
        try
        {
            var admission = _turn.WaitAsync(cancellationToken);
            try { OnAdmissionRequested?.Invoke(admission); }
            catch
            {
                await admission.ConfigureAwait(false);
                ExecuteAndDrain(() => { }, CancellationToken.None);
                throw;
            }
            await admission.ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
