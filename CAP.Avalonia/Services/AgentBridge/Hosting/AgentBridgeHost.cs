using CAP_Core.Preferences;
using CAP.Avalonia.Services.AgentBridge.Contracts;
using System.Net.Sockets;
using CAP.Avalonia.Services.AgentBridge.Transport;

namespace CAP.Avalonia.Services.AgentBridge.Hosting;

/// <summary>
/// Owns the agent bridge's lifecycle: starts, restarts or stops the loopback MCP server so it
/// matches the persisted settings (enabled flag + port), and exposes the status and the
/// connect command for the settings page.
/// </summary>
public sealed class AgentBridgeHost : IAgentBridgeControl
{
    private readonly IAgentBridgePreferences _preferences;
    private readonly McpHttpServer _server;
    private readonly object _settingsSync = new();
    private readonly SemaphoreSlim _settingsApplication = new(1, 1);
    private long _settingsVersion;
    private bool _retired;
    private bool _enabled;
    private CancellationTokenSource? _recovery;
    private readonly Action<Exception>? _reportError;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly TimeProvider _clock;
    private static readonly TimeSpan InitialRetryDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaximumRetryDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan StableListeningPeriod = TimeSpan.FromSeconds(30);
    private TimeSpan _retryDelay = InitialRetryDelay;
    private long? _listeningSince;

    /// <summary>Creates the host (does not start the server — see <see cref="ApplySettings"/>).</summary>
    public AgentBridgeHost(IAgentBridgePreferences preferences, McpHttpServer server,
        Action<Exception>? reportError = null)
        : this(preferences, server, reportError, Task.Delay) { }

    internal AgentBridgeHost(IAgentBridgePreferences preferences, McpHttpServer server,
        Action<Exception>? reportError, Func<TimeSpan, CancellationToken, Task> delay,
        TimeProvider? clock = null)
    {
        _preferences = preferences;
        _server = server;
        _reportError = reportError;
        _delay = delay;
        _clock = clock ?? TimeProvider.System;
        _server.UnexpectedStopped += OnUnexpectedStopped;
    }

    /// <summary>Raised after the server started, stopped or failed to start.</summary>
    public event EventHandler? StatusChanged;

    /// <summary>Whether the server is listening.</summary>
    public bool IsRunning => _server.IsRunning;

    /// <summary>The port the server is bound to (0 when stopped).</summary>
    public int Port => _server.Port;

    /// <summary>The latest listener or startup failure; cleared after a successful start.</summary>
    public string? LastError { get; private set; }

    public static string EndpointUrl(int port) => AgentBridgeAddress.EndpointUrl(port);
    public const string McpServerName = AgentBridgeAddress.ServerName;
    public static IReadOnlyList<string> ClaudeCodeAddArguments(int port, string? token) =>
        AgentBridgeAddress.AddArguments(port, token);
    public static string ClaudeCodeConnectCommand(int port, string? token) =>
        AgentBridgeAddress.ConnectCommand(port, token);

    /// <summary>
    /// Brings the server in line with the persisted settings: starts it when enabled,
    /// restarts it on a port change, stops it when disabled. Never throws for a busy port —
    /// the failure is reported via <see cref="LastError"/>.
    /// </summary>
    public Task ApplySettingsAsync()
    {
        lock (_settingsSync)
        {
            if (_retired) return Task.CompletedTask;
            var version = ++_settingsVersion;
            var enabled = _preferences.GetAgentBridgeEnabled();
            _enabled = enabled;
            if (!enabled) CancelRecovery();
            var port = _preferences.GetAgentBridgePort();
            if (_server.IsRunning && _server.Port != port) ResetBackoffAfterStableListening();
            var stopping = !enabled || !_server.IsRunning || _server.Port != port
                ? _server.StopAsync() : Task.CompletedTask;
            return ApplySettingsCoreAsync(version, enabled, port, stopping);
        }
    }

    private async Task ApplySettingsCoreAsync(long version, bool enabled, int port, Task stopping)
    {
        await _settingsApplication.WaitAsync();
        try
        {
            await stopping;
            lock (_settingsSync)
            {
                if (_retired || version != _settingsVersion) return;
                if (enabled && !_server.IsRunning)
                {
                    TryStart(port);
                    if (!_server.IsRunning) ScheduleRecovery();
                }
                else if (!enabled) LastError = null;
            }
            StatusChanged?.Invoke(this, EventArgs.Empty);
        }
        finally { _settingsApplication.Release(); }
    }

    /// <summary>Fire-and-forget variant of <see cref="ApplySettingsAsync"/> for startup and UI toggles.</summary>
    public void ApplySettings() => _ = ApplySettingsAsync();

    /// <summary>Stops the server (application shutdown).</summary>
    public Task StopAsync()
    {
        lock (_settingsSync)
        {
            _settingsVersion++;
            _enabled = false;
            CancelRecovery();
            return _server.StopAsync();
        }
    }

    /// <summary>Permanently retires application admission and drains accepted requests.</summary>
    public Task RetireAsync()
    {
        lock (_settingsSync)
        {
            _retired = true;
            _enabled = false;
            CancelRecovery();
            _server.UnexpectedStopped -= OnUnexpectedStopped;
            _settingsVersion++;
            return _server.StopAsync();
        }
    }

    private void TryStart(int port)
    {
        try
        {
            _server.Start(port);
            _listeningSince = _clock.GetTimestamp();
            LastError = null;
        }
        catch (SocketException ex)
        {
            LastError = ex.Message;
            ReportError(ex);
        }
    }

    private void OnUnexpectedStopped(object? sender, Exception error)
    {
        ReportError(error);
        lock (_settingsSync)
        {
            if (_retired || !_enabled || _server.IsRunning) return;
            ResetBackoffAfterStableListening();
            LastError = error.Message;
            ScheduleRecovery();
        }
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ScheduleRecovery()
    {
        if (_recovery != null || !_enabled || _retired) return;
        var cancellation = new CancellationTokenSource();
        _recovery = cancellation;
        _ = Task.Run(() => RecoverAsync(cancellation));
    }

    private async Task RecoverAsync(CancellationTokenSource cancellation)
    {
        try
        {
            while (true)
            {
                TimeSpan delay;
                lock (_settingsSync)
                {
                    if (cancellation.IsCancellationRequested || _server.IsRunning) return;
                    ResetBackoffAfterStableListening();
                    delay = _retryDelay;
                    _retryDelay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, MaximumRetryDelay.Ticks));
                }
                await _delay(delay, cancellation.Token).ConfigureAwait(false);
                Task applying;
                lock (_settingsSync)
                {
                    if (cancellation.IsCancellationRequested || !_enabled || _retired) return;
                    applying = ApplySettingsAsync();
                }
                await applying.ConfigureAwait(false);
                lock (_settingsSync)
                {
                    if (_server.IsRunning) return;
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error) { ReportError(error); }
        finally
        {
            lock (_settingsSync)
            {
                if (ReferenceEquals(_recovery, cancellation))
                {
                    _recovery = null;
                    if (!_server.IsRunning) ScheduleRecovery();
                }
                cancellation.Dispose();
            }
        }
    }

    private void CancelRecovery()
    {
        _recovery?.Cancel();
        _recovery = null;
        _retryDelay = InitialRetryDelay;
        _listeningSince = null;
    }

    private void ResetBackoffAfterStableListening()
    {
        if (_listeningSince is { } started && _clock.GetElapsedTime(started) >= StableListeningPeriod)
            _retryDelay = InitialRetryDelay;
        _listeningSince = null;
    }

    private void ReportError(Exception error)
    {
        try
        {
            if (_reportError != null) _reportError(error);
            else System.Diagnostics.Trace.TraceError("Agent bridge failed: {0}", error);
        }
        catch { /* Diagnostics must not prevent recovery. */ }
    }
}
