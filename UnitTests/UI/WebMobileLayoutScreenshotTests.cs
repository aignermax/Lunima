using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using CAP.Avalonia.Controls;
using CAP.Avalonia.ViewModels.Shell;
using CAP.Avalonia.Views.Shell;
using Shouldly;
using UnitTests.UI.Flows;
using UnitTests.UI.Showcase;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// The editor on a phone and a tablet in landscape, after the first touch: on the phone the side
/// panes collapse so the canvas gets the width and the toolbar toggles bring one pane back; on
/// the tablet the panes stay. Toolbar buttons are touch-sized and nothing essential leaves the
/// screen. Frames go to <c>docs/pr-media/issue-1718/</c> with <c>CAP_UPDATE_PR_MEDIA=1</c>.
/// </summary>
[Trait("Category", "UiScreenshots")]
// Boots the real MainWindow — too heavy for local default runs (CI covers it).
[Trait("Category", "Slow")]
[Collection("LocalizationSingleton")]
public class WebMobileLayoutScreenshotTests
{
    private const double MinTouchTarget = CompactLayoutViewModel.TouchToolbarButtonSize;

    [AvaloniaFact]
    public async Task PhoneLandscape_CollapsesThePanes_AndTheToolbarTogglesBringThemBack()
    {
        using var host = new UiFlowTestHost();
        await StageAsync(host, 844, 390);
        var win = host.Window;

        host.Vm.CompactLayout.IsCompact.ShouldBeTrue();
        Named(win, "LeftPanelGrid").IsVisible.ShouldBeFalse();
        Named(win, "RightPanelGrid").IsVisible.ShouldBeFalse();
        Canvas(win).Bounds.Width.ShouldBeGreaterThan(win.Bounds.Width * 0.9, "the canvas gets the phone's width");
        AssertTouchSizedToolbar(win);
        AssertOnScreen(win, StatusBar(win), "status bar");
        var run = Named(win, "CompactRunButton");
        run.IsEffectivelyVisible.ShouldBeTrue("Run (the demo's key action) is pinned on a phone");
        AssertOnScreen(win, run, "pinned Run button");
        Named(win, "OpenInDesktopButton").IsVisible.ShouldBeFalse("there is no desktop app on a phone");
        UiInput.Descendants<Border>(win).First(b => b.Classes.Contains("dockFrame")).IsVisible
            .ShouldBeFalse("the error console bar folds away on a phone");
        Toolbar(win).GetVisualDescendants().OfType<Button>().Single(b => b.Command == host.Vm.ZoomInCommand)
            .IsVisible.ShouldBeFalse("pinch replaces the zoom buttons on a phone");
        ((Button)run).Command.ShouldBeSameAs(((Button)Named(win, "RunSimulationButton")).Command);
        Capture(win, "01-phone-844x390.png");

        UiTouch.Tap(win, UiInput.PointIn(win, Named(win, "CompactLibraryButton")));
        Named(win, "LeftPanelGrid").IsVisible.ShouldBeTrue();
        Named(win, "RightPanelGrid").IsVisible.ShouldBeFalse();
        Capture(win, "02-phone-library-open.png");

        UiTouch.Tap(win, UiInput.PointIn(win, Named(win, "CompactPropertiesButton")));
        Named(win, "LeftPanelGrid").IsVisible.ShouldBeFalse("one pane at a time on a phone");
        Named(win, "RightPanelGrid").IsVisible.ShouldBeTrue();
        Capture(win, "03-phone-properties-open.png");
    }

    [AvaloniaFact]
    public async Task PhoneLandscape_ASwipeScrollsTheToolbar_ToTheToolsPastTheEdge()
    {
        using var host = new UiFlowTestHost();
        await StageAsync(host, 844, 390);
        var win = host.Window;
        var scroller = Toolbar(win).GetVisualDescendants().OfType<ScrollViewer>().First();
        scroller.Extent.Width.ShouldBeGreaterThan(scroller.Viewport.Width, "the phone toolbar overflows");
        var from = UiInput.PointIn(win, Named(win, "ZoomToFitButton"));

        UiTouch.Drag(win, from, from - new Point(400, 0), steps: 12);

        scroller.Offset.X.ShouldBeGreaterThan(200, "a horizontal swipe scrolls the toolbar");
        Capture(win, "05-phone-toolbar-swiped.png");
    }

    [AvaloniaFact]
    public async Task TabletLandscape_KeepsThePanes_WithTouchSizedToolbar()
    {
        using var host = new UiFlowTestHost();
        await StageAsync(host, 1180, 820);
        var win = host.Window;

        host.Vm.CompactLayout.IsCompact.ShouldBeFalse();
        host.Vm.CompactLayout.IsTouchMode.ShouldBeTrue();
        Named(win, "LeftPanelGrid").IsVisible.ShouldBeTrue();
        Named(win, "RightPanelGrid").IsVisible.ShouldBeTrue();
        Named(win, "CompactLibraryButton").IsVisible.ShouldBeFalse();
        AssertTouchSizedToolbar(win);
        AssertOnScreen(win, StatusBar(win), "status bar");
        Capture(win, "04-tablet-1180x820.png");

        win.MouseMove(UiInput.PointIn(win, Canvas(win), 0.5, 0.5));
        win.MouseDown(UiInput.PointIn(win, Canvas(win), 0.97, 0.9), Avalonia.Input.MouseButton.Left,
            Avalonia.Input.RawInputModifiers.LeftMouseButton);
        win.MouseUp(UiInput.PointIn(win, Canvas(win), 0.97, 0.9), Avalonia.Input.MouseButton.Left);
        UiInput.RunJobs();
        host.Vm.CompactLayout.IsTouchMode.ShouldBeFalse("a mouse click brings the desktop target size back");
        Named(win, "SelectModeButton").Bounds.Height.ShouldBeLessThan(MinTouchTarget);
    }

    [AvaloniaFact]
    public void PhoneLandscape_HomeCardScrolls_SoEveryActionIsReachable()
    {
        using var host = new UiFlowTestHost();
        var win = host.Window;
        win.Width = 844;
        win.Height = 390;
        host.Vm.Home.IsHomeVisible = true;
        UiInput.RunJobs();
        var card = UiInput.Named<Border>(win, "HomeCard")!;
        var scroller = card.GetVisualAncestors().OfType<ScrollViewer>().First();

        scroller.Extent.Height.ShouldBeGreaterThan(scroller.Viewport.Height, "the card is taller than a phone");
        UiTouch.Drag(win, new Point(420, 330), new Point(420, 60), steps: 10);

        scroller.Offset.Y.ShouldBeGreaterThan(100, "a vertical swipe reaches the lower half of the card");
        Capture(win, "06-phone-home-scrolled.png");
    }

    [AvaloniaFact]
    public async Task MouseOnly_NarrowDesktopWindow_KeepsTheDesktopToolbarAndPanes()
    {
        using var host = new UiFlowTestHost();
        host.Window.Width = 844;
        host.Window.Height = 600;
        UiInput.RunJobs();
        await Task.Yield();

        host.Vm.CompactLayout.IsTouchMode.ShouldBeFalse();
        Named(host.Window, "LeftPanelGrid").IsVisible.ShouldBeTrue();
        Toolbar(host.Window).GetVisualDescendants().OfType<Button>()
            .First(b => b.Classes.Contains("toolbar") && b.IsEffectivelyVisible)
            .Bounds.Height.ShouldBeLessThan(MinTouchTarget, "desktop mouse sizing is unchanged");
    }

    private static async Task StageAsync(UiFlowTestHost host, double width, double height)
    {
        var win = host.Window;
        host.Vm.CompactLayout.IsBrowserHost = true; // the web app's layout, rendered on the desktop host
        await ShowcaseCircuit.BuildChipAsync(host.Vm);
        win.Width = width;
        win.Height = height;
        UiInput.RunJobs();
        // The first finger switches the shell to touch mode (empty corner: deselects only).
        UiTouch.Tap(win, UiInput.PointIn(win, Canvas(win), 0.97, 0.9));
        UiInput.RunJobs();
        ShowcaseCircuit.FitView(win, host.Vm);
        await ShowcaseCircuit.WaitForRoutingIdleAsync(host.Vm.Canvas);
        UiInput.RunJobs();
    }

    private static void AssertTouchSizedToolbar(Window win)
    {
        var buttons = Toolbar(win).GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("toolbar") && b.IsEffectivelyVisible).ToList();
        buttons.ShouldNotBeEmpty();
        foreach (var button in buttons)
            button.Bounds.Height.ShouldBeGreaterThanOrEqualTo(MinTouchTarget, $"toolbar button {button.Name} is a fingertip target");
        AssertOnScreen(win, Toolbar(win), "toolbar");
    }

    private static void AssertOnScreen(Window win, Visual visual, string what)
    {
        var bottomRight = visual.TranslatePoint(new Point(visual.Bounds.Width, visual.Bounds.Height), win)!.Value;
        bottomRight.Y.ShouldBeLessThanOrEqualTo(win.Bounds.Height + 0.5, $"the {what} stays on screen");
        bottomRight.X.ShouldBeLessThanOrEqualTo(win.Bounds.Width + 0.5, $"the {what} stays on screen");
    }

    private static void Capture(Window win, string fileName)
    {
        var dir = ScreenshotArtifacts.ResolvePrMediaDirectory("issue-1718");
        Directory.CreateDirectory(dir);
        ScreenshotArtifacts.SettleAnimations();
        using var frame = win.CaptureRenderedFrame();
        frame.ShouldNotBeNull();
        ScreenshotArtifacts.SavePng(frame, Path.Combine(dir, fileName));
    }

    private static Control Named(Window win, string name) =>
        UiInput.Named<Control>(win, name) ?? throw new InvalidOperationException($"{name} not found");

    private static DesignCanvas Canvas(Window win) => UiInput.Descendants<DesignCanvas>(win).First();

    private static MainToolbarView Toolbar(Window win) => UiInput.Descendants<MainToolbarView>(win).First();

    private static Border StatusBar(Window win) =>
        UiInput.Descendants<Border>(win).First(b => b.Classes.Contains("statusbar"));
}
