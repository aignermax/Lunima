using Avalonia;
using CAP.Avalonia.Controls.Canvas.TouchGestures;
using Shouldly;
using Xunit;

namespace UnitTests.Canvas.TouchGestures;

/// <summary>
/// The touch state machine: tap vs drag threshold, long-press timing, two-finger pinch and the
/// hand-over between gestures, independent of Avalonia input and timers.
/// </summary>
public class TouchGestureControllerTests
{
    private const long First = 1;
    private const long Second = 2;
    private static readonly CanvasViewport View = new(1.0, 0, 0);
    private static readonly Point Origin = new(200, 150);
    private readonly TouchGestureController _touch = new();

    [Fact]
    public void FirstFinger_IsHeldBackAndArmsTheLongPress()
    {
        _touch.Press(First, Origin, 1000, View).Kind.ShouldBe(TouchDecisionKind.ArmLongPress);
        _touch.IsAwaitingLongPress.ShouldBeTrue();
    }

    [Fact]
    public void ReleaseInsideTheSlop_IsATap()
    {
        _touch.Press(First, Origin, 0, View);
        _touch.Move(First, Origin + new Point(6, 6)).Kind.ShouldBe(TouchDecisionKind.None);

        _touch.Release(First).Kind.ShouldBe(TouchDecisionKind.Tap);
        _touch.IsIdle.ShouldBeTrue();
    }

    [Fact]
    public void MovingPastTheSlop_BeginsADragOnce_ThenForwards()
    {
        _touch.Press(First, Origin, 0, View);

        _touch.Move(First, Origin + new Point(TouchGestureController.TapSlopPixels, 0)).Kind
            .ShouldBe(TouchDecisionKind.None, "exactly the slop is still a tap");
        _touch.Move(First, Origin + new Point(TouchGestureController.TapSlopPixels + 0.5, 0)).Kind
            .ShouldBe(TouchDecisionKind.BeginDrag);
        _touch.Move(First, Origin + new Point(40, 0)).Kind.ShouldBe(TouchDecisionKind.Forward);
        _touch.Release(First).Kind.ShouldBe(TouchDecisionKind.ForwardRelease);
    }

    [Fact]
    public void DragOnEmptyCanvas_SwitchesToPanning_WithTheTravelledDelta()
    {
        _touch.Press(First, Origin, 0, View);
        _touch.Move(First, Origin + new Point(15, 5));

        _touch.SwitchToPanning(Origin + new Point(15, 5)).ShouldBe(new Vector(15, 5));
        var pan = _touch.Move(First, Origin + new Point(25, -5));

        pan.Kind.ShouldBe(TouchDecisionKind.Pan);
        pan.Delta.ShouldBe(new Vector(10, -10));
        _touch.Release(First).Kind.ShouldBe(TouchDecisionKind.None);
        _touch.IsIdle.ShouldBeTrue();
    }

    [Fact]
    public void LongPress_FiresOnlyAfterTheHoldTime()
    {
        _touch.Press(First, Origin, 1000, View);

        _touch.LongPress(1000 + TouchGestureController.LongPressMilliseconds - 1).Kind.ShouldBe(TouchDecisionKind.None);
        var menu = _touch.LongPress(1000 + TouchGestureController.LongPressMilliseconds);

        menu.Kind.ShouldBe(TouchDecisionKind.ContextMenu);
        menu.Point.ShouldBe(Origin);
        _touch.Release(First).Kind.ShouldBe(TouchDecisionKind.None, "the lift after a long press is not a tap");
    }

    [Fact]
    public void LongPress_ToleratesJitterInsideTheSlop()
    {
        _touch.Press(First, Origin, 0, View);
        _touch.Move(First, Origin + new Point(3, -4));

        _touch.LongPress(TouchGestureController.LongPressMilliseconds).Kind.ShouldBe(TouchDecisionKind.ContextMenu);
    }

    [Fact]
    public void LongPress_NeverFiresAfterADragOrATap()
    {
        _touch.Press(First, Origin, 0, View);
        _touch.Move(First, Origin + new Point(30, 0));
        _touch.LongPress(10_000).Kind.ShouldBe(TouchDecisionKind.None);

        _touch.Reset();
        _touch.Press(First, Origin, 0, View);
        _touch.Release(First);
        _touch.LongPress(10_000).Kind.ShouldBe(TouchDecisionKind.None);
    }

    [Fact]
    public void SecondFinger_StartsAPinch_AndCancelsTheLongPress()
    {
        var start = new CanvasViewport(2.0, 10, 20);
        _touch.Press(First, new Point(100, 100), 0, start);
        _touch.Press(Second, new Point(200, 100), 50, start);

        _touch.IsPinching.ShouldBeTrue();
        _touch.LongPress(10_000).Kind.ShouldBe(TouchDecisionKind.None);
        var pinch = _touch.Move(Second, new Point(300, 100));

        pinch.Kind.ShouldBe(TouchDecisionKind.Pinch);
        pinch.Viewport.Zoom.ShouldBe(4.0, 1e-9, "the spread doubled from 100 to 200 px");
        var anchor = start.ScreenToCanvas(new Point(150, 100));
        pinch.Viewport.CanvasToScreen(anchor).X.ShouldBe(200, 1e-9, "the start centroid's canvas point follows the centroid");
    }

    [Fact]
    public void TwoFingerDrag_PansWithoutZooming()
    {
        _touch.Press(First, new Point(100, 100), 0, View);
        _touch.Press(Second, new Point(200, 100), 0, View);
        _touch.Move(First, new Point(130, 140));
        var pinch = _touch.Move(Second, new Point(230, 140));

        pinch.Viewport.Zoom.ShouldBe(1.0, 1e-12);
        pinch.Viewport.PanX.ShouldBe(30, 1e-9);
        pinch.Viewport.PanY.ShouldBe(40, 1e-9);
    }

    [Fact]
    public void LiftingOneOfTwoFingers_KeepsPanningWithTheOther_AndNeverTaps()
    {
        _touch.Press(First, new Point(100, 100), 0, View);
        _touch.Press(Second, new Point(200, 100), 0, View);

        _touch.Release(First).Kind.ShouldBe(TouchDecisionKind.None);
        var pan = _touch.Move(Second, new Point(210, 95));

        pan.Kind.ShouldBe(TouchDecisionKind.Pan);
        pan.Delta.ShouldBe(new Vector(10, -5));
        _touch.Release(Second).Kind.ShouldBe(TouchDecisionKind.None);
        _touch.IsIdle.ShouldBeTrue();
    }

    [Fact]
    public void SecondFingerDuringAComponentDrag_IsIgnored()
    {
        _touch.Press(First, Origin, 0, View);
        _touch.Move(First, Origin + new Point(30, 0)).Kind.ShouldBe(TouchDecisionKind.BeginDrag);

        _touch.Press(Second, new Point(500, 300), 0, View).Kind.ShouldBe(TouchDecisionKind.None);
        _touch.Move(Second, new Point(520, 300)).Kind.ShouldBe(TouchDecisionKind.None);
        _touch.IsPinching.ShouldBeFalse();
        _touch.Move(First, Origin + new Point(40, 0)).Kind.ShouldBe(TouchDecisionKind.Forward);
        _touch.Release(First).Kind.ShouldBe(TouchDecisionKind.ForwardRelease);
    }

    [Fact]
    public void PanningFinger_PlusASecondFinger_BecomesAPinch()
    {
        _touch.Press(First, Origin, 0, View);
        _touch.Move(First, Origin + new Point(30, 0));
        _touch.SwitchToPanning(Origin + new Point(30, 0));

        _touch.Press(Second, Origin + new Point(130, 0), 0, View);

        _touch.IsPinching.ShouldBeTrue();
    }

    [Fact]
    public void CancelDuringAForwardedDrag_AsksToCancelTheCanvasGesture()
    {
        _touch.Press(First, Origin, 0, View);
        _touch.Move(First, Origin + new Point(30, 0));

        _touch.Cancel(First).Kind.ShouldBe(TouchDecisionKind.CancelForwarded);
        _touch.IsIdle.ShouldBeTrue();
        _touch.Release(First).Kind.ShouldBe(TouchDecisionKind.None);
    }

    [Fact]
    public void UnknownFingers_AreIgnored()
    {
        _touch.Move(42, Origin).Kind.ShouldBe(TouchDecisionKind.None);
        _touch.Release(42).Kind.ShouldBe(TouchDecisionKind.None);
        _touch.Cancel(42).Kind.ShouldBe(TouchDecisionKind.None);
        _touch.IsIdle.ShouldBeTrue();
    }
}
