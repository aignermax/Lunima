using Avalonia.Input;
using CAP.Avalonia.ViewModels.Panels;

namespace CAP.Avalonia.Controls;

public partial class DesignCanvas
{
    /// <summary>
    /// Repaints when the interaction mode changes so mode-dependent overlays (the
    /// analysis-output candidate glow #754, the HUD mode indicator) update immediately
    /// after a mode button click instead of on the next pointer movement.
    /// </summary>
    private void OnInteractionPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CanvasInteractionViewModel.CurrentMode)
            or nameof(CanvasInteractionViewModel.SelectedTemplate)
            or nameof(CanvasInteractionViewModel.SelectedGroupTemplate))
        {
            // A toolbar/key mode change has no subsequent canvas pointer event. Drop
            // the old ghost now; movement rearms the current template at the cursor.
            _interactionState.ResetPlacementPreview();
            _interactionState.ResetGroupTemplatePlacementPreview();
            ApplyToolCursor();
            InvalidateVisual();
        }
    }

    /// <summary>The per-tool cursors this canvas shows (exposed for the UI flow tests).</summary>
    internal Canvas.ActiveTool.CanvasToolCursors ToolCursors => _toolCursors;

    /// <summary>The canvas tool currently active, Select when no main view model is attached.</summary>
    private InteractionMode CurrentTool => MainViewModel?.CanvasInteraction.CurrentMode ?? InteractionMode.Select;

    /// <summary>Shows the cursor of the active tool.</summary>
    private void ApplyToolCursor() => Cursor = _toolCursors.For(CurrentTool);

    /// <summary>
    /// Hover feedback from the gestures (a hand over a laser or group-lock icon). Those icons only
    /// react to clicks in Select, so any other tool keeps its own cursor; an Arrow request means
    /// "nothing special here" and also shows the tool cursor.
    /// </summary>
    private void ApplyHoverCursor(StandardCursorType type)
    {
        if (_interactionState.HasPanned)
            return;
        if (CurrentTool != InteractionMode.Select || type == StandardCursorType.Arrow)
            ApplyToolCursor();
        else
            Cursor = _toolCursors.Get(type);
    }

    /// <summary>
    /// Escape, step one: aborts a pointer gesture still in progress (a wire being dragged, a
    /// selection box) and keeps the tool. Only when nothing is in progress does Escape reach the
    /// keyboard handlers, which return to Select (and, already in Select, leave group edit).
    /// </summary>
    /// <returns>True when a gesture was cancelled and the key is consumed.</returns>
    public bool TryCancelActiveGesture()
    {
        if (_activeGesture is not { CancelsOnEscape: true } gesture)
            return false;
        gesture.Cancel();
        _activeGesture = null;
        // The gesture's "Drag to another pin…" status must not outlive it.
        MainViewModel?.CanvasInteraction.ShowModeStatus();
        InvalidateVisual();
        return true;
    }
}
