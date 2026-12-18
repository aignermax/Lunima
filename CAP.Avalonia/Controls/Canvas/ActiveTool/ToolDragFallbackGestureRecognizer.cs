using Avalonia;
using Avalonia.Input;
using CAP.Avalonia.Gestures;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Panels;

namespace CAP.Avalonia.Controls.Canvas.ActiveTool;

/// <summary>
/// A press on empty canvas with a click-only tool (Delete, Probe, Pick output, Cut) used to do
/// nothing when the user dragged, which read as "the selection box is broken". This recognizer
/// holds such a press back: released in place it is the tool's ordinary click; dragged past the
/// click tolerance it switches to Select and hands the drag to the selection box, started at the
/// press point. Presses on a component, waveguide or frozen path are left to the tool.
/// </summary>
public sealed class ToolDragFallbackGestureRecognizer : IGestureRecognizer
{
    /// <summary>Screen-space travel below which a press+release still counts as a click.</summary>
    private const double ClickTolerancePixels = 4.0;

    private readonly SelectionBoxGestureRecognizer _selectionBox;
    private Point _pressCanvasPoint;
    private Vector _travel;
    private bool _pending;
    private bool _boxing;

    /// <summary>Creates the fallback that hands drags to <paramref name="selectionBox"/>.</summary>
    public ToolDragFallbackGestureRecognizer(SelectionBoxGestureRecognizer selectionBox)
    {
        _selectionBox = selectionBox;
    }

    /// <summary>True for tools whose press on empty canvas has no drag meaning of its own.</summary>
    public static bool IsClickOnlyTool(InteractionMode mode) => mode is InteractionMode.Delete
        or InteractionMode.Probe or InteractionMode.PickAnalysisOutput or InteractionMode.Cut;

    /// <summary>True when nothing a click-only tool could act on lies under <paramref name="canvasPoint"/>.</summary>
    public static bool IsEmptyCanvasAt(Point canvasPoint, DesignCanvasViewModel canvas) =>
        DesignCanvasHitTesting.HitTestComponent(canvasPoint, canvas) == null
        && DesignCanvasHitTesting.HitTestConnection(canvasPoint, canvas) == null
        && DesignCanvasHitTesting.HitTestCanvasFrozenPath(canvasPoint, canvas) == null;

    /// <inheritdoc/>
    public bool CancelsOnEscape => true;

    /// <inheritdoc/>
    public bool TryRecognize(PointerPressedEventArgs e, Point canvasPoint, DesignCanvasViewModel canvas, MainViewModel? mainVm)
    {
        if (mainVm == null || !IsClickOnlyTool(mainVm.CanvasInteraction.CurrentMode)) return false;
        if (!e.GetCurrentPoint(null).Properties.IsLeftButtonPressed) return false;
        if (!IsEmptyCanvasAt(canvasPoint, canvas)) return false;

        _pressCanvasPoint = canvasPoint;
        _travel = default;
        _pending = true;
        _boxing = false;
        return true;
    }

    /// <inheritdoc/>
    public void UpdatePassiveState(Point canvasPoint, DesignCanvasViewModel canvas, MainViewModel? mainVm) { }

    /// <inheritdoc/>
    public void OnPointerMoved(PointerEventArgs e, Point delta, Point canvasPoint, DesignCanvasViewModel canvas, MainViewModel? mainVm)
    {
        if (_boxing)
        {
            _selectionBox.OnPointerMoved(e, delta, canvasPoint, canvas, mainVm);
            return;
        }
        if (!_pending || mainVm == null) return;
        _travel += delta;
        if (_travel.Length < ClickTolerancePixels) return;

        _pending = false;
        mainVm.CanvasInteraction.SetSelectModeCommand.Execute(null);
        _boxing = _selectionBox.BeginBox(_pressCanvasPoint, canvas, mainVm);
        if (_boxing)
            _selectionBox.OnPointerMoved(e, delta, canvasPoint, canvas, mainVm);
    }

    /// <inheritdoc/>
    public void OnPointerReleased(PointerReleasedEventArgs e, DesignCanvasViewModel canvas, MainViewModel? mainVm)
    {
        if (_boxing)
            _selectionBox.OnPointerReleased(e, canvas, mainVm);
        else if (_pending)
            // Released in place: the tool's own empty-canvas click (its status hint; Cut ignores it).
            mainVm?.CanvasClicked(_pressCanvasPoint.X, _pressCanvasPoint.Y);
        Reset();
    }

    /// <inheritdoc/>
    public void Cancel()
    {
        if (_boxing)
            _selectionBox.Cancel();
        Reset();
    }

    private void Reset()
    {
        _pending = false;
        _boxing = false;
        _travel = default;
    }
}
