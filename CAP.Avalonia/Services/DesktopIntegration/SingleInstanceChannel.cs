using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CAP.Avalonia.Services.DesktopIntegration;

/// <summary>
/// Hands a start request (arguments and working directory) to the Lunima instance already running
/// for this user, so a link or file opens in the open window instead of a second app. A named pipe
/// that only the same user can open carries it; one instance listens, later ones forward. An
/// instance that found another one listening takes over when that one exits.
/// </summary>
public sealed class SingleInstanceChannel : IAsyncDisposable
{
    /// <summary>Largest message accepted: a share link argument is at most 64 KB, so this is generous.</summary>
    public const int MaxMessageBytes = 1024 * 1024;

    private const int ProbeTimeoutMs = 150;
    private const int ForwardTimeoutMs = 600;
    private const int AcknowledgeTimeoutMs = 3000;
    private const int LengthPrefixBytes = sizeof(int);
    private const byte Acknowledged = 1;
    private const int UserHashLength = 12;
    private const int ServerInstances = 2;
    private static readonly TimeSpan DefaultTakeOverInterval = TimeSpan.FromSeconds(30);

    private readonly string _pipeName;
    private readonly Func<LaunchMessage, Task> _onMessage;
    private readonly TimeSpan _takeOverInterval;
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource<bool> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? _loop;

    private SingleInstanceChannel(string pipeName, Func<LaunchMessage, Task> onMessage, TimeSpan takeOverInterval)
    {
        _pipeName = pipeName;
        _onMessage = onMessage;
        _takeOverInterval = takeOverInterval;
    }

    /// <summary>The pipe name for the current user (two users on one machine never share it).</summary>
    public static string PipeNameForCurrentUser { get; } = "lunima-" + Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(Environment.UserName)))[..UserHashLength].ToLowerInvariant();

    /// <summary>Whether this instance is accepting requests right now.</summary>
    public bool IsListening { get; private set; }

    /// <summary>
    /// Sends <paramref name="message"/> to the running instance. Returns <c>true</c> only when that
    /// instance confirmed receipt; on <c>false</c> the caller starts normally and opens it itself.
    /// Never blocks longer than the connect and acknowledge timeouts.
    /// </summary>
    public static bool TryForward(string pipeName, LaunchMessage message)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(message);
        return payload.Length <= MaxMessageBytes && TrySend(pipeName, payload, ForwardTimeoutMs);
    }

    /// <summary>
    /// Starts listening in the background. When another instance already listens, this one waits
    /// and takes over once that one is gone. <paramref name="onMessage"/> runs on a pool thread
    /// and should return quickly; the sender waits for it.
    /// </summary>
    /// <param name="pipeName">The pipe, normally <see cref="PipeNameForCurrentUser"/>.</param>
    /// <param name="onMessage">Receives each forwarded request.</param>
    /// <param name="takeOverInterval">How often a waiting instance checks whether the listener is gone (default 30 s).</param>
    public static SingleInstanceChannel Listen(string pipeName, Func<LaunchMessage, Task> onMessage, TimeSpan? takeOverInterval = null)
    {
        var channel = new SingleInstanceChannel(pipeName, onMessage, takeOverInterval ?? DefaultTakeOverInterval);
        channel._loop = Task.Run(channel.RunAsync);
        return channel;
    }

    /// <summary>Completes with whether this instance listens from the start (another one may already).</summary>
    public Task<bool> WhenStartedAsync() => _started.Task;

    private async Task RunAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                if (await AcquireServerAsync().ConfigureAwait(false) is { } server)
                {
                    await ListenAsync(server).ConfigureAwait(false);
                    continue;
                }
                _started.TrySetResult(false);
                await Task.Delay(_takeOverInterval, _stop.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
        }
        finally
        {
            IsListening = false;
            _started.TrySetResult(false);
        }
    }

    /// <summary>A server for the pipe, unless another instance answers on it.</summary>
    private async Task<NamedPipeServerStream?> AcquireServerAsync()
    {
        // Unix sockets let a second server silently take the name over, so ask first.
        return await TrySendAsync(_pipeName, [], ProbeTimeoutMs).ConfigureAwait(false) ? null : TryCreateServer();
    }

    private async Task ListenAsync(NamedPipeServerStream server)
    {
        IsListening = true;
        _started.TrySetResult(true);
        NamedPipeServerStream? current = server;
        while (current != null)
            current = await ServeOneAsync(current).ConfigureAwait(false);
        IsListening = false;
    }

    /// <summary>
    /// Serves the next connection on <paramref name="server"/>. The following instance is created
    /// before this one is handled, so a client never finds the pipe missing in between.
    /// Returns that instance, or <c>null</c> when listening ends.
    /// </summary>
    private async Task<NamedPipeServerStream?> ServeOneAsync(NamedPipeServerStream server)
    {
        NamedPipeServerStream? next = null;
        await using (server.ConfigureAwait(false))
        {
            try
            {
                await server.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
                next = TryCreateServer();
                if (await ReadMessageAsync(server).ConfigureAwait(false) is { } payload)
                    await DispatchAsync(server, payload).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested)
            {
                if (next != null)
                    await next.DisposeAsync().ConfigureAwait(false);
                return null;
            }
            catch (Exception ex)
            {
                // One bad client or request must not end the listener; it gets no acknowledgement.
                Trace.TraceWarning($"Lunima: a forwarded start request failed: {ex.Message}");
            }
        }
        return next ?? TryCreateServer();
    }

    private NamedPipeServerStream? TryCreateServer()
    {
        try
        {
            return new NamedPipeServerStream(_pipeName, PipeDirection.InOut, ServerInstances, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Hands the request on, then acknowledges: a confirmed forward has been delivered.</summary>
    private async Task DispatchAsync(NamedPipeServerStream server, byte[] payload)
    {
        var message = payload.Length == 0 ? null : JsonSerializer.Deserialize<LaunchMessage>(payload);
        if (message?.Args != null && message.WorkingDirectory != null)
            await _onMessage(message with { Args = message.Args.Where(arg => arg != null).ToArray() }).ConfigureAwait(false);
        server.WriteByte(Acknowledged);
        await server.FlushAsync(_stop.Token).ConfigureAwait(false);
    }

    private async Task<byte[]?> ReadMessageAsync(Stream stream)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        timeout.CancelAfter(AcknowledgeTimeoutMs);
        var prefix = new byte[LengthPrefixBytes];
        await stream.ReadExactlyAsync(prefix, timeout.Token).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (length is < 0 or > MaxMessageBytes)
            return null;
        var payload = new byte[length];
        await stream.ReadExactlyAsync(payload, timeout.Token).ConfigureAwait(false);
        return payload;
    }

    /// <summary>Blocks the caller (Main, before any window exists) only up to the timeouts.</summary>
    private static bool TrySend(string pipeName, byte[] payload, int connectTimeoutMs) =>
        Task.Run(() => TrySendAsync(pipeName, payload, connectTimeoutMs)).GetAwaiter().GetResult();

    private static async Task<bool> TrySendAsync(string pipeName, byte[] payload, int connectTimeoutMs)
    {
        try
        {
            // Asynchronous, so the timeouts also hold on Windows, where synchronous pipe handles ignore tokens.
            await using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using var timeout = new CancellationTokenSource(connectTimeoutMs + AcknowledgeTimeoutMs);
            await client.ConnectAsync(connectTimeoutMs, timeout.Token).ConfigureAwait(false);
            var prefix = new byte[LengthPrefixBytes];
            BinaryPrimitives.WriteInt32LittleEndian(prefix, payload.Length);
            await client.WriteAsync(prefix, timeout.Token).ConfigureAwait(false);
            await client.WriteAsync(payload, timeout.Token).ConfigureAwait(false);
            await client.FlushAsync(timeout.Token).ConfigureAwait(false);
            var ack = new byte[1];
            return await client.ReadAsync(ack, timeout.Token).ConfigureAwait(false) == 1 && ack[0] == Acknowledged;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>Stops listening.</summary>
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        if (_loop != null)
            await _loop.ConfigureAwait(false);
        _stop.Dispose();
    }
}

/// <summary>What a second start asks the running instance to open.</summary>
/// <param name="Args">The second start's command-line arguments.</param>
/// <param name="WorkingDirectory">Its working directory, for relative file paths.</param>
public sealed record LaunchMessage(IReadOnlyList<string> Args, string WorkingDirectory);
