using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using System.Diagnostics;
using CAP.Avalonia.Services.DesktopHandoff;
using CAP.Avalonia.Services.DesktopIntegration.Registration;
using CAP.Avalonia.ViewModels;

namespace CAP.Avalonia.Services.DesktopIntegration.Hosting;

/// <summary>
/// Delivers links and files that reach the already running desktop app to its editor: forwarded
/// by a second start over <see cref="SingleInstanceChannel"/> (Windows, Linux) or handed over by
/// the system while the app runs (macOS opens URLs and files in the running app).
/// </summary>
public sealed class DesktopLaunchHost : IAsyncDisposable
{
    private readonly MainViewModel _vm;
    private readonly Func<Window?> _mainWindow;
    private readonly SingleInstanceChannel _channel;

    private DesktopLaunchHost(MainViewModel vm, Func<Window?> mainWindow, string pipeName)
    {
        _vm = vm;
        _mainWindow = mainWindow;
        _channel = SingleInstanceChannel.Listen(pipeName, OnForwardedAsync);
    }

    /// <summary>
    /// The instance-side counterpart of <see cref="ForwardToRunningInstance"/>: starts listening
    /// and subscribes to system activations. Dispose on exit.
    /// </summary>
    public static DesktopLaunchHost Attach(MainViewModel vm, Func<Window?> mainWindow, string? pipeName = null)
    {
        var host = new DesktopLaunchHost(vm, mainWindow, pipeName ?? SingleInstanceChannel.PipeNameForCurrentUser);
        if (Application.Current?.TryGetFeature<IActivatableLifetime>() is { } activatable)
            activatable.Activated += host.OnActivated;
        return host;
    }

    /// <summary>
    /// Run first in <c>Main</c>: when <paramref name="args"/> ask to open something and an instance
    /// is running, hands it over and returns <c>true</c> (this process then exits).
    /// </summary>
    public static bool ForwardToRunningInstance(string[] args, string? pipeName = null)
    {
        var workingDirectory = Environment.CurrentDirectory;
        if (!LaunchRequestParser.HasRequest(args, workingDirectory))
            return false;
        WindowsForeground.AllowAnyProcess();
        return SingleInstanceChannel.TryForward(pipeName ?? SingleInstanceChannel.PipeNameForCurrentUser,
            new LaunchMessage(args, workingDirectory));
    }

    /// <summary>
    /// Registers this copy for links and files off the UI thread unless another copy owns them;
    /// a failure is logged, and the Settings page "Links and files" shows the state.
    /// </summary>
    public static void RegisterInBackground(IShellRegistration registration)
    {
        Task.Run(async () =>
        {
            try
            {
                var status = await registration.RegisterIfUnclaimedAsync().ConfigureAwait(false);
                if (status.Problem != null)
                    Trace.TraceWarning($"Lunima: link and file registration incomplete: {status.Problem}");
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Lunima: link and file registration failed: {ex.Message}");
            }
        });
    }

    /// <summary>Whether forwarded starts reach this instance.</summary>
    public Task<bool> WhenListeningAsync() => _channel.WhenStartedAsync();

    private Task OnForwardedAsync(LaunchMessage message)
    {
        if (LaunchRequestParser.Parse(message.Args, message.WorkingDirectory) is { } request)
            Dispatcher.UIThread.Post(() => Open(request));
        return Task.CompletedTask;
    }

    private void OnActivated(object? sender, ActivatedEventArgs e)
    {
        string[] args = e switch
        {
            ProtocolActivatedEventArgs protocol => [protocol.Uri.OriginalString],
            FileActivatedEventArgs files => files.Files.Select(file => file.TryGetLocalPath()).OfType<string>().ToArray(),
            _ => [],
        };
        if (LaunchRequestParser.Parse(args, Environment.CurrentDirectory) is { } request)
            Open(request);
    }

    private void Open(LaunchRequest request)
    {
        BringToFront();
        _vm.Launches.Submit(request);
    }

    private void BringToFront()
    {
        if (_mainWindow() is not { } window)
            return;
        if (window.WindowState == WindowState.Minimized)
            window.WindowState = WindowState.Normal;
        window.Activate();
    }

    /// <summary>Stops listening for forwarded starts.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Application.Current?.TryGetFeature<IActivatableLifetime>() is { } activatable)
            activatable.Activated -= OnActivated;
        await _channel.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Stops listening on exit, from the UI thread, without waiting on it.</summary>
    public void Stop(TimeSpan timeout)
    {
        if (Application.Current?.TryGetFeature<IActivatableLifetime>() is { } activatable)
            activatable.Activated -= OnActivated;
        Task.Run(() => _channel.DisposeAsync().AsTask()).Wait(timeout);
    }
}
