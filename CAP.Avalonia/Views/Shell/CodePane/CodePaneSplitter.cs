using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CAP.Avalonia.ViewModels.DesignText;

namespace CAP.Avalonia.Views.Shell.CodePane;

/// <summary>
/// The code pane's splitter: a drag resizes the pane, a drag that leaves it narrower than
/// <see cref="DesignTextPaneViewModel.CollapseWidth"/> closes it (the pane fades while the
/// release would close it), and a right-click opens the pane menu. The pane grid sits at the
/// right end of the editor area, so the pane width follows from the pointer's distance to that
/// edge; Thumb drag deltas stop tracking the pointer once the column is clamped at its minimum.
/// </summary>
internal static class CodePaneSplitter
{
    /// <summary>Pane opacity while releasing the drag would close it.</summary>
    private const double CollapsePreviewOpacity = 0.4;

    /// <summary>Wires the drag, the collapse and the context menu.</summary>
    public static void Wire(GridSplitter splitter, Control editorArea, ColumnDefinition column, Control dock,
        DesignTextPaneViewModel pane)
    {
        double? wanted = null;
        splitter.DragStarted += (_, _) => wanted = column.Width.Value;
        splitter.AddHandler(InputElement.PointerMovedEvent, (_, e) =>
        {
            if (wanted == null)
                return;
            wanted = editorArea.Bounds.Width - e.GetPosition(editorArea).X - splitter.Bounds.Width / 2;
            column.Width = new GridLength(Math.Clamp(wanted.Value, dock.MinWidth, dock.MaxWidth), GridUnitType.Pixel);
            dock.Opacity = wanted < DesignTextPaneViewModel.CollapseWidth ? CollapsePreviewOpacity : 1;
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        splitter.DragCompleted += (_, _) =>
        {
            var width = wanted;
            wanted = null;
            dock.Opacity = 1;
            if (width < DesignTextPaneViewModel.CollapseWidth)
                pane.CollapseFromDrag();
            else
                pane.PaneWidth = column.Width.Value;
        };
        // The splitter (a Thumb) takes every button press as a drag; a right-click opens the menu instead.
        splitter.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(splitter).Properties.IsRightButtonPressed || splitter.ContextMenu is not { } menu)
                return;
            e.Handled = true;
            menu.Open(splitter);
        }, RoutingStrategies.Tunnel);
    }
}
