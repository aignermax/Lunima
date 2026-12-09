using System.Buffers.Binary;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CAP.Avalonia.Services.DesktopIntegration;

/// <summary>
/// Hands a start request (arguments and working directory) to the Lunima instance already running
/// for this user, so a link or file opens in the open window instead of a second app. A named pipe
/// that only the same user can open carries it; the first instance listens, later ones forward.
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

    private readonly string _pipeName;
    private readonly Func<LaunchMessage, Task> _onMessage;
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource<bool> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? _loop;

    private SingleInstanceChannel(string pipeName, Func<LaunchMessage, Task> onMessage)
    {
        _pipeName = pipeName;
        _onMessage = onMessage;
    }

    /// <summary>The pipe name for the current user (two users on one machine never share it).</summary>
    public static string PipeNameForCurrentUser { get; } = "lunima-" + Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(Environment.UserName)))[..UserHashLength].ToLowerInvariant();

    /// <summary>Whether the listener is accepting requests (false when another instance owns the pipe).</summary>
    public bool IsListening { get; private set; }

    /// <summary>
    /// Sends <paramref name="message"/> to the running instance. Returns <c>true</c> only when that
    /// instance confirmed receipt; on <c>false</c> the caller starts normally and opens it itself.
    /// </summary>
    public static bool TryForward(string pipeName, LaunchMessage message)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(message);
        return payload.Length <= MaxMessageBytes && TrySend(pipeName, payload, ForwardTimeoutMs);
    }

    /// <summary>
    /// Starts listening in the background, unless another instance already does (then
    /// <see cref="IsListening"/> stays false). <paramref name="onMessage"/> runs on a pool thread
    /// and should return quickly; the sender waits for it.
    /// </summary>
    public static SingleInstanceChannel Listen(string pipeName, Func<LaunchMessage, Task> onMessage)
    {
        var channel = new SingleInstanceChannel(pipeName, onMessage);
        channel._loop = Task.Run(channel.RunAsync);
        return channel;
    }

    /// <summary>Completes once the channel knows whether it listens (for tests and diagnostics).</summary>
    public Task<bool> WhenStartedAsync() => _started.Task;

    private async Task RunAsync()
    {
        // Unix sockets let a second server silently take the name over, so ask first.
        if (TrySend(_pipeName, [], ProbeTimeoutMs) || TryCreateServer() is not { } server)
        {
            _started.TrySetResult(false);
            return;
        }
        IsListening = true;
        _started.TrySetResult(true);
        while (server != null)
            server = await ServeOneAsync(server);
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
        await using (server)
        {
            try
            {
                await server.WaitForConnectionAsync(_stop.Token);
                next = TryCreateServer();
                if (await ReadMessageAsync(server) is { } payload)
                    await DispatchAsync(server, payload);
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested)
            {
                if (next != null)
                    await next.DisposeAsync();
                return null;
            }
            catch (Exception ex) when (ex is IOException or JsonException or OperationCanceledException)
            {
                // A client that disconnects, stalls or sends garbage must not end the listener.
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
            await _onMessage(message);
        server.WriteByte(Acknowledged);
        await server.FlushAsync(_stop.Token);
    }

    private async Task<byte[]?> ReadMessageAsync(Stream stream)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        timeout.CancelAfter(AcknowledgeTimeoutMs);
        var prefix = new byte[LengthPrefixBytes];
        await stream.ReadExactlyAsync(prefix, timeout.Token);
        var length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (length is < 0 or > MaxMessageBytes)
            return null;
        var payload = new byte[length];
        await stream.ReadExactlyAsync(payload, timeout.Token);
        return payload;
    }

    private static bool TrySend(string pipeName, byte[] payload, int connectTimeoutMs)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            client.Connect(connectTimeoutMs);
            var prefix = new byte[LengthPrefixBytes];
            BinaryPrimitives.WriteInt32LittleEndian(prefix, payload.Length);
            client.Write(prefix);
            client.Write(payload);
            client.Flush();
            using var timeout = new CancellationTokenSource(AcknowledgeTimeoutMs);
            var ack = new byte[1];
            return client.ReadAsync(ack, timeout.Token).AsTask().GetAwaiter().GetResult() == 1 && ack[0] == Acknowledged;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>Stops listening.</summary>
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        if (_loop != null)
            await _loop;
        _stop.Dispose();
    }
}

/// <summary>What a second start asks the running instance to open.</summary>
/// <param name="Args">The second start's command-line arguments.</param>
/// <param name="WorkingDirectory">Its working directory, for relative file paths.</param>
public sealed record LaunchMessage(IReadOnlyList<string> Args, string WorkingDirectory);
