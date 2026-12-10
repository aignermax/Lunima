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
/// on empty canvas pans, two fingers pan and pinch-zoom, a long press opens the context menu, and
/// a double-tap-drag (tap, then press again and drag) draws a selection box.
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
            case TouchDecisionKind.BeginBoxSelect:
                StopLongPress();
                BeginTouchBoxSelect(e, point);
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
    /// The finger left the tap slop. Only a drag the mouse would use to manipulate something (Select
    /// mode: component, handle, crossing; Connect mode: a pin) replays the held press through the
    /// recognizer chain. Everywhere else — empty canvas, or a mode whose press acts at once (place,
    /// delete, probe, cut, pick output) — the finger pans and the press never reaches the canvas.
    /// </summary>
    private void BeginTouchDrag(PointerEventArgs move, Point point)
    {
        var press = _heldTouchPress;
        _heldTouchPress = null;
        if (press != null && DragManipulates(press))
            ReplayPress(press);
        if (_activeGesture is null or SelectionBoxGestureRecognizer)
        {
            _activeGesture?.Cancel();
            _activeGesture = null;
            PanBy(_touch.SwitchToPanning(point));
            return;
        }
        DispatchMove(move);
    }

    /// <summary>
    /// The second press of a double tap started to drag: it draws a selection box from the held
    /// press, like a mouse box select, even over a component. Outside Select mode (or in the gate
    /// view) the drag behaves like any other one-finger drag.
    /// </summary>
    private void BeginTouchBoxSelect(PointerEventArgs move, Point point)
    {
        if (_heldTouchPress is not { } press || !StartSelectionBox(press))
        {
            BeginTouchDrag(move, point);
            return;
        }
        _heldTouchPress = null;
        DispatchMove(move);
    }

    private bool StartSelectionBox(PointerPressedEventArgs press)
    {
        var box = _gestureRecognizers.OfType<SelectionBoxGestureRecognizer>().FirstOrDefault();
        if (ViewModel is not { } vm || box == null || MainViewModel?.GateView is { IsShown: true })
            return false;
        var pressPoint = press.GetPosition(this);
        if (!box.BeginBox(ScreenToCanvas(pressPoint), vm, MainViewModel))
            return false;
        _interactionState.LastPointerPosition = pressPoint;
        _activeGesture = box;
        return true;
    }

    private bool DragManipulates(PointerPressedEventArgs press)
    {
        if (ViewModel is not { } vm) return false;
        if (MainViewModel?.GateView is { IsShown: true }) return true;
        return MainViewModel?.CanvasInteraction.CurrentMode switch
        {
            ViewModels.Panels.InteractionMode.Select => true,
            ViewModels.Panels.InteractionMode.Connect =>
                DesignCanvasHitTesting.HitTestPin(ScreenToCanvas(press.GetPosition(this)), vm, Zoom) != null,
            _ => false,
        };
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

    /// <summary>Drops any touch gesture in progress (the canvas left the visual tree).</summary>
    private void ResetTouch()
    {
        _touch.Reset();
        EndTouchGesture();
    }

    /// <summary>
    /// True while a finger is down: Avalonia's own press-and-hold would open the menu for it, but
    /// for touch the controller owns the long press (it knows a pinch is not a hold). Pen keeps it.
    /// </summary>
    private bool IsTouchContextRequest => !_touch.IsIdle;

    private void EndTouchGesture()
    {
        StopLongPress();
        _heldTouchPress = null;
    }
}
