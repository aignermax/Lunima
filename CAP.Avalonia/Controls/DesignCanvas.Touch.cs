using System.Diagnostics;
using Avalonia;
using Avalonia.Input;
using Avalonia.Threading;
using CAP.Avalonia.Controls.Canvas.TouchGestures;
using CAP.Avalonia.Gestures;

namespace CAP.Avalonia.Controls;

/// <summary>
/// Touch input of the canvas: <see cref="TouchGestureController"/> decides, this part acts. A tap
/// or a drag that a canvas gesture takes (component, handle, pin) replays the held press through
/// the same recognizer chain as the mouse, so touch selects and moves exactly like a click; a drag
/// on empty canvas pans, two fingers pan and pinch-zoom, a long press opens the context menu.
/// Mouse and pen never reach this code.
/// </summary>
public partial class DesignCanvas
{
    private static readonly Stopwatch TouchClock = Stopwatch.StartNew();

    /// <summary>The timer fires a little after the long-press time so the controller's check passes.</summary>
    private static readonly TimeSpan LongPressTimerInterval =
        TimeSpan.FromMilliseconds(TouchGestureController.LongPressMilliseconds + 15);

    private readonly TouchGestureController _touch = new();
    private PointerPressedEventArgs? _heldTouchPress;
    private DispatcherTimer? _longPressTimer;

    /// <summary>The touch gesture state machine of this canvas (exposed for tests).</summary>
    internal TouchGestureController TouchGestures => _touch;

    private CanvasViewport CurrentViewport => new(Zoom, ViewModel?.PanX ?? 0, ViewModel?.PanY ?? 0);

    private static ulong TouchNow => (ulong)TouchClock.ElapsedMilliseconds;

    private void OnTouchPressed(PointerPressedEventArgs e)
    {
        e.Handled = true;
        Focus();
        var decision = _touch.Press(e.Pointer.Id, e.GetPosition(this), TouchNow, CurrentViewport);
        if (decision.Kind == TouchDecisionKind.ArmLongPress)
        {
            _heldTouchPress = e;
            ArmLongPress();
            return;
        }
        if (_touch.IsPinching)
            StopLongPress();
    }

    private void OnTouchMoved(PointerEventArgs e)
    {
        var point = e.GetPosition(this);
        var decision = _touch.Move(e.Pointer.Id, point);
        switch (decision.Kind)
        {
            case TouchDecisionKind.BeginDrag:
                StopLongPress();
                BeginTouchDrag(e, point);
                break;
            case TouchDecisionKind.Forward:
                DispatchMove(e);
                break;
            case TouchDecisionKind.Pan:
                PanBy(decision.Delta);
                break;
            case TouchDecisionKind.Pinch:
                ApplyViewport(decision.Viewport);
                break;
        }
    }

    private void OnTouchReleased(PointerReleasedEventArgs e)
    {
        e.Handled = true;
        var decision = _touch.Release(e.Pointer.Id);
        if (decision.Kind == TouchDecisionKind.Tap && _heldTouchPress is { } press)
        {
            ReplayPress(press);
            DispatchRelease(e);
        }
        else if (decision.Kind == TouchDecisionKind.ForwardRelease)
        {
            DispatchRelease(e);
        }
        if (_touch.IsIdle)
            EndTouchGesture();
    }

    /// <summary>The system took a finger away (touch cancel, popup): end the touch gesture cleanly.</summary>
    private void OnTouchCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (e.Pointer.Type != PointerType.Touch) return;
        if (_touch.Cancel(e.Pointer.Id).Kind == TouchDecisionKind.CancelForwarded)
        {
            _activeGesture?.Cancel();
            _activeGesture = null;
        }
        if (_touch.IsIdle)
            EndTouchGesture();
    }

    /// <summary>
    /// The finger left the tap slop: replay the held press through the recognizer chain. Only the
    /// selection box (or nothing) taking it means empty canvas — then the finger pans instead.
    /// </summary>
    private void BeginTouchDrag(PointerEventArgs move, Point point)
    {
        if (_heldTouchPress is { } press)
            ReplayPress(press);
        _heldTouchPress = null;
        if (_activeGesture is null or SelectionBoxGestureRecognizer)
        {
            _activeGesture?.Cancel();
            _activeGesture = null;
            PanBy(_touch.SwitchToPanning(point));
            return;
        }
        DispatchMove(move);
    }

    /// <summary>Replays a held press like a mouse that first hovered there, then pressed.</summary>
    private void ReplayPress(PointerPressedEventArgs press)
    {
        var vm = ViewModel;
        if (vm != null)
        {
            var canvasPoint = ScreenToCanvas(press.GetPosition(this));
            _interactionState.LastCanvasPosition = canvasPoint;
            foreach (var recognizer in _gestureRecognizers)
                recognizer.UpdatePassiveState(canvasPoint, vm, MainViewModel);
        }
        DispatchPress(press);
    }

    private void PanBy(Vector delta)
    {
        if (ViewModel is not { } vm) return;
        vm.PanX += delta.X;
        vm.PanY += delta.Y;
        InvalidateVisual();
    }

    private void ApplyViewport(CanvasViewport viewport)
    {
        Zoom = viewport.Zoom;
        if (ViewModel is { } vm)
        {
            vm.PanX = viewport.PanX;
            vm.PanY = viewport.PanY;
        }
        InvalidateVisual();
    }

    private void ArmLongPress()
    {
        _longPressTimer ??= CreateLongPressTimer();
        _longPressTimer.Stop();
        _longPressTimer.Start();
    }

    private DispatcherTimer CreateLongPressTimer()
    {
        var timer = new DispatcherTimer { Interval = LongPressTimerInterval };
        timer.Tick += (_, _) =>
        {
            StopLongPress();
            OnLongPressElapsed(TouchNow);
        };
        return timer;
    }

    /// <summary>Opens the context menu when the controller accepts the long press at <paramref name="now"/>.</summary>
    internal void OnLongPressElapsed(ulong now)
    {
        var decision = _touch.LongPress(now);
        if (decision.Kind != TouchDecisionKind.ContextMenu) return;
        _heldTouchPress = null;
        if (MainViewModel is { } mainVm)
        {
            var canvasPoint = ScreenToCanvas(decision.Point);
            mainVm.CanvasInteraction.SelectComponentAt(canvasPoint.X, canvasPoint.Y);
            InvalidateVisual();
        }
        ContextMenu?.Open(this);
    }

    private void StopLongPress() => _longPressTimer?.Stop();

    private void EndTouchGesture()
    {
        StopLongPress();
        _heldTouchPress = null;
    }
}
