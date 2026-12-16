using System.ComponentModel;
using Avalonia.Controls;
using CAP.Avalonia.ViewModels.DesignText;
using CAP.Avalonia.Views.Panels;

namespace CAP.Avalonia.Views.Shell;

/// <summary>
/// The code pane beside the canvas: restores its saved width, wires its splitter and creates the
/// panel only when the pane is first opened. The panel holds three syntax-highlighted editors,
/// which are costly to build; a shell whose pane stays closed never pays for them.
/// </summary>
internal static class ShellCodePane
{
    /// <summary>Applies the saved width and creates the panel now or on first open.</summary>
    public static void Attach(Grid grid, Border host, DesignTextPaneViewModel pane)
    {
        if (grid.ColumnDefinitions.Count > 1)
            grid.ColumnDefinitions[1].Width = new GridLength(pane.PaneWidth, GridUnitType.Pixel);
        ShellPanelResizing.WireSplitter(grid, columnIndex: 1, direction: -1, host, width => pane.PaneWidth = width.Value);
        if (pane.IsOpen)
        {
            Create(host, pane);
            return;
        }
        void OnPaneChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(DesignTextPaneViewModel.IsOpen) || !pane.IsOpen)
                return;
            pane.PropertyChanged -= OnPaneChanged;
            Create(host, pane);
        }
        pane.PropertyChanged += OnPaneChanged;
        host.DetachedFromVisualTree += (_, _) => pane.PropertyChanged -= OnPaneChanged;
    }

    private static void Create(Border host, DesignTextPaneViewModel pane)
    {
        if (host.Child == null)
            host.Child = new DesignTextPanel { DataContext = pane };
    }
}
