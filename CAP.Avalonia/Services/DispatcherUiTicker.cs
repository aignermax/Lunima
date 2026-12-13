using Avalonia.Threading;

namespace CAP.Avalonia.Services;

/// <summary>Ticks on the Avalonia UI thread with a <see cref="DispatcherTimer"/>.</summary>
public sealed class DispatcherUiTicker : IUiTicker
{
    /// <inheritdoc />
    public IDisposable Start(TimeSpan interval, Action tick)
    {
        var timer = new DispatcherTimer { Interval = interval };
        timer.Tick += (_, _) => tick();
        timer.Start();
        return new Subscription(timer);
    }

    private sealed class Subscription(DispatcherTimer timer) : IDisposable
    {
        public void Dispose() => timer.Stop();
    }
}
