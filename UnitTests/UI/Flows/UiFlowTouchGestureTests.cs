using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using CAP.Avalonia.Controls;
using CAP.Avalonia.Controls.Canvas.TouchGestures;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Panels;
using Shouldly;
using Xunit;

namespace UnitTests.UI.Flows;

/// <summary>
/// Touch on the canvas through the real input pipeline (simulated fingers, PointerType.Touch):
/// tap selects, a drag on a component moves it, a drag on empty canvas pans, two fingers pan and
/// pinch-zoom around their centre, a long press opens the context menu, a double-tap-drag draws a
/// selection box — and the mouse keeps its
/// desktop meaning (a left drag on empty canvas is still a box select, not a pan).
/// </summary>
[Trait("Category", "UiFlows")]
// Boots the real MainWindow through the input pipeline — too heavy for local default
// runs (CI covers it, the local runners exclude Category=Slow).
[Trait("Category", "Slow")]
[Collection("LocalizationSingleton")]
public class UiFlowTouchGestureTests
{
    private const string PdkName = "Demo PDK";
    private const string ComponentName = "1x2 MMI Splitter"; // 80 × 55 µm

    [AvaloniaFact]
    public void Tap_SelectsTheComponent_TapOnEmptyCanvasDeselects()
    {
        using var host = new UiFlowTestHost();
        var (canvas, component) = PlaceOne(host);

        host.Vm.Canvas.Selection.SelectedComponents.ShouldBeEmpty();

        UiTouch.Tap(host.Window, CenterOf(host, canvas, component));
        host.Vm.Canvas.SelectedComponent.ShouldBe(component);
        host.Vm.Canvas.Selection.SelectedComponents.ShouldBe([component]);

        UiTouch.Tap(host.Window, CanvasPoint(host, canvas, 700, 420));
        host.Vm.Canvas.Selection.SelectedComponents.ShouldBeEmpty();
    }

    [AvaloniaFact]
    public void OneFingerDragOnAComponent_MovesIt_WithoutPanning()
    {
        using var host = new UiFlowTestHost();
        var (canvas, component) = PlaceOne(host);
        var (x, y, panX) = (component.X, component.Y, host.Vm.Canvas.PanX);
        var from = CenterOf(host, canvas, component);

        UiTouch.Drag(host.Window, from, from + new Point(80, 40));

        (component.X - x).ShouldBeGreaterThan(40 / canvas.Zoom, "the finger carried the component");
        (component.Y - y).ShouldBeGreaterThan(10 / canvas.Zoom);
        host.Vm.Canvas.PanX.ShouldBe(panX, "dragging a component must not pan the view");
    }

    [AvaloniaFact]
    public void OneFingerDragOnEmptyCanvas_Pans_AndDoesNotBoxSelect()
    {
        using var host = new UiFlowTestHost();
        var (canvas, component) = PlaceOne(host);
        var (x, panX, panY) = (component.X, host.Vm.Canvas.PanX, host.Vm.Canvas.PanY);
        var from = CanvasPoint(host, canvas, 600, 400);

        UiTouch.Drag(host.Window, from, from + new Point(-120, -60));

        host.Vm.Canvas.PanX.ShouldBe(panX - 120, 1e-6);
        host.Vm.Canvas.PanY.ShouldBe(panY - 60, 1e-6);
        component.X.ShouldBe(x);
        host.Vm.Canvas.Selection.IsBoxSelecting.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void Pinch_ZoomsAroundTheFingersCentre()
    {
        using var host = new UiFlowTestHost();
        var (canvas, _) = PlaceOne(host);
        var win = host.Window;
        var centre = CanvasPoint(host, canvas, 300, 250);
        var anchor = ScreenToCanvas(host, canvas, centre);
        var zoom = canvas.Zoom;
        var (a, b) = (UiTouch.NewFinger(), UiTouch.NewFinger());

        UiTouch.Down(win, a, centre + new Point(-50, 0));
        UiTouch.Down(win, b, centre + new Point(50, 0));
        for (var i = 1; i <= 5; i++)
        {
            UiTouch.Move(win, a, centre + new Point(-50 - 10 * i, 0));
            UiTouch.Move(win, b, centre + new Point(50 + 10 * i, 0));
        }
        UiTouch.Up(win, a, centre + new Point(-100, 0));
        UiTouch.Up(win, b, centre + new Point(100, 0));

        canvas.Zoom.ShouldBe(zoom * 2, 1e-6, "the finger spread doubled");
        host.Vm.ViewportControl.ZoomLevel.ShouldBe(canvas.Zoom, 1e-9, "the toolbar zoom follows the pinch");
        var after = ScreenToCanvas(host, canvas, centre);
        after.X.ShouldBe(anchor.X, 1e-6, "the canvas point under the fingers' centre stays put");
        after.Y.ShouldBe(anchor.Y, 1e-6);
        host.Vm.Canvas.Selection.SelectedComponents.ShouldBeEmpty("a pinch is never a tap");
    }

    [AvaloniaFact]
    public void TwoFingerDrag_Pans()
    {
        using var host = new UiFlowTestHost();
        var (canvas, _) = PlaceOne(host);
        var win = host.Window;
        var start = CanvasPoint(host, canvas, 400, 300);
        var (panX, panY, zoom) = (host.Vm.Canvas.PanX, host.Vm.Canvas.PanY, canvas.Zoom);
        var (a, b) = (UiTouch.NewFinger(), UiTouch.NewFinger());

        UiTouch.Down(win, a, start);
        UiTouch.Down(win, b, start + new Point(60, 0));
        UiTouch.Move(win, a, start + new Point(30, 50));
        UiTouch.Move(win, b, start + new Point(90, 50));
        UiTouch.Up(win, a, start + new Point(30, 50));
        UiTouch.Up(win, b, start + new Point(90, 50));

        canvas.Zoom.ShouldBe(zoom, 1e-9);
        host.Vm.Canvas.PanX.ShouldBe(panX + 30, 1e-6);
        host.Vm.Canvas.PanY.ShouldBe(panY + 50, 1e-6);
    }

    [AvaloniaFact]
    public void LongPressOnAComponent_SelectsItAndOpensTheContextMenu()
    {
        using var host = new UiFlowTestHost();
        var (canvas, component) = PlaceOne(host);
        var finger = UiTouch.NewFinger();
        var point = CenterOf(host, canvas, component);

        UiTouch.Down(host.Window, finger, point);
        canvas.OnLongPressElapsed(ulong.MaxValue);

        canvas.ContextMenu!.IsOpen.ShouldBeTrue();
        host.Vm.Canvas.SelectedComponent.ShouldBe(component);
        canvas.ContextMenu.Close();
        UiTouch.Up(host.Window, finger, point);
        canvas.TouchGestures.IsIdle.ShouldBeTrue();
    }

    [AvaloniaFact]
    public async Task LongPress_RealTimer_OpensTheMenu_ButAQuickTapDoesNot()
    {
        using var host = new UiFlowTestHost();
        var (canvas, component) = PlaceOne(host);
        var point = CenterOf(host, canvas, component);

        UiTouch.Tap(host.Window, point);
        await Task.Delay(TimeSpan.FromMilliseconds(TouchGestureController.LongPressMilliseconds + 150));
        UiInput.RunJobs();
        canvas.ContextMenu!.IsOpen.ShouldBeFalse("a tap is not a long press");

        var finger = UiTouch.NewFinger();
        UiTouch.Down(host.Window, finger, point);
        await Task.Delay(TimeSpan.FromMilliseconds(TouchGestureController.LongPressMilliseconds + 150));
        UiInput.RunJobs();

        canvas.ContextMenu.IsOpen.ShouldBeTrue();
        canvas.ContextMenu.Close();
        UiTouch.Up(host.Window, finger, point);
    }

    [AvaloniaFact]
    public void PlaceMode_DragPansWithoutPlacing_TapPlaces()
    {
        using var host = new UiFlowTestHost();
        var (canvas, _) = PlaceOne(host);
        ArmPlacement(host);
        var panX = host.Vm.Canvas.PanX;
        var from = CanvasPoint(host, canvas, 500, 350);

        UiTouch.Drag(host.Window, from, from + new Point(-90, 0));

        host.Vm.Canvas.Components.Count.ShouldBe(1, "a drag only moves the view");
        host.Vm.Canvas.PanX.ShouldBe(panX - 90, 1e-6);
        host.Vm.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.PlaceComponent);

        UiTouch.Tap(host.Window, CanvasPoint(host, canvas, 500, 350));
        host.Vm.Canvas.Components.Count.ShouldBe(2, "a tap places like a click");
    }

    [AvaloniaFact]
    public void DeleteMode_DragOverAComponentPans_TapDeletes()
    {
        using var host = new UiFlowTestHost();
        var (canvas, component) = PlaceOne(host);
        host.Vm.CanvasInteraction.CurrentMode = InteractionMode.Delete;
        UiInput.RunJobs();
        var panX = host.Vm.Canvas.PanX;
        var from = CenterOf(host, canvas, component);

        UiTouch.Drag(host.Window, from, from + new Point(60, 0));

        host.Vm.Canvas.Components.ShouldContain(component, "a drag deletes nothing");
        host.Vm.Canvas.PanX.ShouldBe(panX + 60, 1e-6);

        UiTouch.Tap(host.Window, CenterOf(host, canvas, component));
        host.Vm.Canvas.Components.ShouldNotContain(component, "a tap deletes like a click");
    }

    [AvaloniaFact]
    public void AvaloniaHoldingWhileAFingerIsDown_DoesNotOpenTheMenu()
    {
        using var host = new UiFlowTestHost();
        var (canvas, component) = PlaceOne(host);
        var finger = UiTouch.NewFinger();
        var point = CenterOf(host, canvas, component);
        UiTouch.Down(host.Window, finger, point);

        var request = new Avalonia.Controls.ContextRequestedEventArgs();
        canvas.RaiseEvent(request);
        UiInput.RunJobs();

        request.Handled.ShouldBeTrue("the touch controller owns the long press");
        canvas.ContextMenu!.IsOpen.ShouldBeFalse();
        UiTouch.Up(host.Window, finger, point);

        var penOrKeyboard = new Avalonia.Controls.ContextRequestedEventArgs();
        canvas.RaiseEvent(penOrKeyboard);
        UiInput.RunJobs();
        canvas.ContextMenu.IsOpen.ShouldBeTrue("without a finger down the request opens the menu as before");
        canvas.ContextMenu.Close();
    }

    private static void ArmPlacement(UiFlowTestHost host)
    {
        var vm = host.Vm;
        var template = vm.LeftPanel.AllTemplates.Single(t => t.PdkSource == PdkName && t.Name == ComponentName);
        var library = host.LibraryListBox;
        library.ScrollIntoView(template);
        UiInput.RunJobs();
        UiInput.Click(host.Window, (Avalonia.Controls.ListBoxItem)library.ContainerFromItem(template)!, relX: 0.35);
        vm.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.PlaceComponent);
    }

    [AvaloniaFact]
    public void MouseLeftDragOnEmptyCanvas_StillBoxSelects_AndDoesNotPan()
    {
        using var host = new UiFlowTestHost();
        var (canvas, component) = PlaceOne(host);
        var panX = host.Vm.Canvas.PanX;

        UiInput.DragMouse(host.Window, CanvasPoint(host, canvas, 60, 60),
            CanvasPoint(host, canvas, component.X + component.Width + 40, component.Y + component.Height + 40));

        host.Vm.Canvas.PanX.ShouldBe(panX, "a mouse drag keeps its desktop meaning");
        host.Vm.Canvas.Selection.SelectedComponents.ShouldContain(component);
    }

    [AvaloniaFact]
    public void DoubleTapDragOnEmptyCanvas_BoxSelectsBothComponents_WithoutPanning()
    {
        using var host = new UiFlowTestHost();
        var (canvas, first) = PlaceOne(host);
        ArmPlacement(host);
        UiInput.ClickAt(host.Window, CanvasPoint(host, canvas, 320, 150));
        UiInput.PressKey(host.Window, Key.S);
        UiInput.ClickAt(host.Window, CanvasPoint(host, canvas, 700, 420));
        var second = host.Vm.Canvas.Components.Single(c => c != first);
        host.Vm.Canvas.Selection.SelectedComponents.ShouldBeEmpty();
        var (panX, panY) = (host.Vm.Canvas.PanX, host.Vm.Canvas.PanY);
        var from = CanvasPoint(host, canvas, 60, 60);
        var to = CanvasPoint(host, canvas, Math.Max(first.X + first.Width, second.X + second.Width) + 40,
            Math.Max(first.Y + first.Height, second.Y + second.Height) + 40);

        UiTouch.Tap(host.Window, from);
        var finger = UiTouch.NewFinger();
        UiTouch.Down(host.Window, finger, from);
        for (var i = 1; i <= 6; i++)
        {
            UiTouch.Move(host.Window, finger, UiTouch.Lerp(from, to, i / 6.0));
            if (i == 3)
                host.Vm.Canvas.Selection.IsBoxSelecting.ShouldBeTrue("the box is drawn while the finger drags");
        }
        UiTouch.Up(host.Window, finger, to);

        host.Vm.Canvas.Selection.IsBoxSelecting.ShouldBeFalse();
        host.Vm.Canvas.Selection.SelectedComponents.ShouldBe([first, second], ignoreOrder: true);
        host.Vm.Canvas.PanX.ShouldBe(panX, "a double-tap-drag selects instead of panning");
        host.Vm.Canvas.PanY.ShouldBe(panY);
        canvas.TouchGestures.IsIdle.ShouldBeTrue();
    }

    [AvaloniaFact]
    public void TapThenDragOnAComponent_MovesIt_WithoutABox()
    {
        using var host = new UiFlowTestHost();
        var (canvas, component) = PlaceOne(host);
        var (x, y, panX) = (component.X, component.Y, host.Vm.Canvas.PanX);
        var from = CenterOf(host, canvas, component);

        UiTouch.Tap(host.Window, from);
        host.Vm.Canvas.SelectedComponent.ShouldBe(component);
        var finger = UiTouch.NewFinger();
        UiTouch.Down(host.Window, finger, from);
        for (var i = 1; i <= 6; i++)
        {
            UiTouch.Move(host.Window, finger, UiTouch.Lerp(from, from + new Point(80, 40), i / 6.0));
            host.Vm.Canvas.Selection.IsBoxSelecting.ShouldBeFalse("a double-tap-drag on a component moves it");
        }
        UiTouch.Up(host.Window, finger, from + new Point(80, 40));

        (component.X - x).ShouldBeGreaterThan(40 / canvas.Zoom, "the finger carried the component");
        (component.Y - y).ShouldBeGreaterThan(10 / canvas.Zoom);
        host.Vm.Canvas.PanX.ShouldBe(panX);
        canvas.TouchGestures.IsIdle.ShouldBeTrue();
    }

    private static (DesignCanvas Canvas, ComponentViewModel Component) PlaceOne(UiFlowTestHost host)
    {
        var vm = host.Vm;
        var template = vm.LeftPanel.AllTemplates.Single(t => t.PdkSource == PdkName && t.Name == ComponentName);
        var library = host.LibraryListBox;
        library.ScrollIntoView(template);
        UiInput.RunJobs();
        var row = (Avalonia.Controls.ListBoxItem)library.ContainerFromItem(template)!;
        UiInput.Click(host.Window, row, relX: 0.35);
        var canvas = UiInput.Descendants<DesignCanvas>(host.Window).First();
        UiInput.ClickAt(host.Window, CanvasPoint(host, canvas, 150, 150));
        UiInput.PressKey(host.Window, Key.S);
        vm.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.Select);
        vm.Canvas.Components.Count.ShouldBe(1);
        UiInput.ClickAt(host.Window, CanvasPoint(host, canvas, 700, 420));
        return (canvas, vm.Canvas.Components[0]);
    }

    private static Point CenterOf(UiFlowTestHost host, DesignCanvas canvas, ComponentViewModel component) =>
        CanvasPoint(host, canvas, component.X + component.Width / 2, component.Y + component.Height / 2);

    private static Point CanvasPoint(UiFlowTestHost host, DesignCanvas canvas, double x, double y) =>
        canvas.TranslatePoint(new Point(x * canvas.Zoom + host.Vm.Canvas.PanX, y * canvas.Zoom + host.Vm.Canvas.PanY),
            host.Window)!.Value;

    private static Point ScreenToCanvas(UiFlowTestHost host, DesignCanvas canvas, Point windowPoint)
    {
        var local = host.Window.TranslatePoint(windowPoint, canvas)!.Value;
        return new CanvasViewport(canvas.Zoom, host.Vm.Canvas.PanX, host.Vm.Canvas.PanY).ScreenToCanvas(local);
    }
}
