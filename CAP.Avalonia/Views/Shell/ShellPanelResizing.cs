using Avalonia.Controls;
using Avalonia.Layout;
using CAP.Avalonia.ViewModels;

namespace CAP.Avalonia.Views.Shell;

/// <summary>
/// Restores the saved side-panel widths and keeps them in sync with the splitters. Each side panel
/// is a grid docked into the shell's DockPanel with the splitter in its outermost column, so the
/// GridSplitter finds no neighbouring column to trade space with; the drag is applied here instead.
/// </summary>
internal static class ShellPanelResizing
{
    /// <summary>Applies the saved widths and wires both splitters of the shell.</summary>
    public static void Attach(Grid leftGrid, Layoutable leftPanel, Grid rightGrid, Layoutable rightPanel, MainViewModel vm)
    {
        if (leftGrid.ColumnDefinitions.Count > 0)
            leftGrid.ColumnDefinitions[0].Width = new GridLength(vm.LeftPanel.LeftPanelWidth.Value, GridUnitType.Pixel);
        if (rightGrid.ColumnDefinitions.Count > 1)
            rightGrid.ColumnDefinitions[1].Width = new GridLength(vm.RightPanel.RightPanelWidth.Value, GridUnitType.Pixel);

        WireSplitter(leftGrid, columnIndex: 0, direction: 1, leftPanel, width => vm.LeftPanel.LeftPanelWidth = width);
        WireSplitter(rightGrid, columnIndex: 1, direction: -1, rightPanel, width => vm.RightPanel.RightPanelWidth = width);
    }

    /// <summary>Applies the saved width of the code pane and wires its splitter.</summary>
    public static void AttachCodePane(Grid grid, Layoutable pane, ViewModels.DesignText.DesignTextPaneViewModel vm)
    {
        if (grid.ColumnDefinitions.Count > 1)
            grid.ColumnDefinitions[1].Width = new GridLength(vm.PaneWidth, GridUnitType.Pixel);
        WireSplitter(grid, columnIndex: 1, direction: -1, pane, width => vm.PaneWidth = width.Value);
    }

    private static void WireSplitter(Grid grid, int columnIndex, int direction, Layoutable panel, Action<GridLength> saveWidth)
    {
        if (grid.ColumnDefinitions.Count <= columnIndex)
            return;
        var splitter = grid.Children.OfType<GridSplitter>().FirstOrDefault();
        if (splitter == null)
            return;

        var column = grid.ColumnDefinitions[columnIndex];
        splitter.DragDelta += (_, e) => ResizePanelColumn(column, direction * e.Vector.X, panel);
        splitter.DragCompleted += (_, _) =>
        {
            if (column.Width.Value > 0)
                saveWidth(new GridLength(column.Width.Value));
        };
    }

    /// <summary>Applies a splitter drag to a side panel's pixel column, clamped to the panel's Min/MaxWidth.</summary>
    private static void ResizePanelColumn(ColumnDefinition column, double delta, Layoutable panel)
    {
        double width = Math.Clamp(column.Width.Value + delta, panel.MinWidth, panel.MaxWidth);
        column.Width = new GridLength(width, GridUnitType.Pixel);
    }
}
