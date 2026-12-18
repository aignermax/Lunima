using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using AvaloniaEdit;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Panels;
using CAP.Avalonia.ViewModels.DesignText;
using Shouldly;
using Xunit;
using static UnitTests.UI.Flows.DesignTextPaneFlow;

namespace UnitTests.UI.Flows;

/// <summary>
/// Where the code pane lives, through the real window: the hover button at the canvas edge,
/// the X, the splitter and header menu, closing by dragging it narrow and full screen with Esc,
/// which comes before the canvas Esc sequence of the active tool (the separate window: <see cref="UiFlowDesignTextPaneWindowTests"/>). Screenshots land in
/// <c>docs/pr-media/issue-1861/</c> with <c>UI_SHOT_DIR</c> + <c>CAP_UPDATE_PR_MEDIA=1</c>.
/// </summary>
[Trait("Category", "UiFlows")]
[Trait("Category", "Slow")]
[Collection("LocalizationSingleton")]
public class UiFlowDesignTextPaneLayoutTests
{
    [AvaloniaFact]
    public async Task EdgeButton_FadesInNearTheCorner_OpensThePane_AndTheXClosesIt()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        await LoadMziAsync(vm);
        var area = Named<Panel>(win, "CanvasOverlayHost");
        var button = Named<Button>(win, "CodePaneOpenButton");

        win.MouseMove(UiInput.PointIn(win, area, 0.4, 0.5));
        UiInput.RunJobs();
        button.Classes.ShouldNotContain("near", "the button stays hidden while the pointer is on the design");
        button.IsHitTestVisible.ShouldBeFalse("a hidden button must not swallow canvas clicks");

        var near = area.TranslatePoint(button.Bounds.BottomLeft + new Vector(-30, 20), win)!.Value;
        win.MouseMove(near);
        UiInput.RunJobs();
        button.Classes.ShouldContain("near");
        button.IsHitTestVisible.ShouldBeTrue();
        Capture(win, "06-edge-button.png");

        UiInput.Click(win, button);
        vm.DesignText.IsOpen.ShouldBeTrue("the edge button opens the pane");
        button.IsVisible.ShouldBeFalse();

        UiInput.Click(win, Named<Button>(win, "CloseDesignTextButton"));
        vm.DesignText.IsOpen.ShouldBeFalse("the X in the pane header closes it");
        button.IsVisible.ShouldBeTrue();
    }

    [AvaloniaFact]
    public async Task SplitterMenu_FullScreen_HidesTheCanvas_AndEscRestoresIt()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        await LoadMziAsync(vm);
        vm.DesignText.IsOpen = true;
        UiInput.RunJobs();
        var splitter = Named<GridSplitter>(win, "DesignTextPaneSplitter");

        var menu = RightClick(win, splitter);
        MenuItem(menu, "CloseItem").IsVisible.ShouldBeTrue();
        MenuItem(menu, "OpenWindowItem").IsVisible.ShouldBeTrue();
        Invoke(menu, "FullScreenItem");

        vm.DesignText.IsFullScreen.ShouldBeTrue();
        Named<DockPanel>(win, "CanvasArea").IsVisible.ShouldBeFalse("full screen hides the canvas");
        var editorArea = Named<global::Avalonia.Controls.Grid>(win, "EditorArea");
        Named<Border>(win, "DesignTextPaneBorder").Bounds.Width.ShouldBeGreaterThan(editorArea.Bounds.Width * 0.95,
            "the pane takes the whole editor area");
        Capture(win, "07-full-screen.png");

        var editor = UiInput.Descendants<TextEditor>(win).Single(e => e.Name == "DesignTextEditor");
        editor.TextArea.Focus();
        UiInput.PressKey(win, Key.Escape);
        vm.DesignText.IsFullScreen.ShouldBeFalse("Esc leaves full screen, also from inside the editor");
        Named<DockPanel>(win, "CanvasArea").IsVisible.ShouldBeTrue();
        vm.DesignText.IsOpen.ShouldBeTrue("Esc keeps the pane open beside the canvas");

        var headerMenu = RightClick(win, Named<DockPanel>(win, "DesignTextPaneHeader"));
        Invoke(headerMenu, "CloseItem");
        vm.DesignText.IsOpen.ShouldBeFalse("the header menu closes the pane");
    }

    [AvaloniaFact]
    public async Task FullScreenWithProbeTool_FirstEscExitsFullScreen_SecondEscReturnsToSelect()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        await LoadMziAsync(vm);
        UiInput.Click(win, Named<Button>(win, "ProbeToolButton"));
        vm.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.Probe, "sanity: the probe tool is active");
        vm.DesignText.IsOpen = true;
        vm.DesignText.ToggleFullScreenCommand.Execute(null);
        UiInput.RunJobs();
        vm.DesignText.IsFullScreen.ShouldBeTrue("sanity: the pane is full screen");

        UiInput.PressKey(win, Key.D);
        vm.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.Probe,
            "canvas shortcuts stay off while the canvas is hidden behind the full-screen pane");

        UiInput.PressKey(win, Key.Escape);
        vm.DesignText.IsFullScreen.ShouldBeFalse("the first Esc leaves full screen");
        vm.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.Probe, "…and keeps the active tool");

        UiInput.PressKey(win, Key.Escape);
        vm.CanvasInteraction.CurrentMode.ShouldBe(InteractionMode.Select, "the second Esc returns to Select");
        vm.DesignText.IsOpen.ShouldBeTrue("neither Esc closes the pane");
    }

    [AvaloniaFact]
    public async Task DraggingThePaneNarrow_ClosesIt_AndItReopensAtTheDefaultWidth()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        await LoadMziAsync(vm);
        vm.DesignText.PaneWidth = 600;
        vm.DesignText.IsOpen = true;
        UiInput.RunJobs();
        var grid = Named<global::Avalonia.Controls.Grid>(win, "DesignTextPaneGrid");
        var splitter = Named<GridSplitter>(win, "DesignTextPaneSplitter");

        var from = UiInput.PointIn(win, splitter);
        UiInput.DragMouse(win, from, from + new Vector(200, 0));
        vm.DesignText.IsOpen.ShouldBeTrue("a drag that leaves the pane wide enough only resizes it");
        vm.DesignText.PaneWidth.ShouldBe(400, 5);

        from = UiInput.PointIn(win, splitter);
        UiInput.DragMouse(win, from, from + new Vector(300, 0));
        vm.DesignText.IsOpen.ShouldBeFalse("dragging the pane narrower than the threshold closes it");
        vm.DesignText.PaneWidth.ShouldBe(DesignTextPaneViewModel.DefaultPaneWidth);

        vm.DesignText.IsOpen = true;
        UiInput.RunJobs();
        grid.ColumnDefinitions[1].Width.Value.ShouldBe(DesignTextPaneViewModel.DefaultPaneWidth,
            "the pane reopens at the default width, not as a sliver");
    }
}
