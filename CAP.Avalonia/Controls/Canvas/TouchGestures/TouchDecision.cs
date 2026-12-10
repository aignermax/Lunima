using Avalonia;

namespace CAP.Avalonia.Controls.Canvas.TouchGestures;

/// <summary>What the canvas has to do in response to one touch event.</summary>
public enum TouchDecisionKind
{
    /// <summary>Nothing to do.</summary>
    None,

    /// <summary>A first finger landed: start the long-press timer, hold the press back.</summary>
    ArmLongPress,

    /// <summary>The finger left the tap slop: hand the held press to the canvas gestures.</summary>
    BeginDrag,

    /// <summary>
    /// The second press of a double tap left the tap slop: start a selection box at the held press
    /// and forward the following moves and the release to it.
    /// </summary>
    BeginBoxSelect,

    /// <summary>Forward this move to the canvas gesture that took the press.</summary>
    Forward,

    /// <summary>Forward this release to the canvas gesture that took the press.</summary>
    ForwardRelease,

    /// <summary>The finger lifted inside the slop: replay the held press, then this release.</summary>
    Tap,

    /// <summary>Pan the canvas by <see cref="TouchDecision.Delta"/>.</summary>
    Pan,

    /// <summary>Apply <see cref="TouchDecision.Viewport"/> (two-finger pan and pinch zoom).</summary>
    Pinch,

    /// <summary>Open the context menu at <see cref="TouchDecision.Point"/>.</summary>
    ContextMenu,

    /// <summary>Cancel the canvas gesture that took the press (touch cancelled by the system).</summary>
    CancelForwarded,
}

/// <summary>One result of <see cref="TouchGestureController"/>.</summary>
/// <param name="Kind">The action to take.</param>
/// <param name="Delta">Screen pan delta for <see cref="TouchDecisionKind.Pan"/>.</param>
/// <param name="Point">Screen point for <see cref="TouchDecisionKind.ContextMenu"/>.</param>
/// <param name="Viewport">New view transform for <see cref="TouchDecisionKind.Pinch"/>.</param>
public readonly record struct TouchDecision(TouchDecisionKind Kind, Vector Delta = default, Point Point = default,
    CanvasViewport Viewport = default)
{
    /// <summary>The decision that asks for nothing.</summary>
    public static TouchDecision None { get; } = new(TouchDecisionKind.None);

    /// <summary>Creates a decision of the given kind without payload.</summary>
    public static TouchDecision Of(TouchDecisionKind kind) => new(kind);
}
