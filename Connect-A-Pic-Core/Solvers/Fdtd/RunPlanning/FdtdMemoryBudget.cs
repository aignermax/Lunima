namespace CAP_Core.Solvers.Fdtd.RunPlanning;

/// <summary>
/// Memory an FDTD run may use. On Windows and macOS Meep runs inside Docker Desktop's VM,
/// whose memory limit is usually well below the host's RAM, so the budget is the engine's
/// memory once a query has answered; on Linux (no VM) or when the query fails it is the
/// host's RAM. The query runs once, off the calling thread, and its answer is cached.
/// </summary>
public sealed class FdtdMemoryBudget
{
    private readonly Func<CancellationToken, Task<long?>>? _engineQuery;
    private readonly Func<long> _hostMemory;
    private readonly object _gate = new();
    private Task<long>? _resolution;
    private long? _engineBytes;

    /// <summary>Creates a budget.</summary>
    /// <param name="engineQuery">Asks the container engine for its memory in bytes; null where the solver runs natively.</param>
    /// <param name="hostMemory">Host RAM in bytes; defaults to what the runtime reports.</param>
    public FdtdMemoryBudget(Func<CancellationToken, Task<long?>>? engineQuery, Func<long>? hostMemory = null)
    {
        _engineQuery = engineQuery;
        _hostMemory = hostMemory ?? HostMemoryBytes;
    }

    /// <summary>The host's RAM as the runtime reports it.</summary>
    public static long HostMemoryBytes() => GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;

    /// <summary>Best value known now: the engine's memory once resolved, otherwise the host's RAM.</summary>
    public long AvailableBytes => _engineBytes ?? _hostMemory();

    /// <summary>True when the engine answered and <see cref="AvailableBytes"/> is its limit.</summary>
    public bool IsEngineLimit => _engineBytes.HasValue;

    /// <summary>Queries the engine once (later calls share the answer); never throws.</summary>
    public Task<long> ResolveAsync()
    {
        lock (_gate)
            return _resolution ??= Task.Run(QueryAsync);
    }

    private async Task<long> QueryAsync()
    {
        if (_engineQuery == null)
            return _hostMemory();
        try
        {
            if (await _engineQuery(CancellationToken.None).ConfigureAwait(false) is > 0 and var bytes)
                _engineBytes = bytes;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or TimeoutException
                                       or System.ComponentModel.Win32Exception or OperationCanceledException)
        {
            // The engine is not running or not installed: fall back to the host's RAM.
        }
        return AvailableBytes;
    }
}
