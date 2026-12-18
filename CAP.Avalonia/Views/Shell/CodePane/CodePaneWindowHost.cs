using System.ComponentModel;
using Avalonia.Controls;
using CAP.Avalonia.ViewModels.DesignText;
using CAP.Avalonia.Views.Panels;

namespace CAP.Avalonia.Views.Shell.CodePane;

/// <summary>
/// Moves the one code-pane panel into its own top-level window ("Open in separate window") and
/// back. The panel instance moves, so its editors stay bound to the same view model and no second
/// editor ever shows the same document. Closing the window docks the pane back.
/// </summary>
internal sealed class CodePaneWindowHost : IDisposable
{
    private readonly Border _dock;
    private readonly DesignTextPaneViewModel _pane;
    private readonly Window _owner;
    private readonly Func<DesignTextPanel> _panel;
    private DesignTextPaneWindow? _window;
    private bool _disposed;

    /// <summary>Creates the host; it follows <see cref="DesignTextPaneViewModel.IsDetached"/>.</summary>
    public CodePaneWindowHost(Border dock, DesignTextPaneViewModel pane, Window owner, Func<DesignTextPanel> panel)
    {
        (_dock, _pane, _owner, _panel) = (dock, pane, owner, panel);
        pane.PropertyChanged += OnPaneChanged;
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
        _window = window;
        window.Show(_owner);
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (sender is not DesignTextPaneWindow window)
            return;
        window.Closed -= OnWindowClosed;
        var panel = window.Host.Child;
        window.Host.Child = null;
        if (ReferenceEquals(_window, window))
            _window = null;
        if (_disposed)
            return;
        _dock.Child = panel;
        _pane.DockBack();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _disposed = true;
        _pane.PropertyChanged -= OnPaneChanged;
        _window?.Close();
    }
}
