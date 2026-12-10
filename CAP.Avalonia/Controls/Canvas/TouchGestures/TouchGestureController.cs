using Avalonia;

namespace CAP.Avalonia.Controls.Canvas.TouchGestures;

/// <summary>
/// Turns raw touch points into canvas gestures. A first finger is held back until it either
/// lifts inside the tap slop (a tap: the canvas replays it as a click), leaves the slop (a drag:
/// the canvas hands it to its gesture recognizers or pans) or stays put for the long-press time
/// (context menu). A second finger before the drag is decided starts a two-finger pan and pinch
/// zoom; a second finger during a component drag is ignored so the drag cannot be torn apart.
/// Pure state machine: no timers, no Avalonia input types, deterministic under test.
/// </summary>
public sealed class TouchGestureController
{
    /// <summary>Screen distance a finger may travel and still count as a tap or long press.</summary>
    public const double TapSlopPixels = 10.0;

    /// <summary>How long a still finger must rest before the context menu opens.</summary>
    public const ulong LongPressMilliseconds = 500;

    private enum Phase { Idle, Pending, Forwarded, Panning, Pinching, LongPressed }

    private readonly Dictionary<long, Point> _fingers = new();
    private Phase _phase;
    private long _primaryId;
    private Point _pressPoint;
    private ulong _pressTime;
    private Point _lastPanPoint;
    private long _pinchA;
    private long _pinchB;
    private CanvasViewport _pinchStartViewport;
    private Point _pinchStartCentroid;
    private double _pinchStartSpread;

    /// <summary>True when no touch gesture is in progress.</summary>
    public bool IsIdle => _phase == Phase.Idle;

    /// <summary>True while a first finger rests undecided (the long press can still fire).</summary>
    public bool IsAwaitingLongPress => _phase == Phase.Pending;

    /// <summary>True while two fingers pan and zoom the canvas.</summary>
    public bool IsPinching => _phase == Phase.Pinching;

    /// <summary>A finger touched down at <paramref name="point"/>.</summary>
    /// <param name="id">Pointer id, unique per finger while it is down.</param>
    /// <param name="point">Screen position on the canvas.</param>
    /// <param name="timestamp">Milliseconds on the same clock later passed to <see cref="LongPress"/>.</param>
    /// <param name="viewport">The canvas view transform right now (start of a pinch).</param>
    public TouchDecision Press(long id, Point point, ulong timestamp, CanvasViewport viewport)
    {
        _fingers[id] = point;
        if (_phase == Phase.Idle)
        {
            (_primaryId, _pressPoint, _pressTime, _phase) = (id, point, timestamp, Phase.Pending);
            return TouchDecision.Of(TouchDecisionKind.ArmLongPress);
        }
        if (_phase is Phase.Pending or Phase.Panning)
            BeginPinch(id, viewport);
        return TouchDecision.None;
    }

    /// <summary>A finger moved to <paramref name="point"/>.</summary>
    public TouchDecision Move(long id, Point point)
    {
        if (!_fingers.ContainsKey(id)) return TouchDecision.None;
        _fingers[id] = point;
        return _phase switch
        {
            Phase.Pending when id == _primaryId => LeaveSlop(point),
            Phase.Forwarded when id == _primaryId => TouchDecision.Of(TouchDecisionKind.Forward),
            Phase.Panning when id == _primaryId => PanTo(point),
            Phase.Pinching when id == _pinchA || id == _pinchB => Pinch(),
            _ => TouchDecision.None,
        };
    }

    /// <summary>A finger lifted.</summary>
    public TouchDecision Release(long id)
    {
        if (!_fingers.Remove(id)) return TouchDecision.None;
        var decision = _phase switch
        {
            Phase.Pending when id == _primaryId => Finish(TouchDecisionKind.Tap),
            Phase.Forwarded when id == _primaryId => Finish(TouchDecisionKind.ForwardRelease),
            Phase.LongPressed when id == _primaryId => Finish(TouchDecisionKind.None),
            Phase.Pinching when id == _pinchA || id == _pinchB => ContinueWithOneFinger(),
            Phase.Panning when id == _primaryId => ContinueWithOneFinger(),
            _ => TouchDecision.None,
        };
        if (_fingers.Count == 0) _phase = Phase.Idle;
        return decision;
    }

    /// <summary>
    /// The long-press timer elapsed at <paramref name="now"/>: opens the context menu when the
    /// first finger is still down, undecided, and has rested for <see cref="LongPressMilliseconds"/>.
    /// </summary>
    public TouchDecision LongPress(ulong now)
    {
        if (_phase != Phase.Pending || now < _pressTime + LongPressMilliseconds)
            return TouchDecision.None;
        _phase = Phase.LongPressed;
        return new TouchDecision(TouchDecisionKind.ContextMenu, Point: _pressPoint);
    }

    /// <summary>
    /// The canvas gestures did not take the drag (empty canvas): the finger pans instead.
    /// Returns the pan already travelled since the press.
    /// </summary>
    public Vector SwitchToPanning(Point current)
    {
        _phase = Phase.Panning;
        _lastPanPoint = current;
        return new Vector(current.X - _pressPoint.X, current.Y - _pressPoint.Y);
    }

    /// <summary>The system cancelled a finger (capture lost): forgets every finger.</summary>
    public TouchDecision Cancel(long id)
    {
        if (!_fingers.ContainsKey(id)) return TouchDecision.None;
        var wasForwarded = _phase == Phase.Forwarded;
        Reset();
        return wasForwarded ? TouchDecision.Of(TouchDecisionKind.CancelForwarded) : TouchDecision.None;
    }

    /// <summary>Forgets every finger and returns to idle.</summary>
    public void Reset()
    {
        _fingers.Clear();
        _phase = Phase.Idle;
    }

    private TouchDecision LeaveSlop(Point point)
    {
        if (PinchZoomMath.Distance(point, _pressPoint) <= TapSlopPixels)
            return TouchDecision.None;
        _phase = Phase.Forwarded;
        return TouchDecision.Of(TouchDecisionKind.BeginDrag);
    }

    private TouchDecision PanTo(Point point)
    {
        var delta = new Vector(point.X - _lastPanPoint.X, point.Y - _lastPanPoint.Y);
        _lastPanPoint = point;
        return new TouchDecision(TouchDecisionKind.Pan, Delta: delta);
    }

    private void BeginPinch(long secondId, CanvasViewport viewport)
    {
        (_pinchA, _pinchB) = (_primaryId, secondId);
        var (a, b) = (_fingers[_pinchA], _fingers[_pinchB]);
        _pinchStartViewport = viewport;
        _pinchStartCentroid = PinchZoomMath.Centroid(a, b);
        _pinchStartSpread = PinchZoomMath.Spread(a, b);
        _phase = Phase.Pinching;
    }

    private TouchDecision Pinch()
    {
        var (a, b) = (_fingers[_pinchA], _fingers[_pinchB]);
        var viewport = PinchZoomMath.Apply(_pinchStartViewport, _pinchStartCentroid, _pinchStartSpread,
            PinchZoomMath.Centroid(a, b), PinchZoomMath.Spread(a, b));
        return new TouchDecision(TouchDecisionKind.Pinch, Viewport: viewport);
    }

    /// <summary>Lifting one of two fingers keeps panning with the finger that stays down.</summary>
    private TouchDecision ContinueWithOneFinger()
    {
        if (_fingers.Count == 0) return TouchDecision.None;
        var remaining = _fingers.ContainsKey(_pinchA) ? _pinchA
            : _fingers.ContainsKey(_pinchB) ? _pinchB
            : _fingers.Keys.First();
        _primaryId = remaining;
        _lastPanPoint = _fingers[remaining];
        _phase = Phase.Panning;
        return TouchDecision.None;
    }

    private TouchDecision Finish(TouchDecisionKind kind)
    {
        Reset();
        return TouchDecision.Of(kind);
    }
}
