namespace CAP.Avalonia.Services;

/// <summary>Raises a periodic callback on the UI thread, so a status heartbeat can be replaced in tests.</summary>
public interface IUiTicker
{
    /// <summary>Calls <paramref name="tick"/> every <paramref name="interval"/> until the returned handle is disposed.</summary>
    IDisposable Start(TimeSpan interval, Action tick);
}
