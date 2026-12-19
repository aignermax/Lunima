using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.DesignText;
using CAP.Avalonia.Views.Panels;

namespace CAP.Avalonia.Views.Shell.CodePane;

/// <summary>
/// Moves the one code-pane panel into its own top-level window ("Open in separate window") and
/// back. The panel instance moves, so its editors stay bound to the same view model and no second
/// editor ever shows the same document. Closing the window docks the pane back. The shell's
/// keyboard handlers live on the main window, so the shortcuts that matter for the code (undo,
/// redo, save, toggle the pane) are forwarded from the pane's window.
/// </summary>
internal sealed class CodePaneWindowHost : IDisposable
{
    private readonly Border _dock;
    private readonly MainViewModel _main;
    private readonly DesignTextPaneViewModel _pane;
    private readonly Window _owner;
    private readonly Func<DesignTextPanel> _panel;
    private DesignTextPaneWindow? _window;
    private bool _disposed;

    /// <summary>Creates the host; it follows <see cref="DesignTextPaneViewModel.IsDetached"/>.</summary>
    public CodePaneWindowHost(Border dock, MainViewModel main, Window owner, Func<DesignTextPanel> panel)
    {
        (_dock, _main, _pane, _owner, _panel) = (dock, main, main.DesignText, owner, panel);
        _pane.PropertyChanged += OnPaneChanged;
    }

    private void OnPaneChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(DesignTextPaneViewModel.IsDetached))
            return;
        if (_pane.IsDetached)
            Open();
        else
            _window?.Close();
    }

    private void Open()
    {
        if (_window != null)
            return;
        var panel = _panel();
        _dock.Child = null;
        var window = new DesignTextPaneWindow();
        window.Host.Child = panel;
        window.Closed += OnWindowClosed;
        window.AddHandler(InputElement.KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        _window = window;
        window.Show(_owner);
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (sender is not DesignTextPaneWindow window)
            return;
        window.Closed -= OnWindowClosed;
        window.RemoveHandler(InputElement.KeyDownEvent, OnWindowKeyDown);
        var panel = window.Host.Child;
        window.Host.Child = null;
        if (ReferenceEquals(_window, window))
            _window = null;
        if (_disposed)
            return;
        _dock.Child = panel;
        _pane.DockBack();
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && sender is Window window
            && MainShellKeyboard.HandleCodeWindowShortcut(_main, window.FocusManager?.GetFocusedElement(), e))
            e.Handled = true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _disposed = true;
        _pane.PropertyChanged -= OnPaneChanged;
        _window?.Close();
        _pane.DockBack();
    }
}
