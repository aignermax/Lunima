using Avalonia;
using CAP.Avalonia.Controls.Canvas.TouchGestures;
using Shouldly;
using Xunit;

namespace UnitTests.Canvas.TouchGestures;

/// <summary>
/// Double-tap-drag in the touch state machine: a tap followed by a press near it inside the
/// double-tap interval draws a selection box when it drags, and stays a plain tap when it does
/// not; without the preceding tap (too late, too far) a drag is an ordinary drag.
/// </summary>
public class TouchDoubleTapDragTests
{
    private const long First = 1;
    private const long Second = 2;
    private const long Third = 3;
    private static readonly CanvasViewport View = new(1.0, 0, 0);
    private static readonly Point Origin = new(200, 150);
    private readonly TouchGestureController _touch = new();

    private void TapAt(long id, Point point, ulong timestamp)
    {
        _touch.Press(id, point, timestamp, View);
        _touch.Release(id).Kind.ShouldBe(TouchDecisionKind.Tap);
    }

    [Fact]
    public void TapThenPressAndDrag_BeginsABoxSelect_ThenForwards()
    {
        TapAt(First, Origin, 1000);

        _touch.Press(Second, Origin + new Point(5, 5), 1200, View).Kind.ShouldBe(TouchDecisionKind.ArmLongPress);
        _touch.IsSecondTap.ShouldBeTrue();
        _touch.Move(Second, Origin + new Point(40, 30)).Kind.ShouldBe(TouchDecisionKind.BeginBoxSelect);
        _touch.Move(Second, Origin + new Point(90, 60)).Kind.ShouldBe(TouchDecisionKind.Forward);
        _touch.Release(Second).Kind.ShouldBe(TouchDecisionKind.ForwardRelease);
        _touch.IsIdle.ShouldBeTrue();
    }

    [Fact]
    public void TapThenTap_IsTwoTaps_AndTheThirdDragIsNotABoxSelect()
    {
        TapAt(First, Origin, 1000);
        TapAt(Second, Origin, 1150);

        _touch.Press(Third, Origin, 1300, View);
        _touch.IsSecondTap.ShouldBeFalse("a double tap is used up; a third press starts afresh");
        _touch.Move(Third, Origin + new Point(40, 0)).Kind.ShouldBe(TouchDecisionKind.BeginDrag);
    }

    [Fact]
    public void PressAfterTheDoubleTapInterval_Drags()
    {
        TapAt(First, Origin, 1000);

        _touch.Press(Second, Origin, 1000 + TouchGestureController.DoubleTapMilliseconds + 1, View);
        _touch.Move(Second, Origin + new Point(40, 0)).Kind.ShouldBe(TouchDecisionKind.BeginDrag,
            "too late for a double tap: the drag pans or moves as usual");
    }

    [Fact]
    public void PressExactlyAtTheDoubleTapInterval_StillCounts()
    {
        TapAt(First, Origin, 1000);

        _touch.Press(Second, Origin, 1000 + TouchGestureController.DoubleTapMilliseconds, View);
        _touch.Move(Second, Origin + new Point(40, 0)).Kind.ShouldBe(TouchDecisionKind.BeginBoxSelect);
    }

    [Fact]
    public void DoubleTapWindow_StartsAtTheReleaseOfASlowTap()
    {
        _touch.Press(First, Origin, 1000, View);
        _touch.Release(First, 1400).Kind.ShouldBe(TouchDecisionKind.Tap, "a 400 ms hold is still a tap");

        _touch.Press(Second, Origin, 1600, View);
        _touch.IsSecondTap.ShouldBeTrue("200 ms after the release, though 600 ms after the press");
        _touch.Move(Second, Origin + new Point(40, 0)).Kind.ShouldBe(TouchDecisionKind.BeginBoxSelect);
    }

    [Fact]
    public void DoubleTapWindow_EndsDoubleTapMillisecondsAfterTheRelease()
    {
        _touch.Press(First, Origin, 1000, View);
        _touch.Release(First, 1100);

        _touch.Press(Second, Origin, 1100 + TouchGestureController.DoubleTapMilliseconds + 1, View);
        _touch.IsSecondTap.ShouldBeFalse();
    }

    [Fact]
    public void SecondPressAtTheDoubleTapSlop_Counts_BeyondItDrags()
    {
        var edge = Origin + new Point(TouchGestureController.DoubleTapSlopPixels, 0);
        TapAt(First, Origin, 1000);
        _touch.Press(Second, edge, 1100, View);
        _touch.IsSecondTap.ShouldBeTrue("exactly the slop still counts");
        _touch.Release(Second);

        TapAt(First, Origin, 3000);
        _touch.Press(Second, edge + new Point(0.5, 0), 3100, View);
        _touch.IsSecondTap.ShouldBeFalse();
        _touch.Move(Second, edge + new Point(40, 0)).Kind.ShouldBe(TouchDecisionKind.BeginDrag);
    }

    [Fact]
    public void SecondPress_StaysATapInsideTheTapSlop()
    {
        TapAt(First, Origin, 1000);
        _touch.Press(Second, Origin, 1100, View);

        _touch.Move(Second, Origin + new Point(TouchGestureController.TapSlopPixels, 0)).Kind
            .ShouldBe(TouchDecisionKind.None);
        _touch.Release(Second).Kind.ShouldBe(TouchDecisionKind.Tap);
    }

    [Fact]
    public void DragWithoutAPrecedingTap_IsAnOrdinaryDrag()
    {
        _touch.Press(First, Origin, 1000, View);
        _touch.Move(First, Origin + new Point(40, 0)).Kind.ShouldBe(TouchDecisionKind.BeginDrag);
        _touch.Release(First);

        _touch.Press(Second, Origin, 1100, View);
        _touch.IsSecondTap.ShouldBeFalse("a drag is not a tap and starts no double tap");
    }

    [Fact]
    public void Reset_ForgetsTheEarlierTap()
    {
        TapAt(First, Origin, 1000);
        _touch.Reset();

        _touch.Press(Second, Origin, 1100, View);
        _touch.IsSecondTap.ShouldBeFalse();
    }

    [Fact]
    public void SecondFingerDuringTheSecondPress_StillPinches()
    {
        TapAt(First, Origin, 1000);
        _touch.Press(Second, Origin, 1100, View);
        _touch.Press(Third, Origin + new Point(100, 0), 1120, View);

        _touch.IsPinching.ShouldBeTrue();
        _touch.Move(Third, Origin + new Point(150, 0)).Kind.ShouldBe(TouchDecisionKind.Pinch);
    }
}
