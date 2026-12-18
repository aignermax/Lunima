using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using CAP.Avalonia.Controls;
using CAP.Avalonia.Views;
using Shouldly;
using Xunit;

namespace UnitTests.UI.Flows;

/// <summary>
/// User story: the Home screen never traps the user. Its corner X, Esc and a tap on the dimmed
/// editor beside the card all close it like "Continue without a project"; the chapter list
/// header counts the chapters it lists.
/// </summary>
[Trait("Category", "UiFlows")]
[Collection("LocalizationSingleton")]
public class HomeDismissFlowTests
{
    private const int RevealMilliseconds = 180;
    private const double WindowWidth = 1280;
    private const double WindowHeight = 900;
    private const double NextClickOffset = 40;

    [AvaloniaFact]
    public async Task CornerX_ClosesHome()
    {
        using var host = await ShowHomeAsync();
        var close = UiInput.Named<Button>(host.Window, "HomeCloseButton").ShouldNotBeNull();
        close.IsEffectivelyVisible.ShouldBeTrue();
        CaptureForPr(host.Window, "home-close-x.png");

        UiInput.Click(host.Window, close);

        host.Vm.Home.IsHomeVisible.ShouldBeFalse();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Escape_ClosesHome_EvenWhileTheCanvasBelowHasFocus(bool canvasFocused)
    {
        using var host = await ShowHomeAsync();
        if (canvasFocused)
            UiInput.Descendants<DesignCanvas>(host.Window).First().Focus().ShouldBeTrue();
        UiInput.RunJobs();

        UiInput.PressKey(host.Window, Key.Escape);

        host.Vm.Home.IsHomeVisible.ShouldBeFalse();
    }

    [AvaloniaFact]
    public async Task Escape_IsIgnoredWhileTheStartupProjectLoads()
    {
        using var host = await ShowHomeAsync();
        host.Vm.Home.IsStartupLoadInProgress = true;

        UiInput.PressKey(host.Window, Key.Escape);

        host.Vm.Home.IsHomeVisible.ShouldBeTrue();
    }

    [AvaloniaFact]
    public async Task TapOnTheDimmedEditor_ClosesHome_ButATapOnTheCardDoesNot()
    {
        using var host = await ShowHomeAsync();
        var card = UiInput.Named<Border>(host.Window, "HomeCard").ShouldNotBeNull();
        var cardTopLeft = card.TranslatePoint(new Point(0, 0), host.Window).ShouldNotBeNull();

        UiInput.Click(host.Window, card, relX: 0.5, relY: 0.01);
        host.Vm.Home.IsHomeVisible.ShouldBeTrue("a tap on the card's padding keeps Home open");

        UiInput.ClickAt(host.Window, new Point(cardTopLeft.X / 2, cardTopLeft.Y + card.Bounds.Height / 2));

        host.Vm.Home.IsHomeVisible.ShouldBeFalse();
    }

    [AvaloniaFact]
    public async Task Escape_WithTheSearchContextMenuOpen_ClosesOnlyTheMenu()
    {
        using var host = await ShowHomeAsync();
        var menu = OpenSearchContextMenu(host);

        UiInput.PressKey(host.Window, Key.Escape);

        menu.IsOpen.ShouldBeFalse("Esc closes the open menu first");
        host.Vm.Home.IsHomeVisible.ShouldBeTrue("the Esc that closed the menu must not close Home too");
        UiInput.PressKey(host.Window, Key.Escape);
        host.Vm.Home.IsHomeVisible.ShouldBeFalse("the next Esc closes Home");
    }

    [AvaloniaFact]
    public async Task TapOnTheDim_WithTheSearchContextMenuOpen_ClosesOnlyTheMenu()
    {
        using var host = await ShowHomeAsync();
        var menu = OpenSearchContextMenu(host);
        var dim = DimPoint(host.Window);

        UiInput.ClickAt(host.Window, dim);

        menu.IsOpen.ShouldBeFalse("a click outside light-dismisses the menu");
        host.Vm.Home.IsHomeVisible.ShouldBeTrue("the click that closed the menu must not close Home too");
        // Elsewhere on the dim, so the second click is not read as a double-click.
        UiInput.ClickAt(host.Window, dim + new Vector(0, NextClickOffset));
        host.Vm.Home.IsHomeVisible.ShouldBeFalse("the next click on the dim closes Home");
    }

    [AvaloniaFact]
    public async Task ChapterListHeader_CountsTheListedChapters()
    {
        using var host = await ShowHomeAsync();
        var home = UiInput.Descendants<HomeView>(host.Window).Single();
        var chapters = UiInput.Descendants<Expander>(home).Single();
        var listed = host.Vm.Home.TourEntries.Count;

        listed.ShouldBe(host.Vm.LearningPath.Chapters.Count);
        chapters.Header.ShouldBe(host.Vm.Home.AllChaptersText);
        (chapters.Header as string).ShouldNotBeNull().ShouldContain(listed.ToString());
    }

    private static async Task<UiFlowTestHost> ShowHomeAsync()
    {
        var host = new UiFlowTestHost();
        host.Window.Width = WindowWidth;
        host.Window.Height = WindowHeight;
        host.Vm.Home.Show();
        await Task.Delay(RevealMilliseconds);
        UiInput.RunJobs();
        return host;
    }

    /// <summary>Right-clicks the recents search box (shown once a recent project exists) and returns its open context menu.</summary>
    private static FlyoutBase OpenSearchContextMenu(UiFlowTestHost host)
    {
        host.Vm.Home.HasAnyRecentProjects = true;
        UiInput.RunJobs();
        var home = UiInput.Descendants<HomeView>(host.Window).Single();
        var search = UiInput.Descendants<TextBox>(home).Single(box => box.IsEffectivelyVisible);
        var point = UiInput.PointIn(host.Window, search);
        host.Window.MouseMove(point);
        host.Window.MouseDown(point, MouseButton.Right, RawInputModifiers.RightMouseButton);
        host.Window.MouseUp(point, MouseButton.Right);
        UiInput.RunJobs();
        var menu = search.ContextFlyout.ShouldNotBeNull("the search box offers a context menu");
        menu.IsOpen.ShouldBeTrue("a right-click opens the search box's context menu");
        return menu;
    }

    private static Point DimPoint(Window window)
    {
        var card = UiInput.Named<Border>(window, "HomeCard").ShouldNotBeNull();
        var topLeft = card.TranslatePoint(new Point(0, 0), window).ShouldNotBeNull();
        return new Point(topLeft.X / 2, topLeft.Y + card.Bounds.Height / 2);
    }

    private static void CaptureForPr(Window window, string name)
    {
        var directory = ScreenshotArtifacts.ResolvePrMediaDirectory("home-dismiss");
        Directory.CreateDirectory(directory);
        ScreenshotArtifacts.SettleAnimations();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using WriteableBitmap? frame = window.CaptureRenderedFrame();
        frame.ShouldNotBeNull($"no frame captured for {name}");
        ScreenshotArtifacts.SavePng(frame, Path.Combine(directory, name)).Length.ShouldBeGreaterThan(0);
    }
}
