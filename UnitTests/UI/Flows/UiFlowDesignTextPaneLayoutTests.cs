using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using AvaloniaEdit;
using CAP.Avalonia.Commands;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.DesignText;
using CAP.Avalonia.Views;
using CAP.Avalonia.Views.Panels;
using Shouldly;
using UnitTests.Integration;
using UnitTests.UI.Showcase;
using Xunit;

namespace UnitTests.UI.Flows;

/// <summary>
/// Where the code pane lives, through the real window: the hover button at the canvas edge,
/// the X, the splitter and header menu, closing by dragging it narrow, full screen with Esc and
/// a separate window that docks back when closed. Screenshots land in
/// <c>docs/pr-media/issue-1861/</c> with <c>UI_SHOT_DIR</c> + <c>CAP_UPDATE_PR_MEDIA=1</c>.
/// </summary>
[Trait("Category", "UiFlows")]
[Trait("Category", "Slow")]
[Collection("LocalizationSingleton")]
public class UiFlowDesignTextPaneLayoutTests
{
    private const int CaptureAttempts = 3;

    [AvaloniaFact]
    public async Task EdgeButton_FadesInNearTheCorner_OpensThePane_AndTheXClosesIt()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        await LoadMziAsync(vm);
        var area = Named<Panel>(win, "CanvasOverlayHost");
        var button = Named<Button>(win, "CodePaneOpenButton");

        win.MouseMove(PointIn(win, area, 0.4, 0.5));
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

    [AvaloniaFact]
    public async Task SeparateWindow_KeepsOneLiveEditor_AndClosingItDocksThePaneBack()
    {
        using var host = new UiFlowTestHost();
        var (vm, win) = (host.Vm, host.Window);
        await LoadMziAsync(vm);
        vm.DesignText.IsOpen = true;
        UiInput.RunJobs();
        var editor = SingleEditor(win);

        Invoke(RightClick(win, Named<GridSplitter>(win, "DesignTextPaneSplitter")), "OpenWindowItem");

        vm.DesignText.IsDetached.ShouldBeTrue();
        var paneWindow = win.OwnedWindows.OfType<DesignTextPaneWindow>().ShouldHaveSingleItem();
        UiInput.Descendants<TextEditor>(win).ShouldNotContain(e => e.Name == "DesignTextEditor",
            "the editor moved out of the main window");
        SingleEditor(paneWindow).ShouldBeSameAs(editor, "the one editor moves; no second editor binds the text");
        Named<global::Avalonia.Controls.Grid>(win, "DesignTextPaneGrid").IsVisible.ShouldBeFalse();

        var splitter = vm.Canvas.Components.Single(c => c.Component.Identifier == "mzi_splitter");
        vm.CommandManager.ExecuteCommand(new MoveComponentCommand(vm.Canvas, splitter, splitter.X, splitter.Y, 300, splitter.Y));
        await WaitUntil(() => editor.Text.Contains("mzi_splitter: {x: 300,", StringComparison.Ordinal),
            "a canvas edit reaches the editor in the separate window");
        Capture(paneWindow, "08-separate-window.png");

        paneWindow.Close();
        UiInput.RunJobs();
        vm.DesignText.IsDetached.ShouldBeFalse("closing the window docks the pane back");
        vm.DesignText.IsOpen.ShouldBeTrue();
        SingleEditor(win).ShouldBeSameAs(editor);
        Named<global::Avalonia.Controls.Grid>(win, "DesignTextPaneGrid").IsVisible.ShouldBeTrue();
        win.OwnedWindows.OfType<DesignTextPaneWindow>().ShouldBeEmpty();
        paneWindow.Host.Child.ShouldBeNull("the closed window keeps nothing of the pane");

        // Detach and dock repeatedly: still one window at most and one editor, nothing piles up.
        for (var round = 0; round < 3; round++)
        {
            vm.DesignText.ToggleWindowCommand.Execute(null);
            UiInput.RunJobs();
            var again = win.OwnedWindows.OfType<DesignTextPaneWindow>().ShouldHaveSingleItem();
            SingleEditor(again).ShouldBeSameAs(editor);
            vm.DesignText.ToggleWindowCommand.Execute(null);
            UiInput.RunJobs();
            win.OwnedWindows.OfType<DesignTextPaneWindow>().ShouldBeEmpty("docking back closes the window");
            SingleEditor(win).ShouldBeSameAs(editor);
        }
    }

    private static async Task LoadMziAsync(MainViewModel vm)
    {
        var example = Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), "Mach-Zehnder Interferometer.lun");
        (await vm.FileOperations.LoadDesignFromPathAsync(example)).ShouldBeTrue();
        vm.DesignText.TypingDelay = TimeSpan.Zero;
        vm.DesignText.DesignChangeDelay = TimeSpan.Zero;
        UiInput.RunJobs();
    }

    private static TextEditor SingleEditor(Visual root) =>
        UiInput.Descendants<TextEditor>(root).Single(e => e.Name == "DesignTextEditor");

    private static T Named<T>(Visual root, string name) where T : Control =>
        UiInput.Descendants<T>(root).Single(c => c.Name == name);

    private static Point PointIn(Window window, Visual control, double relX, double relY) =>
        UiInput.PointIn(window, control, relX, relY);

    /// <summary>Right-clicks the control through the window's input pipeline; returns its open context menu.</summary>
    private static ContextMenu RightClick(Window window, Control control)
    {
        var point = UiInput.PointIn(window, control);
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Right, RawInputModifiers.RightMouseButton);
        window.MouseUp(point, MouseButton.Right);
        UiInput.RunJobs();
        var menu = control.ContextMenu.ShouldNotBeNull();
        menu.IsOpen.ShouldBeTrue($"right-click on {control.Name} opens the pane menu");
        menu.ShouldBeOfType<DesignTextPaneMenu>();
        return menu;
    }

    private static MenuItem MenuItem(ContextMenu menu, string name) =>
        menu.Items.OfType<MenuItem>().Single(item => item.Name == name);

    /// <summary>Clicks a menu entry (the popup is its own top level, so the click is raised on the item).</summary>
    private static void Invoke(ContextMenu menu, string name)
    {
        var item = MenuItem(menu, name);
        item.IsVisible.ShouldBeTrue($"{name} is offered");
        item.RaiseEvent(new RoutedEventArgs(global::Avalonia.Controls.MenuItem.ClickEvent));
        menu.Close();
        UiInput.RunJobs();
    }

    private static async Task WaitUntil(Func<bool> condition, string because)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            clock.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10), because);
            await Task.Delay(20);
            UiInput.RunJobs();
        }
    }

    private static void Capture(TopLevel window, string name)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("UI_SHOT_DIR")))
            return;
        var directory = ScreenshotArtifacts.ResolvePrMediaDirectory("issue-1861");
        Directory.CreateDirectory(directory);
        ScreenshotArtifacts.SettleAnimations();
        WriteableBitmap? bitmap = null;
        for (int attempt = 0; attempt < CaptureAttempts; attempt++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var frame = window.CaptureRenderedFrame();
            if (frame == null)
                continue;
            bitmap?.Dispose();
            bitmap = frame;
        }
        bitmap.ShouldNotBeNull($"no frame captured for {name}");
        using (bitmap)
            ScreenshotArtifacts.SavePng(bitmap, Path.Combine(directory, name));
    }
}
