using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Hosting;
using CAP.Avalonia.Services.AgentBridge.Protocol;
using CAP.Avalonia.Services.AgentBridge.Tools;
using CAP.Avalonia.Services.AgentBridge.Transport;
using CAP.Avalonia.Services.AiTools;
using Shouldly;

namespace UnitTests.AgentBridge;

internal sealed class BridgeRecoveryHarness : IAsyncDisposable
{
    internal static readonly TimeSpan Guard = TimeSpan.FromSeconds(5);
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"bridge-recovery-{Guid.NewGuid():N}.json");
    private readonly Channel<Retry> _retries = Channel.CreateUnbounded<Retry>();
    private readonly Channel<TcpListener> _listeners = Channel.CreateUnbounded<TcpListener>();
    private TcpListener? _lastListener;
    internal UserPreferencesService Preferences { get; }
    internal McpHttpServer Server { get; }
    internal AgentBridgeHost Host { get; }
    internal ConcurrentQueue<Exception> Errors { get; } = new();
    internal TaskCompletionSource<TcpListener> Listener { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Func<Task>? BeforeAccept { get; set; }
    internal ManualClock Clock { get; } = new();

    internal BridgeRecoveryHarness(IAgentBridgeTool? tool = null)
    {
        Preferences = new UserPreferencesService(_path);
        Preferences.SetAgentBridgePort(FreePort());
        Preferences.SetAgentBridgeEnabled(true);
        var dispatcher = tool == null ? AgentBridgeTestStack.Dispatcher() : new McpJsonRpcDispatcher(
            new AgentToolCatalog([tool], new AiToolRegistry([]), new InlineUiDispatcher()), "test");
        Server = new McpHttpServer(new McpHttpEndpoint(dispatcher, () => null),
            Errors.Enqueue, async (listener, token) =>
            {
                Listener.TrySetResult(listener);
                if (!ReferenceEquals(_lastListener, listener))
                {
                    _lastListener = listener;
                    _listeners.Writer.TryWrite(listener);
                }
                if (BeforeAccept != null) await BeforeAccept();
                return await listener.AcceptTcpClientAsync(token);
            });
        Host = new AgentBridgeHost(Preferences, Server, Errors.Enqueue, async (duration, token) =>
        {
            var retry = new Retry(duration, token);
            await _retries.Writer.WriteAsync(retry, token);
            await retry.Release.Task.WaitAsync(token);
        }, Clock);
    }

    internal Task<Retry> NextRetryAsync() => _retries.Reader.ReadAsync().AsTask().WaitAsync(Guard);
    internal Task<TcpListener> NextListenerAsync() => _listeners.Reader.ReadAsync().AsTask().WaitAsync(Guard);

    internal Task WaitForRunningAsync()
    {
        var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, EventArgs args)
        {
            if (Host.IsRunning) running.TrySetResult();
        }
        Host.StatusChanged += Changed;
        Changed(null, EventArgs.Empty);
        return ObserveAsync();
        async Task ObserveAsync()
        {
            try { await running.Task.WaitAsync(Guard); }
            finally { Host.StatusChanged -= Changed; }
        }
    }

    internal async Task AssertRequestAsync(string json = """{"jsonrpc":"2.0","id":1,"method":"ping"}""")
    {
        using var client = new HttpClient { Timeout = Guard };
        using var body = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync($"http://127.0.0.1:{Host.Port}/mcp", body);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldContain("\"result\"");
    }

    internal static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    public async ValueTask DisposeAsync()
    {
        await Host.RetireAsync().WaitAsync(Guard);
        File.Delete(_path);
    }

    internal sealed record Retry(TimeSpan Duration, CancellationToken Token)
    {
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    internal sealed class ManualClock : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref _ticks);
        internal void Advance(TimeSpan duration) => Interlocked.Add(ref _ticks, duration.Ticks);
    }
}
