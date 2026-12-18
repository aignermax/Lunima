using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using CAP.Avalonia.Controls;
using CAP.Avalonia.Controls.Canvas.ActiveTool;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Panels;
using Shouldly;
using Xunit;

namespace UnitTests.UI.Flows;

/// <summary>
/// Issue #1868: users could not tell which canvas tool was active — a selection-box drag in
/// "Inspect modes" silently did nothing. These journeys drive the real MainWindow input
/// pipeline: the toolbar button and cursor follow the tool, a label names it next to the
/// pointer, Escape cancels a gesture in progress before it leaves the tool, and a drag on
/// empty canvas with a click-only tool becomes a selection box.
/// </summary>
[Trait("Category", "UiFlows")]
// Boots the real MainWindow through the input pipeline — too heavy for local default
// runs (CI covers it, the local runners exclude Category=Slow).
[Trait("Category", "Slow")]
[Collection("LocalizationSingleton")]
public class UiFlowActiveToolTests
{
    private const string PdkName = "Demo PDK";
    private const string ComponentName = "1x2 MMI Splitter"; // 80 × 55 µm

    [AvaloniaFact]
    public void ProbeTool_showsCursorButtonAndLabel_andEscapeReturnsToSelect()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        var canvas = UiInput.Descendants<DesignCanvas>(win).First();
        var label = UiInput.Descendants<ActiveToolCursorLabel>(win).Single();
        var probeButton = UiInput.Named<Button>(win, "ProbeToolButton")!;

        UiInput.Click(win, probeButton);
        vm.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.Probe);
        probeButton.Classes.ShouldContain("active", "the active tool's toolbar button stays highlighted");
        UiInput.Named<Button>(win, "SelectModeButton")!.Classes.ShouldNotContain("active");
        canvas.Cursor.ShouldBeSameAs(canvas.ToolCursors.For(InteractionMode.Probe), "the probe aims: crosshair");

        var pointer = CanvasPoint(win, vm, canvas, 400, 300);
        win.MouseMove(pointer);
        UiInput.RunJobs();
        label.IsVisible.ShouldBeTrue("a non-select tool is named next to the cursor");
        label.Text.ShouldBe(vm.CanvasInteraction.ActiveToolText);
        label.Text!.ShouldContain("Esc");
        var labelTopLeft = label.TranslatePoint(default, win)!.Value;
        (labelTopLeft.X - pointer.X).ShouldBeInRange(0, 40, "the label sits right of the pointer");
        (labelTopLeft.Y - pointer.Y).ShouldBeInRange(0, 40, "the label sits below the pointer");

        UiInput.PressKey(win, Key.Escape);
        vm.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.Select, "Escape always returns to Select");
        canvas.Cursor.ShouldBeSameAs(canvas.ToolCursors.For(InteractionMode.Select));
        label.IsVisible.ShouldBeFalse("Select shows no tool label");
        probeButton.Classes.ShouldNotContain("active");
    }

    [AvaloniaFact]
    public void WireDragInProgress_firstEscapeCancelsIt_secondEscapeReturnsToSelect()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        var canvas = UiInput.Descendants<DesignCanvas>(win).First();
        var mmi = Place(vm, 300, 200);
        var pin = mmi.Component.PhysicalPins.First();
        vm.CanvasInteraction.SetConnectModeCommand.Execute(null);
        UiInput.RunJobs();

        var (pinX, pinY) = pin.GetAbsolutePosition();
        var pinPoint = CanvasPoint(win, vm, canvas, pinX, pinY);
        var away = CanvasPoint(win, vm, canvas, 700, 500);
        win.MouseMove(pinPoint);
        win.MouseDown(pinPoint, MouseButton.Left, RawInputModifiers.LeftMouseButton);
        win.MouseMove(away, RawInputModifiers.LeftMouseButton);
        UiInput.RunJobs();
        canvas.InteractionState.ConnectionDragStartPin.ShouldBeSameAs(pin, "sanity: a wire is being dragged");
        vm.StatusText.ShouldStartWith("Drag to another pin", Case.Sensitive, "sanity: the drag status is shown");

        UiInput.PressKey(win, Key.Escape);
        canvas.InteractionState.ConnectionDragStartPin.ShouldBeNull("the first Escape cancels the wire drag");
        vm.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.Connect, "…and keeps the tool");
        vm.StatusText.ShouldBe("Connect mode: Move near a pin to start connection",
            "the drag's status must not outlive the cancelled drag");
        win.MouseUp(away, MouseButton.Left);
        UiInput.RunJobs();
        vm.Canvas.Connections.ShouldBeEmpty("a cancelled drag must not create a connection on release");

        UiInput.PressKey(win, Key.Escape);
        vm.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.Select, "the next Escape returns to Select");
    }

    [AvaloniaTheory]
    [InlineData(InteractionMode.Probe)]
    [InlineData(InteractionMode.Delete)]
    [InlineData(InteractionMode.Cut)]
    [InlineData(InteractionMode.PickAnalysisOutput)]
    public void DragOnEmptyCanvas_withClickOnlyTool_switchesToSelectAndBoxSelects(InteractionMode tool)
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        var canvas = UiInput.Descendants<DesignCanvas>(win).First();
        var mmi = Place(vm, 300, 200);
        vm.CanvasInteraction.CurrentMode = tool;
        UiInput.RunJobs();

        UiInput.DragMouse(win, CanvasPoint(win, vm, canvas, 200, 100), CanvasPoint(win, vm, canvas, 450, 350));

        vm.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.Select,
            $"a drag on empty canvas in {tool} falls back to the Select tool");
        vm.Canvas.Selection.SelectedComponents.ShouldContain(mmi, "…and the drag became a selection box");
        vm.Canvas.Components.ShouldContain(mmi, "the fallback must not run the tool's action");
    }

    [AvaloniaFact]
    public void ClickOnEmptyCanvas_withProbe_keepsTheTool()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        var canvas = UiInput.Descendants<DesignCanvas>(win).First();
        vm.CanvasInteraction.SetProbeModeCommand.Execute(null);
        UiInput.RunJobs();

        UiInput.ClickAt(win, CanvasPoint(win, vm, canvas, 600, 400));

        vm.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.Probe, "a plain click is still the tool's click");
        vm.Canvas.Selection.IsBoxSelecting.ShouldBeFalse();
    }

    private static ComponentViewModel Place(MainViewModel vm, double x, double y)
    {
        var template = vm.LeftPanel.AllTemplates.Single(t => t.PdkSource == PdkName && t.Name == ComponentName);
        var component = ComponentTemplates.CreateFromTemplate(template, x, y);
        var placed = vm.Canvas.AddComponent(component, template.Name);
        UiInput.RunJobs();
        return placed;
    }

    private static Point CanvasPoint(Window win, MainViewModel vm, DesignCanvas canvas, double x, double y) =>
        canvas.TranslatePoint(new Point(x * canvas.Zoom + vm.Canvas.PanX, y * canvas.Zoom + vm.Canvas.PanY), win)!.Value;
}
