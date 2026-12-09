using Avalonia.Controls;
using Avalonia.Data;
using CAP.Avalonia.Controls;
using CAP.Avalonia.ViewModels;

namespace UnitTests.UI;

/// <summary>
/// A lightweight canvas host for routing diagnostics: a toolbar strip, the design canvas bound to
/// <see cref="MainViewModel.Canvas"/> and a status line. It keeps the canvas geometry those
/// screenshot tests were written against without booting the full editor shell.
/// </summary>
public sealed class CanvasHostView : UserControl
{
    private const double ToolbarHeight = 40;
    private const double StatusBarHeight = 25;

    /// <summary>Builds the host; the DataContext must be a <see cref="MainViewModel"/>.</summary>
    public CanvasHostView()
    {
        var toolbar = new Border { Height = ToolbarHeight };
        DockPanel.SetDock(toolbar, Dock.Top);

        var status = new TextBlock { Height = StatusBarHeight };
        status.Bind(TextBlock.TextProperty, new Binding(nameof(MainViewModel.StatusText)));
        DockPanel.SetDock(status, Dock.Bottom);

        var canvas = new DesignCanvas();
        canvas.Bind(DesignCanvas.ViewModelProperty, new Binding(nameof(MainViewModel.Canvas)));
        canvas.Bind(DesignCanvas.ZoomProperty, new Binding("ViewportControl.ZoomLevel") { Mode = BindingMode.TwoWay });

        Content = new DockPanel { Children = { toolbar, status, canvas } };
    }
}
