using System.ComponentModel;
using Avalonia.Controls;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.DesignText;
using CAP.Avalonia.Views.Panels;

namespace CAP.Avalonia.Views.Shell.CodePane;

/// <summary>
/// The code pane between canvas and properties: lays it out beside the canvas or full screen,
/// wires its splitter and creates the one panel only when the pane is first opened. The panel
/// holds three syntax-highlighted editors, which are costly to build; a shell whose pane stays
/// closed never pays for them. On the desktop it can also move into its own window.
/// </summary>
internal sealed class ShellCodePane : IDisposable
{
    private readonly Grid _editorArea;
    private readonly Grid _paneGrid;
    private readonly Border _dock;
    private readonly GridSplitter _splitter;
    private readonly DesignTextPaneViewModel _pane;
    private readonly CodePaneWindowHost? _windows;
    private readonly double _dockedMaxWidth;
    private DesignTextPanel? _panel;

    /// <summary>Wires the pane into the shell's editor area.</summary>
    /// <param name="editorArea">Grid with the canvas in column 0 and the pane grid in column 1.</param>
    /// <param name="paneGrid">The pane grid: splitter in column 0, the dock border in column 1.</param>
    /// <param name="dock">Border the panel is docked into.</param>
    /// <param name="main">The editor; its <see cref="MainViewModel.DesignText"/> is the pane.</param>
    /// <param name="owner">The desktop window; null in a host without windows (the web app).</param>
    public ShellCodePane(Grid editorArea, Grid paneGrid, Border dock, MainViewModel main, Window? owner)
    {
        var pane = main.DesignText;
        (_editorArea, _paneGrid, _dock, _pane) = (editorArea, paneGrid, dock, pane);
        _dockedMaxWidth = dock.MaxWidth;
        _splitter = paneGrid.Children.OfType<GridSplitter>().First();
        CodePaneSplitter.Wire(_splitter, editorArea, paneGrid.ColumnDefinitions[1], dock, pane);
        pane.CanDetach = owner != null;
        if (owner != null)
            _windows = new CodePaneWindowHost(dock, main, owner, EnsurePanel);
        pane.PropertyChanged += OnPaneChanged;
        ApplyLayout();
        if (pane.IsOpen)
            EnsurePanel();
    }

    /// <summary>The panel, created on first use and docked unless it lives in its own window.</summary>
    private DesignTextPanel EnsurePanel()
    {
        _panel ??= new DesignTextPanel { DataContext = _pane };
        if (_panel.Parent == null && !_pane.IsDetached)
            _dock.Child = _panel;
        return _panel;
    }

    private void OnPaneChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DesignTextPaneViewModel.IsOpen) when _pane.IsOpen:
                EnsurePanel();
                break;
            case nameof(DesignTextPaneViewModel.PaneWidth):
            case nameof(DesignTextPaneViewModel.IsFullScreen):
                ApplyLayout();
                break;
        }
    }

    /// <summary>Beside the canvas at the saved width, or over the whole editor area with the canvas hidden.</summary>
    private void ApplyLayout()
    {
        var fullScreen = _pane.IsFullScreen;
        _editorArea.ColumnDefinitions[0].Width = fullScreen ? new GridLength(0) : GridLength.Star;
        _editorArea.ColumnDefinitions[1].Width = fullScreen ? GridLength.Star : GridLength.Auto;
        _paneGrid.ColumnDefinitions[1].Width = fullScreen ? GridLength.Star : new GridLength(_pane.PaneWidth, GridUnitType.Pixel);
        _dock.MaxWidth = fullScreen ? double.PositiveInfinity : _dockedMaxWidth;
        _splitter.IsVisible = !fullScreen;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _pane.PropertyChanged -= OnPaneChanged;
        _windows?.Dispose();
    }
}
