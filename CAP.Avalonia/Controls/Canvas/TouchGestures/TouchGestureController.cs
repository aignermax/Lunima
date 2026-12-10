using Avalonia;

namespace CAP.Avalonia.Controls.Canvas.TouchGestures;

/// <summary>
/// Turns raw touch points into canvas gestures. A first finger is held back until it either
/// lifts inside the tap slop (a tap: the canvas replays it as a click), leaves the slop (a drag:
/// the canvas hands it to its gesture recognizers or pans) or stays put for the long-press time
/// (context menu). A press that follows a tap's release within <see cref="DoubleTapMilliseconds"/>
/// and <see cref="DoubleTapSlopPixels"/> and then drags asks for a selection box (double-tap-drag;
/// the canvas starts it only on empty canvas); lifted without moving it stays a second tap. A
/// second finger before the drag is decided starts a two-finger pan and pinch zoom; a second finger during a component drag is ignored so the drag cannot be torn apart.
/// Pure state machine: no timers, no Avalonia input types, deterministic under test.
/// </summary>
public sealed class TouchGestureController
{
    /// <summary>Screen distance a finger may travel and still count as a tap or long press.</summary>
    public const double TapSlopPixels = 10.0;

    /// <summary>How long a still finger must rest before the context menu opens.</summary>
    public const ulong LongPressMilliseconds = 500;

    /// <summary>Longest time from a tap's release to the next press that still makes a double tap.</summary>
    public const ulong DoubleTapMilliseconds = 500;

    /// <summary>Screen distance the second press of a double tap may land from the first tap.</summary>
    public const double DoubleTapSlopPixels = 30.0;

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
    private bool _hasLastTap;
    private Point _lastTapPoint;
    private ulong _lastTapTime;
    private bool _isSecondTap;

    /// <summary>True when no touch gesture is in progress.</summary>
    public bool IsIdle => _phase == Phase.Idle;

    /// <summary>True while a first finger rests undecided (the long press can still fire).</summary>
    public bool IsAwaitingLongPress => _phase == Phase.Pending;

    /// <summary>True while two fingers pan and zoom the canvas.</summary>
    public bool IsPinching => _phase == Phase.Pinching;

    /// <summary>True while the held press is the second press of a double tap.</summary>
    public bool IsSecondTap => _isSecondTap && _phase == Phase.Pending;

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
            _isSecondTap = FollowsTap(point, timestamp);
            _hasLastTap = false;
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
    /// <param name="id">Pointer id of the lifted finger.</param>
    /// <param name="timestamp">
    /// Milliseconds on the <see cref="Press"/> clock; starts the double-tap window when the lift ends
    /// a tap. Without it the tap's press time stands in.
    /// </param>
    public TouchDecision Release(long id, ulong? timestamp = null)
    {
        if (!_fingers.Remove(id)) return TouchDecision.None;
        var decision = _phase switch
        {
            Phase.Pending when id == _primaryId => FinishTap(timestamp ?? _pressTime),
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

    /// <summary>Forgets every finger and any earlier tap, and returns to idle.</summary>
    public void Reset()
    {
        _hasLastTap = false;
        ClearFingers();
    }

    private void ClearFingers()
    {
        _fingers.Clear();
        _isSecondTap = false;
        _phase = Phase.Idle;
    }

    private bool FollowsTap(Point point, ulong timestamp) =>
        _hasLastTap && timestamp >= _lastTapTime && timestamp - _lastTapTime <= DoubleTapMilliseconds
        && PinchZoomMath.Distance(point, _lastTapPoint) <= DoubleTapSlopPixels;

    /// <summary>A lone tap may start a double tap; the second tap of one is used up.</summary>
    private TouchDecision FinishTap(ulong releaseTime)
    {
        var startsDoubleTap = !_isSecondTap;
        ClearFingers();
        (_hasLastTap, _lastTapPoint, _lastTapTime) = (startsDoubleTap, _pressPoint, releaseTime);
        return TouchDecision.Of(TouchDecisionKind.Tap);
    }

    private TouchDecision LeaveSlop(Point point)
    {
        if (PinchZoomMath.Distance(point, _pressPoint) <= TapSlopPixels)
            return TouchDecision.None;
        _phase = Phase.Forwarded;
        return TouchDecision.Of(_isSecondTap ? TouchDecisionKind.BeginBoxSelect : TouchDecisionKind.BeginDrag);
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
