using Avalonia;
using Avalonia.Controls;
using CAP.Avalonia.Controls.FdtdRun;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;

namespace UnitTests.UI;

/// <summary>Hosts the shared FDTD run surface (simulation card and action bar beside the results viewer) outside a component window.</summary>
internal static class FdtdRunSurfaceHost
{
    /// <summary>Default size of a standalone run-surface window, matching the instance dialog.</summary>
    internal const double Width = 1120;

    /// <summary>Default height of a standalone run-surface window.</summary>
    internal const double Height = 720;

    /// <summary>The two panes of the component windows, bound to <paramref name="run"/>.</summary>
    internal static Control Create(FdtdRunViewModel run)
    {
        var layout = new global::Avalonia.Controls.Grid
        {
            ColumnDefinitions = new ColumnDefinitions("420,*"),
            RowDefinitions = new RowDefinitions("*,Auto"),
        };
        layout.Children.Add(new ScrollViewer { Content = new FdtdSimulationCard { DataContext = run, Margin = new Thickness(16) } });
        var actions = new FdtdRunActionBar { DataContext = run };
        global::Avalonia.Controls.Grid.SetRow(actions, 1);
        layout.Children.Add(actions);
        var viewer = new FdtdResultsViewer { DataContext = run, Margin = new Thickness(16) };
        global::Avalonia.Controls.Grid.SetColumn(viewer, 1);
        global::Avalonia.Controls.Grid.SetRowSpan(viewer, 2);
        layout.Children.Add(viewer);
        return layout;
    }
}
