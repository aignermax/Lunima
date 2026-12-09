using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using CAP.Avalonia.Services.Lifetime;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.Views.Shell;

namespace CAP.Avalonia.Views;

/// <summary>
/// The desktop frame around the editor shell. It owns what only a desktop window has: the
/// unsaved-changes guard on close and the shutdown hand-off used by the in-app updater.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>Set once the user confirmed closing so the guard lets the re-issued Close() through.</summary>
    private bool _forceClose;

    /// <summary>Suppresses a second save prompt while the first close confirmation is still open.</summary>
    private bool _confirmingClose;
    private bool _retiring;
    private readonly CallbackBindings _shutdownBindings = new();

    /// <summary>Application composition owns bridge, shell and container retirement.</summary>
    public Func<Task>? RetireApplicationAsync { get; init; }

    /// <summary>The editor this window hosts.</summary>
    internal MainShellView Shell { get; }

    /// <summary>Creates the window around a shell with the default editor hosts.</summary>
    public MainWindow() : this(new MainShellView()) { }

    internal MainWindow(MainShellView shell)
    {
        Shell = shell;
        InitializeComponent();
        Content = shell;

        // Guard against losing unsaved changes when the window is closed
        Closing += OnWindowClosing;
        Closed += (_, _) => { Shell.ReleaseBindings(); _shutdownBindings.Dispose(); };
        Loaded += (_, _) =>
        {
            if (DataContext is MainViewModel vm)
                WireShutdown(vm);
        };
    }

    /// <summary>Deselects every group template in the library pane.</summary>
    public void ClearAllGroupSelections() => Shell.ClearAllGroupSelections();

    /// <summary>The updater asks to confirm, retire and then close the application through this window.</summary>
    private void WireShutdown(MainViewModel vm)
    {
        _shutdownBindings.Bind(() => vm.Update.ConfirmShutdownAsync, value => vm.Update.ConfirmShutdownAsync = value, vm.FileOperations.ConfirmCloseAsync);
        _shutdownBindings.Bind(() => vm.Update.RetireBeforeShutdownAsync, value => vm.Update.RetireBeforeShutdownAsync = value, () => RetireAsync(vm));
        _shutdownBindings.Bind(() => vm.Update.ShutdownAfterConfirmation, value => vm.Update.ShutdownAfterConfirmation = value, () =>
        {
            _forceClose = true;
            if (global::Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
                lifetime.Shutdown();
            else Close();
        });
    }

    /// <summary>
    /// Prompts to save unsaved changes before the window closes. Cancels the
    /// close, asks via <see cref="ViewModels.Panels.FileOperationsViewModel.ConfirmCloseAsync"/>,
    /// and re-issues Close() when the user confirmed (saved or discarded).
    /// </summary>
    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_forceClose || DataContext is not MainViewModel vm)
            return;

        e.Cancel = true;
        if (_confirmingClose || _retiring)
            return;

        _confirmingClose = true;
        try
        {
            if (!vm.FileOperations.HasUnsavedChanges || await vm.FileOperations.ConfirmCloseAsync())
            {
                await RetireAsync(vm);
                _forceClose = true;
                Close();
            }
        }
        finally
        {
            _confirmingClose = false;
        }
    }

    private Task RetireAsync(MainViewModel shell)
    {
        _retiring = true;
        IsEnabled = false;
        Shell.ReleaseBindings();
        return RetireApplicationAsync?.Invoke() ?? shell.DisposeAsync().AsTask();
    }
}
